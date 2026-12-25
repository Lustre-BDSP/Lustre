// Lustre's DLSS module (Linux): NVIDIA's DLSS Super Resolution (DLAA at render scale 1) through NGX's Vulkan API, for
// liblustre_fsr4.so - see lustre_dlss.h. Our code (MIT); built with NVIDIA's DLSS SDK (headers + libnvsdk_ngx.a), whose
// licence keeps the built library out of this repository: build.sh.
#include "lustre_dlss.h"

#include <nvsdk_ngx.h>
#include <nvsdk_ngx_helpers_vk.h>
#include <nvsdk_ngx_vk.h>

#include <algorithm>
#include <cstdio>
#include <cstring>
#include <map>
#include <mutex>
#include <string>
#include <vector>

#ifndef LUSTRE_DLSS_SDK
#define LUSTRE_DLSS_SDK "?"
#endif
#define EXPORT extern "C" __attribute__((visibility("default")))

namespace {

// NGX wants a GUID-like id for an application NVIDIA gave no id to (engine type CUSTOM); this one is Lustre's
const char* const kProjectId = "d59bbf17-88f6-49e2-a44e-729abaf724dd";

std::mutex g_mutex;
std::string g_problem = "DLSS was not started";
std::string g_version;
std::wstring g_featureDir, g_dataDir;
const wchar_t* g_paths[1];
NVSDK_NGX_FeatureCommonInfo g_info{};
std::vector<std::string> g_instanceExt, g_deviceExt;
std::vector<const char*> g_instanceExtPtr, g_deviceExtPtr;

VkDevice g_device = VK_NULL_HANDLE;
PFN_vkCreateImageView g_createView = nullptr;
PFN_vkDestroyImageView g_destroyView = nullptr;
NVSDK_NGX_Parameter* g_params = nullptr;
bool g_ready = false;

struct Context {
    NVSDK_NGX_Handle* feature = nullptr;
    uint32_t outW = 0, outH = 0, flags = 0;
    int mode = -1;                                         // NVSDK_NGX_PerfQuality_Value it was made for
    uint32_t minW = 0, minH = 0, maxW = 0, maxH = 0;       // the render sizes that mode takes
    uint64_t lastFrame = 0;
    uint64_t failedFrame = 0;
};
std::map<int32_t, Context> g_contexts;
struct Retired { NVSDK_NGX_Handle* feature; uint64_t frame; };
std::vector<Retired> g_retired;
struct View { VkImageView view; uint64_t frame; };
std::vector<View> g_views;

std::wstring wide(const char* s) {
    // UTF-8 -> UTF-32 (wchar_t is 32 bits here)
    std::wstring w;
    for (const unsigned char* p = reinterpret_cast<const unsigned char*>(s ? s : ""); *p;) {
        uint32_t c = *p++;
        int more = c >= 0xF0 ? 3 : c >= 0xE0 ? 2 : c >= 0xC0 ? 1 : 0;
        if (more)
            c &= 0x3F >> more;
        for (; more && (*p & 0xC0) == 0x80; more--)
            c = (c << 6) | (*p++ & 0x3F);
        w += wchar_t(c);
    }
    return w;
}

NVSDK_NGX_FeatureDiscoveryInfo discovery() {
    NVSDK_NGX_FeatureDiscoveryInfo d{};
    d.SDKVersion = NVSDK_NGX_Version_API;
    d.FeatureID = NVSDK_NGX_Feature_SuperSampling;
    d.Identifier.IdentifierType = NVSDK_NGX_Application_Identifier_Type_Project_Id;
    d.Identifier.v.ProjectDesc.ProjectId = kProjectId;
    d.Identifier.v.ProjectDesc.EngineType = NVSDK_NGX_ENGINE_TYPE_CUSTOM;
    d.Identifier.v.ProjectDesc.EngineVersion = "1";
    d.ApplicationDataPath = g_dataDir.c_str();
    d.FeatureInfo = &g_info;
    return d;
}

std::string hex(unsigned v) {
    char b[16];
    std::snprintf(b, sizeof(b), "0x%08X", v);
    return b;
}

void problem(const std::string& why) {
    g_problem = why;
}

// the GPU is past these frames: their views and released features go
void collect(uint64_t safeFrame) {
    for (size_t i = 0; i < g_views.size();) {
        if (g_views[i].frame <= safeFrame) {
            g_destroyView(g_device, g_views[i].view, nullptr);
            g_views[i] = g_views.back();
            g_views.pop_back();
        } else
            i++;
    }
    for (size_t i = 0; i < g_retired.size();) {
        if (g_retired[i].frame <= safeFrame) {
            NVSDK_NGX_VULKAN_ReleaseFeature(g_retired[i].feature);
            g_retired[i] = g_retired.back();
            g_retired.pop_back();
        } else
            i++;
    }
}

void retire(Context& c) {
    if (c.feature)
        g_retired.push_back({c.feature, c.lastFrame});
    c.feature = nullptr;
}

bool view(const LustreDlssImage& img, uint64_t frame, NVSDK_NGX_Resource_VK& out, bool readWrite) {
    VkImageViewCreateInfo ci{};
    ci.sType = VK_STRUCTURE_TYPE_IMAGE_VIEW_CREATE_INFO;
    ci.image = img.image;
    ci.viewType = VK_IMAGE_VIEW_TYPE_2D;
    ci.format = img.format;
    ci.subresourceRange = {img.aspect ? img.aspect : VkImageAspectFlags(VK_IMAGE_ASPECT_COLOR_BIT), 0, 1, 0, 1};
    VkImageView v = VK_NULL_HANDLE;
    if (g_createView(g_device, &ci, nullptr, &v) != VK_SUCCESS)
        return false;
    g_views.push_back({v, frame});
    out = NVSDK_NGX_Create_ImageView_Resource_VK(v, img.image, ci.subresourceRange, img.format, img.width, img.height, readWrite);
    return true;
}

// render size against output: DLAA at 1:1, else the quality mode nearest the ratio
NVSDK_NGX_PerfQuality_Value quality(uint32_t renderW, uint32_t outW) {
    float r = renderW ? float(outW) / float(renderW) : 1.f;
    if (r <= 1.01f)
        return NVSDK_NGX_PerfQuality_Value_DLAA;
    if (r <= 1.6f)
        return NVSDK_NGX_PerfQuality_Value_MaxQuality;
    if (r <= 1.85f)
        return NVSDK_NGX_PerfQuality_Value_Balanced;
    if (r <= 2.5f)
        return NVSDK_NGX_PerfQuality_Value_MaxPerf;
    return NVSDK_NGX_PerfQuality_Value_UltraPerformance;
}

const char* modeName(int m) {
    switch (m) {
    case NVSDK_NGX_PerfQuality_Value_DLAA: return "DLAA";
    case NVSDK_NGX_PerfQuality_Value_MaxQuality: return "Quality";
    case NVSDK_NGX_PerfQuality_Value_Balanced: return "Balanced";
    case NVSDK_NGX_PerfQuality_Value_MaxPerf: return "Performance";
    case NVSDK_NGX_PerfQuality_Value_UltraPerformance: return "Ultra Performance";
    default: return "?";
    }
}

// A mode's render sizes for an output size, from NGX (its optimal-settings callback; DLSS guide 3.2.2): the feature is made at
// `opt`, and evaluates any render size in [min,max] (a mode without a range - Ultra Performance, older DLSS - takes `opt` only).
struct Sizes { uint32_t optW = 0, optH = 0, minW = 0, minH = 0, maxW = 0, maxH = 0; };
bool sizes(uint32_t outW, uint32_t outH, NVSDK_NGX_PerfQuality_Value mode, Sizes& s) {
    void* callback = nullptr;
    NVSDK_NGX_Parameter_GetVoidPointer(g_params, NVSDK_NGX_Parameter_DLSSOptimalSettingsCallback, &callback);
    if (!callback)
        return false;
    NVSDK_NGX_Parameter_SetUI(g_params, NVSDK_NGX_Parameter_Width, outW);
    NVSDK_NGX_Parameter_SetUI(g_params, NVSDK_NGX_Parameter_Height, outH);
    NVSDK_NGX_Parameter_SetI(g_params, NVSDK_NGX_Parameter_PerfQualityValue, mode);
    NVSDK_NGX_Parameter_SetI(g_params, NVSDK_NGX_Parameter_RTXValue, 0);
    if (NVSDK_NGX_FAILED(reinterpret_cast<PFN_NVSDK_NGX_DLSS_GetOptimalSettingsCallback>(callback)(g_params)))
        return false;
    NVSDK_NGX_Parameter_GetUI(g_params, NVSDK_NGX_Parameter_OutWidth, &s.optW);
    NVSDK_NGX_Parameter_GetUI(g_params, NVSDK_NGX_Parameter_OutHeight, &s.optH);
    s.minW = s.maxW = s.optW;
    s.minH = s.maxH = s.optH;
    NVSDK_NGX_Parameter_GetUI(g_params, NVSDK_NGX_Parameter_DLSS_Get_Dynamic_Max_Render_Width, &s.maxW);
    NVSDK_NGX_Parameter_GetUI(g_params, NVSDK_NGX_Parameter_DLSS_Get_Dynamic_Max_Render_Height, &s.maxH);
    NVSDK_NGX_Parameter_GetUI(g_params, NVSDK_NGX_Parameter_DLSS_Get_Dynamic_Min_Render_Width, &s.minW);
    NVSDK_NGX_Parameter_GetUI(g_params, NVSDK_NGX_Parameter_DLSS_Get_Dynamic_Min_Render_Height, &s.minH);
    return s.optW && s.optH;
}

// the mode for a render size: the one nearest its ratio when its range holds the size, else any other whose range does (DLSS's
// ranges and Lustre's quality modes need not meet: Ultra Quality's 77 %, a 1/3 that rounds differently). False: none does
bool pick(uint32_t renderW, uint32_t renderH, uint32_t outW, uint32_t outH, NVSDK_NGX_PerfQuality_Value& mode, Sizes& s) {
    const NVSDK_NGX_PerfQuality_Value first = quality(renderW, outW);
    const NVSDK_NGX_PerfQuality_Value all[] = {first, NVSDK_NGX_PerfQuality_Value_DLAA, NVSDK_NGX_PerfQuality_Value_MaxQuality,
                                               NVSDK_NGX_PerfQuality_Value_Balanced, NVSDK_NGX_PerfQuality_Value_MaxPerf,
                                               NVSDK_NGX_PerfQuality_Value_UltraPerformance};
    for (NVSDK_NGX_PerfQuality_Value m : all)
        if (sizes(outW, outH, m, s) && renderW >= s.minW && renderW <= s.maxW && renderH >= s.minH && renderH <= s.maxH) {
            mode = m;
            return true;
        }
    return false;
}

int createFlags(uint32_t f) {
    int n = 0;
    if (f & LUSTRE_DLSS_HDR)
        n |= NVSDK_NGX_DLSS_Feature_Flags_IsHDR;
    if (f & LUSTRE_DLSS_MV_LOW_RES)
        n |= NVSDK_NGX_DLSS_Feature_Flags_MVLowRes;
    if (f & LUSTRE_DLSS_MV_JITTERED)
        n |= NVSDK_NGX_DLSS_Feature_Flags_MVJittered;
    if (f & LUSTRE_DLSS_DEPTH_INVERTED)
        n |= NVSDK_NGX_DLSS_Feature_Flags_DepthInverted;
    if (f & LUSTRE_DLSS_AUTO_EXPOSURE)
        n |= NVSDK_NGX_DLSS_Feature_Flags_AutoExposure;
    return n;
}

} // namespace

