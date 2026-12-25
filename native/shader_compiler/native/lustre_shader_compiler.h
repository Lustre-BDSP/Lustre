// Owned CPU-only compiler ABI. No Unity, graphics device, filesystem include or process API.
#pragma once
#include <stddef.h>
#include <stdint.h>
#if defined(_WIN32)
# define LC_EXPORT __declspec(dllexport)
#else
# define LC_EXPORT __attribute__((visibility("default")))
#endif
#ifdef __cplusplus
extern "C" {
#endif
typedef struct lc_compiler lc_compiler;
typedef struct lc_result lc_result;
LC_EXPORT uint32_t lc_abi_version(void);
LC_EXPORT lc_compiler* lc_create(uint32_t required_abi);
LC_EXPORT void lc_destroy(lc_compiler* compiler);
// Fixed GLSL/Vulkan1.1/SPIR-V1.3/O0, main entry, stage0=VS/1=FS.
// source is exact length; name is a bounded zero-terminated UTF8 diagnostic tag.
// Null denotes invalid arguments/allocation/internal native failure, not a successful empty module.
// Caller serializes a compiler's use and destruction. Result owns its storage independently.
LC_EXPORT lc_result* lc_compile(lc_compiler*,const uint8_t* source,size_t source_bytes,uint32_t stage,const uint8_t* name);
LC_EXPORT void lc_result_destroy(lc_result* result);
LC_EXPORT int32_t lc_result_status(const lc_result* result);
LC_EXPORT size_t lc_result_length(const lc_result* result);
LC_EXPORT const uint8_t* lc_result_bytes(const lc_result* result);
LC_EXPORT size_t lc_result_errors(const lc_result* result);
LC_EXPORT size_t lc_result_warnings(const lc_result* result);
LC_EXPORT size_t lc_result_diagnostic_length(const lc_result* result);
LC_EXPORT const uint8_t* lc_result_diagnostic_bytes(const lc_result* result);
#ifdef __cplusplus
}
#endif
