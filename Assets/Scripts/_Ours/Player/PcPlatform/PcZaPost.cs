// PC platform layer: the Z-A post chain option (Lustre extension, "mega.zapost", off by default). While a Mega Evolution,
// Primal Reversion or Battle Bond scene plays and the option is on, Legends Z-A's own post programs (converted from the
// user's dump at first start: ZaPostChain + the shader converter) replace the port's battle bloom (BattleBloom and its
// ParticleTarget display curve) and add Z-A's lens flares and tone mapping.
//
// Linear blending (with the option on, a Mega sequence camera only): BDSP renders display-encoded colour, and the converted
// particle programs encode their linear light per draw, so overlapping effects blend in display space. Z-A blends them in linear
// light. Before the transparents of the stack camera that draws the scene's effects (in battle CharaEffectCam, which draws the
// Pokemon and trainers too: everything opaque is on the picture by then), PcZaPostLinearPass decodes the picture in place (the
// chain's own `linear` program) and turns the global switch _PcLinearTarget on (ParticleTarget.LinearTarget): the converted
// programs then write linear light, those transparents blend in linear light, and the game's image effects run on that linear
// picture. The chain then starts from the picture as it is (a copy, no decode) and switches the global off again. Without the
// chain (the option off, or a pack prepared without it) the scene's effects blend in linear light too, but only within that
// camera's transparents: PcMegaLinearPass decodes before them (the pack's bloom5) and encodes after them (bloom6), so the image
// effects and the port's own glow see the display picture as before (PcMegaSequence.LinearBlend). Outside a Mega sequence the
// switch stays 0, where every converted program encodes exactly as before.
//
// Order and sizes (base = the picture's size; Z-A's renderer, documented findings):
//   linear      Lustre's adapter: the picture -> MainColor (base): decoded, or copied when the picture is linear already
//   down0..6    DownSample-k = base >> (k + 2); level 0 reads MainColor (EnableClamp), the others the level above
//   blurx/blury n = 0..6: BlurX-n = base >> (8 - n), the horizontal blur of DownSample-(6 - n); the vertical blur writes
//               BlurY-n and Blur-n and reads BlurY-(n-1) / Blur-(n-1) (levels 0 and 1: nothing bound -> black)
//   eye         RT_Histogram = BlurY-0 into the 1x1 adaptation value (kept across frames; no later program reads it)
//   lens        copy Blur-5 -> 160x90 source; bokeh sprites into a cleared base/8 target; ghosts added into Blur-6
//   composite   MainColor + Blur-6 -> RT_PfxComposite (base)
//   radial      while the scene blurs the picture: RT_PfxComposite through Z-A's radial blur (PcMegaSequence.SceneBlur) into
//               RT_PfxRadialBlur (base / 2), copied back up (the composite weight is 1 with the scenes' Offset 0)
//   combine     the 32^3 colour LUT, one draw per slice
//   tonemap     RT_PfxComposite through the LUT -> the picture (display-encoded again by the program itself)
//   fxaa        when the light record asks for it (PfxAntiAliasingMode 1) and the port's own anti-aliasing is off (no FXAA image
//               effect, no upscaler: OwnAntiAliasing): the tone mapping writes an LDR copy instead (RT_FullResTemporaryLDR) and
//               Z-A's FXAA draws it into the picture (RT_kRTPfxAAFinalResult)
// Every pass binds the game's texture slots by number (_ZaSlot<n>); the constant block (ZaPostLight) is the one ZaPostChain
// built, with row 0 (target size) filled here.
#if !SWITCH
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PcConvert;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcPlatform
{
    public sealed partial class PcMegaSequence
    {
        ShieldLightPass shieldLinear;

        void PrepareGalarLinear()
        {
            // An older import can render the original emitters until the
            // first-start upgrade supplies both display transfers.
            if (!particleShaders || QualitySettings.activeColorSpace!=ColorSpace.Gamma ||
                !particleShaders.Contains("galar_decode") || !particleShaders.Contains("galar_encode") ||
                !SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf)) return;
            var decode=particleShaders.LoadAsset<Shader>("galar_decode");
            var encode=particleShaders.LoadAsset<Shader>("galar_encode");
            if (!decode || !encode || !decode.isSupported || !encode.isSupported) return;
            var layers=effects.Where(f=>f.Renderer && f.Source!=null &&
                GalarScreen.LinearEmitter(f.Source.DrawPath,f.Renderer.forceRenderingOff)).ToArray();
            var bloom=ShieldBloom.Create(this);
            if (layers.Length==0 && bloom==null) return;
            shieldLinear=new ShieldLightPass(layers,Own(new Material(decode)),Own(new Material(encode)),bloom) { Rims=DrawGalarRims };
            foreach (var fx in layers)
            {
                if (fx.Program.Instances>0) fx.Material.enableInstancing=true;
                fx.Renderer.forceRenderingOff=true;
            }
        }

        internal static void EnqueueGalar(ScriptableRenderer renderer,Camera stackBase,Camera camera)
        {
            foreach (var owner in shotOwners)
                if (owner && owner.Playing && owner.shieldLinear!=null && owner.battleCamera==stackBase &&
                    PcZaPostFeature.DecodeCamera(stackBase,owner.gameObject.layer,true)==camera)
                    renderer.EnqueuePass(owner.shieldLinear);
        }

        // Only the reserved emitters see the linear target. Neither the
        // trainers nor the independent transparent paths are encoded twice.
        internal Func<bool> GalarBloomEnabled;

        // Shield combines the seven filtered images before the display transfer.
        // Never also run the host bloom pyramid on this camera's output.
        public static bool GalarBloomDrawn(Camera camera)
        {
            foreach (var owner in shotOwners)
                if (owner && owner.Playing && owner.battleCamera==camera &&
                    owner.shieldLinear?.BloomFrame==Time.frameCount) return true;
            return false;
        }

        sealed class ShieldBloom
        {
            readonly PcMegaSequence owner;
            readonly Material extract,combine,display,copy;
            readonly Material[] blur=new Material[14];
            readonly RTHandle[] levels=new RTHandle[7],scratch=new RTHandle[7];
            RTHandle sum,half;
            GalarGlare.Plan plan;
            int width,height;

            internal bool Enabled=>owner.GalarBloomEnabled?.Invoke()==true;

            internal static ShieldBloom Create(PcMegaSequence owner)
            {
                if (owner.shieldGlare==null || !owner.shieldGlare.Preset.TryBloom(out var first)) return null;
                var shaders=new Dictionary<GalarGlare.Pass,Shader>();
                foreach (var id in new[]{first,GalarGlare.Pass.Copy,GalarGlare.Pass.Blur3,GalarGlare.Pass.Blur5,
                    GalarGlare.Pass.Combine7,GalarGlare.Pass.Linear})
                {
                    string key=GalarGlare.Asset(id);
                    if (!owner.particleShaders.Contains(key)) return null;
                    var shader=owner.particleShaders.LoadAsset<Shader>(key);
                    if (!shader || !shader.isSupported) return null;
                    shaders.Add(id,shader);
                }
                return new ShieldBloom(owner,first,shaders);
            }

            ShieldBloom(PcMegaSequence owner,GalarGlare.Pass first,Dictionary<GalarGlare.Pass,Shader> shaders)
            {
                this.owner=owner;
                Material Make(GalarGlare.Pass id)=>owner.Own(new Material(shaders[id]));
                extract=Make(first);
                copy=Make(GalarGlare.Pass.Copy);
                copy.SetVector("_GalarC14",Vector4.one);
                combine=Make(GalarGlare.Pass.Combine7);
                display=Make(GalarGlare.Pass.Linear);
                // Shader 1905, default dither disabled. All targets use the whole viewport.
                display.SetTexture("_GalarTex2",Texture2D.blackTexture);
                for (int i=2;i<=5;i++) display.SetVector("_GalarUv"+i,new Vector4(1,1,0,0));
                display.SetVector("_GalarC10",new Vector4(1f/2.2f,0,0,0));
                display.SetVector("_GalarC15",new Vector4(0,0,0,1));
                display.SetVector("_GalarC46",new Vector4(2,-1,0,0));
                display.SetVector("_GalarC47",new Vector4(.5f,0,0,0));
                display.SetVector("_GalarC48",new Vector4(2,-1,0,1));
                display.SetVector("_GalarC49",new Vector4(.5f,0,0,0));
                // Each recorded blit must retain its own axis and texel offsets.
                for (int i=0;i<blur.Length;i++) blur[i]=Make(i<2 ? GalarGlare.Pass.Blur3 : GalarGlare.Pass.Blur5);
            }

            static Vector4 Vec(System.Numerics.Vector4 v)=>new Vector4(v.X,v.Y,v.Z,v.W);
            static readonly int[] Factors=Enumerable.Range(14,7).Select(i=>Shader.PropertyToID("_GalarC"+i)).ToArray();

            // The glare reads the target the effects are drawn into (the PPFX node is handed the target it gives
            // PostFogPath, R11G11B10F), with everything above white. A picture that ends at white leaves a hot cloud its
            // clipped colours in flat patches (Behemoth Blade) and an inverted key its green (Thunderous Kick).
            internal void Prepare(int w,int h)
            {
                if (width==w && height==h && sum!=null && sum.rt) return;
                plan=new GalarGlare.Plan(w,h,owner.shieldGlare);
                half=PcZaPostTextures.Get("Shield prefilter",(w+1)/2,(h+1)/2,GraphicsFormat.R16G16B16A16_SFloat);
                width=w; height=h;
                extract.SetVector("_GalarC13",Vec(plan.C13));
                extract.SetVector("_GalarC14",Vec(plan.C14));
                extract.SetVector("_GalarC15",Vec(plan.C15));
                display.SetVector("_GalarC14",new Vector4(plan.Exposure,1,1,0));
                for (int i=0;i<levels.Length;i++)
                {
                    var layer=plan.Layers[i];
                    RTHandle Get(string key)=>PcZaPostTextures.Get("Shield "+key+i,layer.Width,layer.Height,
                        GraphicsFormat.R16G16B16A16_SFloat);
                    levels[i]=Get("glow");
                    scratch[i]=Get("blur");
                    if (i==0) sum=Get("sum");
                    else combine.SetTexture("_GalarTex"+i,levels[i].rt);
                    for (int j=0;j<layer.Weights.Length;j++)
                    {
                        float t=layer.Offsets[j];
                        var weight=Vec(layer.Weights[j]);
                        blur[2*i].SetVector(Factors[j],weight);
                        blur[2*i+1].SetVector(Factors[j],weight);
                        blur[2*i].SetVector("_GalarC"+(62+j),new Vector4(t/layer.Width,0,0,0));
                        blur[2*i+1].SetVector("_GalarC"+(62+j),new Vector4(0,t/layer.Height,0,0));
                    }
                }
                display.SetTexture("_GalarTex1",sum.rt);
            }

            internal void Draw(CommandBuffer cmd,RTHandle scene,RTHandle output)
            {
                extract.SetVector("_GalarC16",Vec(plan.C16));
                cmd.Blit(scene,half,copy);
                cmd.Blit(half,levels[0],extract);
                for (int i=0;i<levels.Length;i++)
                {
                    combine.SetVector(Factors[i],Vector4.one*plan.Gain);
                    if (i>=2) cmd.Blit(levels[i-1],levels[i],copy);
                    cmd.Blit(i==1 ? levels[0] : levels[i],scratch[i],blur[i*2]);
                    cmd.Blit(scratch[i],levels[i],blur[i*2+1]);
                }
                cmd.Blit(levels[0],sum,combine);
                cmd.Blit(scene,output,display);
            }
        }

        sealed class ShieldLightPass : ScriptableRenderPass
        {
            readonly Effect[] layers;
            readonly Material decode,encode;
            bool logged,released;
            readonly List<Effect> ordered=new();

            readonly ShieldBloom bloom;
            // Lights on the battlers, in the linear picture and under every effect.
            internal Action<CommandBuffer> Rims;
            internal int BloomFrame { get; private set; } = -1;

            internal ShieldLightPass(Effect[] layers,Material decode,Material encode,ShieldBloom bloom)
            {
                this.bloom=bloom;
                this.layers=layers;
                this.decode=decode;
                this.encode=encode;
                renderPassEvent=RenderPassEvent.AfterRenderingTransparents;
                requiresIntermediateTexture=true;
            }

            internal void Release()
            {
                released=true;
                if (distance) Object.Destroy(distance);
                distance=null;
                foreach (var fx in layers)
                    if (fx.Renderer) fx.Renderer.forceRenderingOff=false;
            }

            // What the soft particles fade against. The pipeline's own copy for this camera (_CameraDepthTexture) reads as an
            // empty scene: the camera draws over the depth of the one below it, and its copy holds neither the field nor the
            // battlers. The depth the effects are tested against does, so it is copied right before they are drawn.
            static readonly int CameraDepth=Shader.PropertyToID("_CameraDepthTexture");
            RenderTexture distance;
            void CopyDepth(CommandBuffer cmd,RenderTexture source)
            {
                if (!source || source.antiAliasing>1 || (SystemInfo.copyTextureSupport & CopyTextureSupport.Basic)==0) return;
                if (!distance || distance.width!=source.width || distance.height!=source.height ||
                    distance.depthStencilFormat!=source.depthStencilFormat)
                {
                    if (distance) Object.Destroy(distance);
                    distance=new RenderTexture(source.width,source.height,GraphicsFormat.None,source.depthStencilFormat)
                        { name="Shield effect depth",filterMode=FilterMode.Point };
                }
                if (!distance.IsCreated() && !distance.Create()) return;
                cmd.CopyTexture(source,distance);
                cmd.SetGlobalTexture(CameraDepth,distance);
            }

            // Shield's scene target. It cannot hold a negative value, and the effects count on that: a colour key
            // below zero or a subtractive glow stops at black, and what is drawn over it starts from black.
            static GraphicsFormat? sceneFormat;
            static GraphicsFormat SceneFormat=>sceneFormat??=
                SystemInfo.IsFormatSupported(GraphicsFormat.B10G11R11_UFloatPack32,GraphicsFormatUsage.Render|GraphicsFormatUsage.Blend|GraphicsFormatUsage.Linear)
                    ? GraphicsFormat.B10G11R11_UFloatPack32 : GraphicsFormat.R16G16B16A16_SFloat;

            sealed class Data
            {
                internal ShieldLightPass Pass;
                internal TextureHandle Color,Depth;
                internal RTHandle Scene;
                internal ShieldBloom Bloom;
            }

            public override void RecordRenderGraph(RenderGraph graph,ContextContainer context)
            {
                if (released) return;
                ordered.Clear();
                // SortBanksByDepth changes the bank order as the camera moves. Insertion keeps equal queues in their order.
                foreach (var fx in layers)
                {
                    if (!MoveBackdrop.Visible(fx)) continue;
                    int queue=fx.Material.renderQueue,at=ordered.Count;
                    while (at>0 && ordered[at-1].Material.renderQueue>queue) at--;
                    ordered.Insert(at,fx);
                }
                if (bloom?.Enabled!=true && ordered.Count==0) return;
                var scene=context.Get<UniversalResourceData>();
                var color=scene.activeColorTexture;
                var depth=scene.activeDepthTexture;
                if (!color.IsValid() || !depth.IsValid()) return;
                var desc=graph.GetTextureDesc(color);
                using var builder=graph.AddUnsafePass<Data>("Shield effects",out var data);
                data.Pass=this;
                data.Color=color;
                data.Depth=depth;
                // Never pair a single-sample HDR target with multisample
                // depth. Retain normal display blending in that case.
                data.Scene=desc.msaaSamples==MSAASamples.None && graph.GetTextureDesc(depth).msaaSamples==MSAASamples.None
                    ? PcZaPostTextures.Get("Shield scene",desc.width,desc.height,SceneFormat) : null;
                if (data.Scene!=null && bloom?.Enabled==true)
                {
                    bloom.Prepare(desc.width,desc.height);
                    data.Bloom=bloom;
                    BloomFrame=Time.frameCount;
                }
                if (!logged)
                {
                    logged=true;
                    Debug.Log($"[Galar] linear effects on {context.Get<UniversalCameraData>().camera.name}, {layers.Length} emitters, linear={data.Scene!=null} glare={data.Bloom!=null}");
                }
                builder.UseTexture(color,AccessFlags.ReadWrite);
                builder.UseTexture(depth,AccessFlags.ReadWrite);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc(static (Data d,UnsafeGraphContext ctx)=>
                {
                    var cmd=CommandBufferHelpers.GetNativeCommandBuffer(ctx.cmd);
                    d.Pass.Draw(cmd,(RTHandle)d.Color,(RTHandle)d.Depth,d.Scene,d.Bloom);
                });
            }

            void Draw(CommandBuffer cmd,RTHandle color,RTHandle depth,RTHandle scene,ShieldBloom active)
            {
                if (released || !decode || !encode) return;
                CopyDepth(cmd,depth.rt);
                if (scene!=null) cmd.Blit(color,scene,decode);
                cmd.SetRenderTarget(scene??color,depth);
                cmd.SetGlobalFloat(PcZaPostFeature.LinearTarget,scene==null ? 0 : SceneFormat==GraphicsFormat.B10G11R11_UFloatPack32 ? 2 : 1);
                try
                {
                    if (scene!=null) Rims?.Invoke(cmd);
                    foreach (var fx in ordered)
                    {
                        var p=fx.Program;
                        if (p.Instances>0)
                            cmd.DrawMeshInstancedProcedural(p.Geometry,0,fx.Material,0,p.Instances);
                        else if (p.Stripe!=null) p.Stripe.Draw(cmd,p.Geometry,fx.Renderer.localToWorldMatrix);
                        else cmd.DrawMesh(p.Geometry,fx.Renderer.localToWorldMatrix,fx.Material,0,0);
                    }
                }
                finally
                {
                    cmd.SetGlobalFloat(PcZaPostFeature.LinearTarget,0);
                    if (active!=null) active.Draw(cmd,scene,color);
                    else if (scene!=null) cmd.Blit(scene,color,encode);
                }
            }
        }
    }

    /// <summary>The chain's resources for one Mega sequence: materials per pass, the constant block, the bokeh texture and
    /// the eye-adaptation value.</summary>
    public sealed class PcZaPostChain : IDisposable
    {
        // The game's texture slots each pass binds (findings: per-pass bindings). A program may sample fewer.
        static readonly Dictionary<string, int[]> Slots = new()
        {
            ["linear"] = Array.Empty<int>(), ["down0"] = new[] { 0 }, ["down"] = new[] { 0 }, ["blurx"] = new[] { 0 },
            ["blury"] = new[] { 0, 1, 2 }, ["eye"] = new[] { 0, 1 }, ["bokeh"] = new[] { 0, 16 }, ["ghost"] = new[] { 16 },
            ["composite"] = new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 }, ["combine"] = Array.Empty<int>(), ["tonemap"] = new[] { 0, 1 },
            ["fxaa"] = new[] { 0 },
        };
        internal static readonly int Picture = Shader.PropertyToID("_ZaPicture"), Slice = Shader.PropertyToID("_ZaSlice");
        internal static int Slot(int n) => Shader.PropertyToID("_ZaSlot" + n);

        readonly Dictionary<string, Material> materials = new();
        readonly List<Object> owned = new();
        GraphicsBuffer constants;
        readonly Vector4[] row0 = new Vector4[1];
        internal RenderTexture EyeValue { get; private set; }
        RTHandle eyeHandle;
        internal bool Lens => materials.ContainsKey("bokeh");
        internal bool Fxaa => materials.ContainsKey("fxaa");

        internal Material this[string pass] => materials[pass];

        /// <summary>Loads the chain from the Presentation pack (null when the pack has none: a pack prepared before the
        /// option existed). A pack that has the chain but cannot load it throws.</summary>
        internal static PcZaPostChain Load(AssetBundle shaders, Func<string, string> resolve)
        {
            if (!shaders || resolve(ZaPostChain.ProgramList) is not string list) return null;
            var chain = new PcZaPostChain();
            try
            {
                var passes = new List<string> { "linear" };
                passes.AddRange(File.ReadAllLines(list).Select(l => l.Split(' ')[0]));
                var block = File.ReadAllBytes(resolve(ZaPostChain.ConstantFile) ?? throw new FileNotFoundException(ZaPostChain.ConstantFile));
                if (block.Length != ZaPostChain.FileBytes) throw new InvalidDataException("Invalid Z-A post constants");
                var values = new Vector4[ZaPostChain.Rows];
                for (int r = 0; r < values.Length; r++)
                    values[r] = new Vector4(BitConverter.ToSingle(block, 16 * r), BitConverter.ToSingle(block, 16 * r + 4),
                        BitConverter.ToSingle(block, 16 * r + 8), BitConverter.ToSingle(block, 16 * r + 12));
                chain.constants = new GraphicsBuffer(GraphicsBuffer.Target.Constant, ZaPostChain.Rows, 16);
                chain.constants.SetData(values);
                foreach (string pass in passes)
                {
                    var shader = shaders.LoadAsset<Shader>("zapost_" + pass);
                    if (!shader || !shader.isSupported) throw new InvalidDataException("Z-A post shader zapost_" + pass + " is missing or unsupported");
                    if (!Slots.TryGetValue(pass, out var bound)) throw new InvalidDataException("Unknown Z-A post pass " + pass);
                    for (int i = 0; i < shader.GetPropertyCount(); i++)
                    {
                        string name = shader.GetPropertyName(i);
                        if (name.StartsWith("_ZaSlot", StringComparison.Ordinal) && !bound.Contains(int.Parse(name.Substring(7))))
                            throw new InvalidDataException($"zapost_{pass} samples {name}, which the chain does not bind");
                    }
                    var material = chain.Own(new Material(shader) { name = "Z-A " + pass });
                    material.SetConstantBuffer("ZaPostLight", chain.constants, 0, ZaPostChain.BlockBytes);
                    chain.materials[pass] = material;
                }
                // The composite's other slots (depth, blur source, eye value, noise, light shaft, depth of field) are not
                // sampled by the variations the chain accepts; refuse one that does.
                var composite = chain.materials["composite"].shader;
                foreach (int n in Slots["composite"].Where(n => n != 0 && n != 3))
                    if (composite.FindPropertyIndex("_ZaSlot" + n) >= 0)
                        throw new InvalidDataException("zapost_composite samples slot " + n + ", which the chain does not draw");
                if (chain.Lens)
                {
                    using var reader = new BinaryReader(File.OpenRead(resolve(ZaPostChain.BokehFile) ?? throw new FileNotFoundException(ZaPostChain.BokehFile)));
                    int width = reader.ReadInt32(), height = reader.ReadInt32();
                    if (width <= 0 || height <= 0 || width > 4096 || height > 4096 || reader.BaseStream.Length != 8 + 4L * width * height)
                        throw new InvalidDataException("Invalid Z-A bokeh texture");
                    var bokeh = chain.Own(new Texture2D(width, height, TextureFormat.RGBA32, false, true)
                        { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "Z-A bokeh" });
                    bokeh.LoadRawTextureData(reader.ReadBytes(4 * width * height));
                    bokeh.Apply(false, true);
                    chain.materials["bokeh"].SetTexture(Slot(0), bokeh);
                }
                chain.EyeValue = chain.Own(new RenderTexture(1, 1, 0, GraphicsFormat.R16G16B16A16_SFloat) { name = "Z-A eye adaptation" });
                chain.EyeValue.Create();
                chain.eyeHandle = RTHandles.Alloc(chain.EyeValue);
                return chain;
            }
            catch
            {
                chain.Dispose();
                throw;
            }
        }

        T Own<T>(T item) where T : Object { owned.Add(item); return item; }

        internal RTHandle EyeHandle => eyeHandle;

        /// <summary>Row 0 of the block: the target's size and its inverse.</summary>
        internal void Target(int width, int height)
        {
            if (row0[0].x == width && row0[0].y == height) return;
            row0[0] = new Vector4(width, height, 1f / width, 1f / height);
            constants.SetData(row0, 0, 0, 1);
        }

        public void Dispose()
        {
            eyeHandle?.Release();
            eyeHandle = null;
            constants?.Release();
            constants = null;
            foreach (var item in owned)
                if (item) Object.Destroy(item);
            owned.Clear();
            materials.Clear();
        }
    }

    /// <summary>The URP renderer feature of the option. PcGameRendererFeature (the renderer's own feature) runs it beside the
    /// game's: it enqueues the chain after the stack's image effects on the camera of a playing Mega sequence.</summary>
    public sealed class PcZaPostFeature : ScriptableRendererFeature
    {
        /// <summary>The option (PcGameOptions "mega.zapost"), installed by the game side at start (BattleBloom); read every
        /// frame, so a change applies on the next frame drawn.</summary>
        public static Func<bool> Option;
        /// <summary>Whether the port's own anti-aliasing smooths the picture (the FXAA image effect or an upscaler), installed by the
        /// game side (PcImageEffects): Z-A's FXAA pass stays out then, so edges are not smoothed twice. Read every frame.</summary>
        public static Func<bool> OwnAntiAliasing;
        static Camera enqueuedFor;
        static int enqueuedFrame = -1;

        /// <summary>Whether the chain draws `camera`'s picture this frame: the battle bloom then stays out.</summary>
        public static bool Enqueued(Camera camera) => camera != null && camera == enqueuedFor && enqueuedFrame == Time.frameCount;

        /// <summary>The global switch of the converted programs (ParticleTarget.LinearTarget): 1 while a linear picture draws.</summary>
        internal static readonly int LinearTarget = Shader.PropertyToID("_PcLinearTarget");
        // the stack base whose picture PcZaPostLinearPass made linear this frame (set when that pass records)
        internal static Camera linearFor;
        internal static int linearFrame = -1;
        internal static bool switchOn;           // the switch may still be 1 (set by a recorded decode, cleared by the chain)
        internal static bool Linear(Camera stackBase) => stackBase != null && stackBase == linearFor && linearFrame == Time.frameCount;

        PcZaPostPass toTarget, toScreen;
        PcZaPostLinearPass linear;
        PcMegaLinearPass decode, encode;

        public override void Create()
        {
            toTarget = new PcZaPostPass(false) { renderPassEvent = RenderPassEvent.AfterRendering + 11 };
            toScreen = new PcZaPostPass(true) { renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing + 1, requiresIntermediateTexture = true };
            // after the game feature's passes of the same event (its battle background tint stays in display space)
            linear = new PcZaPostLinearPass { renderPassEvent = RenderPassEvent.BeforeRenderingTransparents, requiresIntermediateTexture = true };
            decode = new PcMegaLinearPass(false) { renderPassEvent = RenderPassEvent.BeforeRenderingTransparents, requiresIntermediateTexture = true };
            // URP buckets every event below AfterRenderingTransparents (500)
            // back into a previous injection point. Encoding at 499 cancels
            // the decode before the actors and transparent effects are drawn.
            encode = new PcMegaLinearPass(true) { renderPassEvent = RenderPassEvent.AfterRenderingTransparents, requiresIntermediateTexture = true };
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            var cameraData = renderingData.cameraData;
            // A base camera starts with the switch off (a chain that did not run its last frame left it on). Cameras render one
            // after another, each submitted before the next is set up.
            if (switchOn && cameraData.renderType == CameraRenderType.Base)
            {
                Shader.SetGlobalFloat(LinearTarget, 0);
                switchOn = false;
            }
            var camera = cameraData.camera;
            var stackBase = cameraData.renderType == CameraRenderType.Overlay ? cameraData.baseCamera : camera;
            var chain = Option != null && Option() ? PcMegaSequence.ZaPost(stackBase) : null;
            if (chain == null)
            {
                // without the chain (the option off, or a pack without it) the scene's effects blend in linear light between a
                // decode and an encode around the same camera's transparents (PcMegaSequence.LinearBlend)
                var blend = PcMegaSequence.LinearBlend(stackBase);
                bool violet = blend == null;
                int layer = PcMegaSequence.EffectLayer(stackBase);
                if (violet) blend = PcMegaSequence.SvLinearBlend(stackBase, out layer) ?? PcMegaSequence.HisuiLinear(stackBase, out layer);
                if (blend != null && camera == DecodeCamera(stackBase, layer, violet))
                {
                    decode.materials = encode.materials = blend;
                    decode.stackBase = encode.stackBase = stackBase;
                    renderer.EnqueuePass(decode);
                    renderer.EnqueuePass(encode);
                }
                PcMegaSequence.EnqueueGalar(renderer,stackBase,camera);
                return;
            }
            if (camera == DecodeCamera(stackBase, PcMegaSequence.EffectLayer(stackBase)))
            {
                linear.stackBase = stackBase;
                linear.chain = chain;
                renderer.EnqueuePass(linear);
            }
            if (!cameraData.resolveFinalTarget) return;     // (the chain: the stack's last camera only)
            var pass = stackBase.targetTexture == null ? toScreen : toTarget;
            pass.stackBase = stackBase;
            pass.chain = chain;
            renderer.EnqueuePass(pass);
            enqueuedFor = stackBase;
            enqueuedFrame = Time.frameCount;
        }

        // The stack camera whose transparents blend in linear light: the last one that draws the scene's effect layer (in battle
        // CharaEffectCam, which also draws the Pokemon and trainers - decoding earlier, in the base camera, would let those opaque
        // display-encoded models land on the linear picture undecoded). Cameras before it blend as BDSP does.
        internal static Camera DecodeCamera(Camera stackBase, int layer, bool requireLayer = false)
        {
            if (layer < 0) return stackBase;
            Camera last = (stackBase.cullingMask & (1 << layer)) != 0 ? stackBase : null;
            if (stackBase.TryGetComponent<UniversalAdditionalCameraData>(out var data) && data.renderType == CameraRenderType.Base)
                foreach (var overlay in data.cameraStack)
                    if (overlay && overlay.isActiveAndEnabled && (overlay.cullingMask & (1 << layer)) != 0) last = overlay;
            return last || requireLayer ? last : stackBase;
        }

        protected override void Dispose(bool disposing)
        {
            PcZaPostPass.ReleaseHandles();
        }
    }

    /// <summary>The chain's own textures, allocated outside the render graph and kept while their size and format hold: the graph's
    /// CreateTexture(TextureDesc) and ImportTexture have one signature in URP Core built with UNITY_ENABLE_CHECKS (the editor's
    /// script assemblies: an extra caller file/line pair) and another in a player's, so the chain uses neither (as
    /// PcMegaCamera.MoveBackdrop).</summary>
    static class PcZaPostTextures
    {
        static readonly Dictionary<string, RTHandle> handles = new();

        // Every user of the pool is a battle scene: nothing of it stays allocated in the field.
        static PcZaPostTextures() => UnityEngine.SceneManagement.SceneManager.sceneUnloaded += scene =>
        {
            if (scene.name == "Battle") PcZaPostPass.ReleaseHandles();
        };

        internal static RTHandle Get(string name, int width, int height, GraphicsFormat format, int slices = 1,
            TextureDimension dimension = TextureDimension.Tex2D)
        {
            width = Mathf.Max(1, width);
            height = Mathf.Max(1, height);
            if (handles.TryGetValue(name, out var h) && h.rt != null && h.rt.width == width && h.rt.height == height &&
                h.rt.graphicsFormat == format && h.rt.dimension == dimension && h.rt.volumeDepth == slices)
                return h;
            h?.Release();
            h = RTHandles.Alloc(width, height, slices: slices, colorFormat: format, filterMode: FilterMode.Bilinear,
                wrapMode: TextureWrapMode.Clamp, dimension: dimension, useMipMap: false, name: "Z-A " + name);
            handles[name] = h;
            return h;
        }

        internal static void Release()
        {
            foreach (var h in handles.Values) h?.Release();
            handles.Clear();
        }
    }

    /// <summary>Linear blending: decodes the stack's picture in place before the effect camera's transparents and turns the global switch
    /// on (see the top of this file).</summary>
    public sealed class PcZaPostLinearPass : ScriptableRenderPass
    {
        internal Camera stackBase;
        internal PcZaPostChain chain;
        static Camera logged;

        sealed class DecodeData
        {
            public Material material;
            public MaterialPropertyBlock block;
            public TextureHandle picture;
            public RTHandle copy;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (stackBase == null || chain == null) return;
            var color = frameData.Get<UniversalResourceData>().activeColorTexture;
            if (!color.IsValid()) return;
            var desc = renderGraph.GetTextureDesc(color);
            if (logged != stackBase)
            {
                logged = stackBase;
                var stack = stackBase.GetComponent<UniversalAdditionalCameraData>()?.cameraStack;
                Debug.Log($"[PcZaPost] linear blending: {stackBase.name}, decoded before the transparents of " +
                    $"{frameData.Get<UniversalCameraData>().camera.name}; picture {desc.width}x{desc.height} {desc.format} msaa {desc.msaaSamples}; " +
                    $"layers {stackBase.cullingMask:x8}; overlays " + (stack == null ? "none" : string.Join(", ", stack.Where(c => c != null && c.isActiveAndEnabled)
                        .Select(c => $"{c.name} (layers {c.cullingMask:x8}, clear {c.clearFlags})"))));
            }
            // A multisampled picture cannot be copied for the decode; it stays display-encoded (the chain decodes it as before).
            if (desc.msaaSamples != MSAASamples.None) return;
            using (var builder = renderGraph.AddUnsafePass<DecodeData>("Z-A linear blending decode", out var data))
            {
                data.material = chain["linear"];
                data.picture = color;
                // the picture's own size and format, so CopyTexture applies
                data.copy = PcZaPostTextures.Get("display picture", desc.width, desc.height, desc.format);
                builder.UseTexture(color, AccessFlags.ReadWrite);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc(static (DecodeData d, UnsafeGraphContext ctx) =>
                {
                    var cmd = CommandBufferHelpers.GetNativeCommandBuffer(ctx.cmd);
                    // (not a copy pass: the picture can be the camera's imported target - see PcZaPostPass's linear stage)
                    cmd.CopyTexture((RTHandle)d.picture, d.copy);
                    d.block ??= new MaterialPropertyBlock();
                    d.block.Clear();
                    d.block.SetTexture(PcZaPostChain.Picture, d.copy);
                    cmd.SetRenderTarget((RTHandle)d.picture);
                    cmd.DrawProcedural(Matrix4x4.identity, d.material, 0, MeshTopology.Triangles, 3, 1, d.block);
                    cmd.SetGlobalFloat(PcZaPostFeature.LinearTarget, 1);
                });
            }
            PcZaPostFeature.linearFor = stackBase;
            PcZaPostFeature.linearFrame = Time.frameCount;
            PcZaPostFeature.switchOn = true;
        }
    }

    /// <summary>The Mega scene's linear blending without the chain (PcMegaSequence.LinearBlend): before the transparents of the
    /// camera that draws the scene's effects the picture is decoded in place (bloom5) and the converted programs' switch turned
    /// on; after them it is encoded in place again (bloom6) and the switch turned off, so the later passes see the display
    /// picture as before.</summary>
    public sealed class PcMegaLinearPass : ScriptableRenderPass
    {
        internal Camera stackBase;
        internal Material[] materials;
        readonly bool encode;
        static int decodedFrame = -1;
        static Camera decodedFor, logged;

        public PcMegaLinearPass(bool encode) => this.encode = encode;

        sealed class Data
        {
            public Material material;
            public TextureHandle picture;
            public RTHandle copy;
            public float switchValue;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (stackBase == null || materials == null) return;
            var color = frameData.Get<UniversalResourceData>().activeColorTexture;
            if (!color.IsValid()) return;
            var desc = renderGraph.GetTextureDesc(color);
            if (encode)
            {
                if (decodedFor != stackBase || decodedFrame != Time.frameCount) return;     // (nothing decoded this frame)
                decodedFor = null;
            }
            else
            {
                // A multisampled picture cannot be copied for the decode; its effects blend in display space.
                if (desc.msaaSamples != MSAASamples.None) return;
                if (logged != stackBase)
                {
                    logged = stackBase;
                    Debug.Log($"[Mega] linear blending: {stackBase.name}, the transparents of {frameData.Get<UniversalCameraData>().camera.name} " +
                        $"between a decode and an encode; picture {desc.width}x{desc.height} {desc.format}");
                }
                decodedFor = stackBase;
                decodedFrame = Time.frameCount;
            }
            using var builder = renderGraph.AddUnsafePass<Data>(encode ? "Mega linear blending encode" : "Mega linear blending decode", out var data);
            data.material = materials[encode ? 1 : 0];
            data.picture = color;
            data.copy = PcZaPostTextures.Get("display picture", desc.width, desc.height, desc.format);
            data.switchValue = encode ? 0 : 1;
            builder.UseTexture(color, AccessFlags.ReadWrite);
            builder.AllowPassCulling(false);
            builder.AllowGlobalStateModification(true);
            builder.SetRenderFunc(static (Data d, UnsafeGraphContext ctx) =>
            {
                var cmd = CommandBufferHelpers.GetNativeCommandBuffer(ctx.cmd);
                cmd.CopyTexture((RTHandle)d.picture, d.copy);
                cmd.Blit(d.copy, (RTHandle)d.picture, d.material);
                cmd.SetGlobalFloat(PcZaPostFeature.LinearTarget, d.switchValue);
            });
            PcZaPostFeature.switchOn = !encode;
        }
    }

    public sealed class PcZaPostPass : ScriptableRenderPass
    {
        internal Camera stackBase;
        internal PcZaPostChain chain;
        readonly bool screen;
        static RenderTexture importedTarget;
        static int loggedFxaa = -1;
        static RTHandle targetHandle;

        public PcZaPostPass(bool screen) => this.screen = screen;

        internal static void ReleaseHandles()
        {
            targetHandle?.Release();
            targetHandle = null;
            importedTarget = null;
            PcZaPostTextures.Release();
        }

        // One frame of the chain, recorded as one unsafe pass: every texture but the picture lives outside the graph.
        sealed class ChainData
        {
            public PcZaPostChain chain;
            public TextureHandle screenPicture;     // the camera's colour (screen), or
            public RTHandle targetPicture;          // the stack's target texture
            public bool linear, lens, fxaa;
            public Material sceneBlur;
            public int sceneBlurDivisor;
            public RTHandle main, previous, lensSource, lensBlur, composite, radialHalf, radialFull, lut, toneTarget;
            public readonly RTHandle[] down = new RTHandle[7], blurX = new RTHandle[7], blurY = new RTHandle[7], blur = new RTHandle[7];
            public readonly MaterialPropertyBlock block = new();
            public readonly RenderTargetIdentifier[] pair = new RenderTargetIdentifier[2];
        }

        // A pass of the chain: draws `pass` into target (and second, its second colour output), binding the slots it samples.
        static void Draw(CommandBuffer cmd, ChainData d, string pass, RTHandle target, RTHandle second, bool clear,
            (int slot, Texture texture)[] inputs, int vertices = 3, int instances = 1)
        {
            var material = d.chain[pass];
            d.block.Clear();
            foreach (var (slot, texture) in inputs)
                if (material.shader.FindPropertyIndex("_ZaSlot" + slot) >= 0)      // (not sampled: nothing to bind)
                    d.block.SetTexture(PcZaPostChain.Slot(slot), texture);
            if (second == null) cmd.SetRenderTarget(target);
            else
            {
                d.pair[0] = target;
                d.pair[1] = second;
                cmd.SetRenderTarget(d.pair, target);        // (depth: the first target's, which has none)
            }
            if (clear) cmd.ClearRenderTarget(false, true, Color.clear);
            cmd.DrawProcedural(Matrix4x4.identity, material, 0, MeshTopology.Triangles, vertices, instances, d.block);
        }

        static void Run(ChainData d, UnsafeGraphContext ctx)
        {
            var cmd = CommandBufferHelpers.GetNativeCommandBuffer(ctx.cmd);
            RTHandle picture = d.targetPicture ?? (RTHandle)d.screenPicture;

            // linear: the picture -> MainColor. Read with the target set explicitly, as the image effects do (PcEffectFrame.Copy:
            // a blit helper sampled a default texture there). A picture that is linear already (PcZaPostLinearPass) is copied as it is.
            cmd.SetGlobalFloat(PcZaPostFeature.LinearTarget, 0);
            if (d.linear) cmd.Blit(picture, d.main);
            else
            {
                d.block.Clear();
                d.block.SetTexture(PcZaPostChain.Picture, picture);
                cmd.SetRenderTarget(d.main);
                cmd.DrawProcedural(Matrix4x4.identity, d.chain["linear"], 0, MeshTopology.Triangles, 3, 1, d.block);
            }

            // bloom chain
            for (int k = 0; k < 7; k++)
                Draw(cmd, d, k == 0 ? "down0" : "down", d.down[k], null, false, new (int, Texture)[] { (0, k == 0 ? d.main : d.down[k - 1]) });
            for (int n = 0; n < 7; n++)
            {
                Draw(cmd, d, "blurx", d.blurX[n], null, false, new (int, Texture)[] { (0, d.down[6 - n]) });
                Draw(cmd, d, "blury", d.blurY[n], d.blur[n], false, new (int, Texture)[]
                    { (0, d.blurX[n]), (1, n >= 2 ? d.blurY[n - 1] : Texture2D.blackTexture), (2, n >= 2 ? d.blur[n - 1] : Texture2D.blackTexture) });
            }

            // eye adaptation: RT_Histogram (BlurY-0) into the kept 1x1 value, against a copy of last frame's
            cmd.CopyTexture(d.chain.EyeHandle, d.previous);
            Draw(cmd, d, "eye", d.chain.EyeHandle, null, false, new (int, Texture)[] { (0, d.blurY[0]), (1, d.previous) });

            // lens flares: the quarter bloom -> 160x90 source -> bokeh sprites -> ghosts added into BloomSourceHalf (Blur-6)
            if (d.lens)
            {
                cmd.Blit(d.blur[5], d.lensSource);
                Draw(cmd, d, "bokeh", d.lensBlur, null, true, new (int, Texture)[] { (16, d.lensSource) }, 6, (160 / 2) * (90 / 2));
                Draw(cmd, d, "ghost", d.blur[6], null, false, new (int, Texture)[] { (16, d.lensBlur) }, 6, 8);
            }

            Draw(cmd, d, "composite", d.composite, null, false, new (int, Texture)[] { (0, d.main), (3, d.blur[6]) });

            // radial blur: the scene's (PcMegaSequence.SceneBlur, Z-A's program) from RT_PfxComposite into RT_PfxRadialBlur at
            // 1/divisor size, composited back at full size (weight 1: Offset 0) before the tone mapping
            var composite = d.composite;
            if (d.sceneBlur != null)
            {
                cmd.Blit(composite, d.radialHalf, d.sceneBlur);
                cmd.Blit(d.radialHalf, d.radialFull);
                PcMegaSequence.SceneBlurDrawn();
                composite = d.radialFull;
            }

            // the 32^3 colour LUT, one draw per slice
            var combine = d.chain["combine"];
            for (int s = 0; s < 32; s++)
            {
                cmd.SetRenderTarget(d.lut, 0, CubemapFace.Unknown, s);
                d.block.Clear();
                d.block.SetVector(PcZaPostChain.Slice, new Vector4(s + 1, 0, 0, 0));        // the program's layer: slice + 1
                cmd.DrawProcedural(Matrix4x4.identity, combine, 0, MeshTopology.Triangles, 3, 1, d.block);
            }

            // tonemap: RT_PfxComposite through the LUT -> the picture, or -> an LDR copy that Z-A's FXAA then draws into the picture
            Draw(cmd, d, "tonemap", d.fxaa ? d.toneTarget : picture, null, false, new (int, Texture)[] { (0, composite), (1, d.lut) });
            // fxaa: the LDR copy -> the picture (Z-A's program reads its luma from green, on display-encoded colour)
            if (d.fxaa) Draw(cmd, d, "fxaa", picture, null, false, new (int, Texture)[] { (0, d.toneTarget) });
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (stackBase == null || chain == null) return;
            TextureHandle screenPicture = TextureHandle.nullHandle;
            int width, height;
            if (screen)
            {
                screenPicture = frameData.Get<UniversalResourceData>().activeColorTexture;
                if (!screenPicture.IsValid()) return;
                var desc = renderGraph.GetTextureDesc(screenPicture);
                width = desc.width;
                height = desc.height;
            }
            else
            {
                var rt = stackBase.targetTexture;
                if (rt == null) return;
                if (rt != importedTarget || targetHandle == null)
                {
                    targetHandle?.Release();
                    targetHandle = RTHandles.Alloc(rt);
                    importedTarget = rt;
                }
                width = rt.width;
                height = rt.height;
            }
            chain.Target(width, height);

            bool fxaa = chain.Fxaa && PcZaPostFeature.OwnAntiAliasing != null && !PcZaPostFeature.OwnAntiAliasing();
            if (chain.Fxaa && loggedFxaa != (fxaa ? 1 : 0))
            {
                loggedFxaa = fxaa ? 1 : 0;
                Debug.Log("[PcZaPost] Z-A FXAA " + (fxaa ? "draws the picture" : "stays out: the port's own anti-aliasing is on"));
            }

            using var builder = renderGraph.AddUnsafePass<ChainData>("Z-A post chain", out var data);
            const GraphicsFormat Half = GraphicsFormat.R16G16B16A16_SFloat;
            RTHandle Texture(string name, int w, int h) => PcZaPostTextures.Get(name, w, h, Half);
            data.chain = chain;
            data.screenPicture = screenPicture;
            data.targetPicture = screen ? null : targetHandle;
            // (MainColor is half float either way: a half holds every value of the picture's 11/10-bit floats exactly)
            data.linear = PcZaPostFeature.Linear(stackBase);
            data.main = Texture("MainColor", width, height);
            for (int k = 0; k < 7; k++) data.down[k] = Texture("DownSample-" + k, width >> (k + 2), height >> (k + 2));
            for (int n = 0; n < 7; n++)
            {
                int shift = 8 - n;
                data.blurX[n] = Texture("BlurX-" + n, width >> shift, height >> shift);
                data.blurY[n] = Texture("BlurY-" + n, width >> shift, height >> shift);
                data.blur[n] = Texture("Blur-" + n, width >> shift, height >> shift);
            }
            data.previous = Texture("EyeAdaptation previous", 1, 1);
            data.lens = chain.Lens;
            if (data.lens)
            {
                data.lensSource = Texture("LensFlareSource", 160, 90);
                data.lensBlur = Texture("LensFlareBlur", width / 8, height / 8);
            }
            data.composite = Texture("PfxComposite", width, height);
            data.sceneBlur = PcMegaSequence.SceneBlur(stackBase);
            if (data.sceneBlur != null)
            {
                int d = PcMegaSequence.SceneBlurDivisor;
                data.radialHalf = Texture("PfxRadialBlur", width / d, height / d);
                data.radialFull = Texture("PfxComposite radial", width, height);
            }
            data.lut = PcZaPostTextures.Get("PfxLut", 32, 32, Half, 32, TextureDimension.Tex3D);
            data.fxaa = fxaa;
            if (fxaa) data.toneTarget = PcZaPostTextures.Get("FullResTemporaryLDR", width, height, GraphicsFormat.R8G8B8A8_UNorm);

            if (screen) builder.UseTexture(screenPicture, AccessFlags.ReadWrite);
            builder.AllowPassCulling(false);                // (the stack's target texture is outside the graph)
            builder.AllowGlobalStateModification(true);
            builder.SetRenderFunc(static (ChainData d, UnsafeGraphContext ctx) => Run(d, ctx));
            PcZaPostFeature.switchOn = false;
        }
    }
}
#endif
