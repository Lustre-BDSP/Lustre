// SPIR-V to Metal source text through Lustre's native library (native/shader_msl: SPIRV-Cross behind a small C face).
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace Lustre.ShaderCompiler
{
    public static class MetalTranslator
    {
        /// <summary>Where one resource of the module (descriptor set, binding) goes in the Metal function; None: not that kind.</summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct Slot
        {
            public uint Set, Binding, Buffer, Texture, Sampler;
        }
        public const uint None = 0xFFFFFFFF;
        const string Library = "lustre_shader_msl";

        /// <summary>One vertex or fragment module as Metal source whose function is called <paramref name="entry"/>. Throws with the
        /// library's reason when it cannot be translated. Any thread.</summary>
        public static string Translate(byte[] spirv, GlslStage stage, string entry, IReadOnlyList<Slot> slots)
        {
            if (spirv == null || spirv.Length < 20 || (spirv.Length & 3) != 0) throw new ArgumentException("not a SPIR-V module", nameof(spirv));
            if (lm_abi_version() != 1) throw new InvalidOperationException("Unsupported Metal translator ABI");
            var words = new uint[spirv.Length / 4];
            System.Buffer.BlockCopy(spirv, 0, words, 0, spirv.Length);
            var places = new Slot[slots.Count];
            for (int i = 0; i < places.Length; i++) places[i] = slots[i];
            IntPtr result = lm_translate(words, (UIntPtr)(uint)words.Length, (uint)stage, Encoding.UTF8.GetBytes(entry + "\0"), places, (UIntPtr)(uint)places.Length);
            if (result == IntPtr.Zero) throw new InvalidOperationException("Metal translation: bad arguments");
            try
            {
                var text = new byte[checked((int)lm_result_length(result).ToUInt64())];
                if (text.Length > 0) Marshal.Copy(lm_result_text(result), text, 0, text.Length);
                string s = Encoding.UTF8.GetString(text);
                if (lm_result_ok(result) == 0) throw new InvalidOperationException("Metal translation: " + (s.Length > 0 ? s : "failed"));
                return s;
            }
            finally { lm_result_destroy(result); }
        }

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] static extern uint lm_abi_version();
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] static extern IntPtr lm_translate(uint[] words, UIntPtr count, uint stage, byte[] entry, [In] Slot[] slots, UIntPtr slotCount);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] static extern int lm_result_ok(IntPtr result);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] static extern IntPtr lm_result_text(IntPtr result);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] static extern UIntPtr lm_result_length(IntPtr result);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] static extern void lm_result_destroy(IntPtr result);
    }
}
