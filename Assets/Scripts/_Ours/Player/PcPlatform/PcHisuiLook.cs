// PC platform layer: draws Legends Arceus moves in its own light (PcConvert.HisuiLook has the source's rules): the effects
// blend in linear light, then its glow and highlight roll-off replace BDSP's bloom on those frames. Under the imported move
// look option (mega.svlook).
#if !SWITCH
using System;
using System.IO;
using System.Linq;
using PcConvert;
using UnityEngine;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcPlatform
{
    /// <summary>One move's glow materials. Each recorded draw keeps its own: the render graph runs them later.</summary>
    public sealed class PcHisuiGlow
    {
        public const int First=HisuiLook.First,Last=HisuiLook.Last;
        public static readonly int Larger=Shader.PropertyToID("_HisuiLarger"),Glow=Shader.PropertyToID("_HisuiGlow"),Picture=Shader.PropertyToID("_HisuiPicture");
        static readonly int Look=Shader.PropertyToID("_HisuiLook"),Axis=Shader.PropertyToID("_HisuiAxis");

        /// <summary>By level, First to Last (the unused lower entries stay null).</summary>
        public readonly Material[] Vertical=new Material[Last+1],Horizontal=new Material[Last+1],Up=new Material[Last+1];
        public readonly Material Prepare,Composite;
        internal readonly Vector4 Highlight;
        internal readonly Material[] Linear;

        internal PcHisuiGlow(HisuiLook look,Func<string,Material> make)
        {
            var values=new Vector4(look.Intensity,look.Low,look.High,0);
            Material Pass(string name)
            {
                var material=make(name);
                material.SetVector(Look,values);
                return material;
            }
            Highlight=new Vector4(look.High,look.Low,0,0);
            Prepare=Pass("prepare");
            Composite=Pass("look");
            for (int level=First;level<=Last;level++)
            {
                (Vertical[level]=Pass("blur")).SetVector(Axis,new Vector4(0,1,look.Taps(level),0));
                (Horizontal[level]=Pass("blur")).SetVector(Axis,new Vector4(1,0,look.Taps(level),0));
                (Up[level]=Pass("up")).SetVector(Look,new Vector4(look.Intensity,look.Low,look.High,look.Share(level)));
            }
            Linear=new[]{make("decode"),make("encode")};
        }

        public static int Halvings(int height)=>HisuiLook.Halvings(height);
    }

    public sealed partial class PcMegaSequence
    {
        PcHisuiGlow hisuiGlow;
        bool hisuiGlowLogged;
        int hisuiGlowFrame=-9;

        void PrepareHisuiLook(string dir)
        {
            string light=Path.Combine(dir,HisuiLook.LightFile);
            if (QualitySettings.activeColorSpace!=ColorSpace.Gamma || !SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf)) return;
            // Both come from the import: the light file from Arceus's field lights, the passes from this player's converter.
            if (!File.Exists(light) || HisuiLook.Passes.Any(p=>!particleShaders.Contains(HisuiLook.Prefix+p)))
            {
                Debug.LogWarning("[Hisui move] no field light or glow passes in this import: BDSP's glow stays");
                return;
            }
            var shaders=HisuiLook.Passes.ToDictionary(p=>p,p=>particleShaders.LoadAsset<Shader>(HisuiLook.Prefix+p));
            if (shaders.Values.Any(s=>!s || !s.isSupported))
            {
                Debug.LogError("[Hisui move] the glow passes do not load (converter bug)");
                return;
            }
            hisuiGlow=new PcHisuiGlow(HisuiLook.Read(File.ReadAllBytes(light)),
                name=>Own(new Material(shaders[name]) { name="Hisui "+name }));
        }

        // Every Legends Arceus effect program ends with the reverse of the roll-off (row 11 of its light block: end, start), so
        // that the composite brings its colours back and the glow sees their full light. Only while that composite is drawn:
        // with BDSP's bloom off nothing would undo it, and an empty row leaves the colours alone.
        Vector4 HisuiHighlight=>hisuiGlow!=null && Time.frameCount-hisuiGlowFrame<=2 ? hisuiGlow.Highlight : default;

        static PcMegaSequence HisuiLookOwner(Camera camera)
        {
            if (!camera || SvLookOption?.Invoke()!=true) return null;
            foreach (var owner in shotOwners)
                if (owner && owner.Playing && owner.hisuiGlow!=null && owner.battleCamera==camera) return owner;
            return null;
        }

        /// <summary>The decode and encode materials around the effects' transparents (PcZaPostFeature), or null.</summary>
        internal static Material[] HisuiLinear(Camera stackBase,out int layer)
        {
            var owner=HisuiLookOwner(stackBase);
            layer=owner ? owner.gameObject.layer : -1;
            return owner ? owner.hisuiGlow.Linear : null;
        }

        /// <summary>The glow of the Legends Arceus move playing on `camera`, or null (BattleBloom).</summary>
        public static PcHisuiGlow HisuiGlow(Camera camera)
        {
            var owner=HisuiLookOwner(camera);
            if (!owner) return null;
            owner.hisuiGlowFrame=Time.frameCount;
            if (!owner.hisuiGlowLogged)
            {
                owner.hisuiGlowLogged=true;
                Debug.Log($"[Hisui move] Legends Arceus's glow and highlight roll-off on {camera.name}");
                owner.moveAction?.Invoke("hisui_look",0);
            }
            return owner.hisuiGlow;
        }
    }
}
#endif
