// Lustre: SPIR-V to Metal source text (lustre_shader_msl.h). No state is shared between calls: any thread may translate.
#include "lustre_shader_msl.h"
#include "spirv_msl.hpp"
#include <new>
#include <string>
#include <vector>

namespace
{
struct Result { bool ok; std::string text; };
const uint32_t Magic = 0x07230203, OpDecorate = 71, NoContraction = 42;

// The translator marks nearly all arithmetic as exact (NoContraction). SPIRV-Cross can keep that only through helper functions Metal
// may not optimise, for every multiply and add. The vertex position keeps its own guarantee instead: Metal's `invariant`, below.
std::vector<uint32_t> without_exact_marks(const uint32_t *words, size_t count)
{
    std::vector<uint32_t> out(words, words + 5);
    for (size_t at = 5; at < count;)
    {
        size_t length = words[at] >> 16;
        if (length == 0 || at + length > count) throw spirv_cross::CompilerError("damaged SPIR-V module");
        if ((words[at] & 0xFFFF) != OpDecorate || length < 3 || words[at + 2] != NoContraction)
            out.insert(out.end(), words + at, words + at + length);
        at += length;
    }
    return out;
}

std::string translate(const uint32_t *words, size_t count, uint32_t stage, const char *entry, const lm_slot *slots, size_t slot_count)
{
    using namespace spirv_cross;
    const spv::ExecutionModel model = stage == 0 ? spv::ExecutionModelVertex : spv::ExecutionModelFragment;
    CompilerMSL compiler(without_exact_marks(words, count));
    auto options = compiler.get_msl_options();
    options.platform = CompilerMSL::Options::macOS;
    options.set_msl_version(2, 4);                                    // (macOS 12, the oldest Unity 7 supports)
    compiler.set_msl_options(options);

    for (size_t i = 0; i < slot_count; i++)
    {
        MSLResourceBinding b;
        b.stage = model;
        b.desc_set = slots[i].set;
        b.binding = slots[i].binding;
        b.msl_buffer = slots[i].buffer;
        b.msl_texture = slots[i].texture;
        b.msl_sampler = slots[i].sampler;
        compiler.add_msl_resource_binding(b);
    }
    // a resource nobody placed would get a slot of SPIRV-Cross's choosing, which Unity does not know: refuse it
    auto resources = compiler.get_shader_resources(compiler.get_active_interface_variables());
    auto placed = [&](const SmallVector<Resource> &list) {
        for (auto &r : list)
        {
            uint32_t set = compiler.get_decoration(r.id, spv::DecorationDescriptorSet), binding = compiler.get_decoration(r.id, spv::DecorationBinding);
            bool found = false;
            for (size_t i = 0; i < slot_count && !found; i++) found = slots[i].set == set && slots[i].binding == binding;
            if (!found) throw CompilerError("resource " + r.name + " (set " + std::to_string(set) + ", binding " + std::to_string(binding) + ") has no Metal slot");
        }
    };
    placed(resources.uniform_buffers); placed(resources.storage_buffers); placed(resources.sampled_images);
    placed(resources.separate_images); placed(resources.separate_samplers); placed(resources.storage_images);
    if (!resources.push_constant_buffers.empty()) throw CompilerError("push constants");

    compiler.rename_entry_point("main", entry, model);
    compiler.set_entry_point(entry, model);
    std::string source = compiler.compile();
    if (stage == 0)
    {
        // Two passes over one mesh (depth, then colour) must land on the same depth, as Unity's own Metal programs make sure. (The
        // module's position is a member of a built-in block, where a decoration set through the API is not carried over.)
        const std::string plain = "[[position]]", exact = "[[position, invariant]]";
        size_t at = source.find(plain);
        if (at == std::string::npos || source.find(plain, at + 1) != std::string::npos) throw CompilerError("a vertex program without one position");
        source.replace(at, plain.size(), exact);
    }
    return source;
}
} // namespace

uint32_t lm_abi_version(void) { return 1; }

void *lm_translate(const uint32_t *words, size_t count, uint32_t stage, const char *entry, const lm_slot *slots, size_t slot_count)
{
    if (!words || count < 5 || words[0] != Magic || stage > 1 || !entry || !*entry || (slot_count && !slots)) return nullptr;
    auto result = new (std::nothrow) Result{ false, {} };
    if (!result) return nullptr;
    try { result->text = translate(words, count, stage, entry, slots, slot_count); result->ok = true; }
    catch (const std::exception &e) { try { result->text = e.what(); } catch (...) { } }
    catch (...) { }
    return result;
}
int lm_result_ok(const void *result) { return result && static_cast<const Result *>(result)->ok; }
const char *lm_result_text(const void *result) { return result ? static_cast<const Result *>(result)->text.c_str() : ""; }
size_t lm_result_length(const void *result) { return result ? static_cast<const Result *>(result)->text.size() : 0; }
void lm_result_destroy(void *result) { delete static_cast<Result *>(result); }
