// PC platform layer: Legends Arceus's own glow and highlight roll-off for its move scenes.
//
// The glow comes from ever smaller copies of the picture, blurred and laid over one another; the user's own copy of the game says
// how strong and how wide it is. Light above a limit is then compressed, so that bright spots keep their colour. The move effects
// are drawn darker by the same curve, so the last step gives them their full light back (PcMegaMaterials, light block row 11).
// Left out, as they hardly show: the exposure meter (at most two percent, on a white picture) and the glow of the frame before.
using System;
using System.IO;
using System.Linq;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcConvert
{
    internal sealed class HisuiLook
    {
        // (bin/field/env/common/common.trlgt; the pack indexes files by their leaf names)
        internal const string LightFile="look.trlgt",Source="common.trlgt";
        internal const string Prefix="hisui_";
        internal static readonly string[] Passes={"prepare","blur","up","look","decode","encode"};
        // The chain's level numbers: 1 is the half-size picture, 2 to 6 are blurred.
        internal const int First=2,Last=6;

        internal readonly float Intensity,Radius,Low,High;

        internal HisuiLook(float intensity,float radius,float low,float high)
        {
            if (!float.IsFinite(intensity+radius+low+high) || intensity<0 || radius<0)
                throw new InvalidDataException("Invalid Legends Arceus light");
            Intensity=intensity; Radius=radius; Low=low; High=high;
        }

        internal static HisuiLook Read(byte[] light)
        {
            var global=new TrinityTable(light).Children(1).Only(g=>g.Text(0)=="Global" && g.Text(1)=="Global");
            float Value(string name)=>BitConverter.Int32BitsToSingle(global.Children(3).Only(k=>k.Text(0)==name).Int(1));
            return new HisuiLook(Value("BloomIntensity"),Value("BlurRadius"),Value("CCHighLightMin"),Value("CCHighLightMax"));
        }

        /// <summary>The share (z) level keeps of the larger picture it is drawn onto.</summary>
        internal float Share(int level) =>
            (level==2 ? Math.Max(1-Radius,0) : level==3 ? Math.Max(1-.5f*Radius,0) : 1)/(Last-level+2);

        internal int Taps(int level)=>Math.Min(Math.Min(2*level+1,7),(int)Math.Ceiling(Radius*7));

        /// <summary>The luminance factor of the highlight roll-off.</summary>
        internal float Rolloff(float luma) => High<=Low || luma<=Low ? 1 :
            (Low+Math.Clamp(1-Low,0,1)*(luma-Low)/(High-Low))/luma;

        /// <summary>Halvings before the chain, so the glow keeps its size on pictures larger than the game's 1080 lines
        /// (Lustre's own rule; 720 and 1080 lines use the source's single halving).</summary>
        internal static int Halvings(int height)=>Math.Max(1,(int)Math.Round(Math.Log(Math.Max(height,1)/540.0,2)));

        internal static void Export(string root,string folder,IKrakenDecoder decoder,Action<string> report)
        {
            string pack=Path.Combine(root,"romfs/bin/archive/field/light.gfpak");
            try
            {
                byte[] light=new GfPack(pack,decoder).Read(Source);
                Read(light);
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder,LightFile),light);
            }
            catch (Exception e) when (!SourceFiles.Stops(e) && (e is IOException or InvalidDataException or InvalidOperationException or ArgumentException or
                OverflowException or System.Collections.Generic.KeyNotFoundException))
            {
                if (SourceFiles.IsFile(e)) SourceFiles.Left(report,"the light of Legends Arceus' moves",e);
                else report("Legends Arceus field light unavailable, its moves keep BDSP's glow. "+SourceFiles.Why(e));
            }
        }
    }
}
