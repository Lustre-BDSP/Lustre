// Lustre: HDR10 output for Unity's Linux player (hdr_present.cpp) - the hooks lustre_fsr4.cpp calls.
#pragma once
#include <IUnityInterface.h>
#include <vulkan/vulkan.h>

#include <string>

void udpr_log(const std::string& s);                       // lustre_fsr4.cpp: Unity's log

void udpr_hdr_load();                                        // plugin load, before Vulkan starts
// Unity's instance-level lookups: our function for `name`, or nullptr (the caller goes on to the next in the chain)
PFN_vkVoidFunction udpr_hdr_instance_hook(VkInstance instance, const char* name, PFN_vkGetInstanceProcAddr gipa);
void udpr_hdr_device_made(VkInstance instance, VkPhysicalDevice gpu, VkDevice dev, const VkDeviceCreateInfo* info,
                          PFN_vkGetInstanceProcAddr gipa);
