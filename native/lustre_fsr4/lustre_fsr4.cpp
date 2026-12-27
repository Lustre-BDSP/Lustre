// Lustre: AMD FSR 4 for Unity's Vulkan renderer - a Unity native rendering plugin (liblustre_fsr4.so on Linux, lustre_fsr4.dll on
// Windows). NOT shipped code of the original game: part of the PC port (Assets/Scripts/_Ours/PcPlatform/PcFsr4.cs is its C# side).
//
// FSR 4 is AMD's: its Vulkan runtime is Windows DLLs (amd_fidelityfx_loader_vk.dll + amd_fidelityfx_upscaler_vk.dll from AMD's
// FSR SDK 2.4, whose upscaler DLL carries FSR 4 itself). On Windows they are loaded as they are (LoadLibrary) and called through
// AMD's FSR API (ffxCreateContext / ffxDispatch ...); on Linux ffx-vk-linux (libffx_vk_linux.so, MIT) maps them natively and
// exposes the same API. The player ships them in fsr4/ beside the executable (Lustre.x86_64 / Lustre.exe; LUSTRE_FSR4_DIR, or the old
// UDPR_FSR4_DIR, names another folder). Without them, or on another GPU, nothing below changes Unity's Vulkan device and the C#
// side reports why FSR 4 is not offered.
//
// 1. Start-up (the plugin is preloaded - setup/lib/preload_plugins.py puts it in the player's BuildSettings): it hooks Unity's
//    Vulkan initialisation. With the files present: the instance asks for Vulkan 1.3 (Unity asks 1.1) and the device gets the
//    features FSR 4's shaders use - every feature the GPU has, as AMD's own probe enables them (CR2-U's approach): Unity's
//    per-extension feature blocks that Vulkan 1.1/1.2/1.3 cover are replaced by the core blocks (the spec forbids both).
// 2. Device ready: AMD's library is loaded and asked which FSR it offers (a small context's provider version: 4.x where the
//    SDK DLL's own GPU checks take the GPU - on Linux ffx-vk-linux from e1d5a41 on answers them without AMD's driver DLL, which
//    stays optional: beside the SDK DLLs the SDK takes its FSR 4 from it, the same 4.1.2; on Windows AMD's driver answers).
// 3. Per frame (render thread, a plugin event from PcFsr4Upscaler's render-graph pass): Unity's textures are put in the layouts
//    the dispatch wants (AccessTexture records the barriers and Unity tracks the new layouts), the depth copied to an R32 image
//    when it has stencil (AMD's SDK views a depth image as D32 only), and the upscale recorded into Unity's command buffer.
//    Contexts are per camera (PcFsr4Upscaler's context handles) and are destroyed once Unity says the GPU is past them - never
//    vkDeviceWaitIdle: Unity's threads use the queue.
//
// Platforms: one source (the "platform" section below: library loading, the executable's folder, the environment). Windows has
// no HDR presenter (hdr_present.cpp is the Linux player's; Windows players are Vulkan-only). FSR 4 Lite: AMD's SDK has no option
// for the model (its DLLs pick it from the GPU - Lite on Radeon 800M); ffx-vk-linux chooses it on Linux by what it tells the DLLs
// about the GPU (ffxvkFsr4Model), and on Windows the plugin tells them the same (lite::start, at start-up).
#include <IUnityGraphics.h>
#include <IUnityGraphicsVulkan.h>
#include <IUnityInterface.h>
#include <IUnityLog.h>
#include "environment.h"

#ifdef _WIN32
// (AMD's headers declare the API's entry points dllexport: declarations only, this DLL defines and exports none of them)
#include <ffx_api.h>
#include <ffx_upscale.h>
#include <vk/ffx_api_vk.h>

#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#else
#include "hdr_present.h"
#include "../lustre_dlss/lustre_dlss.h"   // (our interface only: NVIDIA's code stays in liblustre_dlss.so)

#define __declspec(x) // (AMD's headers mark the API's entry points dllexport)
#include <ffx_api.h>
#include <ffx_upscale.h>
#include <vk/ffx_api_vk.h>

#include <dlfcn.h>
#include <sys/stat.h>
#include <unistd.h>
#endif

#include <algorithm>
#include <cctype>
#include <atomic>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <map>
#include <mutex>
#include <string>
#include <vector>

