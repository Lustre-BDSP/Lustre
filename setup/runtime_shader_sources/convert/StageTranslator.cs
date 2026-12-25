// Lustre in-player shader converter: one Switch stage program through the pinned Ryujinx translator to Vulkan GLSL.
// Owned code.
using System;
using System.Collections.Generic;
using System.Linq;
using Ryujinx.Graphics.Shader;
using Ryujinx.Graphics.Shader.Translation;

namespace Lustre.ShaderConvert
{
    public sealed class TranslatedStage
    {
        public SwitchProgram Source;
        public string Glsl;
        public ShaderProgramInfo Info;
        /// <summary>Translator texture binding (set 2) -> the program's texture slot.</summary>
        public Dictionary<int, TextureSlot> TextureByBinding = new Dictionary<int, TextureSlot>();
        /// <summary>Translator storage-buffer binding (set 3) -> the program's Unity buffer name.</summary>
        public Dictionary<int, string> StorageByBinding = new Dictionary<int, string>();
        public IReadOnlyList<string> Messages;
    }

    public static class StageTranslator
    {
        public static TranslatedStage Translate(SwitchProgram program)
        {
            var accessor = new NvnAccessor(program);
            var options = new TranslationOptions(TargetLanguage.Glsl, TargetApi.Vulkan, TranslationFlags.None);
            var result = Translator.CreateContext(0, accessor, options).Translate();
            // the translator logs and carries on past an invalid or unimplemented instruction, which would leave its effect out
            if (accessor.Messages.Count != 0) throw new NotSupportedException("translator: " + accessor.Messages[0]);
            // the translator writes lines with StringBuilder.AppendLine, so "\r\n" on Windows: every pass after this one matches "\n"
            var t = new TranslatedStage { Source = program, Glsl = GlslRewriter.Lines(result.Code), Info = result.Info, Messages = accessor.Messages };
            // VFXB supplies the active target dimensions in its view block.
            // The emulator's guest-to-host resolution ratio is one when
            // rendering directly into that target in Unity.
            if (program.NativePixelCoordinates)
            {
                t.Glsl = ParticleTarget.NativeResolution(t.Glsl);
                if (program.Stage == 0) t.Glsl = ParticleTarget.Vertex(t.Glsl);
            }
            foreach (var d in result.Info.Textures)
            {
                if (d.Set != 2) throw new InvalidOperationException("texture outside the translator's texture set");
                t.TextureByBinding[d.Binding] = accessor.ResolveTexture(d.HandleIndex, d.CbufSlot);
            }
            foreach (var d in result.Info.SBuffers)
            {
                if (d.Set != 3) throw new InvalidOperationException("storage buffer outside the translator's storage set");
                // the translator's slot is the NVN storage-buffer slot, which Unity's Switch program names by m_Index
                var named = program.StorageBuffers.Where(x => x.Index == d.Slot).ToList();
                if (named.Count == 0 && program.StorageBuffers.Count == 1 && result.Info.SBuffers.Count == 1) named = program.StorageBuffers;
                if (named.Count != 1) throw new NotSupportedException($"storage buffer slot {d.Slot} has no Unity name");
                t.StorageByBinding[d.Binding] = named[0].Name;
            }
            if (result.Info.Images.Count != 0) throw new NotSupportedException("image resources");
            return t;
        }
    }
}