EXPORT int lustre_dlss_abi(void) { return LUSTRE_DLSS_ABI; }

EXPORT void lustre_dlss_setup(const char* feature_dir, const char* data_dir) {
    std::lock_guard<std::mutex> lock(g_mutex);
    g_featureDir = wide(feature_dir);
    g_dataDir = wide(data_dir);
    g_paths[0] = g_featureDir.c_str();
    g_info = {};
    g_info.PathListInfo.Path = g_paths;
    g_info.PathListInfo.Length = 1;
}

EXPORT int lustre_dlss_instance_extensions(uint32_t* count, const char* const** names) {
    std::lock_guard<std::mutex> lock(g_mutex);
    NVSDK_NGX_FeatureDiscoveryInfo d = discovery();
    uint32_t n = 0;
    VkExtensionProperties* props = nullptr;
    NVSDK_NGX_Result r = NVSDK_NGX_VULKAN_GetFeatureInstanceExtensionRequirements(&d, &n, &props);
    if (NVSDK_NGX_FAILED(r)) {
        problem("NGX did not name its Vulkan instance extensions (" + hex(r) + ")");
        return 1;
    }
    g_instanceExt.clear();
    for (uint32_t i = 0; i < n && props; i++)
        g_instanceExt.push_back(props[i].extensionName);
    g_instanceExtPtr.clear();
    for (const std::string& e : g_instanceExt)
        g_instanceExtPtr.push_back(e.c_str());
    *count = uint32_t(g_instanceExtPtr.size());
    *names = g_instanceExtPtr.data();
    return 0;
}