namespace {

// ---------------------------------------------------------------------------------------------------------------- platform
// library loading, files, the environment: dlopen / readlink on Linux, LoadLibraryExW / GetModuleFileNameW on Windows (paths
// are UTF-8 here and UTF-16 for Windows' calls)
#ifdef _WIN32
const char* const kExe = "Lustre.exe";
const char* const kLib = "amd_fidelityfx_loader_vk.dll";      // AMD's loader, which loads the upscaler DLL beside it

std::wstring wide(const std::string& s) {
    if (s.empty())
        return {};
    int n = MultiByteToWideChar(CP_UTF8, 0, s.c_str(), int(s.size()), nullptr, 0);
    std::wstring w(size_t(n), L'\0');
    MultiByteToWideChar(CP_UTF8, 0, s.c_str(), int(s.size()), &w[0], n);
    return w;
}

std::string utf8(const wchar_t* w, int len = -1) {
    int n = WideCharToMultiByte(CP_UTF8, 0, w, len, nullptr, 0, nullptr, nullptr);
    if (n <= 0)
        return {};
    std::string s(size_t(n), '\0');
    WideCharToMultiByte(CP_UTF8, 0, w, len, &s[0], n, nullptr, nullptr);
    if (len < 0 && !s.empty() && s.back() == '\0')
        s.pop_back();
    return s;
}

bool exists(const std::string& p) {
    return GetFileAttributesW(wide(p).c_str()) != INVALID_FILE_ATTRIBUTES;
}

std::string envVar(const char* name) {
    const std::wstring w = wide(name);
    const wchar_t* v = _wgetenv(w.c_str());
    return v ? utf8(v) : std::string();
}

std::string exeDir() {
    std::vector<wchar_t> b(32768);
    DWORD n = GetModuleFileNameW(nullptr, b.data(), DWORD(b.size()));
    if (!n || n >= b.size())
        return {};
    std::string d = utf8(b.data(), int(n));
    size_t cut = d.find_last_of("\\/");
    return cut == std::string::npos ? std::string() : d.substr(0, cut);
}

// Windows' text for its last error ("error 126: The specified module could not be found.")
std::string lastError() {
    DWORD e = GetLastError();
    wchar_t* text = nullptr;
    FormatMessageW(FORMAT_MESSAGE_ALLOCATE_BUFFER | FORMAT_MESSAGE_FROM_SYSTEM | FORMAT_MESSAGE_IGNORE_INSERTS, nullptr, e, 0,
                   reinterpret_cast<wchar_t*>(&text), 0, nullptr);
    std::string s = "error " + std::to_string(unsigned(e));
    if (text) {
        std::string t = utf8(text);
        LocalFree(text);
        while (!t.empty() && (t.back() == '\n' || t.back() == '\r' || t.back() == ' '))
            t.pop_back();
        s += ": " + t;
    }
    return s;
}

// AMD's DLLs, with the DLLs they import searched beside them first (LOAD_WITH_ALTERED_SEARCH_PATH: a full path)
void* openLibrary(const std::string& path, std::string& error) {
    std::wstring w = wide(path);
    for (wchar_t& c : w)
        if (c == L'/')
            c = L'\\';
    HMODULE h = LoadLibraryExW(w.c_str(), nullptr, LOAD_WITH_ALTERED_SEARCH_PATH);
    if (!h) {
        error = lastError();
        // AMD's DLLs are built with Visual C++ 2015-2022: its runtime (MSVCP140.dll, VCRUNTIME140(_1).dll) has to be on the system
        // (or beside them in fsr4/)
        if (exists(path) && !GetModuleHandleW(L"msvcp140.dll") && !LoadLibraryExW(L"msvcp140.dll", nullptr, 0))
            error += " (AMD's DLLs need the Microsoft Visual C++ 2015-2022 Redistributable (x64): MSVCP140.dll is not on this system)";
    }
    return reinterpret_cast<void*>(h);
}

void* symbol(void* lib, const char* name) {
    return reinterpret_cast<void*>(GetProcAddress(reinterpret_cast<HMODULE>(lib), name));
}
#else
const char* const kExe = "Lustre.x86_64";
const char* const kLib = "libffx_vk_linux.so";                // ffx-vk-linux, which maps AMD's DLLs

bool exists(const std::string& p) {
    struct stat st;
    return stat(p.c_str(), &st) == 0;
}

std::string envVar(const char* name) {
    const char* v = std::getenv(name);
    return v ? std::string(v) : std::string();
}

std::string exeDir() {
    char exe[4096];
    ssize_t n = readlink("/proc/self/exe", exe, sizeof(exe) - 1);
    if (n <= 0)
        return {};
    exe[n] = 0;
    std::string d(exe);
    return d.substr(0, d.rfind('/'));
}

void* openLibrary(const std::string& path, std::string& error) {
    void* h = dlopen(path.c_str(), RTLD_NOW | RTLD_LOCAL);
    if (!h) {
        const char* e = dlerror();
        error = e ? e : "?";
    }
    return h;
}

void* symbol(void* lib, const char* name) {
    return dlsym(lib, name);
}
#endif

// ---------------------------------------------------------------------------------------------------------------- state
IUnityLog* g_log = nullptr;
IUnityGraphics* g_graphics = nullptr;
IUnityGraphicsVulkanV2* g_vk = nullptr;

enum State { kNotLoaded = 0, kLoadedLate = 1, kIntercepted = 2, kDeviceMade = 3, kReady = 4 };
int g_state = kNotLoaded;
std::string g_problem = "the plugin did not see Unity's Vulkan start (not preloaded, or not the Vulkan renderer)";
std::string g_version;
std::string g_dir;           // FSR 4's folder ("" not found)
bool g_wanted = false;       // the device was made for FSR 4
// FSR 4's model (ffx-vk-linux's ffxvkFsr4Model): "lite" = FSR 4 Lite, AMD's smaller network for its integrated GPUs (faster, its
// own picture), "" the GPU's own. Set by PcFsr4 (setting fsr4_model) through udpr_fsr4_set_model; applied on the render thread
// (the library wants no other call running) and contexts made before it are made again.
std::mutex g_modelMutex;
std::string g_model;
std::atomic<bool> g_modelPending{false};
int g_modelGen = 0;

PFN_vkGetInstanceProcAddr g_gipa = nullptr;   // the loader's (next in the chain)
PFN_vkCreateInstance g_nextCreateInstance = nullptr;
PFN_vkCreateDevice g_nextCreateDevice = nullptr;
VkInstance g_instance = VK_NULL_HANDLE;

#ifndef _WIN32
// ---- NVIDIA's DLSS (Linux) through Lustre's DLSS module, liblustre_dlss.so (native/lustre_dlss): built with NVIDIA's SDK and
// never committed - setup or the user puts it in dlss/ beside Lustre.x86_64 (or LUSTRE_DLSS_DIR) with NVIDIA's
// libnvidia-ngx-dlss.so. This plugin adds the Vulkan extensions NGX names to Unity's instance and, on an NVIDIA GPU, device,
// then hands the module the frames whose provider is kProviderDlss. (Windows: Unity's own DLSS, nvidia.dlss4.)
struct Dlss {
    void* lib = nullptr;
    int (*abi)() = nullptr;
    void (*setup)(const char*, const char*) = nullptr;
    int (*instanceExtensions)(uint32_t*, const char* const**) = nullptr;
    int (*deviceExtensions)(VkInstance, VkPhysicalDevice, uint32_t*, const char* const**) = nullptr;
    int (*init)(VkInstance, VkPhysicalDevice, VkDevice, PFN_vkGetInstanceProcAddr, PFN_vkGetDeviceProcAddr) = nullptr;
    const char* (*problem)() = nullptr;
    const char* (*version)() = nullptr;
    int (*evaluate)(VkCommandBuffer, const LustreDlssFrame*, uint64_t, uint64_t) = nullptr;
    void (*release)(int32_t, uint64_t, uint64_t) = nullptr;
    void (*shutdown)() = nullptr;
    bool instanceOk = false;    // the instance has NGX's extensions
    bool deviceMade = false;    // ... and the device
} g_dlss;
std::atomic<bool> g_dlssTried{false}, g_dlssReady{false};   // (initDlss: from the device event or C#'s udpr_dlss_state - one runs it)
std::mutex g_dlssInit;      // held for the whole of initDlss: a status query during the device event's start waits for its verdict
std::string g_dlssProblem = "DLSS's module is not in dlss/ beside Lustre.x86_64 (liblustre_dlss.so, built from native/lustre_dlss with "
                            "NVIDIA's DLSS SDK, and NVIDIA's libnvidia-ngx-dlss.so)";
#endif

void log(const std::string& s) {
    std::string line = "[lustre_fsr4] " + s;
    if (g_log)
        g_log->Log(kUnityLogTypeLog, line.c_str(), __FILE__, __LINE__);
    else
        std::fprintf(stderr, "%s\n", line.c_str());
}

void fail(const std::string& why) {
    g_problem = why;
    log(why);
}

std::string version(uint32_t v) {
    return std::to_string(VK_API_VERSION_MAJOR(v)) + "." + std::to_string(VK_API_VERSION_MINOR(v)) + "." + std::to_string(VK_API_VERSION_PATCH(v));
}

// fsr4/ beside the executable, or LUSTRE_FSR4_DIR (the old name UDPR_FSR4_DIR still read): the folder holding AMD's loader DLL
// and, on Linux, ffx-vk-linux's library (Windows: AMD's upscaler DLL)
std::string findDir() {
    std::vector<std::string> dirs;
    std::string env = envVar("LUSTRE_FSR4_DIR");
    if (env.empty())
        env = envVar("UDPR_FSR4_DIR");
    if (!env.empty())
        dirs.push_back(env);
    std::string d = exeDir();
    if (!d.empty()) {
        dirs.push_back(d + "/fsr4");
        dirs.push_back(d);
    }
    for (std::string d : dirs) {
        if (d.empty())
            continue;
#ifdef _WIN32
        if (d.back() != '/' && d.back() != '\\')
            d += '/';
        if (exists(d + "amd_fidelityfx_loader_vk.dll") && exists(d + "amd_fidelityfx_upscaler_vk.dll")) {
            std::replace(d.begin(), d.end(), '/', '\\');
            return d;
        }
#else
        if (d.back() != '/')
            d += '/';
        if (exists(d + "libffx_vk_linux.so") && exists(d + "amd_fidelityfx_loader_vk.dll"))
            return d;
#endif
    }
    return {};
}

#ifndef _WIN32
// a writable folder for NGX's logs: $XDG_CACHE_HOME/lustre/ngx (~/.cache/lustre/ngx)
std::string ngxDataDir() {
    std::string base = envVar("XDG_CACHE_HOME");
    if (base.empty())
        base = envVar("HOME").empty() ? std::string() : envVar("HOME") + "/.cache";
    if (base.empty())
        return exeDir() + "/dlss";          // (no home: beside the module, not a shared /tmp folder)
    std::string d = base + "/lustre";
    mkdir(d.c_str(), 0755);
    d += "/ngx";
    mkdir(d.c_str(), 0755);
    return d;
}

// Lustre's DLSS module, when it is there (LUSTRE_DLSS_DIR, else dlss/ beside the executable)
void loadDlss() {
    if (g_dlss.lib)
        return;
    std::vector<std::string> dirs;
    std::string env = envVar("LUSTRE_DLSS_DIR");
    if (!env.empty())
        dirs.push_back(env);
    if (!exeDir().empty())
        dirs.push_back(exeDir() + "/dlss");
    for (std::string d : dirs) {
        while (d.size() > 1 && d.back() == '/')
            d.pop_back();
        const std::string path = d + "/liblustre_dlss.so";
        if (!exists(path))
            continue;
        std::string error;
        void* h = openLibrary(path, error);
        if (!h) {
            g_dlssProblem = "DLSS: " + path + " did not load: " + error;
            log(g_dlssProblem);
            continue;
        }
        Dlss m;
        m.lib = h;
#define SYM(field, name) m.field = reinterpret_cast<decltype(m.field)>(symbol(h, name))
        SYM(abi, "lustre_dlss_abi");
        SYM(setup, "lustre_dlss_setup");
        SYM(instanceExtensions, "lustre_dlss_instance_extensions");
        SYM(deviceExtensions, "lustre_dlss_device_extensions");
        SYM(init, "lustre_dlss_init");
        SYM(problem, "lustre_dlss_problem");
        SYM(version, "lustre_dlss_version");
        SYM(evaluate, "lustre_dlss_evaluate");
        SYM(release, "lustre_dlss_release");
        SYM(shutdown, "lustre_dlss_shutdown");
#undef SYM
        if (!m.abi || !m.setup || !m.instanceExtensions || !m.deviceExtensions || !m.init || !m.problem || !m.version || !m.evaluate ||
            !m.release || !m.shutdown || m.abi() != LUSTRE_DLSS_ABI) {
            g_dlssProblem = "DLSS: " + path + " is not the DLSS module this plugin was built for (interface " +
                            std::to_string(LUSTRE_DLSS_ABI) + ")";
            log(g_dlssProblem);
            dlclose(h);
            return;
        }
        m.setup(d.c_str(), ngxDataDir().c_str());
        g_dlss = m;
        g_dlssProblem = "DLSS: the Vulkan device was not made yet";
        log("DLSS module loaded from " + d);
        return;
    }
}

// Unity's instance extensions + those NGX names (all, or none: DLSS is then left out)
bool dlssInstanceInfo(const VkInstanceCreateInfo* info, VkInstanceCreateInfo& out, std::vector<const char*>& ext) {
    loadDlss();
    if (!g_dlss.lib)
        return false;
    uint32_t n = 0;
    const char* const* names = nullptr;
    if (g_dlss.instanceExtensions(&n, &names) != 0) {
        g_dlssProblem = std::string("DLSS: ") + g_dlss.problem();
        log(g_dlssProblem);
        return false;
    }
    auto enumerate = reinterpret_cast<PFN_vkEnumerateInstanceExtensionProperties>(g_gipa(VK_NULL_HANDLE, "vkEnumerateInstanceExtensionProperties"));
    uint32_t count = 0;
    if (enumerate)
        enumerate(nullptr, &count, nullptr);
    std::vector<VkExtensionProperties> have(count);
    if (enumerate)
        enumerate(nullptr, &count, have.data());
    ext.assign(info->ppEnabledExtensionNames, info->ppEnabledExtensionNames + info->enabledExtensionCount);
    std::string added;
    for (uint32_t i = 0; i < n; i++) {
        bool supported = std::any_of(have.begin(), have.end(), [&](const VkExtensionProperties& e) { return !std::strcmp(e.extensionName, names[i]); });
        if (!supported) {
            g_dlssProblem = std::string("DLSS: the Vulkan loader lacks the instance extension ") + names[i];
            log(g_dlssProblem);
            return false;
        }
        if (!std::any_of(ext.begin(), ext.end(), [&](const char* e) { return !std::strcmp(e, names[i]); })) {
            ext.push_back(names[i]);
            added += std::string(added.empty() ? "" : ", ") + names[i];
        }
    }
    out = *info;
    out.enabledExtensionCount = uint32_t(ext.size());
    out.ppEnabledExtensionNames = ext.data();
    log("instance: NGX's extensions for DLSS" + (added.empty() ? std::string(" (already there)") : ": " + added));
    return true;
}
#endif

// ---------------------------------------------------------------------------------------------------------------- start-up
VKAPI_ATTR VkResult VKAPI_CALL CreateInstanceFsr(const VkInstanceCreateInfo* info, const VkAllocationCallbacks* alloc, VkInstance* out) {
    uint32_t asked = info->pApplicationInfo ? info->pApplicationInfo->apiVersion : VK_API_VERSION_1_0;
    uint32_t loader = VK_API_VERSION_1_0;
    auto enumerateVersion = reinterpret_cast<PFN_vkEnumerateInstanceVersion>(g_gipa(VK_NULL_HANDLE, "vkEnumerateInstanceVersion"));
    if (enumerateVersion)
        enumerateVersion(&loader);
    g_dir = findDir();
#ifndef _WIN32
    // RADV: FSR 4's compressed (DCC) storage writes cost about 0.3 ms a frame at 4K (ffx-vk-linux's README: 2.60 -> 2.28 ms);
    // the game's own rendering and FSR 3 measured the same without them. Mesa reads this driconf option when the instance is
    // made; one set in the environment already (e.g. radv_disable_dcc_stores=false) is kept. Other drivers ignore it. (Whenever
    // FSR 4 can run - also when Unity asks for Vulkan 1.3 itself, where the instance below is Unity's own.)
    if (!g_dir.empty() && loader >= VK_API_VERSION_1_3 && !std::getenv("radv_disable_dcc_stores")) {
        setenv("radv_disable_dcc_stores", "true", 0);
        log("instance: radv_disable_dcc_stores=true (FSR 4's storage writes without DCC on RADV)");
    }
#endif
    if (g_dir.empty() || loader < VK_API_VERSION_1_3 || asked >= VK_API_VERSION_1_3) {
        if (g_dir.empty())
#ifdef _WIN32
            g_problem = std::string("FSR 4's files are not in fsr4/ beside ") + kExe + " (AMD's SDK DLLs amd_fidelityfx_loader_vk.dll + "
                        "amd_fidelityfx_upscaler_vk.dll)";
#else
            g_problem = "FSR 4's files are not in fsr4/ beside Lustre.x86_64 (libffx_vk_linux.so from ffx-vk-linux, AMD's SDK DLLs "
                        "amd_fidelityfx_loader_vk.dll + amd_fidelityfx_upscaler_vk.dll)";
#endif
        else if (loader < VK_API_VERSION_1_3)
            g_problem = "FSR 4 needs Vulkan 1.3 (the Vulkan loader offers " + version(loader) + ")";
        if (loader < VK_API_VERSION_1_3)
            g_dir.clear();
        VkResult r = g_nextCreateInstance(info, alloc, out);
        if (r == VK_SUCCESS)
            g_instance = *out;
        return r;
    }
    // Vulkan 1.3 for the device's feature blocks; Unity itself keeps to what it asked for
    VkApplicationInfo app = info->pApplicationInfo ? *info->pApplicationInfo : VkApplicationInfo{VK_STRUCTURE_TYPE_APPLICATION_INFO, nullptr, nullptr, 0, nullptr, 0, 0};
    app.apiVersion = VK_API_VERSION_1_3;
    VkInstanceCreateInfo ci = *info;
    ci.pApplicationInfo = &app;
    VkResult r = g_nextCreateInstance(&ci, alloc, out);
    if (r != VK_SUCCESS) {
        log("vkCreateInstance with Vulkan 1.3 failed (" + std::to_string(int(r)) + "): Unity's own request instead");
        g_problem = "the Vulkan instance could not be made for Vulkan 1.3";
        g_dir.clear();
        r = g_nextCreateInstance(info, alloc, out);
    } else
        log("instance: Vulkan " + version(asked) + " asked, 1.3 given (FSR 4's files in " + g_dir + ")");
    if (r == VK_SUCCESS)
        g_instance = *out;
    return r;
}

// the instance as FSR 4 wants it, with NGX's extensions for DLSS (Linux, when its module is there); without them if that fails
VKAPI_ATTR VkResult VKAPI_CALL CreateInstance(const VkInstanceCreateInfo* info, const VkAllocationCallbacks* alloc, VkInstance* out) {
#ifndef _WIN32
    VkInstanceCreateInfo withDlss{};
    std::vector<const char*> ext;
    if (dlssInstanceInfo(info, withDlss, ext)) {
        VkResult r = CreateInstanceFsr(&withDlss, alloc, out);
        if (r == VK_SUCCESS) {
            g_dlss.instanceOk = true;
            return r;
        }
        g_dlssProblem = "DLSS: the Vulkan instance could not be made with NGX's extensions (" + std::to_string(int(r)) + ")";
        log(g_dlssProblem);
    }
#endif
    return CreateInstanceFsr(info, alloc, out);
}

// the feature blocks Vulkan 1.1 / 1.2 / 1.3 cover: may not be chained beside VkPhysicalDeviceVulkan1xFeatures
bool coveredByCore(VkStructureType t) {
    switch (t) {
    // 1.1
    case VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_16BIT_STORAGE_FEATURES:
    case VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MULTIVIEW_FEATURES:
    case VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VARIABLE_POINTERS_FEATURES:
    case VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PROTECTED_MEMORY_FEATURES:
    case VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SAMPLER_YCBCR_CONVERSION_FEATURES:
    case VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_DRAW_PARAMETERS_FEATURES:
    // 1.2
    case VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_8BIT_STORAGE_FEATURES:
    case VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_ATOMIC_INT64_FEATURES:
    case VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_FLOAT16_INT8_FEATURES:
    case VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DESCRIPTOR_INDEXING_FEATURES:
    case VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SCALAR_BLOCK_LAYOUT_FEATURES:
    case VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_IMAGELESS_FRAMEBUFFER_FEATURES:
    case VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_UNIFORM_BUFFER_STANDARD_LAYOUT_FEATURES:
    case VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_SUBGROUP_EXTENDED_TYPES_FEATURES:
    case VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SEPARATE_DEPTH_STENCIL_LAYOUTS_FEATURES:
    case VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_HOST_QUERY_RESET_FEATURES:
    case VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_TIMELINE_SEMAPHORE_FEATURES:
    case VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_BUFFER_DEVICE_ADDRESS_FEATURES:
    case VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_MEMORY_MODEL_FEATURES:
    // 1.3
    case VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_IMAGE_ROBUSTNESS_FEATURES:
    case VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_INLINE_UNIFORM_BLOCK_FEATURES:
    case VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PIPELINE_CREATION_CACHE_CONTROL_FEATURES:
    case VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PRIVATE_DATA_FEATURES:
    case VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_DEMOTE_TO_HELPER_INVOCATION_FEATURES:
    case VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_TERMINATE_INVOCATION_FEATURES:
    case VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SUBGROUP_SIZE_CONTROL_FEATURES:
    case VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SYNCHRONIZATION_2_FEATURES:
    case VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_TEXTURE_COMPRESSION_ASTC_HDR_FEATURES:
    case VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_ZERO_INITIALIZE_WORKGROUP_MEMORY_FEATURES:
    case VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DYNAMIC_RENDERING_FEATURES:
    case VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_INTEGER_DOT_PRODUCT_FEATURES:
    case VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MAINTENANCE_4_FEATURES:
        return true;
    default:
        return false;
    }
}

// a feature block's VkBool32s (after sType and pNext) copied from the GPU's supported set
template <typename T> void copyFeatures(T& to, const T& supported) {
    std::memcpy(reinterpret_cast<char*>(&to) + 16, reinterpret_cast<const char*>(&supported) + 16, sizeof(T) - 16);
}

VKAPI_ATTR VkResult VKAPI_CALL CreateDeviceFsr(VkPhysicalDevice gpu, const VkDeviceCreateInfo* info, const VkAllocationCallbacks* alloc, VkDevice* out) {
    g_wanted = false;
    g_state = kDeviceMade;
    if (g_dir.empty() || !g_instance)
        return g_nextCreateDevice(gpu, info, alloc, out);
    auto getProps = reinterpret_cast<PFN_vkGetPhysicalDeviceProperties>(g_gipa(g_instance, "vkGetPhysicalDeviceProperties"));
    auto getFeatures2 = reinterpret_cast<PFN_vkGetPhysicalDeviceFeatures2>(g_gipa(g_instance, "vkGetPhysicalDeviceFeatures2"));
    auto enumExt = reinterpret_cast<PFN_vkEnumerateDeviceExtensionProperties>(g_gipa(g_instance, "vkEnumerateDeviceExtensionProperties"));
    VkPhysicalDeviceProperties p{};
    getProps(gpu, &p);
    if (p.vendorID != 0x1002) {
        fail(std::string("FSR 4 needs an AMD GPU (RDNA 2 or later) - this is ") + p.deviceName);
        return g_nextCreateDevice(gpu, info, alloc, out);
    }
    if (p.apiVersion < VK_API_VERSION_1_3 || !getFeatures2) {
        fail("FSR 4 needs a Vulkan 1.3 driver (" + std::string(p.deviceName) + " offers " + version(p.apiVersion) + ")");
        return g_nextCreateDevice(gpu, info, alloc, out);
    }
    // Unity's chain: the blocks the core ones cover are left out (their features are among "all the GPU has")
    std::vector<VkBaseOutStructure*> kept;
    bool hasDerivatives = false, hasCoherent = false;
    std::vector<VkStructureType> chained;
    for (auto* s = reinterpret_cast<VkBaseOutStructure*>(const_cast<void*>(info->pNext)); s; s = s->pNext) {
        if (s->sType == VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_1_1_FEATURES || s->sType == VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_1_2_FEATURES ||
            s->sType == VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_1_3_FEATURES || s->sType == VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_FEATURES_2) {
            fail("Unity's device already chains core feature blocks (sType " + std::to_string(int(s->sType)) + "): FSR 4 left out");
            return g_nextCreateDevice(gpu, info, alloc, out);
        }
        chained.push_back(s->sType);
        hasDerivatives |= s->sType == VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_COMPUTE_SHADER_DERIVATIVES_FEATURES_KHR;
        hasCoherent |= s->sType == VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_COHERENT_MEMORY_FEATURES_AMD;
        if (!coveredByCore(s->sType))
            kept.push_back(s);
    }
    uint32_t n = 0;
    enumExt(gpu, nullptr, &n, nullptr);
    std::vector<VkExtensionProperties> have(n);
    enumExt(gpu, nullptr, &n, have.data());
    auto supported = [&](const char* name) {
        return std::any_of(have.begin(), have.end(), [&](const VkExtensionProperties& e) { return !std::strcmp(e.extensionName, name); });
    };
    std::vector<const char*> ext(info->ppEnabledExtensionNames, info->ppEnabledExtensionNames + info->enabledExtensionCount);
    auto enabled = [&](const char* name) { return std::any_of(ext.begin(), ext.end(), [&](const char* e) { return !std::strcmp(e, name); }); };

    // every feature the GPU has (FSR 4's shaders take float16 / int8 storage and arithmetic, subgroup size control, integer dot
    // products ... among them), as AMD's own probe enables them
    const bool derivatives = supported(VK_KHR_COMPUTE_SHADER_DERIVATIVES_EXTENSION_NAME);
    const bool coherent = supported(VK_AMD_DEVICE_COHERENT_MEMORY_EXTENSION_NAME);
    VkPhysicalDeviceComputeShaderDerivativesFeaturesKHR qDerivatives{};
    qDerivatives.sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_COMPUTE_SHADER_DERIVATIVES_FEATURES_KHR;
    VkPhysicalDeviceCoherentMemoryFeaturesAMD qCoherent{};
    qCoherent.sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_COHERENT_MEMORY_FEATURES_AMD;
    VkPhysicalDeviceVulkan13Features q13{};
    q13.sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_1_3_FEATURES;
    VkPhysicalDeviceVulkan12Features q12{};
    q12.sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_1_2_FEATURES;
    q12.pNext = &q13;
    VkPhysicalDeviceVulkan11Features q11{};
    q11.sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_1_1_FEATURES;
    q11.pNext = &q12;
    VkPhysicalDeviceFeatures2 q2{};
    q2.sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_FEATURES_2;
    q2.pNext = &q11;
    void** tail = &q13.pNext;
    if (derivatives) {
        *tail = &qDerivatives;
        tail = &qDerivatives.pNext;
    }
    if (coherent) {
        *tail = &qCoherent;
        tail = &qCoherent.pNext;
    }
#ifndef _WIN32
    // what FSR 4's matrix shaders for RX 9000 use (Linux, as ffx-vk-linux's README asks for; Windows' driver was never asked):
    // of each block only the features those shaders name, and a block Unity chains itself is left as Unity set it
    auto unityChains = [&](VkStructureType t) { return std::find(chained.begin(), chained.end(), t) != chained.end(); };
    VkPhysicalDeviceCooperativeMatrixFeaturesKHR qMatrix{};
    qMatrix.sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_COOPERATIVE_MATRIX_FEATURES_KHR;
    const bool askMatrix = supported(VK_KHR_COOPERATIVE_MATRIX_EXTENSION_NAME) && !unityChains(qMatrix.sType);
    if (askMatrix) {
        *tail = &qMatrix;
        tail = &qMatrix.pNext;
    }
#ifdef VK_EXT_shader_float8
    VkPhysicalDeviceShaderFloat8FeaturesEXT qFloat8{};
    qFloat8.sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_FLOAT8_FEATURES_EXT;
    const bool askFloat8 = askMatrix && supported(VK_EXT_SHADER_FLOAT8_EXTENSION_NAME) && !unityChains(qFloat8.sType);
    if (askFloat8) {
        *tail = &qFloat8;
        tail = &qFloat8.pNext;
    }
#endif
#ifdef VK_EXT_cooperative_matrix_maintenance1
    VkPhysicalDeviceCooperativeMatrixMaintenance1FeaturesEXT qConversions{};
    qConversions.sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_COOPERATIVE_MATRIX_MAINTENANCE_1_FEATURES_EXT;
    const bool askConversions = askMatrix && supported(VK_EXT_COOPERATIVE_MATRIX_MAINTENANCE_1_EXTENSION_NAME) && !unityChains(qConversions.sType);
    if (askConversions)
        *tail = &qConversions;
#endif
#endif
    getFeatures2(gpu, &q2);

    VkPhysicalDeviceVulkan11Features f11 = q11;
    VkPhysicalDeviceVulkan12Features f12 = q12;
    VkPhysicalDeviceVulkan13Features f13 = q13;
    VkPhysicalDeviceComputeShaderDerivativesFeaturesKHR fDerivatives = qDerivatives;
    VkPhysicalDeviceCoherentMemoryFeaturesAMD fCoherent = qCoherent;
    f13.robustImageAccess = VK_FALSE;            // (a cost of its own, which Unity did not ask for)
    f12.bufferDeviceAddressCaptureReplay = VK_FALSE;
    f12.bufferDeviceAddressMultiDevice = VK_FALSE;
    // the base features too (shaderInt16 ... are not in the core blocks), also when Unity names none (no pEnabledFeatures; a
    // VkPhysicalDeviceFeatures2 of Unity's is turned away above)
    VkPhysicalDeviceFeatures base = q2.features;
    base.robustBufferAccess = info->pEnabledFeatures ? info->pEnabledFeatures->robustBufferAccess : VK_FALSE;   // (as Unity had it)
    // the new chain: 1.1 -> 1.2 -> 1.3 -> [derivatives] -> [coherent] -> [matrix] -> Unity's other blocks
    std::vector<VkBaseOutStructure*> chain = {reinterpret_cast<VkBaseOutStructure*>(&f11), reinterpret_cast<VkBaseOutStructure*>(&f12),
                                              reinterpret_cast<VkBaseOutStructure*>(&f13)};
    if (derivatives && !hasDerivatives) {
        chain.push_back(reinterpret_cast<VkBaseOutStructure*>(&fDerivatives));
        if (!enabled(VK_KHR_COMPUTE_SHADER_DERIVATIVES_EXTENSION_NAME))
            ext.push_back(VK_KHR_COMPUTE_SHADER_DERIVATIVES_EXTENSION_NAME);
    }
    if (coherent && !hasCoherent) {
        chain.push_back(reinterpret_cast<VkBaseOutStructure*>(&fCoherent));
        if (!enabled(VK_AMD_DEVICE_COHERENT_MEMORY_EXTENSION_NAME))
            ext.push_back(VK_AMD_DEVICE_COHERENT_MEMORY_EXTENSION_NAME);
    }
    std::vector<VkBaseOutStructure*> matrixBlocks;      // (added in front of Unity's other blocks, left out again if the device fails)
    std::vector<const char*> matrixExt;
#ifndef _WIN32
    bool conversions = false;
    VkPhysicalDeviceCooperativeMatrixFeaturesKHR fMatrix{};
    fMatrix.sType = qMatrix.sType;
    fMatrix.cooperativeMatrix = qMatrix.cooperativeMatrix;
    auto addMatrix = [&](void* block, const char* name) {
        matrixBlocks.push_back(static_cast<VkBaseOutStructure*>(block));
        if (!enabled(name))
            matrixExt.push_back(name);
    };
    if (askMatrix && qMatrix.cooperativeMatrix)
        addMatrix(&fMatrix, VK_KHR_COOPERATIVE_MATRIX_EXTENSION_NAME);
#ifdef VK_EXT_shader_float8
    VkPhysicalDeviceShaderFloat8FeaturesEXT fFloat8{};
    fFloat8.sType = qFloat8.sType;
    fFloat8.shaderFloat8 = qFloat8.shaderFloat8;
    fFloat8.shaderFloat8CooperativeMatrix = qFloat8.shaderFloat8CooperativeMatrix;
    if (askFloat8 && qMatrix.cooperativeMatrix && qFloat8.shaderFloat8)
        addMatrix(&fFloat8, VK_EXT_SHADER_FLOAT8_EXTENSION_NAME);
#endif
#ifdef VK_EXT_cooperative_matrix_maintenance1
    VkPhysicalDeviceCooperativeMatrixMaintenance1FeaturesEXT fConversions{};
    fConversions.sType = qConversions.sType;
    fConversions.cooperativeMatrixConversions = VK_TRUE;
    conversions = askConversions && qMatrix.cooperativeMatrix && qConversions.cooperativeMatrixConversions;
    if (conversions)
        addMatrix(&fConversions, VK_EXT_COOPERATIVE_MATRIX_MAINTENANCE_1_EXTENSION_NAME);
#endif
#endif
    std::vector<VkBaseOutStructure*> savedNext;
    for (auto* s : kept)
        savedNext.push_back(s->pNext);
    auto make = [&](bool matrix) {
        std::vector<VkBaseOutStructure*> all = chain;
        std::vector<const char*> names = ext;
        if (matrix) {
            all.insert(all.end(), matrixBlocks.begin(), matrixBlocks.end());
            names.insert(names.end(), matrixExt.begin(), matrixExt.end());
        }
        all.insert(all.end(), kept.begin(), kept.end());
        for (size_t i = 0; i + 1 < all.size(); i++)
            all[i]->pNext = all[i + 1];
        all.back()->pNext = nullptr;
        VkDeviceCreateInfo ci = *info;
        ci.pNext = all.front();
        ci.enabledExtensionCount = uint32_t(names.size());
        ci.ppEnabledExtensionNames = names.data();
        ci.pEnabledFeatures = &base;
        return g_nextCreateDevice(gpu, &ci, alloc, out);
    };
    bool matrix = !matrixBlocks.empty();
    VkResult r = make(matrix);
    if (r != VK_SUCCESS && matrix) {                    // (a driver that names them and refuses them: FSR 4 as before they were asked for)
        log("the Vulkan device could not be made with the matrix features (" + std::to_string(int(r)) + "): without them");
        matrix = false;
        r = make(false);
    }
    for (size_t i = 0; i < kept.size(); i++)            // Unity's blocks as they were
        kept[i]->pNext = savedNext[i];
    if (r == VK_SUCCESS) {
        g_wanted = true;
#ifndef _WIN32
        // ffx-vk-linux may now declare the matrix shaders' conversions as the EXT extension (before its first context; a value
        // of the user's own stays)
        if (matrix && conversions)
            setenv("FFXVK_COOPMAT_MAINTENANCE1", "1", 0);
#endif
        std::string matrixNames;
        if (matrix)
            for (const char* e : matrixExt)
                matrixNames += std::string(" + ") + e;
        log(std::string("device: ") + p.deviceName + " (Vulkan " + version(p.apiVersion) + ") made with all its features for FSR 4" +
            (info->pEnabledFeatures ? "" : " (Unity named no base features)") +
            (derivatives ? " + " VK_KHR_COMPUTE_SHADER_DERIVATIVES_EXTENSION_NAME : "") + (coherent ? " + " VK_AMD_DEVICE_COHERENT_MEMORY_EXTENSION_NAME : "") + matrixNames);
        return r;
    }
    fail("the Vulkan device could not be made with FSR 4's features (" + std::to_string(int(r)) + "): FSR 4 left out");
    return g_nextCreateDevice(gpu, info, alloc, out);
}

#ifndef _WIN32
// on an NVIDIA GPU DLSS runs on: Unity's device extensions + those NGX names (+ buffer device addresses when NGX's extensions are
// about them and Unity's chain leaves the feature to us); false: DLSS is left out (g_dlssProblem says why)
bool dlssDeviceInfo(VkPhysicalDevice gpu, const VkDeviceCreateInfo* info, VkDeviceCreateInfo& out, std::vector<const char*>& ext,
                    VkPhysicalDeviceBufferDeviceAddressFeatures& bda) {
    if (!g_dlss.lib || !g_dlss.instanceOk || !g_instance)
        return false;
    auto getProps = reinterpret_cast<PFN_vkGetPhysicalDeviceProperties>(g_gipa(g_instance, "vkGetPhysicalDeviceProperties"));
    auto enumExt = reinterpret_cast<PFN_vkEnumerateDeviceExtensionProperties>(g_gipa(g_instance, "vkEnumerateDeviceExtensionProperties"));
    auto getFeatures2 = reinterpret_cast<PFN_vkGetPhysicalDeviceFeatures2>(g_gipa(g_instance, "vkGetPhysicalDeviceFeatures2"));
    VkPhysicalDeviceProperties p{};
    getProps(gpu, &p);
    if (p.vendorID != 0x10DE) {
        g_dlssProblem = std::string("DLSS needs an NVIDIA RTX GPU - this is ") + p.deviceName;
        log(g_dlssProblem);
        return false;
    }
    uint32_t n = 0;
    const char* const* names = nullptr;
    if (g_dlss.deviceExtensions(g_instance, gpu, &n, &names) != 0) {
        g_dlssProblem = std::string("DLSS: ") + g_dlss.problem() + " (" + p.deviceName + ")";
        log(g_dlssProblem);
        return false;
    }
    uint32_t count = 0;
    enumExt(gpu, nullptr, &count, nullptr);
    std::vector<VkExtensionProperties> have(count);
    enumExt(gpu, nullptr, &count, have.data());
    ext.assign(info->ppEnabledExtensionNames, info->ppEnabledExtensionNames + info->enabledExtensionCount);
    auto unityHas = [info](const char* name) {
        return std::any_of(info->ppEnabledExtensionNames, info->ppEnabledExtensionNames + info->enabledExtensionCount,
                           [name](const char* e) { return !std::strcmp(e, name); });
    };
    bool vk12Bda = false;      // Unity's chain turns on Vulkan 1.2's bufferDeviceAddress
    for (auto* c = reinterpret_cast<const VkBaseInStructure*>(info->pNext); c; c = c->pNext)
        if (c->sType == VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_1_2_FEATURES)
            vk12Bda |= reinterpret_cast<const VkPhysicalDeviceVulkan12Features*>(c)->bufferDeviceAddress == VK_TRUE;
    bool wantsBda = false;
    std::string added;
    for (uint32_t i = 0; i < n; i++) {
        if (!std::any_of(have.begin(), have.end(), [&](const VkExtensionProperties& e) { return !std::strcmp(e.extensionName, names[i]); })) {
            g_dlssProblem = std::string("DLSS: the driver lacks the device extension ") + names[i] + " (" + p.deviceName + ")";
            log(g_dlssProblem);
            return false;
        }
        // (the KHR extension's feature block is added below when Unity's chain has none.) Vulkan forbids the EXT extension beside
        // the KHR one, either way round, and beside Vulkan 1.2's bufferDeviceAddress feature: such a merge leaves DLSS out
        const bool isKhr = !std::strcmp(names[i], "VK_KHR_buffer_device_address"), isExt = !std::strcmp(names[i], "VK_EXT_buffer_device_address");
        wantsBda |= isKhr;
        const char* clash = nullptr;
        if (isExt && unityHas("VK_KHR_buffer_device_address"))
            clash = "NGX asks for VK_EXT_buffer_device_address, Unity's device has the KHR one";
        else if (isKhr && unityHas("VK_EXT_buffer_device_address"))
            clash = "NGX asks for VK_KHR_buffer_device_address, Unity's device has the EXT one";
        else if (isExt && vk12Bda)
            clash = "NGX asks for VK_EXT_buffer_device_address, Unity's device turns on Vulkan 1.2's bufferDeviceAddress";
        if (clash) {
            g_dlssProblem = std::string("DLSS: ") + clash + " (" + p.deviceName + ")";
            log(g_dlssProblem);
            return false;
        }
        if (!std::any_of(ext.begin(), ext.end(), [&](const char* e) { return !std::strcmp(e, names[i]); })) {
            ext.push_back(names[i]);
            added += std::string(added.empty() ? "" : ", ") + names[i];
        }
    }
    out = *info;
    out.enabledExtensionCount = uint32_t(ext.size());
    out.ppEnabledExtensionNames = ext.data();
    if (wantsBda && getFeatures2) {
        bool chained = false, off = false;
        for (auto* c = reinterpret_cast<const VkBaseInStructure*>(info->pNext); c; c = c->pNext) {
            if (c->sType == VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_1_2_FEATURES)
                off |= !reinterpret_cast<const VkPhysicalDeviceVulkan12Features*>(c)->bufferDeviceAddress;
            else if (c->sType == VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_BUFFER_DEVICE_ADDRESS_FEATURES)
                off |= !reinterpret_cast<const VkPhysicalDeviceBufferDeviceAddressFeatures*>(c)->bufferDeviceAddress;
            else if (c->sType != VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_BUFFER_DEVICE_ADDRESS_FEATURES_EXT)
                continue;
            chained = true;
        }
        VkPhysicalDeviceBufferDeviceAddressFeatures q{};
        q.sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_BUFFER_DEVICE_ADDRESS_FEATURES;
        VkPhysicalDeviceFeatures2 q2{};
        q2.sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_FEATURES_2;
        q2.pNext = &q;
        getFeatures2(gpu, &q2);
        if (!chained && q.bufferDeviceAddress) {
            bda = {};
            bda.sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_BUFFER_DEVICE_ADDRESS_FEATURES;
            bda.pNext = const_cast<void*>(info->pNext);
            bda.bufferDeviceAddress = VK_TRUE;
            out.pNext = &bda;
            added += " + bufferDeviceAddress";
        } else if (chained)
            log(std::string("device: Unity's feature chain already holds the buffer device address block (left as Unity set it")
                + (off ? ", off: NGX may refuse DLSS)" : ")"));
    }
    log(std::string("device: ") + p.deviceName + " - NGX's extensions for DLSS" + (added.empty() ? std::string(" (already there)") : ": " + added));
    return true;
}
#endif

// the device as made for FSR 4 (or as Unity asked) with NGX's extensions for DLSS (Linux, NVIDIA), then the HDR presenter told
// about it (hdr_present.cpp)
VKAPI_ATTR VkResult VKAPI_CALL CreateDevice(VkPhysicalDevice gpu, const VkDeviceCreateInfo* info, const VkAllocationCallbacks* alloc, VkDevice* out) {
#ifndef _WIN32
    VkDeviceCreateInfo withDlss{};
    std::vector<const char*> ext;
    VkPhysicalDeviceBufferDeviceAddressFeatures bda{};
    g_dlss.deviceMade = false;
    if (dlssDeviceInfo(gpu, info, withDlss, ext, bda)) {
        VkResult r = CreateDeviceFsr(gpu, &withDlss, alloc, out);
        if (r == VK_SUCCESS) {
            g_dlss.deviceMade = true;
            g_dlssProblem = "DLSS: NGX was not started yet";
            udpr_hdr_device_made(g_instance, gpu, *out, info, g_gipa);
            return r;
        }
        g_dlssProblem = "DLSS: the Vulkan device could not be made with NGX's extensions (" + std::to_string(int(r)) + ")";
        log(g_dlssProblem);
    }
#endif
    VkResult r = CreateDeviceFsr(gpu, info, alloc, out);
#ifndef _WIN32
    if (r == VK_SUCCESS)
        udpr_hdr_device_made(g_instance, gpu, *out, info, g_gipa);
#endif
    return r;
}

VKAPI_ATTR PFN_vkVoidFunction VKAPI_CALL GetInstanceProcAddr(VkInstance instance, const char* name) {
    if (!std::strcmp(name, "vkCreateInstance")) {
        g_nextCreateInstance = reinterpret_cast<PFN_vkCreateInstance>(g_gipa(instance, name));
        return reinterpret_cast<PFN_vkVoidFunction>(&CreateInstance);
    }
    if (!std::strcmp(name, "vkCreateDevice")) {
        g_nextCreateDevice = reinterpret_cast<PFN_vkCreateDevice>(g_gipa(instance, name));
        return reinterpret_cast<PFN_vkVoidFunction>(&CreateDevice);
    }
#ifndef _WIN32
    if (PFN_vkVoidFunction hdr = udpr_hdr_instance_hook(instance, name, g_gipa))
        return hdr;
#endif
    return g_gipa(instance, name);
}

PFN_vkGetInstanceProcAddr UNITY_INTERFACE_API InterceptInit(PFN_vkGetInstanceProcAddr gipa, void*) {
    g_gipa = gipa;
    g_state = kIntercepted;
    return &GetInstanceProcAddr;
}

constexpr int kEventDispatch = 0x46535234;      // 'FSR4'
constexpr int kEventDestroy = kEventDispatch + 1;
int g_majors = 0;               // the FSR major versions AMD's files offer (bit n: n.x)
std::string g_fsr4Problem;      // why FSR 4 itself is not offered ("" it is)

// ---------------------------------------------------------------------------------------------------------------- AMD's API
struct Vk {
    VkInstance instance = VK_NULL_HANDLE;
    VkPhysicalDevice gpu = VK_NULL_HANDLE;
    VkDevice device = VK_NULL_HANDLE;
    PFN_vkGetDeviceProcAddr gdpa = nullptr;
    PFN_vkGetPhysicalDeviceMemoryProperties memoryProperties = nullptr;
    PFN_vkCreateImage createImage = nullptr;
    PFN_vkDestroyImage destroyImage = nullptr;
    PFN_vkCreateBuffer createBuffer = nullptr;
    PFN_vkDestroyBuffer destroyBuffer = nullptr;
    PFN_vkGetImageMemoryRequirements imageRequirements = nullptr;
    PFN_vkGetBufferMemoryRequirements bufferRequirements = nullptr;
    PFN_vkAllocateMemory allocate = nullptr;
    PFN_vkFreeMemory free = nullptr;
    PFN_vkBindImageMemory bindImage = nullptr;
    PFN_vkBindBufferMemory bindBuffer = nullptr;
    PFN_vkCmdPipelineBarrier barrier = nullptr;
    PFN_vkCmdCopyImageToBuffer copyImageToBuffer = nullptr;
    PFN_vkCmdCopyBufferToImage copyBufferToImage = nullptr;
    PFN_vkCmdBlitImage blitImage = nullptr;                                   // (fallbackPicture)
    PFN_vkGetPhysicalDeviceFormatProperties formatProperties = nullptr;
    // LUSTRE_FSR4_TIMING=1: GPU timestamps around the dispatch
    PFN_vkCreateQueryPool createQueryPool = nullptr;
    PFN_vkDestroyQueryPool destroyQueryPool = nullptr;
    PFN_vkCmdResetQueryPool resetQueryPool = nullptr;
    PFN_vkCmdWriteTimestamp writeTimestamp = nullptr;
    PFN_vkGetQueryPoolResults queryResults = nullptr;
    float timestampPeriod = 0.f;
} vk;

struct Ffx {
    void* lib = nullptr;
    PfnFfxCreateContext createContext = nullptr;
    PfnFfxDestroyContext destroyContext = nullptr;
    PfnFfxConfigure configure = nullptr;
    PfnFfxQuery query = nullptr;
    PfnFfxDispatch dispatch = nullptr;
} ffx;

void message(uint32_t type, const wchar_t* text) {
    std::string s;
    for (const wchar_t* p = text; p && *p; ++p)
        s += *p < 0x80 ? char(*p) : '?';
    log("AMD's runtime (" + std::to_string(type) + "): " + s);
}

struct Provider { uint64_t id; std::string name; };
std::vector<Provider> g_providers;      // what AMD's files offer (initRuntime)

// the provider id of an FSR major version (0: none - AMD's default)
uint64_t providerId(int major) {
    const std::string prefix = std::to_string(major) + ".";
    for (const Provider& p : g_providers)
        if (p.name.compare(0, prefix.size(), prefix) == 0)
            return p.id;
    return 0;
}

ffxContext createContext(uint32_t renderW, uint32_t renderH, uint32_t outW, uint32_t outH, uint32_t flags, ffxReturnCode_t* code,
                         int major = 0) {
    ffxOverrideVersion pick{};
    pick.header.type = FFX_API_DESC_TYPE_OVERRIDE_VERSION;
    pick.versionId = major ? providerId(major) : 0;
    ffxCreateContextDescUpscaleVersion ver{};
    ver.header.type = FFX_API_CREATE_CONTEXT_DESC_TYPE_UPSCALE_VERSION;
    ver.version = FFX_UPSCALER_VERSION;
    ffxCreateBackendVKDesc backend{};
    backend.header.type = FFX_API_CREATE_CONTEXT_DESC_TYPE_BACKEND_VK;
    backend.header.pNext = &ver.header;
    backend.deviceContext = {vk.device, vk.gpu, vk.gdpa};
    ffxCreateContextDescUpscale up{};
    up.header.type = FFX_API_CREATE_CONTEXT_DESC_TYPE_UPSCALE;
    up.header.pNext = &backend.header;
    up.maxRenderSize = {renderW, renderH};
    up.maxUpscaleSize = {outW, outH};
    up.flags = flags;
    up.fpMessage = &message;
    if (pick.versionId) {
        pick.header.pNext = up.header.pNext;
        up.header.pNext = &pick.header;
    }
    ffxContext ctx = nullptr;
    *code = ffx.createContext(&ctx, &up.header, nullptr);
    return *code == FFX_API_RETURN_OK ? ctx : nullptr;
}

#ifdef _WIN32
// FSR 4 Lite on Windows (fsr4_model=lite), as on Linux. AMD's SDK has no option for the model:
// its DLLs - the SDK's upscaler DLL, and the driver's FSR 4 DLL when the SDK takes FSR 4 from it - ask Windows which GPU they run
// on (gdi32's D3DKMTQueryAdapterInfo, KMTQAITYPE_UMDRIVERPRIVATE: the ASIC family and revision at bytes 48 and 52) and give Lite
// to AMD's integrated GPUs. ffx-vk-linux answers that question on Linux; here the plugin puts its own answer in front of
// Windows' - in AMD's DLLs' import tables only (and in the DLLs they load, or look the call up in, afterwards) - and changes only
// those two numbers, to the Radeon 890M's (GC 11.5.0: family 150, revision 0x10), as ffx-vk-linux does. The DLLs settle on a
// model the first time they ask, so the model is taken when AMD's DLLs load: a change in the Options applies at the next start.
// With Full (the default) nothing is put in front of anything.
namespace lite {
struct Query { UINT handle; INT type; void* data; UINT size; };   // D3DKMT_QUERYADAPTERINFO
using PfnQuery = LONG(APIENTRY*)(Query*);
PfnQuery g_query = nullptr;           // Windows' own
std::mutex g_mutex;
std::vector<HMODULE> g_patched;
std::atomic<int> g_answered{0};
bool g_on = false;                    // (set once, when AMD's DLLs load)
void patch(HMODULE module);

LONG APIENTRY queryAdapter(Query* q) {
    LONG r = g_query ? g_query(q) : LONG(0xC0000001);   // (STATUS_UNSUCCESSFUL)
    if (r == 0 && q && q->type == 0 && q->data && q->size >= 0x260) {
        uint32_t family = 0;
        std::memcpy(&family, static_cast<char*>(q->data) + 48, 4);
        if (family) {                                      // (AMD's driver's answer: it has a family there)
            const uint32_t liteFamily = 150, revision = 0x10;
            std::memcpy(static_cast<char*>(q->data) + 48, &liteFamily, 4);
            std::memcpy(static_cast<char*>(q->data) + 52, &revision, 4);
            if (g_answered++ == 0)
                log("FSR 4 Lite: AMD's DLL told the GPU family of the Radeon 890M (family " + std::to_string(family) + " here)");
        }
    }
    return r;
}

bool amdModule(HMODULE m, std::string& shown) {
    wchar_t path[MAX_PATH];
    DWORD n = m ? GetModuleFileNameW(m, path, MAX_PATH) : 0;
    if (!n || n >= MAX_PATH)
        return false;
    const wchar_t* name = path;
    for (const wchar_t* c = path; *c; c++)
        if (*c == L'\\' || *c == L'/')
            name = c + 1;
    char utf8[MAX_PATH * 3] = "";
    WideCharToMultiByte(CP_UTF8, 0, path, -1, utf8, sizeof(utf8), nullptr, nullptr);
    shown = utf8;
    return _wcsnicmp(name, L"amd", 3) == 0;
}

FARPROC WINAPI getProcAddress(HMODULE m, LPCSTR name) {
    if (reinterpret_cast<ULONG_PTR>(name) > 0xFFFF && std::strcmp(name, "D3DKMTQueryAdapterInfo") == 0)
        return reinterpret_cast<FARPROC>(reinterpret_cast<void*>(&queryAdapter));
    return GetProcAddress(m, name);
}
HMODULE WINAPI loadLibraryA(LPCSTR n) { HMODULE h = LoadLibraryA(n); patch(h); return h; }
HMODULE WINAPI loadLibraryW(LPCWSTR n) { HMODULE h = LoadLibraryW(n); patch(h); return h; }
HMODULE WINAPI loadLibraryExA(LPCSTR n, HANDLE f, DWORD fl) { HMODULE h = LoadLibraryExA(n, f, fl); patch(h); return h; }
HMODULE WINAPI loadLibraryExW(LPCWSTR n, HANDLE f, DWORD fl) { HMODULE h = LoadLibraryExW(n, f, fl); patch(h); return h; }

void* standIn(const char* dll, const char* name) {
    if (_stricmp(dll, "gdi32.dll") == 0 || _strnicmp(dll, "ext-ms-win-gdi-", 15) == 0)
        return std::strcmp(name, "D3DKMTQueryAdapterInfo") == 0 ? reinterpret_cast<void*>(&queryAdapter) : nullptr;
    if (_stricmp(dll, "kernel32.dll") && _stricmp(dll, "kernelbase.dll") && _strnicmp(dll, "api-ms-win-core-libraryloader-", 30))
        return nullptr;
    if (!std::strcmp(name, "GetProcAddress")) return reinterpret_cast<void*>(&getProcAddress);
    if (!std::strcmp(name, "LoadLibraryA")) return reinterpret_cast<void*>(&loadLibraryA);
    if (!std::strcmp(name, "LoadLibraryW")) return reinterpret_cast<void*>(&loadLibraryW);
    if (!std::strcmp(name, "LoadLibraryExA")) return reinterpret_cast<void*>(&loadLibraryExA);
    if (!std::strcmp(name, "LoadLibraryExW")) return reinterpret_cast<void*>(&loadLibraryExW);
    return nullptr;
}

// one of AMD's DLLs: its imports of those calls go to the ones above (once per DLL)
void patch(HMODULE module) {
    std::string shown;
    if (!module || !amdModule(module, shown))
        return;
    std::lock_guard<std::mutex> lock(g_mutex);
    if (std::find(g_patched.begin(), g_patched.end(), module) != g_patched.end())
        return;
    g_patched.push_back(module);
    auto* base = reinterpret_cast<unsigned char*>(module);
    auto* dos = reinterpret_cast<IMAGE_DOS_HEADER*>(base);
    if (dos->e_magic != IMAGE_DOS_SIGNATURE)
        return;
    auto* nt = reinterpret_cast<IMAGE_NT_HEADERS*>(base + dos->e_lfanew);
    if (nt->Signature != IMAGE_NT_SIGNATURE)
        return;
    const IMAGE_DATA_DIRECTORY& dir = nt->OptionalHeader.DataDirectory[IMAGE_DIRECTORY_ENTRY_IMPORT];
    int replaced = 0;
    for (auto* d = dir.VirtualAddress ? reinterpret_cast<IMAGE_IMPORT_DESCRIPTOR*>(base + dir.VirtualAddress) : nullptr; d && d->Name; d++) {
        if (!d->OriginalFirstThunk || !d->FirstThunk)
            continue;                                      // (no import names to go by)
        const char* dll = reinterpret_cast<const char*>(base + d->Name);
        auto* names = reinterpret_cast<IMAGE_THUNK_DATA*>(base + d->OriginalFirstThunk);
        auto* slots = reinterpret_cast<IMAGE_THUNK_DATA*>(base + d->FirstThunk);
        for (; names->u1.AddressOfData; names++, slots++) {
            if (IMAGE_SNAP_BY_ORDINAL(names->u1.Ordinal))
                continue;
            const char* name = reinterpret_cast<const char*>(reinterpret_cast<IMAGE_IMPORT_BY_NAME*>(base + names->u1.AddressOfData)->Name);
            void* to = standIn(dll, name);
            if (!to)
                continue;
            DWORD was = 0;
            if (!VirtualProtect(&slots->u1.Function, sizeof(slots->u1.Function), PAGE_READWRITE, &was))
                continue;
            slots->u1.Function = reinterpret_cast<ULONG_PTR>(to);
            VirtualProtect(&slots->u1.Function, sizeof(slots->u1.Function), was, &was);
            replaced++;
        }
    }
    log("FSR 4 Lite: " + std::to_string(replaced) + " imports of " + shown + " answered by the plugin");
}

// The model asked for, read by the plugin itself: AMD's DLLs load when Unity's device is made, before any C# runs (PcFsr4 tells
// the model later, which on Linux ffx-vk-linux can still follow). As Lustre's settings are found (PcSettingsIni / PcPaths): a
// `--set fsr4_model=<m>` (or `-pcset`) on the command line, else settings.ini in the Lustre folder: --user-dir <folder> /
// BDSP_USER_DIR, else the program's own folder, or the one above it when that is called program.
std::vector<std::string> commandLine() {
    std::vector<std::string> args;
    std::string cur;
    bool quoted = false, any = false;
    const std::string line = utf8(GetCommandLineW());
    for (char ch : line) {
        if (ch == '"') {
            quoted = !quoted;
            any = true;
        } else if ((ch == ' ' || ch == '\t') && !quoted) {
            if (any || !cur.empty())
                args.push_back(cur);
            cur.clear();
            any = false;
        } else
            cur += ch;
    }
    if (any || !cur.empty())
        args.push_back(cur);
    return args;
}

std::string lower(std::string v) {
    for (char& ch : v)
        ch = char(std::tolower(static_cast<unsigned char>(ch)));
    return v;
}

std::string trim(const std::string& v) {
    size_t a = v.find_first_not_of(" \t\r\n"), b = v.find_last_not_of(" \t\r\n");
    return a == std::string::npos ? std::string() : v.substr(a, b - a + 1);
}

// PcArgs' option spelling: any number of leading dashes, the name in any case, `-x=value` or `-x value`; every value given
std::vector<std::string> optionValues(const std::vector<std::string>& args, const std::string& name) {
    std::vector<std::string> out;
    for (size_t i = 1; i < args.size(); i++) {
        const std::string& a = args[i];
        if (a.empty() || a[0] != '-')
            continue;
        std::string n = a.substr(a.find_first_not_of('-') == std::string::npos ? a.size() : a.find_first_not_of('-'));
        size_t eq = n.find('=');
        std::string value;
        bool attached = eq != std::string::npos;
        if (attached) {
            value = n.substr(eq + 1);
            n = n.substr(0, eq);
        }
        if (lower(n) != name)
            continue;
        if (!attached && i + 1 < args.size())
            value = args[++i];
        out.push_back(value);
    }
    return out;
}

// "lite" or "" (Full), and where it was read. The same rules as the game's (PcSettingsIni.Get, PcPaths.UserDir): -pcset first,
// then --set (the first that names fsr4_model), else settings.ini of the Lustre folder - BDSP_USER_DIR, --user-dir (the last one),
// else where the program is.
std::string startupModel(std::string& from) {
    const std::vector<std::string> args = commandLine();
    auto model = [](const std::string& kv) { return lower(trim(kv.substr(11))) == "lite" ? std::string("lite") : std::string(); };
    for (size_t i = 1; i + 1 < args.size(); i++)
        if (args[i] == "-pcset" && lower(args[i + 1]).rfind("fsr4_model=", 0) == 0) {
            from = "the command line (-pcset)";
            return model(args[i + 1]);
        }
    for (const std::string& kv : optionValues(args, "set"))
        if (lower(kv).rfind("fsr4_model=", 0) == 0) {
            from = "the command line (--set)";
            return model(kv);
        }
    std::string userDir = envVar("BDSP_USER_DIR");
    if (userDir.empty()) {
        const std::vector<std::string> dirs = optionValues(args, "user-dir");
        if (!dirs.empty())
            userDir = dirs.back();
    }
    if (userDir.empty()) {
        userDir = exeDir();
        const size_t slash = userDir.find_last_of("\\/");
        if (slash != std::string::npos && lower(userDir.substr(slash + 1)) == "program")
            userDir.resize(slash);
    }
    std::vector<std::string> files;
    if (!userDir.empty())
        files.push_back(userDir + "\\settings.ini");
    for (const std::string& f : files) {
        FILE* in = _wfopen(wide(f).c_str(), L"rb");
        if (!in)
            continue;
        std::string text;
        char buf[4096];
        size_t n;
        while ((n = std::fread(buf, 1, sizeof(buf), in)) > 0)
            text.append(buf, n);
        std::fclose(in);
        if (text.compare(0, 3, "\xEF\xBB\xBF") == 0)    // a UTF-8 BOM (File.ReadAllLines, the game's reader, skips it)
            text.erase(0, 3);
        from = f;
        size_t at = 0;
        while (at < text.size()) {
            size_t end = text.find('\n', at);
            const std::string line = trim(text.substr(at, end == std::string::npos ? std::string::npos : end - at));
            at = end == std::string::npos ? text.size() : end + 1;
            if (lower(line).rfind("fsr4_model=", 0) == 0)
                return lower(trim(line.substr(11))) == "lite" ? "lite" : "";
        }
        return "";                                         // (the first settings file found is the one in use)
    }
    from = "no settings file";
    return "";
}

// at the load of AMD's DLLs (`loader`: the SDK's loader DLL, before any FSR context): Lite from now on
bool start(void* loader) {
    HMODULE gdi = LoadLibraryW(L"gdi32.dll");
    g_query = gdi ? reinterpret_cast<PfnQuery>(GetProcAddress(gdi, "D3DKMTQueryAdapterInfo")) : nullptr;
    if (!g_query)
        return false;
    g_on = true;
    patch(reinterpret_cast<HMODULE>(loader));
    for (const wchar_t* n : {L"amd_fidelityfx_upscaler_vk.dll", L"amdvkffx64.dll", L"amdxcffx64.dll"})
        patch(GetModuleHandleW(n));
    return true;
}
}   // namespace lite
#endif

// the FSR 4 model PcFsr4 asked for, given to ffx-vk-linux (Linux) or answered by the plugin (Windows: lite::start) (no other call into it may run: the render thread, or before it starts)
void applyModel(bool atLoad) {
    if (!atLoad && !g_modelPending.exchange(false))
        return;
    if (atLoad)
        g_modelPending = false;
    std::string m;
    {
        std::lock_guard<std::mutex> lock(g_modelMutex);
        m = g_model;
    }
#ifdef _WIN32
    // AMD's SDK has no way to ask for a model (all its FSR 4 providers share one version id, so ffxOverrideVersion cannot pick Lite
    // either): the plugin answers the DLLs' GPU question (lite::start), once, when they load
    if (atLoad) {
        std::string from = "PcFsr4";
        if (m.empty())
            m = lite::startupModel(from);
        if (m == "lite") {
            if (lite::start(ffx.lib))
                log("FSR 4 model: lite, from " + from + " (AMD's DLLs are told an integrated GPU's family)");
            else
                log("FSR 4 model lite not set: gdi32's D3DKMTQueryAdapterInfo not found");
        }
    } else if ((m == "lite") != lite::g_on)
        log("FSR 4 model " + (m.empty() ? std::string("full") : m) + ": on Windows from the next start (AMD's DLLs settle on a model "
            "when they first ask)");
    return;
#endif
    auto set = reinterpret_cast<int (*)(const char*)>(symbol(ffx.lib, "ffxvkFsr4Model"));
    auto why = reinterpret_cast<const char* (*)()>(symbol(ffx.lib, "ffxvkError"));
    if (!set) {
        if (!m.empty())
            log("FSR 4 model " + m + " not set: this ffx-vk-linux has no ffxvkFsr4Model (older than November 2026)");
        return;
    }
    if (set(m.empty() ? nullptr : m.c_str()) != 0) {
        log("FSR 4 model " + (m.empty() ? std::string("(the GPU's own)") : m) + " not set: " + (why ? why() : "?"));
        return;
    }
    if (!atLoad || !m.empty())
        log("FSR 4 model: " + (m.empty() ? std::string("the GPU's own") : m));
    g_modelGen++;
}

// device ready: AMD's library loaded and asked which FSR it offers
void initRuntime() {
    if (!g_wanted || g_state != kDeviceMade)
        return;
    UnityVulkanInstance inst = g_vk->Instance();
    if (!inst.device)
        return;
    g_state = kDeviceMade + 10;     // (tried: not again)
    vk.instance = inst.instance;
    vk.gpu = inst.physicalDevice;
    vk.device = inst.device;
    auto gipa = inst.getInstanceProcAddr;
    vk.gdpa = reinterpret_cast<PFN_vkGetDeviceProcAddr>(gipa(vk.instance, "vkGetDeviceProcAddr"));
    vk.memoryProperties = reinterpret_cast<PFN_vkGetPhysicalDeviceMemoryProperties>(gipa(vk.instance, "vkGetPhysicalDeviceMemoryProperties"));
    vk.formatProperties = reinterpret_cast<PFN_vkGetPhysicalDeviceFormatProperties>(gipa(vk.instance, "vkGetPhysicalDeviceFormatProperties"));
#define DEV(field, name) vk.field = reinterpret_cast<PFN_##name>(vk.gdpa(vk.device, #name))
    DEV(createImage, vkCreateImage);
    DEV(destroyImage, vkDestroyImage);
    DEV(createBuffer, vkCreateBuffer);
    DEV(destroyBuffer, vkDestroyBuffer);
    DEV(imageRequirements, vkGetImageMemoryRequirements);
    DEV(bufferRequirements, vkGetBufferMemoryRequirements);
    DEV(allocate, vkAllocateMemory);
    DEV(free, vkFreeMemory);
    DEV(bindImage, vkBindImageMemory);
    DEV(bindBuffer, vkBindBufferMemory);
    DEV(barrier, vkCmdPipelineBarrier);
    DEV(copyImageToBuffer, vkCmdCopyImageToBuffer);
    DEV(copyBufferToImage, vkCmdCopyBufferToImage);
    DEV(blitImage, vkCmdBlitImage);
    DEV(createQueryPool, vkCreateQueryPool);
    DEV(destroyQueryPool, vkDestroyQueryPool);
    DEV(resetQueryPool, vkCmdResetQueryPool);
    DEV(writeTimestamp, vkCmdWriteTimestamp);
    DEV(queryResults, vkGetQueryPoolResults);
#undef DEV
    if (auto props = reinterpret_cast<PFN_vkGetPhysicalDeviceProperties>(gipa(vk.instance, "vkGetPhysicalDeviceProperties"))) {
        VkPhysicalDeviceProperties p{};
        props(vk.gpu, &p);
        vk.timestampPeriod = p.limits.timestampComputeAndGraphics ? p.limits.timestampPeriod : 0.f;
    }
    g_state = kDeviceMade;
    // Linux: ffx-vk-linux's library, which maps AMD's DLLs (ffxvkLoad) and exports AMD's API; Windows: AMD's loader DLL itself
    const std::string lib = g_dir + kLib;
    std::string error;
    ffx.lib = openLibrary(lib, error);
    if (!ffx.lib) {
        fail("FSR 4: " + lib + " did not load: " + error);
        g_wanted = false;
        return;
    }
#ifndef _WIN32
    auto load = reinterpret_cast<int (*)(const char*)>(symbol(ffx.lib, "ffxvkLoad"));
    auto why = reinterpret_cast<const char* (*)()>(symbol(ffx.lib, "ffxvkError"));
    if (!load || load(g_dir.c_str()) != 0) {
        fail(std::string("FSR 4: AMD's DLLs did not load: ") + (load && why ? why() : "not ffx-vk-linux's library"));
        g_wanted = false;
        return;
    }
#endif
    ffx.createContext = reinterpret_cast<PfnFfxCreateContext>(symbol(ffx.lib, "ffxCreateContext"));
    ffx.destroyContext = reinterpret_cast<PfnFfxDestroyContext>(symbol(ffx.lib, "ffxDestroyContext"));
    ffx.configure = reinterpret_cast<PfnFfxConfigure>(symbol(ffx.lib, "ffxConfigure"));
    ffx.query = reinterpret_cast<PfnFfxQuery>(symbol(ffx.lib, "ffxQuery"));
    ffx.dispatch = reinterpret_cast<PfnFfxDispatch>(symbol(ffx.lib, "ffxDispatch"));
    if (!ffx.createContext || !ffx.destroyContext || !ffx.configure || !ffx.query || !ffx.dispatch) {
        fail("FSR 4: " + lib + " does not export AMD's FSR API");
        g_wanted = false;
        return;
    }
    applyModel(true);
    ffxReturnCode_t code = 0;
    // the upscaler providers AMD's files offer (4.1.2, 3.1.6, 2.3.4 from the SDK's upscaler DLL; 4.x only for a GPU it takes)
    {
        VkDeviceContext dc{vk.device, vk.gpu, vk.gdpa};
        uint64_t count = 0;
        ffxQueryDescGetVersions gv{};
        gv.header.type = FFX_API_QUERY_DESC_TYPE_GET_VERSIONS;
        gv.createDescType = FFX_API_CREATE_CONTEXT_DESC_TYPE_UPSCALE;
        gv.device = &dc;
        gv.outputCount = &count;
        if (ffx.query(nullptr, &gv.header) == FFX_API_RETURN_OK && count > 0) {
            std::vector<uint64_t> ids(count);
            std::vector<const char*> names(count);
            gv.versionIds = ids.data();
            gv.versionNames = names.data();
            ffx.query(nullptr, &gv.header);
            std::string list;
            g_providers.clear();
            for (uint64_t i = 0; i < count; i++) {
                list += (i ? ", " : "") + std::string(names[i] ? names[i] : "?");
                g_providers.push_back({ids[i], names[i] ? names[i] : ""});
            }
            log("upscaler providers: " + list);
        } else
            log("upscaler providers: the query failed");
    }
    ffxContext probe = createContext(128, 72, 256, 144, FFX_UPSCALE_ENABLE_AUTO_EXPOSURE, &code);
    if (!probe) {
        fail("FSR 4 could not start (code " + std::to_string(code) + ")");
        g_wanted = false;
        return;
    }
    ffxQueryGetProviderVersion pv{};
    pv.header.type = FFX_API_QUERY_DESC_TYPE_GET_PROVIDER_VERSION;
    ffxReturnCode_t r = ffx.query(&probe, &pv.header);
    uint32_t v = uint32_t(pv.versionId) & 0x7fffffffu;
    int major = int(v >> 22), minor = int((v >> 12) & 0x3ff), patch = int(v & 0xfff);
    g_version = pv.versionName ? pv.versionName : std::to_string(major) + "." + std::to_string(minor) + "." + std::to_string(patch);
    ffx.destroyContext(&probe, nullptr);
    if (r != FFX_API_RETURN_OK) {
        fail("AMD's upscaler did not say its version (code " + std::to_string(r) + ")");
        g_wanted = false;
        return;
    }
    g_majors = 0;
    for (const Provider& p : g_providers)
        if (!p.name.empty() && p.name[0] >= '1' && p.name[0] <= '9')
            g_majors |= 1 << (p.name[0] - '0');
    if (!g_majors)
        g_majors = 1 << major;
    g_fsr4Problem.clear();
    if (!(g_majors & (1 << 4)))
#ifdef _WIN32
        g_fsr4Problem = "FSR 4 is not offered here (AMD's SDK gives " + g_version + "): its FSR 4 takes AMD's RX 9000, RX 7000, some "
                        "RX 6000 and Radeon 800M GPUs with a current AMD driver";
#else
        g_fsr4Problem = "FSR 4 is not offered here (AMD's SDK gives " + g_version + "): its FSR 4 takes AMD's RX 7000, some RX 6000 "
                        "and Radeon 800M GPUs, and needs ffx-vk-linux from November 2026 or later (libffx_vk_linux.so in " + g_dir + ")";
#endif
    // the upscale is a compute dispatch outside any render pass; it binds its own pipelines and descriptor sets (configured
    // once the device exists: at plugin load it crashes)
    UnityVulkanPluginEventConfig cfg{};
    cfg.renderPassPrecondition = kUnityVulkanRenderPass_EnsureOutside;
    cfg.graphicsQueueAccess = kUnityVulkanGraphicsQueueAccess_DontCare;
    cfg.flags = kUnityVulkanEventConfigFlag_EnsurePreviousFrameSubmission | kUnityVulkanEventConfigFlag_ModifiesCommandBuffersState;
    g_vk->ConfigureEvent(kEventDispatch, &cfg);
    g_vk->ConfigureEvent(kEventDestroy, &cfg);
    g_problem.clear();
    g_state = kReady;
    log("FSR " + g_version + " ready (AMD's upscaler from " + g_dir + ")" + (g_fsr4Problem.empty() ? "" : " - " + g_fsr4Problem));
}

#ifndef _WIN32
constexpr int32_t kProviderDlss = 100;      // Frame.provider of PcFsr4's DLSS upscaler (udpr.dlss)

// device ready and made with NGX's extensions: NGX started on it, DLSS Super Resolution asked for
void initDlss() {
    std::lock_guard<std::mutex> once(g_dlssInit);
    if (!g_dlss.deviceMade || g_dlssTried || !g_vk)
        return;
    UnityVulkanInstance inst = g_vk->Instance();
    if (!inst.device || g_dlssTried.exchange(true))
        return;
    auto gdpa = reinterpret_cast<PFN_vkGetDeviceProcAddr>(inst.getInstanceProcAddr(inst.instance, "vkGetDeviceProcAddr"));
    if (!vk.blitImage) {        // (fallbackPicture when FSR's runtime did not start, e.g. without fsr4/)
        vk.gpu = inst.physicalDevice;
        vk.blitImage = reinterpret_cast<PFN_vkCmdBlitImage>(gdpa(inst.device, "vkCmdBlitImage"));
        vk.formatProperties = reinterpret_cast<PFN_vkGetPhysicalDeviceFormatProperties>(
            inst.getInstanceProcAddr(inst.instance, "vkGetPhysicalDeviceFormatProperties"));
    }
    if (g_dlss.init(inst.instance, inst.physicalDevice, inst.device, inst.getInstanceProcAddr, gdpa) != 0) {
        g_dlssProblem = std::string("DLSS: ") + g_dlss.problem();
        log(g_dlssProblem);
        return;
    }
    UnityVulkanPluginEventConfig cfg{};
    cfg.renderPassPrecondition = kUnityVulkanRenderPass_EnsureOutside;
    cfg.graphicsQueueAccess = kUnityVulkanGraphicsQueueAccess_DontCare;
    cfg.flags = kUnityVulkanEventConfigFlag_EnsurePreviousFrameSubmission | kUnityVulkanEventConfigFlag_ModifiesCommandBuffersState;
    g_vk->ConfigureEvent(kEventDispatch, &cfg);
    g_vk->ConfigureEvent(kEventDestroy, &cfg);
    g_dlssReady = true;
    g_dlssProblem.clear();
    log(std::string(g_dlss.version()) + " ready");
}
#endif

// ---------------------------------------------------------------------------------------------------------------- per frame
// (must match PcFsr4.Frame)
struct Frame {
    int32_t handle;            // PcFsr4Upscaler's context
    int32_t flags;             // FFX_UPSCALE_ENABLE_* for the context
    void* color;               // GetNativeTexturePtr()s
    void* depth;
    void* motion;
    void* output;
    int32_t renderW, renderH, maxRenderW, maxRenderH, outW, outH;
    float jitterX, jitterY, motionScaleX, motionScaleY;
    float cameraNear, cameraFar, fovY, deltaMs, sharpness;
    int32_t reset;
    int32_t dispatchFlags;     // FFX_UPSCALE_FLAG_*
    void* opaqueOnly;          // the colour before the effects (null: no reactive mask) - see PcFsr4's reactive mask
    float reactiveScale;       // the mask's strength
    int32_t provider;          // AMD's upscaler by major version: 4, 3, 2 (0: AMD's default, the newest)
};

struct Image {
    VkImage image = VK_NULL_HANDLE;
    VkBuffer buffer = VK_NULL_HANDLE;
    VkDeviceMemory imageMemory = VK_NULL_HANDLE, bufferMemory = VK_NULL_HANDLE;
    uint32_t w = 0, h = 0;
    VkFormat format = VK_FORMAT_UNDEFINED;
};

struct Context {
    ffxContext ctx = nullptr;
    uint32_t maxRenderW = 0, maxRenderH = 0, outW = 0, outH = 0, flags = 0;
    Image depth;   // the depth as R32 when Unity's has stencil
    Image reactive;  // R8 reactive mask (AMD's generator, from the colour before and after the effects)
    unsigned long long failedFrame = 0;     // the frame its context could not be made (retried 120 frames later)
    int modelGen = 0;                       // g_modelGen when it was made (a model change makes it again)
    int provider = 0;                       // Frame.provider it was made for
};

struct Retired {
    ffxContext ctx = nullptr;
    std::vector<Image> images;
    unsigned long long frame = 0;
};

std::mutex g_mutex;
std::map<int, Context> g_contexts;
std::vector<Retired> g_retired;
std::vector<int> g_destroyQueue;
int g_failures = 0;

void freeImage(Image& im) {
    if (im.image)
        vk.destroyImage(vk.device, im.image, nullptr);
    if (im.buffer)
        vk.destroyBuffer(vk.device, im.buffer, nullptr);
    if (im.imageMemory)
        vk.free(vk.device, im.imageMemory, nullptr);
    if (im.bufferMemory)
        vk.free(vk.device, im.bufferMemory, nullptr);
    im = Image{};
}

void retire(Context& c, unsigned long long frame) {
    Retired r;
    r.ctx = c.ctx;
    r.frame = frame;
    for (Image* im : {&c.depth, &c.reactive})
        if (im->image) {
            r.images.push_back(*im);
            *im = Image{};
        }
    if (r.ctx || !r.images.empty())
        g_retired.push_back(r);
    c.ctx = nullptr;
}

// one image of a live context replaced (another size): freed once the GPU is past it
void retireImage(Context&, Image& im, unsigned long long frame) {
    Retired r;
    r.images.push_back(im);
    r.frame = frame;
    g_retired.push_back(r);
    im = Image{};
}

void collect(unsigned long long safeFrame) {
    for (size_t i = 0; i < g_retired.size();) {
        if (g_retired[i].frame <= safeFrame) {
            if (g_retired[i].ctx)
                ffx.destroyContext(&g_retired[i].ctx, nullptr);
            for (Image& im : g_retired[i].images)
                freeImage(im);
            g_retired[i] = g_retired.back();
            g_retired.pop_back();
        } else
            i++;
    }
}

uint32_t memoryType(uint32_t bits, VkMemoryPropertyFlags want) {
    VkPhysicalDeviceMemoryProperties mp;
    vk.memoryProperties(vk.gpu, &mp);
    for (uint32_t i = 0; i < mp.memoryTypeCount; i++)
        if ((bits & (1u << i)) && (mp.memoryTypes[i].propertyFlags & want) == want)
            return i;
    return UINT32_MAX;
}

// an image the upscale reads or writes
bool makeImage(Image& im, VkFormat format, uint32_t w, uint32_t h, VkImageUsageFlags usage) {
    VkImageCreateInfo ii{};
    ii.sType = VK_STRUCTURE_TYPE_IMAGE_CREATE_INFO;
    ii.imageType = VK_IMAGE_TYPE_2D;
    ii.format = format;
    ii.extent = {w, h, 1};
    ii.mipLevels = 1;
    ii.arrayLayers = 1;
    ii.samples = VK_SAMPLE_COUNT_1_BIT;
    ii.tiling = VK_IMAGE_TILING_OPTIMAL;
    ii.usage = usage;
    ii.initialLayout = VK_IMAGE_LAYOUT_UNDEFINED;
    if (vk.createImage(vk.device, &ii, nullptr, &im.image) != VK_SUCCESS)
        return false;
    VkMemoryRequirements req;
    vk.imageRequirements(vk.device, im.image, &req);
    VkMemoryAllocateInfo ai{};
    ai.sType = VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_INFO;
    ai.allocationSize = req.size;
    ai.memoryTypeIndex = memoryType(req.memoryTypeBits, VK_MEMORY_PROPERTY_DEVICE_LOCAL_BIT);
    if (ai.memoryTypeIndex == UINT32_MAX || vk.allocate(vk.device, &ai, nullptr, &im.imageMemory) != VK_SUCCESS ||
        vk.bindImage(vk.device, im.image, im.imageMemory, 0) != VK_SUCCESS)
        return false;
    im.w = w;
    im.h = h;
    im.format = format;
    return true;
}

// a depth with stencil is copied for the upscale (AMD's SDK views a depth image as a depth-only format, which an image with
// stencil cannot be viewed as): into the colour format whose texels are what a copy of its depth aspect writes - D32 + S8: 32-bit
// floats (R32), D16 + S8: 16-bit unorm (R16). A depth without stencil is given as it is. D24 has no such format (its copies are
// 24-bit unorm in 32-bit words, which the upscale would read as floats): kUnsupported.
enum DepthCopy { kNoCopy, kCopy, kUnsupported };
DepthCopy depthCopyFormat(VkFormat depth, VkFormat& to, uint32_t& texel) {
    switch (depth) {
    case VK_FORMAT_D32_SFLOAT_S8_UINT:
        to = VK_FORMAT_R32_SFLOAT, texel = 4;
        return kCopy;
    case VK_FORMAT_D16_UNORM_S8_UINT:
        to = VK_FORMAT_R16_UNORM, texel = 2;
        return kCopy;
    case VK_FORMAT_D24_UNORM_S8_UINT:
    case VK_FORMAT_X8_D24_UNORM_PACK32:
        return kUnsupported;
    default:
        return kNoCopy;
    }
}

// the copy of a depth with stencil (depthCopyFormat), and the buffer the copy goes through (core Vulkan copies a depth aspect to
// a buffer, not to a colour image)
bool makeDepthCopy(Image& im, VkFormat format, uint32_t texel, uint32_t w, uint32_t h) {
    if (!makeImage(im, format, w, h, VK_IMAGE_USAGE_TRANSFER_DST_BIT | VK_IMAGE_USAGE_SAMPLED_BIT))
        return false;
    VkBufferCreateInfo bi{};
    bi.sType = VK_STRUCTURE_TYPE_BUFFER_CREATE_INFO;
    bi.size = VkDeviceSize(w) * h * texel;
    bi.usage = VK_BUFFER_USAGE_TRANSFER_SRC_BIT | VK_BUFFER_USAGE_TRANSFER_DST_BIT;
    bi.sharingMode = VK_SHARING_MODE_EXCLUSIVE;
    if (vk.createBuffer(vk.device, &bi, nullptr, &im.buffer) != VK_SUCCESS)
        return false;
    VkMemoryRequirements req;
    vk.bufferRequirements(vk.device, im.buffer, &req);
    VkMemoryAllocateInfo ai{};
    ai.sType = VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_INFO;
    ai.allocationSize = req.size;
    ai.memoryTypeIndex = memoryType(req.memoryTypeBits, VK_MEMORY_PROPERTY_DEVICE_LOCAL_BIT);
    if (ai.memoryTypeIndex == UINT32_MAX || vk.allocate(vk.device, &ai, nullptr, &im.bufferMemory) != VK_SUCCESS ||
        vk.bindBuffer(vk.device, im.buffer, im.bufferMemory, 0) != VK_SUCCESS)
        return false;
    return true;
}

// the R8 reactive mask AMD's generator writes and the upscale reads
bool makeReactive(Image& im, uint32_t w, uint32_t h) {
    return makeImage(im, VK_FORMAT_R8_UNORM, w, h, VK_IMAGE_USAGE_STORAGE_BIT | VK_IMAGE_USAGE_SAMPLED_BIT);
}

FfxApiResource resource(VkImage image, VkFormat format, VkImageUsageFlags usage, uint32_t w, uint32_t h, uint32_t state) {
    FfxApiResourceDescription d{};
    d.type = FFX_API_RESOURCE_TYPE_TEXTURE2D;
    d.format = ffxApiGetSurfaceFormatVK(format);
    d.width = w;
    d.height = h;
    d.depth = 1;
    d.mipCount = 1;
    d.flags = FFX_API_RESOURCE_FLAGS_NONE;
    d.usage = FFX_API_RESOURCE_USAGE_READ_ONLY;
    if (ffxApiIsDepthFormat(format))
        d.usage |= FFX_API_RESOURCE_USAGE_DEPTHTARGET;
    if (usage & VK_IMAGE_USAGE_STORAGE_BIT)
        d.usage |= FFX_API_RESOURCE_USAGE_UAV;
    return ffxApiGetResourceVK(reinterpret_cast<void*>(image), d, state);
}

// ---- LUSTRE_FSR4_TIMING=1: the GPU time of the upscale (timestamps before and after AMD's dispatch, read a few frames later),
// logged every 120 dispatches. The TOP_OF_PIPE start can include earlier depth copy or reactive mask work still in flight.
constexpr int kTimingSlots = 16;
VkQueryPool g_timingPool = VK_NULL_HANDLE;
int g_timingNext = 0;
bool g_timingUsed[kTimingSlots] = {};
double g_timingSum = 0, g_timingMin = 1e9, g_timingMax = 0;
int g_timingCount = 0;

void timingCollect(int slot) {
    if (!g_timingUsed[slot])
        return;
    uint64_t v[4] = {};     // value, availability x 2
    VkResult r = vk.queryResults(vk.device, g_timingPool, uint32_t(slot * 2), 2, sizeof(v), v, 2 * sizeof(uint64_t),
                                 VK_QUERY_RESULT_64_BIT | VK_QUERY_RESULT_WITH_AVAILABILITY_BIT);
    if (r != VK_SUCCESS || !v[1] || !v[3])
        return;     // not done yet: skipped (the slot is reset when used again)
    g_timingUsed[slot] = false;
    double ms = double(v[2] - v[0]) * vk.timestampPeriod * 1e-6;
    g_timingSum += ms;
    g_timingMin = std::min(g_timingMin, ms);
    g_timingMax = std::max(g_timingMax, ms);
    if (++g_timingCount == 120) {
        char b[160];
        std::snprintf(b, sizeof(b), "GPU time of the upscale: %.3f ms average (%.3f..%.3f) over %d dispatches", g_timingSum / g_timingCount,
                      g_timingMin, g_timingMax, g_timingCount);
        log(b);
        g_timingSum = 0, g_timingMin = 1e9, g_timingMax = 0, g_timingCount = 0;
    }
}

int timingBegin(VkCommandBuffer cmd) {
    static const bool on = lustre::environment("LUSTRE_FSR4_TIMING", "UDPR_FSR4_TIMING") != nullptr;
    if (!on || vk.timestampPeriod <= 0.f || !vk.createQueryPool)
        return -1;
    if (!g_timingPool) {
        VkQueryPoolCreateInfo qi{VK_STRUCTURE_TYPE_QUERY_POOL_CREATE_INFO};
        qi.queryType = VK_QUERY_TYPE_TIMESTAMP;
        qi.queryCount = kTimingSlots * 2;
        if (vk.createQueryPool(vk.device, &qi, nullptr, &g_timingPool) != VK_SUCCESS)
            return -1;
    }
    int slot = g_timingNext;
    g_timingNext = (g_timingNext + 1) % kTimingSlots;
    timingCollect(slot);
    vk.resetQueryPool(cmd, g_timingPool, uint32_t(slot * 2), 2);
    vk.writeTimestamp(cmd, VK_PIPELINE_STAGE_TOP_OF_PIPE_BIT, g_timingPool, uint32_t(slot * 2));
    return slot;
}

void timingEnd(VkCommandBuffer cmd, int slot) {
    if (slot < 0)
        return;
    vk.writeTimestamp(cmd, VK_PIPELINE_STAGE_BOTTOM_OF_PIPE_BIT, g_timingPool, uint32_t(slot * 2 + 1));
    g_timingUsed[slot] = true;
}

// a frame whose upscale failed still gets a picture: the colour scaled into the output (a linear blit where the formats allow it),
// not whatever the output texture held (URP shows it either way)
void fallbackPicture(const Frame& f) {
    if (!vk.blitImage || !vk.formatProperties || !f.color || !f.output)
        return;
    // (what the images allow is read first, without a barrier: a transfer layout needs the transfer usage)
    UnityVulkanImage src{}, dst{};
    if (!g_vk->AccessTexture(f.color, UnityVulkanWholeImage, VK_IMAGE_LAYOUT_UNDEFINED, 0, 0, kUnityVulkanResourceAccess_ObserveOnly, &src) ||
        !g_vk->AccessTexture(f.output, UnityVulkanWholeImage, VK_IMAGE_LAYOUT_UNDEFINED, 0, 0, kUnityVulkanResourceAccess_ObserveOnly, &dst))
        return;
    if (!(src.usage & VK_IMAGE_USAGE_TRANSFER_SRC_BIT) || !(dst.usage & VK_IMAGE_USAGE_TRANSFER_DST_BIT) || src.tiling != VK_IMAGE_TILING_OPTIMAL ||
        dst.tiling != VK_IMAGE_TILING_OPTIMAL)
        return;
    VkFormatProperties a{}, b{};
    vk.formatProperties(vk.gpu, src.format, &a);
    vk.formatProperties(vk.gpu, dst.format, &b);
    if (!(a.optimalTilingFeatures & VK_FORMAT_FEATURE_BLIT_SRC_BIT) || !(b.optimalTilingFeatures & VK_FORMAT_FEATURE_BLIT_DST_BIT))
        return;
    if (!g_vk->AccessTexture(f.color, UnityVulkanWholeImage, VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL, VK_PIPELINE_STAGE_TRANSFER_BIT,
                             VK_ACCESS_TRANSFER_READ_BIT, kUnityVulkanResourceAccess_PipelineBarrier, &src) ||
        !g_vk->AccessTexture(f.output, UnityVulkanWholeImage, VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL, VK_PIPELINE_STAGE_TRANSFER_BIT,
                             VK_ACCESS_TRANSFER_WRITE_BIT, kUnityVulkanResourceAccess_PipelineBarrier, &dst))
        return;
    const bool linear = (a.optimalTilingFeatures & VK_FORMAT_FEATURE_SAMPLED_IMAGE_FILTER_LINEAR_BIT) != 0;
    UnityVulkanRecordingState rs{};
    if (!g_vk->CommandRecordingState(&rs, kUnityVulkanGraphicsQueueAccess_DontCare))
        return;
    VkImageBlit r{};
    r.srcSubresource = {VK_IMAGE_ASPECT_COLOR_BIT, 0, 0, 1};
    r.dstSubresource = {VK_IMAGE_ASPECT_COLOR_BIT, 0, 0, 1};
    r.srcOffsets[1] = {int32_t(std::min<uint32_t>(uint32_t(f.renderW), src.extent.width)),
                       int32_t(std::min<uint32_t>(uint32_t(f.renderH), src.extent.height)), 1};
    r.dstOffsets[1] = {int32_t(std::min<uint32_t>(uint32_t(f.outW), dst.extent.width)),
                       int32_t(std::min<uint32_t>(uint32_t(f.outH), dst.extent.height)), 1};
    vk.blitImage(rs.commandBuffer, src.image, VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL, dst.image, VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL, 1, &r,
                 linear ? VK_FILTER_LINEAR : VK_FILTER_NEAREST);
}

void failFrame(const std::string& why, const Frame* f = nullptr) {
    if (g_failures++ < 8)
        log("FSR 4 frame skipped: " + why + (f ? " (the colour scaled in instead)" : ""));
    if (f)
        fallbackPicture(*f);
}

// the context of an upscale, made (again) when its sizes, flags, model or provider changed; false: none this frame
bool ensureContext(Context& c, const Frame& f, unsigned long long frame, uint32_t ctxFlags) {
    uint32_t maxW = uint32_t(std::max(f.maxRenderW, f.renderW)), maxH = uint32_t(std::max(f.maxRenderH, f.renderH));
    if (c.ctx && (c.maxRenderW != maxW || c.maxRenderH != maxH || c.outW != uint32_t(f.outW) || c.outH != uint32_t(f.outH) ||
                  c.flags != ctxFlags || c.modelGen != g_modelGen || c.provider != f.provider))
        retire(c, frame);
    if (c.ctx)
        return true;
    // a failed creation is not retried every frame: each attempt of AMD's runtime took memory it kept (a context
    // limit reached - contexts were never destroyed - turned into gigabytes within seconds)
    if (c.failedFrame && frame < c.failedFrame + 120)
        return false;
    ffxReturnCode_t code = 0;
    c.ctx = createContext(maxW, maxH, uint32_t(f.outW), uint32_t(f.outH), ctxFlags, &code, f.provider);
    if (!c.ctx) {
        c.failedFrame = frame ? frame : 1;
        failFrame("context " + std::to_string(f.handle) + " not made (code " + std::to_string(code) + "), " +
                  std::to_string(g_contexts.size()) + " live");
        return false;
    }
    c.failedFrame = 0;
    c.maxRenderW = maxW;
    c.maxRenderH = maxH;
    c.outW = uint32_t(f.outW);
    c.outH = uint32_t(f.outH);
    c.flags = ctxFlags;
    c.modelGen = g_modelGen;
    c.provider = f.provider;
    ffxQueryGetProviderVersion pv{};
    pv.header.type = FFX_API_QUERY_DESC_TYPE_GET_PROVIDER_VERSION;
    std::string which = ffx.query(&c.ctx, &pv.header) == FFX_API_RETURN_OK && pv.versionName ? pv.versionName : "?";
    log("context " + std::to_string(f.handle) + ": FSR " + which + ", " + std::to_string(maxW) + "x" + std::to_string(maxH) + " -> " +
        std::to_string(f.outW) + "x" + std::to_string(f.outH));
    return true;
}

// contexts URP or PcFsr4.Housekeep is done with, and resources the GPU is past (from every dispatch and every destroy event)
void housekeeping(const UnityVulkanRecordingState& rs) {
#ifndef _WIN32
    if (g_dlssReady) {
        for (int h : g_destroyQueue)
            g_dlss.release(h, rs.currentFrameNumber, rs.safeFrameNumber);      // (the module ignores FSR's handles)
        g_dlss.release(0, rs.currentFrameNumber, rs.safeFrameNumber);          // (handle 0 is none: frees the NGX features the GPU is past)
    }
#endif
    collect(rs.safeFrameNumber);
    for (int h : g_destroyQueue) {
        auto it = g_contexts.find(h);
        if (it != g_contexts.end()) {
            retire(it->second, rs.currentFrameNumber);
            g_contexts.erase(it);
            log("context " + std::to_string(h) + " released");
        }
    }
    g_destroyQueue.clear();
}

void dispatch(const Frame& f) {
    if (g_state != kReady)
        return;
    std::lock_guard<std::mutex> lock(g_mutex);
    UnityVulkanRecordingState rs{};
    if (!g_vk->CommandRecordingState(&rs, kUnityVulkanGraphicsQueueAccess_DontCare))
        return failFrame("no command buffer");
    housekeeping(rs);
    if (!f.color || !f.depth || !f.motion || !f.output)
        return failFrame("a texture is missing");

    // Unity's textures in the layouts the dispatch wants (barriers recorded by Unity, which tracks the new layouts)
    UnityVulkanImage color{}, depth{}, motion{}, output{}, depthInfo{};
    const VkPipelineStageFlags cs = VK_PIPELINE_STAGE_COMPUTE_SHADER_BIT;
    if (!g_vk->AccessTexture(f.depth, UnityVulkanWholeImage, VK_IMAGE_LAYOUT_UNDEFINED, 0, 0, kUnityVulkanResourceAccess_ObserveOnly, &depthInfo))
        return failFrame("Unity did not give the depth");
    VkFormat copyFormat = VK_FORMAT_UNDEFINED;
    uint32_t copyTexel = 0;
    const DepthCopy depthCopy = (depthInfo.aspect & VK_IMAGE_ASPECT_DEPTH_BIT) ? depthCopyFormat(depthInfo.format, copyFormat, copyTexel) : kNoCopy;
    if (depthCopy == kUnsupported)
        return failFrame("the depth's format (" + std::to_string(int(depthInfo.format)) + ", 24-bit) is not one the upscale reads", &f);
    const bool copyDepth = depthCopy == kCopy;
    if (!g_vk->AccessTexture(f.color, UnityVulkanWholeImage, VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL, cs, VK_ACCESS_SHADER_READ_BIT,
                             kUnityVulkanResourceAccess_PipelineBarrier, &color) ||
        !g_vk->AccessTexture(f.motion, UnityVulkanWholeImage, VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL, cs, VK_ACCESS_SHADER_READ_BIT,
                             kUnityVulkanResourceAccess_PipelineBarrier, &motion) ||
        !g_vk->AccessTexture(f.output, UnityVulkanWholeImage, VK_IMAGE_LAYOUT_GENERAL, cs, VK_ACCESS_SHADER_READ_BIT | VK_ACCESS_SHADER_WRITE_BIT,
                             kUnityVulkanResourceAccess_PipelineBarrier, &output) ||
        !g_vk->AccessTexture(f.depth, UnityVulkanWholeImage, copyDepth ? VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL : VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL,
                             copyDepth ? VK_PIPELINE_STAGE_TRANSFER_BIT : cs, copyDepth ? VK_ACCESS_TRANSFER_READ_BIT : VK_ACCESS_SHADER_READ_BIT,
                             kUnityVulkanResourceAccess_PipelineBarrier, &depth))
        return failFrame("Unity did not give a texture");
    if (!(output.usage & VK_IMAGE_USAGE_STORAGE_BIT))
        return failFrame("the output is not a storage image", &f);
    // the colour before the effects, for the reactive mask (PcFsr4: battle effects - sparks, flashes - change every frame and
    // were averaged away by the history)
    UnityVulkanImage opaque{};
    bool reactive = f.opaqueOnly &&
        g_vk->AccessTexture(f.opaqueOnly, UnityVulkanWholeImage, VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL, cs, VK_ACCESS_SHADER_READ_BIT,
                            kUnityVulkanResourceAccess_PipelineBarrier, &opaque) &&
        opaque.extent.width == color.extent.width && opaque.extent.height == color.extent.height;
    // (AccessTexture may record: the recording state is taken again)
    if (!g_vk->CommandRecordingState(&rs, kUnityVulkanGraphicsQueueAccess_DontCare))
        return failFrame("no command buffer");
    VkCommandBuffer cmd = rs.commandBuffer;

    static bool logged = false;
    if (!logged) {
        logged = true;
        log("first frame: colour format " + std::to_string(int(color.format)) + " " + std::to_string(color.extent.width) + "x" +
            std::to_string(color.extent.height) + ", depth " + std::to_string(int(depthInfo.format)) +
            (copyDepth ? std::string(" (copied to ") + (copyTexel == 4 ? "R32)" : "R16)") : std::string()) +
            ", motion " + std::to_string(int(motion.format)) + " " + std::to_string(motion.extent.width) + "x" + std::to_string(motion.extent.height) +
            ", output " + std::to_string(int(output.format)) + "; render " + std::to_string(f.renderW) + "x" + std::to_string(f.renderH) +
            " -> " + std::to_string(f.outW) + "x" + std::to_string(f.outH) + ", flags " + std::to_string(f.flags) + ", motion scale " +
            std::to_string(f.motionScaleX) + "," + std::to_string(f.motionScaleY));
    }

    // debugging: LUSTRE_FSR4_DEBUG_VIEW=1 draws AMD's debug view (inputs, disocclusion ...) into the output;
    // LUSTRE_FSR4_MV=<x>,<y> multiplies the motion vector scale
    static const bool debugView = lustre::environment("LUSTRE_FSR4_DEBUG_VIEW", "UDPR_FSR4_DEBUG_VIEW") != nullptr;
    static float mvX = 1.f, mvY = 1.f;
    static bool mvRead = false;
    if (!mvRead) {
        mvRead = true;
        if (const char* e = lustre::environment("LUSTRE_FSR4_MV", "UDPR_FSR4_MV"))
            std::sscanf(e, "%f,%f", &mvX, &mvY);
    }
    const uint32_t ctxFlags = uint32_t(f.flags) | (debugView ? FFX_UPSCALE_ENABLE_DEBUG_VISUALIZATION : 0u);
    applyModel(false);
    Context& c = g_contexts[f.handle];
    if (!ensureContext(c, f, rs.currentFrameNumber, ctxFlags))
        return fallbackPicture(f);

    VkImage depthImage = depth.image;
    VkFormat depthFormat = depth.format;
    VkImageUsageFlags depthUsage = depth.usage;
    if (copyDepth) {
        if (c.depth.image && (c.depth.w != depth.extent.width || c.depth.h != depth.extent.height || c.depth.format != copyFormat)) {
            retireImage(c, c.depth, rs.currentFrameNumber);
        }
        if (!c.depth.image && !makeDepthCopy(c.depth, copyFormat, copyTexel, depth.extent.width, depth.extent.height)) {
            freeImage(c.depth);
            return failFrame("no memory for the depth copy", &f);
        }
        VkBufferImageCopy region{};
        region.imageSubresource = {VK_IMAGE_ASPECT_DEPTH_BIT, 0, 0, 1};
        region.imageExtent = {c.depth.w, c.depth.h, 1};
        // (the buffer and image may still be read by last frame's dispatch)
        VkBufferMemoryBarrier bb{};
        bb.sType = VK_STRUCTURE_TYPE_BUFFER_MEMORY_BARRIER;
        bb.srcAccessMask = VK_ACCESS_TRANSFER_READ_BIT;
        bb.dstAccessMask = VK_ACCESS_TRANSFER_WRITE_BIT;
        bb.srcQueueFamilyIndex = bb.dstQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED;
        bb.buffer = c.depth.buffer;
        bb.size = VK_WHOLE_SIZE;
        vk.barrier(cmd, VK_PIPELINE_STAGE_TRANSFER_BIT, VK_PIPELINE_STAGE_TRANSFER_BIT, 0, 0, nullptr, 1, &bb, 0, nullptr);
        vk.copyImageToBuffer(cmd, depth.image, VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL, c.depth.buffer, 1, &region);
        bb.srcAccessMask = VK_ACCESS_TRANSFER_WRITE_BIT;
        bb.dstAccessMask = VK_ACCESS_TRANSFER_READ_BIT;
        VkImageMemoryBarrier ib{};
        ib.sType = VK_STRUCTURE_TYPE_IMAGE_MEMORY_BARRIER;
        ib.srcAccessMask = VK_ACCESS_SHADER_READ_BIT;
        ib.dstAccessMask = VK_ACCESS_TRANSFER_WRITE_BIT;
        ib.oldLayout = VK_IMAGE_LAYOUT_UNDEFINED;
        ib.newLayout = VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL;
        ib.srcQueueFamilyIndex = ib.dstQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED;
        ib.image = c.depth.image;
        ib.subresourceRange = {VK_IMAGE_ASPECT_COLOR_BIT, 0, 1, 0, 1};
        vk.barrier(cmd, VK_PIPELINE_STAGE_TRANSFER_BIT | VK_PIPELINE_STAGE_COMPUTE_SHADER_BIT, VK_PIPELINE_STAGE_TRANSFER_BIT, 0, 0, nullptr, 1,
                   &bb, 1, &ib);
        region.imageSubresource.aspectMask = VK_IMAGE_ASPECT_COLOR_BIT;
        vk.copyBufferToImage(cmd, c.depth.buffer, c.depth.image, VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL, 1, &region);
        ib.srcAccessMask = VK_ACCESS_TRANSFER_WRITE_BIT;
        ib.dstAccessMask = VK_ACCESS_SHADER_READ_BIT;
        ib.oldLayout = VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL;
        ib.newLayout = VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL;
        vk.barrier(cmd, VK_PIPELINE_STAGE_TRANSFER_BIT, VK_PIPELINE_STAGE_COMPUTE_SHADER_BIT, 0, 0, nullptr, 0, nullptr, 1, &ib);
        depthImage = c.depth.image;
        depthFormat = copyFormat;
        depthUsage = VK_IMAGE_USAGE_SAMPLED_BIT;
    }

    FfxApiResource reactiveMask{};
    if (reactive) {
        uint32_t w = color.extent.width, h = color.extent.height;
        if (c.reactive.image && (c.reactive.w != w || c.reactive.h != h)) {
            retireImage(c, c.reactive, rs.currentFrameNumber);
        }
        if (!c.reactive.image && !makeReactive(c.reactive, w, h)) {
            freeImage(c.reactive);
            reactive = false;
        }
    }
    if (reactive) {
        uint32_t w = color.extent.width, h = color.extent.height;
        const VkImageUsageFlags usage = VK_IMAGE_USAGE_STORAGE_BIT | VK_IMAGE_USAGE_SAMPLED_BIT;
        VkImageMemoryBarrier b{};
        b.sType = VK_STRUCTURE_TYPE_IMAGE_MEMORY_BARRIER;
        b.srcQueueFamilyIndex = b.dstQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED;
        b.image = c.reactive.image;
        b.subresourceRange = {VK_IMAGE_ASPECT_COLOR_BIT, 0, 1, 0, 1};
        b.oldLayout = VK_IMAGE_LAYOUT_UNDEFINED;          // (written whole every frame)
        b.newLayout = VK_IMAGE_LAYOUT_GENERAL;
        b.dstAccessMask = VK_ACCESS_SHADER_WRITE_BIT;
        // (after last frame's upscale, which read it: as the depth copy's buffer)
        vk.barrier(cmd, VK_PIPELINE_STAGE_COMPUTE_SHADER_BIT, VK_PIPELINE_STAGE_COMPUTE_SHADER_BIT, 0, 0, nullptr, 0, nullptr, 1, &b);
        ffxDispatchDescUpscaleGenerateReactiveMask g{};
        g.header.type = FFX_API_DISPATCH_DESC_TYPE_UPSCALE_GENERATEREACTIVEMASK;
        g.commandList = cmd;
        g.colorOpaqueOnly = resource(opaque.image, opaque.format, opaque.usage, w, h, FFX_API_RESOURCE_STATE_COMPUTE_READ);
        g.colorPreUpscale = resource(color.image, color.format, color.usage, w, h, FFX_API_RESOURCE_STATE_COMPUTE_READ);
        g.outReactive = resource(c.reactive.image, VK_FORMAT_R8_UNORM, usage, w, h, FFX_API_RESOURCE_STATE_UNORDERED_ACCESS);
        g.renderSize = {uint32_t(f.renderW), uint32_t(f.renderH)};
        g.scale = f.reactiveScale;
        if (const char* e = lustre::environment("LUSTRE_FSR4_REACTIVE_SCALE", "UDPR_FSR4_REACTIVE_SCALE")) // debugging: override the strength
            g.scale = float(std::atof(e));
        // AMD's sample: a binary mask (0.9 where the effects changed a pixel by more than 0.2). LUSTRE_FSR4_REACTIVE_SOFT=1: no
        // threshold, the mask follows the change (soft, large flashes too)
        static const bool soft = lustre::environment("LUSTRE_FSR4_REACTIVE_SOFT", "UDPR_FSR4_REACTIVE_SOFT") != nullptr;
        g.cutoffThreshold = 0.2f;
        g.binaryValue = 0.9f;
        g.flags = FFX_UPSCALE_AUTOREACTIVEFLAGS_APPLY_TONEMAP | FFX_UPSCALE_AUTOREACTIVEFLAGS_USE_COMPONENTS_MAX |
                  (soft ? 0u : uint32_t(FFX_UPSCALE_AUTOREACTIVEFLAGS_APPLY_THRESHOLD));
        if (ffx.dispatch(&c.ctx, &g.header) == FFX_API_RETURN_OK) {
            b.oldLayout = b.newLayout = VK_IMAGE_LAYOUT_GENERAL;
            b.srcAccessMask = VK_ACCESS_SHADER_WRITE_BIT;
            b.dstAccessMask = VK_ACCESS_SHADER_READ_BIT;
            vk.barrier(cmd, VK_PIPELINE_STAGE_COMPUTE_SHADER_BIT, VK_PIPELINE_STAGE_COMPUTE_SHADER_BIT, 0, 0, nullptr, 0, nullptr, 1, &b);
            reactiveMask = resource(c.reactive.image, VK_FORMAT_R8_UNORM, usage, w, h, FFX_API_RESOURCE_STATE_COMPUTE_READ);
            static bool logged = false;
            if (!logged) {
                logged = true;
                log("reactive mask: generated from the colour before the effects (" + std::to_string(w) + "x" + std::to_string(h) + ")");
            }
        } else
            failFrame("AMD's reactive mask generation failed");
    }

    ffxDispatchDescUpscale d{};
    d.header.type = FFX_API_DISPATCH_DESC_TYPE_UPSCALE;
    d.reactive = reactiveMask;
    d.commandList = cmd;
    d.color = resource(color.image, color.format, color.usage, color.extent.width, color.extent.height, FFX_API_RESOURCE_STATE_COMPUTE_READ);
    d.depth = resource(depthImage, depthFormat, depthUsage, depth.extent.width, depth.extent.height, FFX_API_RESOURCE_STATE_COMPUTE_READ);
    d.motionVectors = resource(motion.image, motion.format, motion.usage, motion.extent.width, motion.extent.height, FFX_API_RESOURCE_STATE_COMPUTE_READ);
    d.output = resource(output.image, output.format, output.usage, output.extent.width, output.extent.height, FFX_API_RESOURCE_STATE_UNORDERED_ACCESS);
    d.jitterOffset = {f.jitterX, f.jitterY};
    d.motionVectorScale = {f.motionScaleX * mvX, f.motionScaleY * mvY};
    d.renderSize = {uint32_t(f.renderW), uint32_t(f.renderH)};
    d.upscaleSize = {uint32_t(f.outW), uint32_t(f.outH)};
    d.enableSharpening = f.sharpness > 0;
    d.sharpness = f.sharpness;
    d.frameTimeDelta = f.deltaMs;
    d.preExposure = 1.0f;
    d.reset = f.reset != 0;
    d.cameraNear = f.cameraNear;
    d.cameraFar = f.cameraFar;
    d.cameraFovAngleVertical = f.fovY;
    d.viewSpaceToMetersFactor = 1.0f;
    d.flags = uint32_t(f.dispatchFlags) | (debugView ? FFX_UPSCALE_FLAG_DRAW_DEBUG_VIEW : 0u);
    // LUSTRE_FSR4_TRACE=1: the inputs of each context's first 12 frames and every 120th after
    static const bool trace = lustre::environment("LUSTRE_FSR4_TRACE", "UDPR_FSR4_TRACE") != nullptr;
    if (trace) {
        static std::map<int, int> counts;
        int n = counts[f.handle]++;
        if (n < 12 || n % 120 == 0)
            log("trace ctx " + std::to_string(f.handle) + " #" + std::to_string(n) + " reset " + std::to_string(f.reset) + " jitter " +
                std::to_string(f.jitterX) + "," + std::to_string(f.jitterY) + " dt " + std::to_string(f.deltaMs) + " near/far " +
                std::to_string(f.cameraNear) + "/" + std::to_string(f.cameraFar) + " fov " + std::to_string(f.fovY) + " unity frame " +
                std::to_string(rs.currentFrameNumber));
    }
    const int slot = timingBegin(cmd);
    ffxReturnCode_t r = ffx.dispatch(&c.ctx, &d.header);
    timingEnd(cmd, slot);
    if (r != FFX_API_RETURN_OK)
        failFrame("AMD's dispatch failed (code " + std::to_string(r) + ")", &f);
}


#ifndef _WIN32
int g_dlssFailures = 0;

void failDlss(const std::string& why, const Frame* f = nullptr) {
    if (g_dlssFailures++ < 8)
        log("DLSS frame skipped: " + why + (f ? " (the colour scaled in instead)" : ""));
    if (f)
        fallbackPicture(*f);
}

// one upscale through Lustre's DLSS module: Unity's images in the layouts it wants, the frame's values as NGX takes them (the
// same jitter and motion-vector scale as FSR's: Unity's own DLSS passes URP's values the same way)
void dispatchDlss(const Frame& f) {
    if (!g_dlssReady)
        return;
    std::lock_guard<std::mutex> lock(g_mutex);
    UnityVulkanRecordingState rs{};
    if (!g_vk->CommandRecordingState(&rs, kUnityVulkanGraphicsQueueAccess_DontCare))
        return failDlss("no command buffer");
    for (size_t i = 0; i < g_destroyQueue.size();) {        // contexts URP is done with (FSR's stay for housekeeping)
        g_dlss.release(g_destroyQueue[i], rs.currentFrameNumber, rs.safeFrameNumber);
        if (g_contexts.count(g_destroyQueue[i]))
            i++;
        else
            g_destroyQueue.erase(g_destroyQueue.begin() + long(i));
    }
    if (!f.color || !f.depth || !f.motion || !f.output)
        return failDlss("a texture is missing");
    const VkPipelineStageFlags cs = VK_PIPELINE_STAGE_COMPUTE_SHADER_BIT;
    UnityVulkanImage color{}, depth{}, motion{}, output{};
    if (!g_vk->AccessTexture(f.color, UnityVulkanWholeImage, VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL, cs, VK_ACCESS_SHADER_READ_BIT,
                             kUnityVulkanResourceAccess_PipelineBarrier, &color) ||
        !g_vk->AccessTexture(f.motion, UnityVulkanWholeImage, VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL, cs, VK_ACCESS_SHADER_READ_BIT,
                             kUnityVulkanResourceAccess_PipelineBarrier, &motion) ||
        !g_vk->AccessTexture(f.depth, UnityVulkanWholeImage, VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL, cs, VK_ACCESS_SHADER_READ_BIT,
                             kUnityVulkanResourceAccess_PipelineBarrier, &depth) ||
        !g_vk->AccessTexture(f.output, UnityVulkanWholeImage, VK_IMAGE_LAYOUT_GENERAL, cs, VK_ACCESS_SHADER_READ_BIT | VK_ACCESS_SHADER_WRITE_BIT,
                             kUnityVulkanResourceAccess_PipelineBarrier, &output))
        return failDlss("Unity did not give a texture");
    if (!(output.usage & VK_IMAGE_USAGE_STORAGE_BIT))
        return failDlss("the output is not a storage image", &f);
    if (!g_vk->CommandRecordingState(&rs, kUnityVulkanGraphicsQueueAccess_DontCare))      // (AccessTexture may record)
        return failDlss("no command buffer");
    auto image = [](const UnityVulkanImage& u, VkImageAspectFlags aspect) {
        LustreDlssImage i{};
        i.image = u.image;
        i.format = u.format;
        i.width = u.extent.width;
        i.height = u.extent.height;
        i.aspect = aspect;
        return i;
    };
    LustreDlssFrame d{};
    d.handle = f.handle;
    const uint32_t ff = uint32_t(f.flags);
    d.flags = ((ff & FFX_UPSCALE_ENABLE_HIGH_DYNAMIC_RANGE) ? LUSTRE_DLSS_HDR : 0u) |
              ((ff & FFX_UPSCALE_ENABLE_DISPLAY_RESOLUTION_MOTION_VECTORS) ? 0u : LUSTRE_DLSS_MV_LOW_RES) |
              ((ff & FFX_UPSCALE_ENABLE_MOTION_VECTORS_JITTER_CANCELLATION) ? LUSTRE_DLSS_MV_JITTERED : 0u) |
              ((ff & FFX_UPSCALE_ENABLE_DEPTH_INVERTED) ? LUSTRE_DLSS_DEPTH_INVERTED : 0u) |
              ((ff & FFX_UPSCALE_ENABLE_AUTO_EXPOSURE) ? LUSTRE_DLSS_AUTO_EXPOSURE : 0u);
    d.color = image(color, VK_IMAGE_ASPECT_COLOR_BIT);
    d.depth = image(depth, (depth.aspect & VK_IMAGE_ASPECT_DEPTH_BIT) ? VK_IMAGE_ASPECT_DEPTH_BIT : VK_IMAGE_ASPECT_COLOR_BIT);
    d.motion = image(motion, VK_IMAGE_ASPECT_COLOR_BIT);
    d.output = image(output, VK_IMAGE_ASPECT_COLOR_BIT);
    d.renderW = uint32_t(f.renderW);
    d.renderH = uint32_t(f.renderH);
    d.outW = uint32_t(f.outW);
    d.outH = uint32_t(f.outH);
    d.jitterX = f.jitterX;
    d.jitterY = f.jitterY;
    d.mvScaleX = f.motionScaleX;
    d.mvScaleY = f.motionScaleY;
    d.sharpness = f.sharpness;
    d.deltaMs = f.deltaMs;
    d.reset = f.reset;
    static std::map<int, bool> seen;
    if (g_dlss.evaluate(rs.commandBuffer, &d, rs.currentFrameNumber, rs.safeFrameNumber) != 0)
        return failDlss(g_dlss.problem(), &f);
    if (!seen[f.handle]) {
        seen[f.handle] = true;
        log("context " + std::to_string(f.handle) + ": " + g_dlss.version() + ", " + std::to_string(d.renderW) + "x" + std::to_string(d.renderH) +
            " -> " + std::to_string(d.outW) + "x" + std::to_string(d.outH) + (d.renderW == d.outW ? " (DLAA)" : "") + ", colour format " +
            std::to_string(int(color.format)) + ", depth " + std::to_string(int(depth.format)) + ", flags " + std::to_string(d.flags));
    }
}
#endif

void UNITY_INTERFACE_API OnRenderEvent(int id, void* data) {
#ifndef _WIN32
    if (id == kEventDispatch && data && static_cast<const Frame*>(data)->provider == kProviderDlss) {
        dispatchDlss(*static_cast<const Frame*>(data));
        return;
    }
#endif
    if (id == kEventDispatch && data)
        dispatch(*static_cast<const Frame*>(data));
    else if (id == kEventDestroy) {
        // released here and now (PcFsr4.Housekeep sends these each frame something is to go, then a few with handle 0 to collect):
        // waiting for the next dispatch kept a DLSS feature or FSR context for good once no upscaler of ours ran any more
        std::lock_guard<std::mutex> lock(g_mutex);
        if (int h = int(reinterpret_cast<intptr_t>(data)))
            g_destroyQueue.push_back(h);
        UnityVulkanRecordingState rs{};
        if (g_vk && g_vk->CommandRecordingState(&rs, kUnityVulkanGraphicsQueueAccess_DontCare))
            housekeeping(rs);
    }
}

void UNITY_INTERFACE_API OnGraphicsDeviceEvent(UnityGfxDeviceEventType type) {
    if (type == kUnityGfxDeviceEventInitialize && g_graphics && g_graphics->GetRenderer() == kUnityGfxRendererVulkan) {
        initRuntime();
#ifndef _WIN32
        initDlss();
#endif
    }
#ifndef _WIN32
    if (type == kUnityGfxDeviceEventShutdown && g_dlssReady) {
        std::lock_guard<std::mutex> lock(g_mutex);
        g_dlss.shutdown();      // (the device is idle at shut-down)
        g_dlssReady = false;
        g_dlssProblem = "DLSS: shut down";
    }
#endif
    if (type == kUnityGfxDeviceEventShutdown && g_state == kReady) {
        std::lock_guard<std::mutex> lock(g_mutex);
        for (auto& kv : g_contexts)
            retire(kv.second, 0);
        g_contexts.clear();
        collect(~0ull);         // (the device is idle at shut-down)
        if (g_timingPool) {
            vk.destroyQueryPool(vk.device, g_timingPool, nullptr);
            g_timingPool = VK_NULL_HANDLE;
        }
        g_state = kDeviceMade;
        g_wanted = false;
    }
}

} // namespace

