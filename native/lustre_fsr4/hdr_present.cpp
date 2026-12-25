// Lustre: HDR10 output for Unity's Linux player - part of liblustre_fsr4.so (the plugin that already hooks Unity's Vulkan start).
// NOT shipped code of the original game: part of the PC port (C# side: PcPlatform.PcHdrLinux, the Options row PcHdr).
//
// Unity 6.7's Linux player never makes an HDR swapchain: both of its swapchain set-ups pass hdr = 0 (UnityPlayer.so
// 6000.7.0b9, InitializeOrResetSwapChain), so SystemInfo.hdrDisplaySupportFlags stays None whatever the display offers. This
// does it below Unity: when the surface offers HDR10 (A2B10G10R10 + HDR10_ST2084 - e.g. gamescope --hdr-enabled, whose WSI
// layer offers it to clients when DXVK_HDR=1, which this sets at load) and the setting is on, Unity's swapchain is made HDR10,
// Unity is handed images of the format it asked for ("shadows") to draw into, and at present a compute pass writes each
// shadow into the real image (hdr_encode.comp: sRGB -> linear x paper white -> Rec.2020 -> PQ) with HDR10 metadata.
// A change of the setting answers Unity's next acquire with VK_ERROR_OUT_OF_DATE_KHR: Unity makes its swapchain again (as on
// a resize), now in the wanted mode. Otherwise every call goes straight through.
#include "hdr_present.h"
#include "environment.h"

#include <algorithm>
#include <atomic>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <map>
#include <mutex>
#include <string>
#include <vector>

