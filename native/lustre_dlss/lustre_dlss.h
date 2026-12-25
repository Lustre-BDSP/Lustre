// Lustre's DLSS module (Linux): the interface between liblustre_fsr4.so (committed, MIT, no NVIDIA code) and liblustre_dlss.so
// (built from lustre_dlss.cpp with NVIDIA's DLSS SDK - never committed: the NVIDIA RTX SDKs License lets its static library ship
// only inside an application's object code, under NVIDIA's terms, not under this repository's MIT licence).
//
// liblustre_fsr4.so dlopens liblustre_dlss.so when it is there (dlss/ beside Lustre.x86_64, or LUSTRE_DLSS_DIR), adds the
// extensions NGX asks for to Unity's Vulkan instance and (on an NVIDIA GPU) device, then hands the module Unity's device and,
// per frame, Unity's images in the layouts below. Without the module, or on a GPU DLSS does not run on, DLSS is simply not
// offered: PcUpscaling's rows list what runs.
#pragma once
#include <stdint.h>
#include <vulkan/vulkan.h>

#ifdef __cplusplus
extern "C" {
#endif

#define LUSTRE_DLSS_ABI 1

// LustreDlssFrame.flags
#define LUSTRE_DLSS_HDR 1u                 // the colour is linear HDR
#define LUSTRE_DLSS_MV_LOW_RES 2u          // the motion vectors are at the render size (not the output size)
#define LUSTRE_DLSS_MV_JITTERED 4u         // the motion vectors include the jitter
#define LUSTRE_DLSS_DEPTH_INVERTED 8u      // reversed Z
#define LUSTRE_DLSS_AUTO_EXPOSURE 16u

typedef struct LustreDlssImage {
    VkImage image;
    VkFormat format;
    uint32_t width, height;
    VkImageAspectFlags aspect;             // VK_IMAGE_ASPECT_DEPTH_BIT for the depth, else colour
} LustreDlssImage;

// one upscale. color, depth, motion: VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL; output: VK_IMAGE_LAYOUT_GENERAL, storage usage.
typedef struct LustreDlssFrame {
    int32_t handle;                        // the caller's context (one DLSS feature, its own history, per handle)
    uint32_t flags;
    LustreDlssImage color, depth, motion, output;
    uint32_t renderW, renderH, outW, outH;
    float jitterX, jitterY;                // in render pixels, as given to the projection
    float mvScaleX, mvScaleY;              // motion vectors x this = render pixels, current -> previous
    float sharpness;                       // (DLSS 3.7+ ignores it)
    float deltaMs;
    int32_t reset;                         // 1: drop the history
} LustreDlssFrame;

// LUSTRE_DLSS_ABI
int lustre_dlss_abi(void);
// first: feature_dir = the folder holding NVIDIA's libnvidia-ngx-dlss.so.*, data_dir = a writable folder for NGX's logs
void lustre_dlss_setup(const char* feature_dir, const char* data_dir);
// the instance extensions NGX wants (call before vkCreateInstance); 0 when it answered
int lustre_dlss_instance_extensions(uint32_t* count, const char* const** names);
// the device extensions NGX wants on this GPU (after the instance exists, before vkCreateDevice); 0 when it answered
// (also says whether DLSS runs on this GPU and driver: 1 = it does not, lustre_dlss_problem() says why)
int lustre_dlss_device_extensions(VkInstance instance, VkPhysicalDevice gpu, uint32_t* count, const char* const** names);
// NGX started on Unity's device and DLSS Super Resolution found available: 0; else lustre_dlss_problem() says why
int lustre_dlss_init(VkInstance instance, VkPhysicalDevice gpu, VkDevice device, PFN_vkGetInstanceProcAddr gipa,
                     PFN_vkGetDeviceProcAddr gdpa);
const char* lustre_dlss_problem(void);
// NVIDIA's DLSS version ("" before init)
const char* lustre_dlss_version(void);
// records the upscale into cmd (Unity's current command buffer, frame frame_number; frames up to safe_frame_number are done on
// the GPU). 0 when recorded; else lustre_dlss_problem() says why
int lustre_dlss_evaluate(VkCommandBuffer cmd, const LustreDlssFrame* frame, uint64_t frame_number, uint64_t safe_frame_number);
// the context is done with: its feature is released once the GPU is past its last use (frames up to safe_frame_number done)
void lustre_dlss_release(int32_t handle, uint64_t frame_number, uint64_t safe_frame_number);
// everything released (the device is idle: Unity's shutdown)
void lustre_dlss_shutdown(void);

#ifdef __cplusplus
}
#endif
