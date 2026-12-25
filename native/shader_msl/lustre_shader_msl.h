/* Lustre: SPIR-V to Metal source text, for the shader converter's Mac target. A small C face over SPIRV-Cross (Apache-2.0 / MIT). */
#pragma once
#include <stddef.h>
#include <stdint.h>
#if defined(_WIN32)
#define LM_API __declspec(dllexport)
#else
#define LM_API __attribute__((visibility("default")))
#endif
#ifdef __cplusplus
extern "C" {
#endif

/* Where one resource of the SPIR-V module (descriptor set, binding) goes in the Metal function. Slots not used are 0xFFFFFFFF. */
typedef struct { uint32_t set, binding, buffer, texture, sampler; } lm_slot;

LM_API uint32_t lm_abi_version(void);                                /* 1 */
/* One vertex (stage 0) or fragment (stage 1) module, entry point "main", as Metal 2.4 source whose function is called `entry`. Every
 * resource the module declares must be in `slots`. Returns a result to be destroyed, or null for bad arguments. */
LM_API void *lm_translate(const uint32_t *words, size_t count, uint32_t stage, const char *entry, const lm_slot *slots, size_t slot_count);
LM_API int lm_result_ok(const void *result);
LM_API const char *lm_result_text(const void *result);               /* the source, or why there is none; UTF-8, zero-terminated */
LM_API size_t lm_result_length(const void *result);
LM_API void lm_result_destroy(void *result);

#ifdef __cplusplus
}
#endif