namespace {

const uint32_t kSpirv[] = {
#include "hdr_encode.spv.h"
};

std::atomic<bool> g_wanted{false};
std::atomic<float> g_paperWhite{203.f};      // nits: BT.2408's graphics white
std::atomic<float> g_peak{203.f};            // nits SDR white is lifted to (highlights; <= paper white: none)
std::atomic<float> g_knee{0.5f};             // linear luminance where the lift starts
std::atomic<float> g_neutral{0.15f};         // saturation below which nothing is lifted (menus are neutral white / grey)
std::atomic<bool> g_metadataDirty{false};
std::atomic<int> g_available{-1};             // -1 unknown, 0 / 1: the last surface offered HDR10
std::atomic<bool> g_active{false};
std::mutex g_mutex;

// LUSTRE_HDR_DUMP=<file prefix>: at present number LUSTRE_HDR_DUMP_FRAME (default 600; -N: every N), Unity's picture and the encoded HDR10
// image are copied out (<prefix>.rgba8 / <prefix>.a2b10g10r10: width, height (uint32), then the pixels) - to check the encode
int g_presents = 0;

// LUSTRE_HDR_TRACE=1: the hooks' first calls on stderr (flushed at once - a hang keeps them)
int g_trace = -1;
void trace(const std::string& s) {
    if (g_trace < 0)
        g_trace = lustre::environment("LUSTRE_HDR_TRACE", "UDPR_HDR_TRACE") ? 200 : 0;
    if (g_trace <= 0)
        return;
    g_trace--;
    std::fprintf(stderr, "[lustre_hdr] %s\n", s.c_str());
    std::fflush(stderr);
}

PFN_vkGetInstanceProcAddr g_gipa = nullptr;
VkInstance g_instance = VK_NULL_HANDLE;
PFN_vkGetDeviceProcAddr g_nextGdpa = nullptr;

struct Device {
    VkPhysicalDevice gpu = VK_NULL_HANDLE;
    VkDevice dev = VK_NULL_HANDLE;
    uint32_t family = 0;
    PFN_vkCreateSwapchainKHR createSwapchain = nullptr;
    PFN_vkDestroySwapchainKHR destroySwapchain = nullptr;
    PFN_vkGetSwapchainImagesKHR getSwapchainImages = nullptr;
    PFN_vkAcquireNextImageKHR acquire = nullptr;
    PFN_vkAcquireNextImage2KHR acquire2 = nullptr;
    PFN_vkQueuePresentKHR present = nullptr;
    PFN_vkSetHdrMetadataEXT setHdrMetadata = nullptr;
    PFN_vkGetDeviceProcAddr gdpa = nullptr;
    // the encode pass (made once)
    VkDescriptorSetLayout dsl = VK_NULL_HANDLE;
    VkPipelineLayout layout = VK_NULL_HANDLE;
    VkPipeline pipeline = VK_NULL_HANDLE;
    VkCommandPool pool = VK_NULL_HANDLE;
    bool passFailed = false;
};
Device g_dev;

// the loader's instance-level entry points for the same functions (Unity may look them up before any device exists)
struct InstanceNext {
    PFN_vkCreateSwapchainKHR createSwapchain = nullptr;
    PFN_vkDestroySwapchainKHR destroySwapchain = nullptr;
    PFN_vkGetSwapchainImagesKHR getSwapchainImages = nullptr;
    PFN_vkAcquireNextImageKHR acquire = nullptr;
    PFN_vkAcquireNextImage2KHR acquire2 = nullptr;
    PFN_vkQueuePresentKHR present = nullptr;
};
InstanceNext g_inext;
bool g_loggedPath = false;

struct Swap {
    bool hdr = false;
    VkExtent2D extent{};
    std::vector<VkImage> real, shadow;
    std::vector<VkDeviceMemory> memory;
    std::vector<VkImageView> srcView, dstView;
    VkDescriptorPool descPool = VK_NULL_HANDLE;
    std::vector<VkDescriptorSet> sets;
    std::vector<VkCommandBuffer> cmds;
    std::vector<VkFence> fences;       // made signalled: waiting on one never used returns at once (a swapchain destroyed after
                                       // one frame waited forever on the others before)
    std::vector<VkSemaphore> done;
};
std::map<VkSwapchainKHR, Swap> g_swaps;

template <class T> T dfn(const char* name) { return reinterpret_cast<T>(g_dev.gdpa(g_dev.dev, name)); }
template <class T> T ifn(const char* name) { return reinterpret_cast<T>(g_gipa(g_instance, name)); }

bool surfaceOffersHdr10(VkSurfaceKHR surface, bool* storage) {
    auto formats = ifn<PFN_vkGetPhysicalDeviceSurfaceFormatsKHR>("vkGetPhysicalDeviceSurfaceFormatsKHR");
    auto caps = ifn<PFN_vkGetPhysicalDeviceSurfaceCapabilitiesKHR>("vkGetPhysicalDeviceSurfaceCapabilitiesKHR");
    if (!formats || !caps)
        return false;
    uint32_t n = 0;
    if (formats(g_dev.gpu, surface, &n, nullptr) != VK_SUCCESS || !n)
        return false;
    std::vector<VkSurfaceFormatKHR> list(n);
    formats(g_dev.gpu, surface, &n, list.data());
    bool found = false;
    for (auto& f : list)
        if (f.format == VK_FORMAT_A2B10G10R10_UNORM_PACK32 && f.colorSpace == VK_COLOR_SPACE_HDR10_ST2084_EXT)
            found = true;
    VkSurfaceCapabilitiesKHR c{};
    *storage = caps(g_dev.gpu, surface, &c) == VK_SUCCESS && (c.supportedUsageFlags & VK_IMAGE_USAGE_STORAGE_BIT);
    return found;
}

bool makePass() {
    if (g_dev.pipeline || g_dev.passFailed)
        return g_dev.pipeline != VK_NULL_HANDLE;
    VkDevice d = g_dev.dev;
    VkDescriptorSetLayoutBinding b[2]{};
    for (int i = 0; i < 2; i++) {
        b[i].binding = i;
        b[i].descriptorType = VK_DESCRIPTOR_TYPE_STORAGE_IMAGE;
        b[i].descriptorCount = 1;
        b[i].stageFlags = VK_SHADER_STAGE_COMPUTE_BIT;
    }
    VkDescriptorSetLayoutCreateInfo dl{VK_STRUCTURE_TYPE_DESCRIPTOR_SET_LAYOUT_CREATE_INFO};
    dl.bindingCount = 2;
    dl.pBindings = b;
    VkPushConstantRange pc{VK_SHADER_STAGE_COMPUTE_BIT, 0, 4 * sizeof(float)};
    VkPipelineLayoutCreateInfo pl{VK_STRUCTURE_TYPE_PIPELINE_LAYOUT_CREATE_INFO};
    pl.setLayoutCount = 1;
    pl.pushConstantRangeCount = 1;
    pl.pPushConstantRanges = &pc;
    VkShaderModuleCreateInfo sm{VK_STRUCTURE_TYPE_SHADER_MODULE_CREATE_INFO};
    sm.codeSize = sizeof(kSpirv);
    sm.pCode = kSpirv;
    VkShaderModule module = VK_NULL_HANDLE;
    VkCommandPoolCreateInfo cp{VK_STRUCTURE_TYPE_COMMAND_POOL_CREATE_INFO};
    cp.flags = VK_COMMAND_POOL_CREATE_RESET_COMMAND_BUFFER_BIT;
    cp.queueFamilyIndex = g_dev.family;
    bool ok = dfn<PFN_vkCreateDescriptorSetLayout>("vkCreateDescriptorSetLayout")(d, &dl, nullptr, &g_dev.dsl) == VK_SUCCESS;
    pl.pSetLayouts = &g_dev.dsl;
    ok = ok && dfn<PFN_vkCreatePipelineLayout>("vkCreatePipelineLayout")(d, &pl, nullptr, &g_dev.layout) == VK_SUCCESS;
    ok = ok && dfn<PFN_vkCreateShaderModule>("vkCreateShaderModule")(d, &sm, nullptr, &module) == VK_SUCCESS;
    if (ok) {
        VkComputePipelineCreateInfo ci{VK_STRUCTURE_TYPE_COMPUTE_PIPELINE_CREATE_INFO};
        ci.stage.sType = VK_STRUCTURE_TYPE_PIPELINE_SHADER_STAGE_CREATE_INFO;
        ci.stage.stage = VK_SHADER_STAGE_COMPUTE_BIT;
        ci.stage.module = module;
        ci.stage.pName = "main";
        ci.layout = g_dev.layout;
        ok = dfn<PFN_vkCreateComputePipelines>("vkCreateComputePipelines")(d, VK_NULL_HANDLE, 1, &ci, nullptr, &g_dev.pipeline) == VK_SUCCESS;
        dfn<PFN_vkDestroyShaderModule>("vkDestroyShaderModule")(d, module, nullptr);
    }
    ok = ok && dfn<PFN_vkCreateCommandPool>("vkCreateCommandPool")(d, &cp, nullptr, &g_dev.pool) == VK_SUCCESS;
    if (!ok) {
        g_dev.passFailed = true;
        udpr_log("HDR: the encode pass could not be made - HDR left off");
    }
    return ok;
}

uint32_t memoryType(uint32_t bits, VkMemoryPropertyFlags want) {
    VkPhysicalDeviceMemoryProperties mp;
    ifn<PFN_vkGetPhysicalDeviceMemoryProperties>("vkGetPhysicalDeviceMemoryProperties")(g_dev.gpu, &mp);
    for (uint32_t i = 0; i < mp.memoryTypeCount; i++)
        if ((bits & (1u << i)) && (mp.memoryTypes[i].propertyFlags & want) == want)
            return i;
    return UINT32_MAX;
}

void freeSwap(Swap& s) {
    VkDevice d = g_dev.dev;
    if (!s.fences.empty())
        dfn<PFN_vkWaitForFences>("vkWaitForFences")(d, uint32_t(s.fences.size()), s.fences.data(), VK_TRUE, UINT64_MAX);
    auto destroyView = dfn<PFN_vkDestroyImageView>("vkDestroyImageView");
    for (auto v : s.srcView) destroyView(d, v, nullptr);
    for (auto v : s.dstView) destroyView(d, v, nullptr);
    for (auto i : s.shadow) dfn<PFN_vkDestroyImage>("vkDestroyImage")(d, i, nullptr);
    for (auto m : s.memory) dfn<PFN_vkFreeMemory>("vkFreeMemory")(d, m, nullptr);
    for (auto f : s.fences) dfn<PFN_vkDestroyFence>("vkDestroyFence")(d, f, nullptr);
    for (auto x : s.done) dfn<PFN_vkDestroySemaphore>("vkDestroySemaphore")(d, x, nullptr);
    if (!s.cmds.empty())
        dfn<PFN_vkFreeCommandBuffers>("vkFreeCommandBuffers")(d, g_dev.pool, uint32_t(s.cmds.size()), s.cmds.data());
    if (s.descPool)
        dfn<PFN_vkDestroyDescriptorPool>("vkDestroyDescriptorPool")(d, s.descPool, nullptr);
    s = Swap{};
}

// shadows, views, descriptor sets, command buffers and sync for an HDR swapchain; false = leave it (made SDR again by the caller)
bool setUpShadows(VkSwapchainKHR sc, const VkSwapchainCreateInfoKHR* unity, Swap& s) {
    VkDevice d = g_dev.dev;
    uint32_t n = 0;
    g_dev.getSwapchainImages(d, sc, &n, nullptr);
    s.real.resize(n);
    g_dev.getSwapchainImages(d, sc, &n, s.real.data());
    s.extent = unity->imageExtent;
    VkImageCreateInfo ii{VK_STRUCTURE_TYPE_IMAGE_CREATE_INFO};
    ii.imageType = VK_IMAGE_TYPE_2D;
    ii.format = unity->imageFormat;
    ii.extent = {s.extent.width, s.extent.height, 1};
    ii.mipLevels = 1;
    ii.arrayLayers = unity->imageArrayLayers;
    ii.samples = VK_SAMPLE_COUNT_1_BIT;
    ii.tiling = VK_IMAGE_TILING_OPTIMAL;
    ii.usage = unity->imageUsage | VK_IMAGE_USAGE_STORAGE_BIT;
    ii.sharingMode = VK_SHARING_MODE_EXCLUSIVE;
    ii.initialLayout = VK_IMAGE_LAYOUT_UNDEFINED;
    auto createImage = dfn<PFN_vkCreateImage>("vkCreateImage");
    auto reqs = dfn<PFN_vkGetImageMemoryRequirements>("vkGetImageMemoryRequirements");
    auto alloc = dfn<PFN_vkAllocateMemory>("vkAllocateMemory");
    auto bind = dfn<PFN_vkBindImageMemory>("vkBindImageMemory");
    auto createView = dfn<PFN_vkCreateImageView>("vkCreateImageView");
    for (uint32_t i = 0; i < n; i++) {
        VkImage img = VK_NULL_HANDLE;
        if (createImage(d, &ii, nullptr, &img) != VK_SUCCESS)
            return false;
        s.shadow.push_back(img);
        VkMemoryRequirements mr;
        reqs(d, img, &mr);
        VkMemoryAllocateInfo ai{VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_INFO};
        ai.allocationSize = mr.size;
        ai.memoryTypeIndex = memoryType(mr.memoryTypeBits, VK_MEMORY_PROPERTY_DEVICE_LOCAL_BIT);
        VkDeviceMemory mem = VK_NULL_HANDLE;
        if (ai.memoryTypeIndex == UINT32_MAX || alloc(d, &ai, nullptr, &mem) != VK_SUCCESS)
            return false;
        s.memory.push_back(mem);
        if (bind(d, img, mem, 0) != VK_SUCCESS)
            return false;
        VkImageViewCreateInfo vi{VK_STRUCTURE_TYPE_IMAGE_VIEW_CREATE_INFO};
        vi.viewType = VK_IMAGE_VIEW_TYPE_2D;
        vi.subresourceRange = {VK_IMAGE_ASPECT_COLOR_BIT, 0, 1, 0, 1};
        vi.image = img;
        vi.format = unity->imageFormat;
        VkImageView src = VK_NULL_HANDLE, dst = VK_NULL_HANDLE;
        if (createView(d, &vi, nullptr, &src) != VK_SUCCESS)
            return false;
        s.srcView.push_back(src);
        vi.image = s.real[i];
        vi.format = VK_FORMAT_A2B10G10R10_UNORM_PACK32;
        if (createView(d, &vi, nullptr, &dst) != VK_SUCCESS)
            return false;
        s.dstView.push_back(dst);
    }
    VkDescriptorPoolSize ps{VK_DESCRIPTOR_TYPE_STORAGE_IMAGE, 2 * n};
    VkDescriptorPoolCreateInfo dp{VK_STRUCTURE_TYPE_DESCRIPTOR_POOL_CREATE_INFO};
    dp.maxSets = n;
    dp.poolSizeCount = 1;
    dp.pPoolSizes = &ps;
    if (dfn<PFN_vkCreateDescriptorPool>("vkCreateDescriptorPool")(d, &dp, nullptr, &s.descPool) != VK_SUCCESS)
        return false;
    std::vector<VkDescriptorSetLayout> layouts(n, g_dev.dsl);
    VkDescriptorSetAllocateInfo da{VK_STRUCTURE_TYPE_DESCRIPTOR_SET_ALLOCATE_INFO};
    da.descriptorPool = s.descPool;
    da.descriptorSetCount = n;
    da.pSetLayouts = layouts.data();
    s.sets.resize(n);
    if (dfn<PFN_vkAllocateDescriptorSets>("vkAllocateDescriptorSets")(d, &da, s.sets.data()) != VK_SUCCESS)
        return false;
    for (uint32_t i = 0; i < n; i++) {
        VkDescriptorImageInfo im[2] = {{VK_NULL_HANDLE, s.srcView[i], VK_IMAGE_LAYOUT_GENERAL},
                                       {VK_NULL_HANDLE, s.dstView[i], VK_IMAGE_LAYOUT_GENERAL}};
        VkWriteDescriptorSet w[2]{};
        for (int k = 0; k < 2; k++) {
            w[k].sType = VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET;
            w[k].dstSet = s.sets[i];
            w[k].dstBinding = k;
            w[k].descriptorCount = 1;
            w[k].descriptorType = VK_DESCRIPTOR_TYPE_STORAGE_IMAGE;
            w[k].pImageInfo = &im[k];
        }
        dfn<PFN_vkUpdateDescriptorSets>("vkUpdateDescriptorSets")(d, 2, w, 0, nullptr);
    }
    VkCommandBufferAllocateInfo ca{VK_STRUCTURE_TYPE_COMMAND_BUFFER_ALLOCATE_INFO};
    ca.commandPool = g_dev.pool;
    ca.level = VK_COMMAND_BUFFER_LEVEL_PRIMARY;
    ca.commandBufferCount = n;
    s.cmds.resize(n);
    if (dfn<PFN_vkAllocateCommandBuffers>("vkAllocateCommandBuffers")(d, &ca, s.cmds.data()) != VK_SUCCESS) {
        s.cmds.clear();
        return false;
    }
    for (uint32_t i = 0; i < n; i++) {
        VkFenceCreateInfo fi{VK_STRUCTURE_TYPE_FENCE_CREATE_INFO};
        fi.flags = VK_FENCE_CREATE_SIGNALED_BIT;
        VkSemaphoreCreateInfo si{VK_STRUCTURE_TYPE_SEMAPHORE_CREATE_INFO};
        VkFence f = VK_NULL_HANDLE;
        VkSemaphore x = VK_NULL_HANDLE;
        if (dfn<PFN_vkCreateFence>("vkCreateFence")(d, &fi, nullptr, &f) != VK_SUCCESS)
            return false;
        s.fences.push_back(f);
        if (dfn<PFN_vkCreateSemaphore>("vkCreateSemaphore")(d, &si, nullptr, &x) != VK_SUCCESS)
            return false;
        s.done.push_back(x);
    }
    return true;
}

void setMetadata(VkSwapchainKHR sc) {
    if (!g_dev.setHdrMetadata)
        return;
    float white = g_paperWhite.load();
    VkHdrMetadataEXT m{VK_STRUCTURE_TYPE_HDR_METADATA_EXT};
    m.displayPrimaryRed = {0.708f, 0.292f};          // Rec.2020
    m.displayPrimaryGreen = {0.170f, 0.797f};
    m.displayPrimaryBlue = {0.131f, 0.046f};
    m.whitePoint = {0.3127f, 0.3290f};               // D65
    m.maxLuminance = 1000.f;
    m.minLuminance = 0.001f;
    m.maxContentLightLevel = std::max(white, g_peak.load());     // the brightest the encode makes (highlights)
    m.maxFrameAverageLightLevel = white;
    g_dev.setHdrMetadata(g_dev.dev, 1, &sc, &m);
}

// ------------------------------------------------------------------------------------------------------------- the hooks
// the next function in the chain for a call on device `d`: the device's own once it is known, else the loader's
bool ours(VkDevice d) { return d == g_dev.dev && g_dev.createSwapchain; }
PFN_vkCreateSwapchainKHR nextCreate(VkDevice d) { return ours(d) ? g_dev.createSwapchain : g_inext.createSwapchain; }
PFN_vkDestroySwapchainKHR nextDestroy(VkDevice d) { return ours(d) ? g_dev.destroySwapchain : g_inext.destroySwapchain; }
PFN_vkGetSwapchainImagesKHR nextImages(VkDevice d) { return ours(d) ? g_dev.getSwapchainImages : g_inext.getSwapchainImages; }
PFN_vkAcquireNextImageKHR nextAcquire(VkDevice d) { return ours(d) ? g_dev.acquire : g_inext.acquire; }
PFN_vkAcquireNextImage2KHR nextAcquire2(VkDevice d) { return ours(d) ? g_dev.acquire2 : g_inext.acquire2; }

VKAPI_ATTR VkResult VKAPI_CALL CreateSwapchain(VkDevice d, const VkSwapchainCreateInfoKHR* ci, const VkAllocationCallbacks* a, VkSwapchainKHR* out) {
    if (!ours(d))
        return nextCreate(d)(d, ci, a, out);
    std::lock_guard<std::mutex> lock(g_mutex);
    bool storage = false;
    bool offered = d == g_dev.dev && surfaceOffersHdr10(ci->surface, &storage);
    g_available = offered && storage ? 1 : 0;
    bool hdr = g_wanted && g_available == 1 && ci->imageFormat == VK_FORMAT_R8G8B8A8_UNORM && ci->imageArrayLayers == 1 && makePass();
    if (!hdr) {
        VkResult r = g_dev.createSwapchain(d, ci, a, out);
        if (r == VK_SUCCESS)
            g_swaps[*out] = Swap{};
        g_active = false;
        return r;
    }
    VkSwapchainCreateInfoKHR c = *ci;
    c.imageFormat = VK_FORMAT_A2B10G10R10_UNORM_PACK32;
    c.imageColorSpace = VK_COLOR_SPACE_HDR10_ST2084_EXT;
    c.imageUsage = VK_IMAGE_USAGE_STORAGE_BIT;
    VkResult r = g_dev.createSwapchain(d, &c, a, out);
    if (r != VK_SUCCESS) {
        udpr_log("HDR: the HDR10 swapchain was refused (" + std::to_string(int(r)) + ") - SDR");
        g_available = 0;
        r = g_dev.createSwapchain(d, ci, a, out);
        if (r == VK_SUCCESS)
            g_swaps[*out] = Swap{};
        g_active = false;
        return r;
    }
    Swap s;
    s.hdr = true;
    if (!setUpShadows(*out, ci, s)) {
        udpr_log("HDR: the swapchain's shadow images could not be made - SDR");
        freeSwap(s);
        g_dev.destroySwapchain(d, *out, a);
        g_available = 0;
        r = g_dev.createSwapchain(d, ci, a, out);
        if (r == VK_SUCCESS)
            g_swaps[*out] = Swap{};
        g_active = false;
        return r;
    }
    setMetadata(*out);
    g_swaps[*out] = std::move(s);
    g_active = true;
    udpr_log("HDR: swapchain " + std::to_string(ci->imageExtent.width) + "x" + std::to_string(ci->imageExtent.height) +
             " made HDR10 (PQ, Rec.2020), paper white " + std::to_string(int(g_paperWhite.load())) + " nits, highlights to " +
             std::to_string(int(std::max(g_peak.load(), g_paperWhite.load()))) + " nits from luminance " + std::to_string(g_knee.load()).substr(0, 4));
    return r;
}

VKAPI_ATTR void VKAPI_CALL DestroySwapchain(VkDevice d, VkSwapchainKHR sc, const VkAllocationCallbacks* a) {
    if (!ours(d))
        return nextDestroy(d)(d, sc, a);
    {
        std::lock_guard<std::mutex> lock(g_mutex);
        auto it = g_swaps.find(sc);
        if (it != g_swaps.end()) {
            if (it->second.hdr)
                freeSwap(it->second);
            g_swaps.erase(it);
        }
    }
    g_dev.destroySwapchain(d, sc, a);
}

VKAPI_ATTR VkResult VKAPI_CALL GetSwapchainImages(VkDevice d, VkSwapchainKHR sc, uint32_t* count, VkImage* images) {
    if (!ours(d))
        return nextImages(d)(d, sc, count, images);
    {
        std::lock_guard<std::mutex> lock(g_mutex);
        auto it = g_swaps.find(sc);
        if (it != g_swaps.end() && it->second.hdr) {
            auto& sh = it->second.shadow;
            trace(std::string("images: shadows ") + (images ? "filled" : "counted"));
            if (!images) {
                *count = uint32_t(sh.size());
                return VK_SUCCESS;
            }
            uint32_t n = std::min<uint32_t>(*count, uint32_t(sh.size()));
            for (uint32_t i = 0; i < n; i++)
                images[i] = sh[i];
            *count = n;
            return n < sh.size() ? VK_INCOMPLETE : VK_SUCCESS;
        }
    }
    return g_dev.getSwapchainImages(d, sc, count, images);
}

// the setting changed: Unity makes its swapchain again
bool stale(VkSwapchainKHR sc) {
    std::lock_guard<std::mutex> lock(g_mutex);
    auto it = g_swaps.find(sc);
    if (it == g_swaps.end())
        return false;
    bool want = g_wanted && g_available == 1;
    return it->second.hdr != want;
}

VKAPI_ATTR VkResult VKAPI_CALL Acquire(VkDevice d, VkSwapchainKHR sc, uint64_t timeout, VkSemaphore sem, VkFence fence, uint32_t* index) {
    if (ours(d) && stale(sc)) {
        trace("acquire: stale -> OUT_OF_DATE");
        return VK_ERROR_OUT_OF_DATE_KHR;
    }
    trace("acquire: in (ours " + std::to_string(ours(d)) + ", timeout " + std::to_string(timeout) + ", fence " + std::to_string(fence != VK_NULL_HANDLE) + ")");
    VkResult r = nextAcquire(d)(d, sc, timeout, sem, fence, index);
    trace("acquire: " + std::to_string(int(r)) + " index " + std::to_string(r >= 0 ? *index : 99));
    return r;
}

VKAPI_ATTR VkResult VKAPI_CALL Acquire2(VkDevice d, const VkAcquireNextImageInfoKHR* info, uint32_t* index) {
    if (ours(d) && stale(info->swapchain))
        return VK_ERROR_OUT_OF_DATE_KHR;
    trace("acquire2");
    return nextAcquire2(d)(d, info, index);
}

VkImageMemoryBarrier barrier(VkImage img, VkImageLayout from, VkImageLayout to, VkAccessFlags src, VkAccessFlags dst) {
    VkImageMemoryBarrier b{VK_STRUCTURE_TYPE_IMAGE_MEMORY_BARRIER};
    b.srcAccessMask = src;
    b.dstAccessMask = dst;
    b.oldLayout = from;
    b.newLayout = to;
    b.srcQueueFamilyIndex = b.dstQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED;
    b.image = img;
    b.subresourceRange = {VK_IMAGE_ASPECT_COLOR_BIT, 0, 1, 0, 1};
    return b;
}

// debugging (LUSTRE_HDR_DUMP): both images of present `i` copied to host memory after its encode (the queue waits idle - once)
void dumpOnce(VkQueue queue, Swap& s, uint32_t i) {
    static const char* prefix = lustre::environment("LUSTRE_HDR_DUMP", "UDPR_HDR_DUMP");
    static const char* frame = lustre::environment("LUSTRE_HDR_DUMP_FRAME", "UDPR_HDR_DUMP_FRAME");
    static int at = frame ? std::atoi(frame) : 600;
    if (!prefix)
        return;
    ++g_presents;
    if (at > 0 ? g_presents != at : (at == 0 || g_presents % -at != 0))      // (negative: every -N presents, the last kept)
        return;
    VkDevice d = g_dev.dev;
    uint32_t w = s.extent.width, h = s.extent.height;
    VkDeviceSize size = VkDeviceSize(w) * h * 4;
    VkBuffer buf[2]{};
    VkDeviceMemory mem[2]{};
    for (int k = 0; k < 2; k++) {
        VkBufferCreateInfo bi{VK_STRUCTURE_TYPE_BUFFER_CREATE_INFO};
        bi.size = size;
        bi.usage = VK_BUFFER_USAGE_TRANSFER_DST_BIT;
        dfn<PFN_vkCreateBuffer>("vkCreateBuffer")(d, &bi, nullptr, &buf[k]);
        VkMemoryRequirements mr;
        dfn<PFN_vkGetBufferMemoryRequirements>("vkGetBufferMemoryRequirements")(d, buf[k], &mr);
        VkMemoryAllocateInfo ai{VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_INFO};
        ai.allocationSize = mr.size;
        ai.memoryTypeIndex = memoryType(mr.memoryTypeBits, VK_MEMORY_PROPERTY_HOST_VISIBLE_BIT | VK_MEMORY_PROPERTY_HOST_COHERENT_BIT);
        dfn<PFN_vkAllocateMemory>("vkAllocateMemory")(d, &ai, nullptr, &mem[k]);
        dfn<PFN_vkBindBufferMemory>("vkBindBufferMemory")(d, buf[k], mem[k], 0);
    }
    VkCommandBufferAllocateInfo ca{VK_STRUCTURE_TYPE_COMMAND_BUFFER_ALLOCATE_INFO};
    ca.commandPool = g_dev.pool;
    ca.level = VK_COMMAND_BUFFER_LEVEL_PRIMARY;
    ca.commandBufferCount = 1;
    VkCommandBuffer cb;
    dfn<PFN_vkAllocateCommandBuffers>("vkAllocateCommandBuffers")(d, &ca, &cb);
    VkCommandBufferBeginInfo bi{VK_STRUCTURE_TYPE_COMMAND_BUFFER_BEGIN_INFO};
    dfn<PFN_vkBeginCommandBuffer>("vkBeginCommandBuffer")(cb, &bi);
    VkImage img[2] = {s.shadow[i], s.real[i]};
    VkImageMemoryBarrier to[2], back[2];
    for (int k = 0; k < 2; k++) {
        to[k] = barrier(img[k], VK_IMAGE_LAYOUT_PRESENT_SRC_KHR, VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL, 0, VK_ACCESS_TRANSFER_READ_BIT);
        back[k] = barrier(img[k], VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL, VK_IMAGE_LAYOUT_PRESENT_SRC_KHR, VK_ACCESS_TRANSFER_READ_BIT, 0);
    }
    dfn<PFN_vkCmdPipelineBarrier>("vkCmdPipelineBarrier")(cb, VK_PIPELINE_STAGE_ALL_COMMANDS_BIT, VK_PIPELINE_STAGE_TRANSFER_BIT, 0, 0, nullptr, 0, nullptr, 2, to);
    for (int k = 0; k < 2; k++) {
        VkBufferImageCopy region{};
        region.imageSubresource = {VK_IMAGE_ASPECT_COLOR_BIT, 0, 0, 1};
        region.imageExtent = {w, h, 1};
        dfn<PFN_vkCmdCopyImageToBuffer>("vkCmdCopyImageToBuffer")(cb, img[k], VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL, buf[k], 1, &region);
    }
    dfn<PFN_vkCmdPipelineBarrier>("vkCmdPipelineBarrier")(cb, VK_PIPELINE_STAGE_TRANSFER_BIT, VK_PIPELINE_STAGE_BOTTOM_OF_PIPE_BIT, 0, 0, nullptr, 0, nullptr, 2, back);
    dfn<PFN_vkEndCommandBuffer>("vkEndCommandBuffer")(cb);
    VkSubmitInfo si{VK_STRUCTURE_TYPE_SUBMIT_INFO};
    si.commandBufferCount = 1;
    si.pCommandBuffers = &cb;
    dfn<PFN_vkQueueSubmit>("vkQueueSubmit")(queue, 1, &si, VK_NULL_HANDLE);
    dfn<PFN_vkQueueWaitIdle>("vkQueueWaitIdle")(queue);
    const char* ext[2] = {".rgba8", ".a2b10g10r10"};
    for (int k = 0; k < 2; k++) {
        void* p = nullptr;
        dfn<PFN_vkMapMemory>("vkMapMemory")(d, mem[k], 0, size, 0, &p);
        std::string path = std::string(prefix) + ext[k];
        if (FILE* f = std::fopen(path.c_str(), "wb")) {
            std::fwrite(&w, 4, 1, f);
            std::fwrite(&h, 4, 1, f);
            std::fwrite(p, 1, size_t(size), f);
            std::fclose(f);
        }
        dfn<PFN_vkUnmapMemory>("vkUnmapMemory")(d, mem[k]);
        dfn<PFN_vkDestroyBuffer>("vkDestroyBuffer")(d, buf[k], nullptr);
        dfn<PFN_vkFreeMemory>("vkFreeMemory")(d, mem[k], nullptr);
    }
    dfn<PFN_vkFreeCommandBuffers>("vkFreeCommandBuffers")(d, g_dev.pool, 1, &cb);
    udpr_log("HDR: dumped present " + std::to_string(at) + " to " + prefix + ".*");
}

VKAPI_ATTR VkResult VKAPI_CALL Present(VkQueue queue, const VkPresentInfoKHR* pi) {
    std::unique_lock<std::mutex> lock(g_mutex);
    std::vector<std::pair<Swap*, uint32_t>> work;
    std::vector<VkSwapchainKHR> hdrSwapchains;
    for (uint32_t i = 0; i < pi->swapchainCount; i++) {
        auto it = g_swaps.find(pi->pSwapchains[i]);
        if (it != g_swaps.end() && it->second.hdr) {
            work.push_back({&it->second, pi->pImageIndices[i]});
            hdrSwapchains.push_back(pi->pSwapchains[i]);
        }
    }
    PFN_vkQueuePresentKHR nextPresent = g_dev.present ? g_dev.present : g_inext.present;
    trace("present: " + std::to_string(pi->swapchainCount) + " swapchain(s), " + std::to_string(work.size()) + " HDR, waits " +
          std::to_string(pi->waitSemaphoreCount) + ", pNext " + std::to_string(pi->pNext != nullptr));
    if (work.empty()) {
        lock.unlock();
        return nextPresent(queue, pi);
    }
    VkDevice d = g_dev.dev;
    auto waitFences = dfn<PFN_vkWaitForFences>("vkWaitForFences");
    auto resetFences = dfn<PFN_vkResetFences>("vkResetFences");
    auto begin = dfn<PFN_vkBeginCommandBuffer>("vkBeginCommandBuffer");
    auto end = dfn<PFN_vkEndCommandBuffer>("vkEndCommandBuffer");
    auto pipeBarrier = dfn<PFN_vkCmdPipelineBarrier>("vkCmdPipelineBarrier");
    auto bindPipe = dfn<PFN_vkCmdBindPipeline>("vkCmdBindPipeline");
    auto bindSets = dfn<PFN_vkCmdBindDescriptorSets>("vkCmdBindDescriptorSets");
    auto push = dfn<PFN_vkCmdPushConstants>("vkCmdPushConstants");
    auto dispatch = dfn<PFN_vkCmdDispatch>("vkCmdDispatch");
    auto submit = dfn<PFN_vkQueueSubmit>("vkQueueSubmit");
    float params[4] = {g_paperWhite.load(), g_peak.load(), g_knee.load(), g_neutral.load()};
    bool metadata = g_metadataDirty.exchange(false);
    std::vector<VkSemaphore> signal;
    for (size_t k = 0; k < work.size(); k++) {
        Swap& s = *work[k].first;
        uint32_t i = work[k].second;
        waitFences(d, 1, &s.fences[i], VK_TRUE, UINT64_MAX);      // (this image's last encode)
        resetFences(d, 1, &s.fences[i]);
        VkCommandBuffer cb = s.cmds[i];
        VkCommandBufferBeginInfo bi{VK_STRUCTURE_TYPE_COMMAND_BUFFER_BEGIN_INFO};
        bi.flags = VK_COMMAND_BUFFER_USAGE_ONE_TIME_SUBMIT_BIT;
        begin(cb, &bi);
        VkImageMemoryBarrier in[2] = {
            barrier(s.shadow[i], VK_IMAGE_LAYOUT_PRESENT_SRC_KHR, VK_IMAGE_LAYOUT_GENERAL, VK_ACCESS_MEMORY_WRITE_BIT, VK_ACCESS_SHADER_READ_BIT),
            barrier(s.real[i], VK_IMAGE_LAYOUT_UNDEFINED, VK_IMAGE_LAYOUT_GENERAL, 0, VK_ACCESS_SHADER_WRITE_BIT)};
        pipeBarrier(cb, VK_PIPELINE_STAGE_ALL_COMMANDS_BIT, VK_PIPELINE_STAGE_COMPUTE_SHADER_BIT, 0, 0, nullptr, 0, nullptr, 2, in);
        bindPipe(cb, VK_PIPELINE_BIND_POINT_COMPUTE, g_dev.pipeline);
        bindSets(cb, VK_PIPELINE_BIND_POINT_COMPUTE, g_dev.layout, 0, 1, &s.sets[i], 0, nullptr);
        push(cb, g_dev.layout, VK_SHADER_STAGE_COMPUTE_BIT, 0, sizeof(params), params);
        dispatch(cb, (s.extent.width + 7) / 8, (s.extent.height + 7) / 8, 1);
        VkImageMemoryBarrier out[2] = {
            barrier(s.shadow[i], VK_IMAGE_LAYOUT_GENERAL, VK_IMAGE_LAYOUT_PRESENT_SRC_KHR, VK_ACCESS_SHADER_READ_BIT, 0),
            barrier(s.real[i], VK_IMAGE_LAYOUT_GENERAL, VK_IMAGE_LAYOUT_PRESENT_SRC_KHR, VK_ACCESS_SHADER_WRITE_BIT, 0)};
        pipeBarrier(cb, VK_PIPELINE_STAGE_COMPUTE_SHADER_BIT, VK_PIPELINE_STAGE_BOTTOM_OF_PIPE_BIT, 0, 0, nullptr, 0, nullptr, 2, out);
        end(cb);
        // the first swapchain's submit waits for Unity's semaphores; each signals its own for the present
        std::vector<VkPipelineStageFlags> stages(k == 0 ? pi->waitSemaphoreCount : 0, VK_PIPELINE_STAGE_ALL_COMMANDS_BIT);
        VkSubmitInfo si{VK_STRUCTURE_TYPE_SUBMIT_INFO};
        si.waitSemaphoreCount = k == 0 ? pi->waitSemaphoreCount : 0;
        si.pWaitSemaphores = pi->pWaitSemaphores;
        si.pWaitDstStageMask = stages.data();
        si.commandBufferCount = 1;
        si.pCommandBuffers = &cb;
        si.signalSemaphoreCount = 1;
        si.pSignalSemaphores = &s.done[i];
        VkResult r = submit(queue, 1, &si, s.fences[i]);
        if (r == VK_SUCCESS && k == 0)
            dumpOnce(queue, s, i);
        trace("present: encode of image " + std::to_string(i) + " submitted: " + std::to_string(int(r)));
        if (r != VK_SUCCESS)
            return r;
        signal.push_back(s.done[i]);
    }
    lock.unlock();
    if (metadata)
        for (VkSwapchainKHR sc : hdrSwapchains)
            setMetadata(sc);
    VkPresentInfoKHR p = *pi;
    p.waitSemaphoreCount = uint32_t(signal.size());
    p.pWaitSemaphores = signal.data();
    VkResult pr = nextPresent(queue, &p);
    trace("present: " + std::to_string(int(pr)));
    return pr;
}

PFN_vkVoidFunction deviceHook(const char* name) {
    if (!std::strcmp(name, "vkCreateSwapchainKHR")) return reinterpret_cast<PFN_vkVoidFunction>(&CreateSwapchain);
    if (!std::strcmp(name, "vkDestroySwapchainKHR")) return reinterpret_cast<PFN_vkVoidFunction>(&DestroySwapchain);
    if (!std::strcmp(name, "vkGetSwapchainImagesKHR")) return reinterpret_cast<PFN_vkVoidFunction>(&GetSwapchainImages);
    if (!std::strcmp(name, "vkAcquireNextImageKHR")) return reinterpret_cast<PFN_vkVoidFunction>(&Acquire);
    if (!std::strcmp(name, "vkAcquireNextImage2KHR")) return reinterpret_cast<PFN_vkVoidFunction>(&Acquire2);
    if (!std::strcmp(name, "vkQueuePresentKHR")) return reinterpret_cast<PFN_vkVoidFunction>(&Present);
    return nullptr;
}

VKAPI_ATTR PFN_vkVoidFunction VKAPI_CALL GetDeviceProcAddr(VkDevice d, const char* name) {
    PFN_vkVoidFunction next = g_nextGdpa ? g_nextGdpa(d, name) : nullptr;
    if (next && d == g_dev.dev && g_dev.createSwapchain)
        if (PFN_vkVoidFunction ours = deviceHook(name))
            return ours;
    return next;
}

} // namespace