EXPORT int lustre_dlss_device_extensions(VkInstance instance, VkPhysicalDevice gpu, uint32_t* count, const char* const** names) {
    std::lock_guard<std::mutex> lock(g_mutex);
    NVSDK_NGX_FeatureDiscoveryInfo d = discovery();
    NVSDK_NGX_FeatureRequirement req{};
    NVSDK_NGX_Result r = NVSDK_NGX_VULKAN_GetFeatureRequirements(instance, gpu, &d, &req);
    if (NVSDK_NGX_FAILED(r)) {
        problem("DLSS does not run on this GPU or driver (NGX " + hex(r) + ")");
        return 1;
    }
    if (req.FeatureSupported != NVSDK_NGX_FeatureSupportResult_Supported) {
        std::string why;
        if (req.FeatureSupported & NVSDK_NGX_FeatureSupportResult_DriverVersionUnsupported)
            why += ", the driver is too old";
        if (req.FeatureSupported & NVSDK_NGX_FeatureSupportResult_AdapterUnsupported)
            why += ", the GPU is not an RTX GPU";
        if (req.FeatureSupported & NVSDK_NGX_FeatureSupportResult_OSVersionBelowMinimumSupported)
            why += ", the system is too old";
        problem("DLSS does not run here" + (why.empty() ? " (NGX " + hex(unsigned(req.FeatureSupported)) + ")" : why.substr(1)));
        return 1;
    }
    uint32_t n = 0;
    VkExtensionProperties* props = nullptr;
    r = NVSDK_NGX_VULKAN_GetFeatureDeviceExtensionRequirements(instance, gpu, &d, &n, &props);
    if (NVSDK_NGX_FAILED(r)) {
        problem("NGX did not name its Vulkan device extensions (" + hex(r) + ")");
        return 1;
    }
    g_deviceExt.clear();
    for (uint32_t i = 0; i < n && props; i++)
        g_deviceExt.push_back(props[i].extensionName);
    g_deviceExtPtr.clear();
    for (const std::string& e : g_deviceExt)
        g_deviceExtPtr.push_back(e.c_str());
    *count = uint32_t(g_deviceExtPtr.size());
    *names = g_deviceExtPtr.data();
    return 0;
}