#ifndef _WIN32
void udpr_log(const std::string& s) { log(s); }
#endif

extern "C" void UNITY_INTERFACE_EXPORT UNITY_INTERFACE_API UnityPluginLoad(IUnityInterfaces* unity) {
#ifndef _WIN32
    udpr_hdr_load();
#endif
    g_log = unity->Get<IUnityLog>();
    g_graphics = unity->Get<IUnityGraphics>();
    g_vk = unity->Get<IUnityGraphicsVulkanV2>();
    g_state = kLoadedLate;
    if (!g_vk) {
        log("no IUnityGraphicsVulkanV2");
        return;
    }
    if (!g_vk->AddInterceptInitialization(&InterceptInit, nullptr, 0)) {
        fail("loaded after Vulkan started: FSR 4 needs the plugin preloaded (BuildSettings.preloadedPlugins)");
        return;
    }
    if (g_graphics)
        g_graphics->RegisterDeviceEventCallback(&OnGraphicsDeviceEvent);
}

extern "C" void UNITY_INTERFACE_EXPORT UNITY_INTERFACE_API UnityPluginUnload() {
    if (g_graphics)
        g_graphics->UnregisterDeviceEventCallback(&OnGraphicsDeviceEvent);
}

// ---- for C# (PcFsr4)
// 0 not loaded, 1 loaded too late, 2 Vulkan start seen, 3 device made (FSR 4 not available: udpr_fsr4_problem), 4 ready
extern "C" int UNITY_INTERFACE_EXPORT UNITY_INTERFACE_API udpr_fsr4_state() {
    if (g_state == kDeviceMade && g_wanted && g_vk)
        initRuntime();      // (in case the device event came before the callback was registered)
    return g_state;
}
extern "C" UNITY_INTERFACE_EXPORT const char* UNITY_INTERFACE_API udpr_fsr4_problem() { return g_problem.c_str(); }
extern "C" UNITY_INTERFACE_EXPORT const char* UNITY_INTERFACE_API udpr_fsr4_version() { return g_version.c_str(); }
extern "C" UnityRenderingEventAndData UNITY_INTERFACE_EXPORT UNITY_INTERFACE_API udpr_fsr4_event() { return &OnRenderEvent; }
extern "C" int UNITY_INTERFACE_EXPORT UNITY_INTERFACE_API udpr_fsr4_frame_size() { return int(sizeof(Frame)); }
// the FSR major versions AMD's files offer (bit n: n.x) and why FSR 4 itself is not ("" it is)
extern "C" int UNITY_INTERFACE_EXPORT UNITY_INTERFACE_API udpr_fsr4_providers() { return g_majors; }
extern "C" UNITY_INTERFACE_EXPORT const char* UNITY_INTERFACE_API udpr_fsr4_fsr4_problem() { return g_fsr4Problem.c_str(); }