void udpr_hdr_load() {
    // gamescope's WSI layer offers HDR colour spaces to a client only when this is set (its DXVK convention)
    setenv("DXVK_HDR", "1", 0);
    if (const char* e = lustre::environment("LUSTRE_HDR_NITS", "UDPR_HDR_NITS")) {
        float v = float(std::atof(e));
        if (v >= 80.f && v <= 1000.f)
            g_paperWhite = v;
    }
}

PFN_vkVoidFunction udpr_hdr_instance_hook(VkInstance instance, const char* name, PFN_vkGetInstanceProcAddr gipa) {
    g_gipa = gipa;
    if (instance)
        g_instance = instance;
    if (!std::strcmp(name, "vkGetDeviceProcAddr")) {
        g_nextGdpa = reinterpret_cast<PFN_vkGetDeviceProcAddr>(gipa(instance, name));
        return reinterpret_cast<PFN_vkVoidFunction>(&GetDeviceProcAddr);
    }
    // a device function asked through the instance (Unity looks its functions up there, before any device exists): ours, which
    // go on to the loader's entry point until the device is known
    if (PFN_vkVoidFunction hook = deviceHook(name)) {
        PFN_vkVoidFunction next = gipa(instance, name);
        if (!next)
            return nullptr;
        if (!std::strcmp(name, "vkCreateSwapchainKHR")) g_inext.createSwapchain = reinterpret_cast<PFN_vkCreateSwapchainKHR>(next);
        else if (!std::strcmp(name, "vkDestroySwapchainKHR")) g_inext.destroySwapchain = reinterpret_cast<PFN_vkDestroySwapchainKHR>(next);
        else if (!std::strcmp(name, "vkGetSwapchainImagesKHR")) g_inext.getSwapchainImages = reinterpret_cast<PFN_vkGetSwapchainImagesKHR>(next);
        else if (!std::strcmp(name, "vkAcquireNextImageKHR")) g_inext.acquire = reinterpret_cast<PFN_vkAcquireNextImageKHR>(next);
        else if (!std::strcmp(name, "vkAcquireNextImage2KHR")) g_inext.acquire2 = reinterpret_cast<PFN_vkAcquireNextImage2KHR>(next);
        else if (!std::strcmp(name, "vkQueuePresentKHR")) g_inext.present = reinterpret_cast<PFN_vkQueuePresentKHR>(next);
        if (!g_loggedPath && !std::strcmp(name, "vkCreateSwapchainKHR")) {
            g_loggedPath = true;
            udpr_log("HDR: Unity looks the swapchain functions up through the instance - hooked there");
        }
        return hook;
    }
    return nullptr;
}

