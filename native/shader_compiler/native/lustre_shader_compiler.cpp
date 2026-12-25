// Owned thin shim over exact shaderc C headers. Shaderc and its dependencies retain their own notices.
#include "lustre_shader_compiler.h"
#include <shaderc/shaderc.h>
#include <memory>
#include <new>
static_assert(sizeof(shaderc_shader_kind)==4 && sizeof(shaderc_compilation_status)==4,"shaderc enum ABI");
static_assert(shaderc_vertex_shader==0 && shaderc_fragment_shader==1 && shaderc_source_language_glsl==0,"shaderc stage/language");
static_assert(shaderc_target_env_vulkan==0 && shaderc_env_version_vulkan_1_1==0x00401000 && shaderc_spirv_version_1_3==0x00010300,"shaderc target profile");
static_assert(shaderc_optimization_level_zero==0 && shaderc_compilation_status_success==0,"shaderc status/optimization");
struct lc_compiler {
 shaderc_compiler_t compiler=nullptr;
 shaderc_compile_options_t options=nullptr;
 ~lc_compiler(){if(options)shaderc_compile_options_release(options);if(compiler)shaderc_compiler_release(compiler);}
};
static shaderc_compilation_result_t value(const lc_result* r){return reinterpret_cast<shaderc_compilation_result_t>(const_cast<lc_result*>(r));}
extern "C" {
uint32_t lc_abi_version(void){return 1;}
lc_compiler* lc_create(uint32_t abi){
 if(abi!=1)return nullptr;
 try{
  std::unique_ptr<lc_compiler> c(new lc_compiler());
  c->compiler=shaderc_compiler_initialize();if(!c->compiler)return nullptr;
  c->options=shaderc_compile_options_initialize();if(!c->options)return nullptr;
  shaderc_compile_options_set_source_language(c->options,shaderc_source_language_glsl);
  shaderc_compile_options_set_target_env(c->options,shaderc_target_env_vulkan,shaderc_env_version_vulkan_1_1);
  shaderc_compile_options_set_target_spirv(c->options,shaderc_spirv_version_1_3);
  shaderc_compile_options_set_optimization_level(c->options,shaderc_optimization_level_zero);
  shaderc_compile_options_set_auto_bind_uniforms(c->options,false);
  shaderc_compile_options_set_auto_map_locations(c->options,false);
  // min, max and clamp give the other value when one is no number, as the Switch's chip does (GLSL leaves it open, and drivers differ)
  shaderc_compile_options_set_nan_clamp(c->options,true);
  // No include callbacks: shaderc refuses includes instead of reading arbitrary files.
  return c.release();
 }catch(...){return nullptr;}
}
void lc_destroy(lc_compiler* c){delete c;}
lc_result* lc_compile(lc_compiler* c,const uint8_t* src,size_t n,uint32_t stage,const uint8_t* name){
 if(!c||!src||!name||n==0||n>16u*1024u*1024u||stage>1)return nullptr;
 size_t tag=0;while(tag<=512 && name[tag])++tag;if(tag>512)return nullptr;
 for(size_t i=0;i<n;++i)if(src[i]==0)return nullptr;
 try{return reinterpret_cast<lc_result*>(shaderc_compile_into_spv(c->compiler,reinterpret_cast<const char*>(src),n,stage==0?shaderc_vertex_shader:shaderc_fragment_shader,reinterpret_cast<const char*>(name),"main",c->options));}
 catch(...){return nullptr;}
}
void lc_result_destroy(lc_result* r){if(r)shaderc_result_release(value(r));}
int32_t lc_result_status(const lc_result* r){return r?static_cast<int32_t>(shaderc_result_get_compilation_status(value(r))):-1;}
size_t lc_result_length(const lc_result* r){return r?shaderc_result_get_length(value(r)):0;}
const uint8_t* lc_result_bytes(const lc_result* r){return r?reinterpret_cast<const uint8_t*>(shaderc_result_get_bytes(value(r))):nullptr;}
size_t lc_result_errors(const lc_result* r){return r?shaderc_result_get_num_errors(value(r)):0;}
size_t lc_result_warnings(const lc_result* r){return r?shaderc_result_get_num_warnings(value(r)):0;}
size_t lc_result_diagnostic_length(const lc_result* r){
 if(!r)return 0;
 const char* p=shaderc_result_get_error_message(value(r));
 if(!p)return 0;
 size_t n=0;while(n<=1024u*1024u && p[n])++n;return n;
}
const uint8_t* lc_result_diagnostic_bytes(const lc_result* r){return r?reinterpret_cast<const uint8_t*>(shaderc_result_get_error_message(value(r))):nullptr;}
}