#ifndef _WIN32
// DLSS through Lustre's DLSS module (Linux; PcFsr4's udpr.dlss): 1 ready, 0 not (udpr_dlss_problem says why)
extern "C" int UNITY_INTERFACE_EXPORT UNITY_INTERFACE_API udpr_dlss_state() {
    initDlss();             // (in case the device event came before the callback was registered; while it runs, this waits for it)
    return g_dlssReady ? 1 : 0;
}
extern "C" UNITY_INTERFACE_EXPORT const char* UNITY_INTERFACE_API udpr_dlss_problem() { return g_dlssProblem.c_str(); }
extern "C" UNITY_INTERFACE_EXPORT const char* UNITY_INTERFACE_API udpr_dlss_version() { return g_dlssReady ? g_dlss.version() : ""; }
#endif

// FSR 4's model: "lite" (FSR 4 Lite) or "" / null (the GPU's own); before the device exists it is applied when AMD's DLLs load
extern "C" void UNITY_INTERFACE_EXPORT UNITY_INTERFACE_API udpr_fsr4_set_model(const char* model) {
    std::string m = model ? model : "";
    {
        std::lock_guard<std::mutex> lock(g_modelMutex);
        if (m == g_model)
            return;
        g_model = m;
    }
    g_modelPending = true;
}
