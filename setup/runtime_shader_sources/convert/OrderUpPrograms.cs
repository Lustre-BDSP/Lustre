// Lustre runtime shader converter: Violet's Order Up companion passes.
using System;
using System.Collections.Generic;
using System.IO;
using Lustre.ShaderCompiler;
using File=PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace Lustre.ShaderConvert
{
    internal sealed partial class ParticleShaderWriter
    {
        bool orderUpCoat;

        static void OrderUpPrograms(string directory,GlslCompiler compiler,Action<string,Func<byte[]>,bool> add)
        {
            using var reader=new BinaryReader(File.OpenRead(Path.Combine(directory,"orderup.programs")));
            if (reader.ReadInt32()!=3) throw new InvalidDataException("Invalid Order Up pass count");
            foreach (string pass in new[]{"sss","eye","eye_clear_coat"})
            {
                if (reader.ReadString()!=pass) throw new InvalidDataException("Invalid Order Up bank");
                int index=reader.ReadInt32();
                byte[] bank=File.ReadAllBytes(Path.Combine(directory,"orderup_"+pass+".bnsh"));
                add("orderup_"+pass+"_"+index,()=>new ParticleShaderWriter().Orb(compiler,bank,index,pass,fish:true),false);
            }
        }

        // Reuse the forward renderer's arena probe, light and view bindings.
        // The prop has one UV stream, and does not use the mask's displacement.
        static void OrderUpBindings(Dictionary<string,string> samplers,Dictionary<string,string> inputs,
            string pass,string fragment)
        {
            if (fragment.Contains("out vec4 out_attr1;"))
                throw new InvalidDataException("Deferred Order Up shader in forward pass");
            samplers["1A"]="_SSSMaskMap";
            if (pass=="sss")
            {
                inputs["3_116"]="f._SssAngles";
                inputs["7_17"]="f._SssScale";
                inputs["7_41"]="f._SssOffset";
                inputs["8_41"]="f._Subsurface";
                // A category-6 prop cannot enter the category-5 head-light
                // branch. Its vertex stage therefore needs no face-bone block.
                inputs["3_229"]=inputs["10_16"]="vec4(0)";
                for (int i=0;i<7;i++) inputs["11_"+i]="vec4(0)";
                for (int i=4;i<7;i++) inputs["5_"+i]="vec4(0)";
                inputs["4_47"]=inputs["4_50"]="vec4(0)";
                return;
            }
            inputs["7_16"]="f._EyeRotation";
            if (pass=="eye")
            {
                inputs["7_2"]="f._MetalLayers";
                inputs["7_6"]="f._RoughLayers";
                for (int i=1;i<=4;i++) inputs["8_"+(19+i)]="f._Glow"+i;
                return;
            }
            inputs["7_7"]="f._CoatRoughness";
            inputs["8_18"]="f._CoatColor";
            // No world-space highlight locator on this prop. Scene initialization
            // at 0xbdedd8 and 0xbdf1d8 sets c3[227].xy to (1,100). The supplied
            // battle light omits the luminance override read at 0xfd8578.
            inputs["8_96"]=inputs["8_24"]=inputs["7_57"]=inputs["7_58"]="vec4(0)";
            inputs["3_227"]="vec4(1,100,0,0)";
        }
    }
}