EXPORT int lustre_dlss_init(VkInstance instance, VkPhysicalDevice gpu, VkDevice device, PFN_vkGetInstanceProcAddr gipa,
                            PFN_vkGetDeviceProcAddr gdpa) {
    std::lock_guard<std::mutex> lock(g_mutex);
    if (g_ready)
        return 0;
    g_createView = reinterpret_cast<PFN_vkCreateImageView>(gdpa(device, "vkCreateImageView"));
    g_destroyView = reinterpret_cast<PFN_vkDestroyImageView>(gdpa(device, "vkDestroyImageView"));
    if (!g_createView || !g_destroyView) {
        problem("the device gave no vkCreateImageView");
        return 1;
    }
    NVSDK_NGX_Result r = NVSDK_NGX_VULKAN_Init_with_ProjectID(kProjectId, NVSDK_NGX_ENGINE_TYPE_CUSTOM, "1", g_dataDir.c_str(), instance,
                                                              gpu, device, gipa, gdpa, &g_info, NVSDK_NGX_Version_API);
    if (NVSDK_NGX_FAILED(r)) {
        problem("NGX did not start (" + hex(r) + (r == NVSDK_NGX_Result_FAIL_FeatureNotSupported ? ": not supported on this system)" : ")"));
        return 1;
    }
    g_device = device;
    r = NVSDK_NGX_VULKAN_GetCapabilityParameters(&g_params);
    if (NVSDK_NGX_FAILED(r) || !g_params) {
        problem("NGX gave no capability parameters (" + hex(r) + ")");
        NVSDK_NGX_VULKAN_Shutdown1(device);
        g_device = VK_NULL_HANDLE;
        return 1;
    }
    int available = 0, needsDriver = 0;
    unsigned minMajor = 0, minMinor = 0;
    NVSDK_NGX_Parameter_GetI(g_params, NVSDK_NGX_Parameter_SuperSampling_NeedsUpdatedDriver, &needsDriver);
    NVSDK_NGX_Parameter_GetUI(g_params, NVSDK_NGX_Parameter_SuperSampling_MinDriverVersionMajor, &minMajor);
    NVSDK_NGX_Parameter_GetUI(g_params, NVSDK_NGX_Parameter_SuperSampling_MinDriverVersionMinor, &minMinor);
    r = NVSDK_NGX_Parameter_GetI(g_params, NVSDK_NGX_Parameter_SuperSampling_Available, &available);
    if (needsDriver || NVSDK_NGX_FAILED(r) || !available) {
        int init = 0;
        NVSDK_NGX_Parameter_GetI(g_params, NVSDK_NGX_Parameter_SuperSampling_FeatureInitResult, &init);
        if (needsDriver)
            problem("DLSS needs NVIDIA driver " + std::to_string(minMajor) + "." + std::to_string(minMinor) + " or later");
        else
            problem("DLSS Super Resolution is not available (NGX " + hex(unsigned(init)) + " - is libnvidia-ngx-dlss.so beside the module?)");
        NVSDK_NGX_VULKAN_DestroyParameters(g_params);
        g_params = nullptr;
        NVSDK_NGX_VULKAN_Shutdown1(device);
        g_device = VK_NULL_HANDLE;
        return 1;
    }
    g_version = "DLSS (NGX SDK " LUSTRE_DLSS_SDK ")";
    g_problem.clear();
    g_ready = true;
    return 0;
}