void udpr_hdr_device_made(VkInstance instance, VkPhysicalDevice gpu, VkDevice dev, const VkDeviceCreateInfo* info, PFN_vkGetInstanceProcAddr gipa) {
    std::lock_guard<std::mutex> lock(g_mutex);
    g_gipa = gipa;
    if (instance)
        g_instance = instance;
    g_dev = Device{};
    g_dev.gpu = gpu;
    g_dev.dev = dev;
    g_dev.family = info->queueCreateInfoCount ? info->pQueueCreateInfos[0].queueFamilyIndex : 0;
    g_dev.gdpa = reinterpret_cast<PFN_vkGetDeviceProcAddr>(gipa(instance, "vkGetDeviceProcAddr"));
    if (!g_dev.gdpa)
        return;
    g_dev.createSwapchain = dfn<PFN_vkCreateSwapchainKHR>("vkCreateSwapchainKHR");
    g_dev.destroySwapchain = dfn<PFN_vkDestroySwapchainKHR>("vkDestroySwapchainKHR");
    g_dev.getSwapchainImages = dfn<PFN_vkGetSwapchainImagesKHR>("vkGetSwapchainImagesKHR");
    g_dev.acquire = dfn<PFN_vkAcquireNextImageKHR>("vkAcquireNextImageKHR");
    g_dev.acquire2 = dfn<PFN_vkAcquireNextImage2KHR>("vkAcquireNextImage2KHR");
    g_dev.present = dfn<PFN_vkQueuePresentKHR>("vkQueuePresentKHR");
    g_dev.setHdrMetadata = dfn<PFN_vkSetHdrMetadataEXT>("vkSetHdrMetadataEXT");
    if (!g_dev.createSwapchain || !g_dev.destroySwapchain || !g_dev.getSwapchainImages || !g_dev.acquire || !g_dev.present) {
        g_dev.createSwapchain = nullptr;      // (no swapchain functions: nothing hooked)
        udpr_log("HDR: the device has no swapchain functions - HDR off");
    }
}

