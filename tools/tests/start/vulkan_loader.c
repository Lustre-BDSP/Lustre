/* A stand-in vulkan-1.dll for test_windows_start.py. Windows' own (the Khronos loader) gives NULL when a global function
   (vkCreateInstance, vkEnumerateInstance...) is asked for with an instance made for Vulkan 1.3 or newer; Wine's gives the function always,
   so a plugin that asks that way works under Wine and not on Windows. This one keeps the Khronos rule and leaves the rest to Wine's
   winevulkan.dll. No Vulkan headers needed: only what the rule needs is declared here. */
#include <windows.h>
#include <stdio.h>
#include <string.h>

typedef void (WINAPI *Function)(void);
typedef Function (WINAPI *GetInstanceProcAddr)(void *instance, const char *name);
typedef struct { int type; const void *next; const char *app; unsigned appVersion; const char *engine; unsigned engineVersion, apiVersion; } ApplicationInfo;
typedef struct { int type; const void *next; unsigned flags; const ApplicationInfo *application; } InstanceCreateInfo;
typedef int (WINAPI *CreateInstance)(const InstanceCreateInfo *info, const void *allocator, void **instance);

#define VULKAN_1_3 ((1u << 22) | (3u << 12))

static GetInstanceProcAddr next;
static CreateInstance create;
static void *strict[64];
static int count;

static void start(void)
{
    if (next) return;
    GetDpiForSystem();                              /* (as Wine's own vulkan-1.dll does: it brings Wine's graphics driver up) */
    HMODULE wine = LoadLibraryW(L"winevulkan.dll");
    create = (CreateInstance)(void *)GetProcAddress(wine, "vkCreateInstance");
    next = (GetInstanceProcAddr)(void *)GetProcAddress(wine, "vkGetInstanceProcAddr");
}

int WINAPI vkCreateInstance(const InstanceCreateInfo *info, const void *allocator, void **instance)
{
    start();
    int result = create(info, allocator, instance);
    unsigned version = info->application ? info->application->apiVersion : 0;
    if (!result && version >= VULKAN_1_3 && count < 64) strict[count++] = *instance;
    fprintf(stderr, "[test loader] instance for Vulkan %u.%u: %d\n", version >> 22 & 0x7f, version >> 12 & 0x3ff, result);
    fflush(stderr);
    return result;
}

Function WINAPI vkGetInstanceProcAddr(void *instance, const char *name)
{
    start();
    if (!strcmp(name, "vkGetInstanceProcAddr")) return (Function)vkGetInstanceProcAddr;
    if (!strcmp(name, "vkCreateInstance") && !instance) return (Function)vkCreateInstance;
    if (instance && (!strcmp(name, "vkCreateInstance") || !strncmp(name, "vkEnumerateInstance", 19)))
        for (int i = 0; i < count; i++)
            if (strict[i] == instance)
            {
                fprintf(stderr, "[test loader] NULL for %s\n", name);
                fflush(stderr);
                return NULL;
            }
    return next(instance, name);
}