EXPORT const char* lustre_dlss_problem(void) { return g_problem.c_str(); }
EXPORT const char* lustre_dlss_version(void) { return g_version.c_str(); }

EXPORT int lustre_dlss_evaluate(VkCommandBuffer cmd, const LustreDlssFrame* f, uint64_t frame, uint64_t safeFrame) {
    std::lock_guard<std::mutex> lock(g_mutex);
    if (!g_ready) {
        return 1;
    }
    collect(safeFrame);
    Context& c = g_contexts[f->handle];
    // made again when the output or the flags change, or the render size leaves the range of the mode it was made for
    if (c.feature && (c.outW != f->outW || c.outH != f->outH || c.flags != f->flags || f->renderW < c.minW || f->renderW > c.maxW ||
                      f->renderH < c.minH || f->renderH > c.maxH))
        retire(c);
    if (!c.feature) {
        if (c.failedFrame && frame < c.failedFrame + 120)
            return 1;
        NVSDK_NGX_PerfQuality_Value mode = quality(f->renderW, f->outW);
        Sizes z;
        if (!pick(f->renderW, f->renderH, f->outW, f->outH, mode, z)) {
            // (no range from NGX, or none holds the size: made at the render size itself, which NGX may refuse - said once)
            z = {};
            z.optW = z.minW = z.maxW = f->renderW;
            z.optH = z.minH = z.maxH = f->renderH;
            if (!c.failedFrame)
                problem("context " + std::to_string(f->handle) + ": " + std::to_string(f->renderW) + "x" + std::to_string(f->renderH)
                        + " -> " + std::to_string(f->outW) + "x" + std::to_string(f->outH) + " is in no DLSS mode's range; "
                        + modeName(mode) + " tried at that size");
        }
        NVSDK_NGX_DLSS_Create_Params p{};
        p.Feature.InWidth = z.optW;
        p.Feature.InHeight = z.optH;
        p.Feature.InTargetWidth = f->outW;
        p.Feature.InTargetHeight = f->outH;
        p.Feature.InPerfQualityValue = mode;
        p.InFeatureCreateFlags = createFlags(f->flags);
        NVSDK_NGX_Result r = NGX_VULKAN_CREATE_DLSS_EXT1(g_device, cmd, 1, 1, &c.feature, g_params, &p);
        if (NVSDK_NGX_FAILED(r) || !c.feature) {
            c.feature = nullptr;
            c.failedFrame = frame ? frame : 1;
            problem("context " + std::to_string(f->handle) + ": DLSS feature not made (" + hex(r) + ")");
            return 1;
        }
        c.failedFrame = 0;
        c.mode = mode;
        c.minW = z.minW;
        c.minH = z.minH;
        c.maxW = z.maxW;
        c.maxH = z.maxH;
        c.outW = f->outW;
        c.outH = f->outH;
        c.flags = f->flags;
    }
    c.lastFrame = frame;
    NVSDK_NGX_Resource_VK color{}, depth{}, motion{}, output{};
    if (!view(f->color, frame, color, false) || !view(f->depth, frame, depth, false) || !view(f->motion, frame, motion, false) ||
        !view(f->output, frame, output, true)) {
        problem("an image view was not made");
        return 1;
    }
    NVSDK_NGX_VK_DLSS_Eval_Params e{};
    e.Feature.pInColor = &color;
    e.Feature.pInOutput = &output;
    e.Feature.InSharpness = f->sharpness;
    e.pInDepth = &depth;
    e.pInMotionVectors = &motion;
    e.InJitterOffsetX = f->jitterX;
    e.InJitterOffsetY = f->jitterY;
    e.InRenderSubrectDimensions = {f->renderW, f->renderH};
    e.InReset = f->reset;
    e.InMVScaleX = f->mvScaleX;
    e.InMVScaleY = f->mvScaleY;
    e.InPreExposure = 1.f;
    e.InExposureScale = 1.f;
    e.InFrameTimeDeltaInMsec = f->deltaMs;
    NVSDK_NGX_Result r = NGX_VULKAN_EVALUATE_DLSS_EXT(cmd, c.feature, g_params, &e);
    if (NVSDK_NGX_FAILED(r)) {
        problem("DLSS evaluate failed (" + hex(r) + ")");
        return 1;
    }
    return 0;
}

EXPORT void lustre_dlss_release(int32_t handle, uint64_t frame, uint64_t safeFrame) {
    std::lock_guard<std::mutex> lock(g_mutex);
    if (!g_ready)
        return;
    auto it = g_contexts.find(handle);
    if (it != g_contexts.end()) {
        it->second.lastFrame = std::max(it->second.lastFrame, frame);
        retire(it->second);
        g_contexts.erase(it);
    }
    collect(safeFrame);
}

EXPORT void lustre_dlss_shutdown(void) {
    std::lock_guard<std::mutex> lock(g_mutex);
    if (!g_ready)
        return;
    for (auto& kv : g_contexts)
        retire(kv.second);
    g_contexts.clear();
    collect(~0ull);
    if (g_params)
        NVSDK_NGX_VULKAN_DestroyParameters(g_params);
    g_params = nullptr;
    NVSDK_NGX_VULKAN_Shutdown1(g_device);
    g_device = VK_NULL_HANDLE;
    g_ready = false;
    g_problem = "DLSS was shut down";
}