// ---- for C# (PcPlatform.PcHdrLinux)
// bit 0: the surface offers HDR10 (known once Unity has made a swapchain), bit 1: the swapchain is HDR10 now, bit 2: known
extern "C" int UNITY_INTERFACE_EXPORT UNITY_INTERFACE_API udpr_hdr_state() {
    int a = g_available.load();
    return (a == 1 ? 1 : 0) | (g_active ? 2 : 0) | (a >= 0 ? 4 : 0);
}

extern "C" void UNITY_INTERFACE_EXPORT UNITY_INTERFACE_API udpr_hdr_set(int on, float paperWhiteNits) {
    if (paperWhiteNits >= 80.f && paperWhiteNits <= 1000.f && paperWhiteNits != g_paperWhite.load()) {
        g_paperWhite = paperWhiteNits;
        g_metadataDirty = true;
    }
    g_wanted = on != 0;
}

// highlights: SDR white lifted to peakNits (<= paper white: none), from linear luminance `knee` up, for pixels at least
// `neutral` saturated (fading in up to twice that)
extern "C" void UNITY_INTERFACE_EXPORT UNITY_INTERFACE_API udpr_hdr_set_neutral(float neutral) {
    g_neutral = std::min(std::max(neutral, 0.f), 0.5f);
}

extern "C" void UNITY_INTERFACE_EXPORT UNITY_INTERFACE_API udpr_hdr_set_highlights(float peakNits, float knee) {
    float peak = std::min(std::max(peakNits, 0.f), 10000.f);
    float k = std::min(std::max(knee, 0.f), 0.95f);
    if (peak != g_peak.load() || k != g_knee.load()) {
        g_peak = peak;
        g_knee = k;
        g_metadataDirty = true;
    }
}
