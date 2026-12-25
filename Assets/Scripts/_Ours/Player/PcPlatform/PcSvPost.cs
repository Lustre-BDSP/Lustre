// PC platform layer: a Scarlet/Violet move's screen effects - radial blur and chromatic aberration (PcConvert.SvScreenPost has
// the source's readings: values and formulas come from reading Scarlet / Violet's shaders and code). Where BDSP's own effect draws the same picture it is used: the radial blur with
// Offset 0 is BDSP's radial blur with intensity -Intensity / 10 over 10 samples (MoveBlur, the battle view's post effects).
// The radial blur with a falloff (Offset > 0) and the aberration (BDSP's spreads every channel over five spectral taps; the
// source shifts red and green only, past a threshold) use our passes from the move bundle (SvPostPrograms.cs).
// With the Violet grade they sample the linear composite. Older bundles draw after the game's image effects.
using System;
using System.IO;
using System.Linq;
using PcConvert;
using UnityEngine;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcPlatform
{
    public sealed partial class PcMegaSequence
    {
        SvScreenPost movePost;
        Material svRadial, svAberration;
        Material svComposeLinear, svGradeLinear, svRadialHalf, svRadialResolve;
        readonly Material[] svActive = new Material[2];
        Material[] svPasses = Array.Empty<Material>();
        Vector2 svCentre = new Vector2(.5f, .5f);
        bool svBlurBdsp, svLogged, svDrawLogged;
        int svDrawnFrames, svDrawnFrame = -1;
        static PcMegaSequence svOwner;

        /// <summary>BDSP's radial blur for this move (set by the battle view): on, centre (viewport), intensity per sample,
        /// samples. Called with false once the blur ends.</summary>
        public Action<bool, Vector2, float, int> MoveBlur;

        static readonly int SvBlur = Shader.PropertyToID("_SvBlur"), SvBlurShape = Shader.PropertyToID("_SvBlurShape"),
            SvAberrationValues = Shader.PropertyToID("_SvAberration");

        void PrepareMovePost(System.Collections.Generic.IEnumerable<TrinityTimeline.Cue> ordered, int id)
        {
            PrepareSvBloom(particleShaders, false);
            PrepareMoveLight();
            movePost = new SvScreenPost(ordered);
            if (!movePost.Active) return;
            LoadScreenPasses(particleShaders,id.ToString());
            svOwner = this;
        }

        void LoadScreenPasses(AssetBundle bundle,string id)
        {
            Shader Load(string name)
            {
                var shader = bundle && bundle.Contains(name) ? bundle.LoadAsset<Shader>(name) : null;
                return shader && shader.isSupported ? shader : null;
            }
            var radial = Load("svpost_radial");
            var aberration = Load("svpost_aberration");
            if (radial) svRadial = Own(new Material(radial) { name = "SV radial blur" });
            if (aberration) svAberration = Own(new Material(aberration) { name = "SV chromatic aberration" });
            // an older bundle has no passes: the Offset 0 blur still plays through BDSP's
            if (!radial || !aberration)
                Debug.LogWarning($"[SV move] {id}: the timeline has screen effects but the move bundle has no screen-effect passes " +
                    "(stale bundle, re-import to restore the missing passes)");
        }

        // Unlike a move the jewel host lives past the scene. Claim the screen
        // passes only on frames with a visible effect, and relinquish them
        // immediately on a skipped end cue, cancellation or camera reset.
        void SampleFaintPost(int tick)
        {
            if (tick>=0 && movePost!=null && SvLookOption?.Invoke()==true)
                SampleMovePost(tick);
            else
                svPasses=Array.Empty<Material>();
            if (svPasses.Length!=0) svOwner=this;
            else if (svOwner==this) svOwner=null;
        }

        // The Terastal scene authors its own blur and colour fringes: from the growing crystal to its shatter and again at
        // the last burst. Its bank plays under another sequence, so the crown's host draws them, with the light, the
        // glow and the colour table it already carries for the faint.
        SvScreenPost scenePost;
        bool scenePosting;

        internal void PrepareScenePost(TrinityTimeline track,AssetBundle bundle)
        {
            scenePost=null;
            if (svBloom==null) return;
            var post=new SvScreenPost(track.Events.OrderBy(c=>c.Start));
            if (!post.Active) return;
            if (!svRadial || !svAberration) LoadScreenPasses(bundle,"Terastal scene");
            scenePost=post;
        }

        internal void SampleScenePost(int tick)
        {
            if (scenePost==null) return;
            scenePosting=tick>=0 && SvLookOption?.Invoke()==true;
            svPasses=Array.Empty<Material>();
            if (scenePosting)
            {
                movePost=scenePost;
                SampleMovePost(tick);
                movePost=starTrack;
            }
            if (svPasses.Length!=0) svOwner=this;
            else if (svOwner==this) svOwner=null;
            if (tick<0) scenePost=null;
        }

        /// <summary>PcImageEffects drew this frame's passes (counted for the move's closing log).</summary>
        public static void SvPostDrawn()
        {
            var owner = svOwner;
            if (!owner || owner.svDrawnFrame == Time.frameCount) return;
            owner.svDrawnFrame = Time.frameCount;
            owner.svDrawnFrames++;
        }

        /// <summary>A move with screen-effect passes, or a Mega scene's radial blur, is playing (PcImageEffects enqueues its pass
        /// for them).</summary>
        public static bool SvPostActive => svOwner && svOwner.svPasses.Length > 0 || sceneOwner && sceneOwner.sceneBlurOn;

        /// <summary>This frame's screen-effect passes for the stack of `camera` (drawn after the game's image effects), or null.</summary>
        public static Material[] SvPostPasses(Camera camera)
        {
            var owner = svOwner;
            if (!owner || !camera || camera != owner.battleCamera || owner.svPasses.Length == 0) return null;
            if (owner.svBloomCrown ? owner.starTick<0 && !owner.scenePosting || SvBloomOwner(camera)!=owner :
                !owner.Playing || owner.moveTrack==null) return null;
            if (!owner.svDrawLogged)
            {
                owner.svDrawLogged = true;
                Debug.Log($"[SV move] screen-effect passes on {camera.name}: {string.Join(", ", Array.ConvertAll(owner.svPasses, m => m.name))}");
            }
            return owner.svPasses;
        }

        void SampleMovePost(int frame)
        {
            if (movePost == null || !movePost.Active) return;
            var f = movePost.Sample(frame, (svCentre.x, svCentre.y));
            int count = 0;
            if (f.Blur)
            {
                var centre = new Vector2(f.CentreX, f.CentreY);
                if (f.CentreTarget != null && battleCamera)
                {
                    try
                    {
                        var point = battleCamera.WorldToViewportPoint(Anchor(f.CentreTarget, f.CentreNode).position);
                        var target = point.z > 0 ? new Vector2(point.x, point.y) : new Vector2(.5f, .5f);
                        centre = Vector2.Lerp(new Vector2(f.CentreFromX, f.CentreFromY), target, f.CentreWeight);
                    }
                    catch (System.IO.InvalidDataException) { }      // (an actor or node this battle does not have: the centre stays)
                }
                svCentre = centre;
                bool bdsp = f.BlurOffset <= 1e-4f && MoveBlur != null &&
                    !(svRadial && svComposeLinear && SvLookOption?.Invoke()==true);
                if (bdsp) MoveBlur(true, centre, -f.BlurIntensity / SvScreenPost.BlurSamples, SvScreenPost.BlurSamples);
                else if (svRadial)
                {
                    var settings=new Vector4(centre.x, centre.y, f.BlurIntensity, f.BlurOffset);
                    svRadial.SetVector(SvBlur, settings);
                    if (svRadialHalf && svRadialResolve)
                    {
                        svRadialHalf.SetVector(SvBlur,settings);
                        svRadialResolve.SetVector(SvBlur,settings);
                    }
                    svRadial.SetVector(SvBlurShape, new Vector4(SvScreenPost.BlurSamples, battleCamera ? battleCamera.aspect : 16f / 9, 0, 0));
                    svActive[count++] = svRadial;
                }
                if (svBlurBdsp && !bdsp) MoveBlur?.Invoke(false, default, 0, 0);
                svBlurBdsp = bdsp;
            }
            else if (svBlurBdsp)
            {
                MoveBlur?.Invoke(false, default, 0, 0);
                svBlurBdsp = false;
            }
            if (f.Aberration && svAberration)
            {
                var (red, green, threshold) = SvScreenPost.Aberration(f.AberrationIntensity, f.AberrationOffset);
                svAberration.SetVector(SvAberrationValues, new Vector4(red, green, threshold, 0));
                svActive[count++] = svAberration;
            }
            if (count != svPasses.Length || (count > 0 && svPasses[0] != svActive[0])) svPasses = svActive[..count];
            if (f.Any && !svLogged)
            {
                svLogged = true;
                Debug.Log($"[SV move] {(stage ? stage.name : "move")}: screen effects from frame {frame}: radial blur {f.Blur} " +
                    $"(intensity {f.BlurIntensity:0.###}, offset {f.BlurOffset:0.###}, {(svBlurBdsp ? "BDSP's" : svRadial ? "own pass" : "not drawn, stale bundle")}), " +
                    $"aberration {f.Aberration}{(f.Aberration && !svAberration ? " (not drawn, stale bundle)" : "")} (intensity {f.AberrationIntensity:0.###}, offset {f.AberrationOffset:0.###})");
            }
        }

        // Violet's bloom and display curve on Scarlet/Violet frames (SvBloom; Lustre extension, the Scarlet/Violet move look
        // option, mega.svlook, on by default): while an SV move plays, or a Tera crown is out, on the battle
        // camera, the battle glow passes from that bundle (Violet's defaults, its tone curve) replace BDSP's bloom
        // (BattleBloom.UsePyramid through BloomPasses). Off, and on other frames, BDSP's bloom stays.
        public static Func<bool> SvLookOption;
        Material[] svBloom, svLinear;
        bool svBloomCrown, svBloomLogged;
        static readonly System.Collections.Generic.List<PcMegaSequence> svBloomOwners = new();

        Material[] starPasses;
        SvStarProfile starProfile;
        SvScreenPost starTrack;
        int starTick=-1;
        bool starLogged;

        // Only the crown bundle carries the selected field light. Keep the
        // existing composite for earlier imports or a different lighting mode.
        void PrepareSvGrade(AssetBundle bundle,byte[] light,string path)
        {
            if (!bundle.Contains("svgrade") || !SystemInfo.supports3DTextures ||
                !SystemInfo.SupportsTextureFormat(TextureFormat.RGBAHalf)) return;
            var shader=bundle.LoadAsset<Shader>("svgrade");
            if (!shader || !shader.isSupported) return;
            try
            {
                var clock=PcSettingsIni.Get("probe_diag")=="1" ? System.Diagnostics.Stopwatch.StartNew() : null;
                bool prefetched=PcPrewarm.GradeReady(path,out float[] pixels);
                if (!prefetched) pixels=SvColorLut.Build(light);
                double build=clock?.Elapsed.TotalMilliseconds ?? 0;
                if (pixels==null) return;
                const int n=SvColorLut.Size;
                var lut=Own(new Texture3D(n,n,n,TextureFormat.RGBAHalf,false)
                {
                    name="SV colour grade",filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp
                });
                lut.SetPixelData(Array.ConvertAll(pixels,Mathf.FloatToHalf),0);
                lut.Apply(false,true);
                var composite=Own(new Material(shader));
                composite.SetTexture("_SvColorLut",lut);
                composite.SetVector("_Meter",Vector4.zero);
                // Keep the unsplit material for frames with no screen effects.
                // RenderGraph executes later, so changing one material between
                // recorded draws would run both with the last stage selected.
                if (composite.HasProperty("_SvLinearStage") && SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf))
                {
                    composite.SetVector("_SvLinearStage",Vector4.zero);
                    svComposeLinear=Own(new Material(composite));
                    svComposeLinear.SetVector("_SvLinearStage",new Vector4(1,0,0,0));
                    svGradeLinear=Own(new Material(composite));
                    svGradeLinear.SetVector("_SvLinearStage",new Vector4(2,0,0,0));
                    if (bundle.Contains("svradialhalf") && bundle.Contains("svradialresolve"))
                    {
                        var blur=bundle.LoadAsset<Shader>("svradialhalf");
                        var resolve=bundle.LoadAsset<Shader>("svradialresolve");
                        if (blur && blur.isSupported && resolve && resolve.isSupported)
                        {
                            svRadialHalf=Own(new Material(blur));
                            svRadialHalf.SetVector(SvBlurShape,new Vector4(SvScreenPost.BlurSamples,16f/9,0,0));
                            svRadialResolve=Own(new Material(resolve));
                        }
                    }
                }
                svBloom[3]=composite;
                if (clock!=null)
                    Debug.Log($"[SV bloom] probe_diag: LUT prefetched={prefetched}, obtain {build:F2} ms, upload {clock.Elapsed.TotalMilliseconds-build:F2} ms, frame {Time.frameCount}");
                Debug.Log("[SV bloom] Bound field colour LUT, size "+n);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[SV bloom] Colour table unavailable: "+e.Message);
            }
        }

        // Select only the current camera's winning bloom chain. A different
        // owner, a legacy grade or an unavailable LUT keeps its normal path.
        public static Material[] SvLinearFilters(Camera camera,Material[] bloom,out Material compose,out Material grade)
        {
            compose=grade=null;
            var owner=svOwner;
            if (!owner || owner.svBloom!=bloom || !owner.svComposeLinear || !owner.svGradeLinear) return null;
            var filters=SvPostPasses(camera);
            if (filters==null) return null;
            compose=owner.svComposeLinear;
            grade=owner.svGradeLinear;
            return filters;
        }

        public static bool SvRadialStages(Material filter,int width,int height,
            out Material blur,out Material resolve,out Vector2Int size)
        {
            blur=resolve=null;
            size=default;
            var owner=svOwner;
            if (!owner || filter!=owner.svRadial || !owner.svRadialHalf || !owner.svRadialResolve ||
                !SvScreenPost.HalfBlur(owner.svRadial.GetVector(SvBlurShape).y)) return false;
            blur=owner.svRadialHalf;
            resolve=owner.svRadialResolve;
            size=new Vector2Int(SvScreenPost.BlurExtent(width),SvScreenPost.BlurExtent(height));
            return true;
        }

        AssetBundle svGradeBundle;
        void PrepareMoveLight()
        {
            if (svBloom==null || SvLookOption?.Invoke()!=true) return;
            string path=PcMods.ModFilePath("NatDex/Tera/"+TeraMedia.FileName(TeraMedia.StarLight));
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                // A move can play with or without a crown. Only the selected
                // SvBloomOwner draws passes[3]. Replace that slot once; never
                // run a second grading pass over the battle camera.
                byte[] light=File.ReadAllBytes(path);
                var profile=new SvStarProfile(light);
                ApplySvLight(profile);
                string bundlePath=Path.Combine(Path.GetDirectoryName(path),"particles.bundle");
                if (!File.Exists(bundlePath)) return;
                svGradeBundle=PcSharedBundle.Acquire(bundlePath);
                PrepareSvGrade(svGradeBundle,light,path);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[SV move] Field lighting unavailable: "+ex.Message);
            }
        }

        void ApplySvLight(SvStarProfile light)
        {
            var profile=new Vector4(light.BloomEnabled ? light.BloomIntensity : 0,
                light.BloomThreshold,light.BloomIntensityMax,light.KernelScale);
            foreach (var pass in svBloom) pass.SetVector("_BloomProfile",profile);
        }

        void PrepareStars(string folder,AssetBundle bundle,TrinityTimeline track)
        {
            string path=Path.Combine(folder,TeraMedia.FileName(TeraMedia.StarLight));
            if (!File.Exists(path)) return;
            byte[] light=File.ReadAllBytes(path);
            // Material lighting also applies when the player disables screen effects.
            if (DownCamera!=null)
            {
                try { faintLighting=SvFaintLighting.Read(light,DownCamera); }
                catch (Exception e) { Debug.LogWarning("[Tera] Keeping arena material lighting: "+e.Message); }
            }
            if (svBloom==null) return;
            starProfile=new SvStarProfile(light);
            PrepareSvGrade(bundle,light,path);
            ApplySvLight(starProfile);
            starTrack=new SvScreenPost(track.Events.OrderBy(c=>c.Start),starProfile);
            movePost=starTrack;
            LoadScreenPasses(bundle,"Terastal faint");
            if (!starProfile.BloomEnabled || !bundle.Contains("svstar0")) return;
            var passes=new Material[1+2*starProfile.Count];
            for (int i=0;i<passes.Length;i++)
            {
                string key="svstar"+i;
                var shader=bundle.LoadAsset<Shader>(key);
                if (!shader || !shader.isSupported)
                {
                    Debug.LogWarning("[SV bloom] Missing star pass "+key);
                    return;
                }
                passes[i]=Own(new Material(shader));
            }
            starPasses=passes;
        }

        // A Z-A fallback pack can also have four materials.
        public static bool IsSvBloom(Material[] passes)
        {
            foreach (var owner in svBloomOwners)
                if (owner && owner.svBloom==passes) return true;
            return false;
        }

        // The game-side render graph calls this only for an enabled bloom chain. Resolve by
        // the winning stack's materials so a hidden crown cannot light another shot.
        public static Material[] StarPasses(Material[] passes,int width,int height,out float intensity)
        {
            intensity=0;
            foreach (var owner in svBloomOwners)
            {
                if (!owner || owner.svBloom!=passes || owner.starTick<0 || owner.starPasses==null) continue;
                var track=owner.starTrack;
                int tick=owner.starTick;
                if (track.Star("PfxBloomStarEnable",tick)<=0) return null;
                intensity=Mathf.Clamp(track.Star("PfxBloomStarIntensity",tick),0,2);
                if (!(intensity>0) || !float.IsFinite(intensity)) return null;
                var p=owner.starProfile;
                // [0].zw * [1].zw is one full-resolution pixel even
                // for the quarter-size intermediates. Unity's texture y points up.
                var pixel=new Vector4(width,height,1f/width,-1f/height);
                var tint=new Vector4(p.R,p.G,p.B,intensity);
                var shape=new Vector4(p.Count,track.Star("PfxBloomStarAngle",tick)*Mathf.Deg2Rad,
                    Mathf.Clamp01(track.Star("PfxBloomStarPower",tick)),track.Star("PfxBloomStarScale",tick));
                var fade=new Vector4(Mathf.Clamp(track.Star("PfxBloomStarThreshold",tick),0,10),p.Fade,0,0);
                if (!float.IsFinite(shape.y+shape.z+shape.w+fade.x)) return null;
                for (int i=0;i<owner.starPasses.Length;i++)
                {
                    var m=owner.starPasses[i];
                    m.SetVector("_StarViewport",pixel);
                    m.SetVector("_StarScale",Vector4.one);
                    m.SetVector("_StarColor",tint);
                    m.SetVector("_StarShape",shape);
                    m.SetVector("_StarFalloff",fade);
                }
                if (!owner.starLogged)
                {
                    owner.starLogged=true;
                    Debug.Log($"[SV bloom] Star filter at {tick}, {p.Count} directions, sample level {p.Level}");
                }
                return owner.starPasses;
            }
            return null;
        }

        void PrepareSvBloom(AssetBundle bundle, bool crown)
        {
            if (!bundle) return;
            var shaders = new Shader[SvBloom.Passes];
            for (int i = 0; i < shaders.Length; i++)
            {
                string name = SvBloom.Pass + i;
                shaders[i] = bundle.Contains(name) ? bundle.LoadAsset<Shader>(name) : null;
                if (!shaders[i])
                {
                    // (an import made before the passes; prepare rebuilds it with the current converter)
                    Debug.LogWarning($"[SV bloom] {bundle.name} has no {name} (stale bundle): BDSP's bloom stays on these frames");
                    return;
                }
                if (!shaders[i].isSupported)
                {
                    Debug.LogError($"[SV bloom] {bundle.name}: {name} is not supported on this GPU (converter bug)");
                    return;
                }
            }
            var profile = new Vector4(SvBloom.Intensity, SvBloom.Threshold, SvBloom.IntensityMax, SvBloom.KernelScale);
            svBloom = Array.ConvertAll(shaders, shader => Own(new Material(shader) { name = "SV " + shader.name }));
            foreach (var pass in svBloom)
            {
                pass.SetVector("_BloomProfile", profile);
                pass.SetVector("_Meter", Vector4.zero);
            }
            // Do not enable the switch for old bundles with only svbloom0-3.
            // Both transfer passes must be usable together.
            if (bundle.Contains("svbloom5") && bundle.Contains("svbloom6"))
            {
                var decode = bundle.LoadAsset<Shader>("svbloom5");
                var encode = bundle.LoadAsset<Shader>("svbloom6");
                if (decode && encode && decode.isSupported && encode.isSupported)
                    svLinear = new[] { Own(new Material(decode)), Own(new Material(encode)) };
            }
            svBloomCrown = crown;
            svBloomOwners.Remove(this);
            svBloomOwners.Add(this);
        }

        /// <summary>Violet's glow passes for the stack of `camera` this frame (the option on, an SV move playing or a Tera crown
        /// out on it), or null.</summary>
        public static Material[] SvBloomPasses(Camera camera) => SvBloomOwner(camera)?.svBloom;

        static PcMegaSequence SvBloomOwner(Camera camera)
        {
            if (!camera || SvLookOption?.Invoke() != true) return null;
            for (int i = svBloomOwners.Count - 1; i >= 0; i--)
            {
                var owner = svBloomOwners[i];
                if (!owner) { svBloomOwners.RemoveAt(i); continue; }
                if (owner.svBloom == null || camera != owner.battleCamera) continue;
                if (!owner.isActiveAndEnabled) continue;
                if (owner.svBloomCrown)
                {
                    // The crown host also survives a switch or a completed faint.
                    // Only the activation shot should light a hidden crown.
                    if (!owner.stage || !owner.stage.activeInHierarchy)
                    {
                        var crown = owner.GetComponentInParent<PcTeraCrown>();
                        if (!crown || crown.host != owner || !crown.Opening) continue;
                    }
                }
                else if (!owner.Playing || owner.moveTrack == null) continue;
                if (!owner.svBloomLogged)
                {
                    owner.svBloomLogged = true;
                    Debug.Log($"[SV bloom] Violet's bloom and tone curve on {camera.name} ({(owner.svBloomCrown ? "Tera crown" : "SV move")})");
                }
                return owner;
            }
            return null;
        }

        void EndMovePost()
        {
            if (!svBloomCrown) svBloomOwners.Remove(this);
            PcSharedBundle.Release(svGradeBundle);
            svGradeBundle=null;
            if (svLogged) Debug.Log($"[SV move] {(stage ? stage.name : "move")}: screen-effect passes drawn on {svDrawnFrames} frames");
            svDrawnFrames = 0;
            if (svBlurBdsp) MoveBlur?.Invoke(false, default, 0, 0);
            svBlurBdsp = svLogged = svDrawLogged = false;
            MoveBlur = null;
            svPasses = Array.Empty<Material>();
            if (svOwner == this) svOwner = null;
        }
    }
}
