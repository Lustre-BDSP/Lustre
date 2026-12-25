// PC platform layer: the battle arena's own environment probe for SV effect models.
//
// Violet lights an effect model (912 Hard Press's plates, 747's berry) with the loaded scene's DiffuseProbe/SpecularProbe
// (those of the area resource) and only falls back to its default
// pair (env/master/master/probemain_*) when no scene probe is loaded. Those scene probes are captures of the
// area itself, so Hard Press's plates mirror the snow field around them. BDSP's battle scene has no reflection probe (the
// default reflection is a black cube, 0 ReflectionProbes) and its ambient is a flat SH, so the move folder's default pair was
// all we had: about 0.005 linear, a slate plate even after scaling it to Unity's untouched default ambient.
//
// Here the arena is captured the way an area probe is made: a cube of the static scene (no skinned bodies, no particles,
// nothing of the move) from the middle of the two battlers. The specular probe is that cube decoded to linear light with its
// mip chain; the diffuse probe is its cosine-weighted irradiance (order-2 spherical harmonics) divided by pi. The probe's level
// is the arena's own, so the program's indirect weight (c4 row 26, IBLWeight's default 1) stays 1.
//
// One probe serves the whole battle: it is captured when the battle's move list first opens (Mega.MegaUi ->
// PcMegaSequence.PrewarmArenaProbe), or when a user asks first (912's plates, the Tera crystal or orb), and
// kept while the arena's light stays the same (the battle camera, the sun, its colour, intensity and direction, the ambient
// SH); a change of any of them captures again. The capture never runs in the frame that asks for it: it starts the next frame
// and renders three faces a frame, read back without waiting for the GPU, and the probe is built when the six faces are in.
// A move waits for it with its binding (PcMovePlayback.BindSome). Field tints and stage lights of a move are applied only
// while the battle camera renders, so the capture sees the arena's own light.
//
// Lustre choices (no source value): the capture point (midway between the battlers' bounds centres; the Terastallized
// Pokemon's centre when its crystal or orb asks first), one probe per battle and light, the moment it is taken,
// the cube size (64, the size of Violet's probes) and box-filtered mips (Violet's probes carry a prefiltered chain).
#if !SWITCH
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;
using M = PcConvert.SceneProbeMath;
using N = System.Numerics.Vector3;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcPlatform
{
    internal sealed class PcSceneProbe
    {
        internal const int Size=64, Levels=7, DiffuseSize=16;
        internal Cubemap Specular { get; private set; }
        internal Cubemap Diffuse { get; private set; }
        // The diffuse probe's mean over the six axes / pi: what the converted program's probeGain() divides by, so the
        // program's indirect weight comes out 1 (the probe already carries the arena's level).
        internal Vector3 Ambient { get; private set; }

        static readonly CubemapFace[] Faces={CubemapFace.PositiveX,CubemapFace.NegativeX,CubemapFace.PositiveY,
            CubemapFace.NegativeY,CubemapFace.PositiveZ,CubemapFace.NegativeZ};

        // The battle's probe, the light it was captured under, the capture under way, and probes replaced in this battle
        // (materials of a running effect can still hold them; they go when the battle does).
        static PcSceneProbe current;
        static Lighting currentLight;
        static Capture running;
        static readonly List<PcSceneProbe> retired=new();

        static PcSceneProbe() => SceneManager.sceneUnloaded+=_=>Forget();

        readonly struct Lighting : IEquatable<Lighting>
        {
            readonly Camera camera;
            readonly Light sun;
            readonly Color color;
            readonly float intensity;
            readonly Quaternion rotation;
            readonly SphericalHarmonicsL2 ambient;

            internal Lighting(Camera battle)
            {
                camera=battle;
                sun=RenderSettings.sun;
                color=sun ? sun.color : default;
                intensity=sun ? sun.intensity : 0;
                rotation=sun ? sun.transform.rotation : Quaternion.identity;
                ambient=RenderSettings.ambientProbe;
            }

            internal bool Alive => camera;
            public bool Equals(Lighting o) => camera==o.camera && sun==o.sun && color==o.color && intensity==o.intensity &&
                rotation==o.rotation && ambient==o.ambient;
            public override bool Equals(object o) => o is Lighting l && Equals(l);
            public override int GetHashCode() => HashCode.Combine(color,intensity,rotation);
        }

        /// <summary>The battle's arena probe when one was captured under the arena's present light, else null.</summary>
        internal static PcSceneProbe Ready(Camera battle)
        {
            Forget();
            return current!=null && currentLight.Equals(new Lighting(battle)) ? current : null;
        }

        /// <summary>Calls ready with the battle's arena probe: at once when one matches the arena's present light, else when the
        /// capture this starts (or the one under way) is done, from the next frame on. ready gets null when the capture fails.
        /// leaveOut: roots whose renderers stay out of the capture (the move's stage; battlers are left out anyway).</summary>
        internal static void Request(Camera battle,Vector3 centre,IEnumerable<Transform> leaveOut,Action<PcSceneProbe> ready)
        {
            var probe=Ready(battle);
            if (probe!=null) { ready(probe); return; }
            if (!battle) throw new InvalidOperationException("No battle camera for the arena probe");
            if (!running || !running.Matches(battle)) running=Capture.Start(battle,centre);
            running.Add(leaveOut,ready);
        }

        /// <summary>The battle's arena probe in this frame: the matching one, else the capture finished at once (every face
        /// rendered and read back now). Only for paths that bind at once and have no later frame to wait in.</summary>
        internal static PcSceneProbe Now(Camera battle,Vector3 centre,IEnumerable<Transform> leaveOut)
        {
            var probe=Ready(battle);
            if (probe!=null) return probe;
            if (!battle) throw new InvalidOperationException("No battle camera for the arena probe");
            if (!running || !running.Matches(battle)) running=Capture.Start(battle,centre);
            running.Add(leaveOut,null);
            running.Finish();
            return Ready(battle) ?? throw new InvalidOperationException("The arena probe could not be captured");
        }

        /// <summary>Binds the probe pair to a converted effect program (Violet's DiffuseProbe/SpecularProbe slots) and sets
        /// _Ambient (rgb; its w, the colour-space flag, is kept) so that the program's probeGain() is 1.</summary>
        internal void Bind(Material mat)
        {
            var a=mat.GetVector("_Ambient");
            mat.SetVector("_Ambient",new Vector4(Ambient.x,Ambient.y,Ambient.z,a.w));
            if (mat.HasProperty("_EffectEnvironment")) mat.SetTexture("_EffectEnvironment",Specular);
            mat.SetTexture("_EffectDiffuse",Diffuse);
        }

        // The battle is over (its camera is gone): its probes go too.
        static void Forget()
        {
            if (current==null || currentLight.Alive) return;
            foreach (var p in retired.Append(current)) p.Release();
            retired.Clear();
            current=null;
        }

        void Release()
        {
            if (Specular) Object.Destroy(Specular);
            if (Diffuse) Object.Destroy(Diffuse);
        }

        static void Install(PcSceneProbe probe,Lighting light)
        {
            Forget();
            if (current!=null) retired.Add(current);
            current=probe;
            currentLight=light;
        }

        static bool Diag => PcSettingsIni.Get("probe_diag")=="1";      // TEST-ONLY timing and face dumps

        /// <summary>A capture under way: three faces a frame from the frame after it starts (LateUpdate), each read back without
        /// waiting; the probe is built in the frame the last read-back is in. Lives in the battle's scene, so it ends with it.</summary>
        sealed class Capture : MonoBehaviour
        {
            Camera view,source;
            internal bool Matches(Camera battle) => light.Equals(new Lighting(battle));
            bool completed;
            readonly bool[] pending=new bool[6];
            Vector3 centre;
            Lighting light;
            int startFrame,face;
            readonly RenderTexture[] targets=new RenderTexture[6];
            readonly AsyncGPUReadbackRequest[] reads=new AsyncGPUReadbackRequest[6];
            string readError;
            readonly Color32[][] pixels=new Color32[6][];
            readonly List<Transform> leaveOut=new();
            readonly List<Action<PcSceneProbe>> waiting=new();
            double spent;
            // Faces rendered a frame: about 1-1.5 ms of main-thread time each on the b2 player (912, 2026-12-19), so three keep
            // a frame near 4 ms while the read-backs come in two frames sooner than one a frame.
            const int FacesPerFrame=3;
            int hiddenCount;

            internal static Capture Start(Camera battle,Vector3 centre)
            {
                var holder=new GameObject("Lustre arena probe");
                SceneManager.MoveGameObjectToScene(holder,battle.gameObject.scene);
                var view=holder.AddComponent<Camera>();
                view.enabled=false;
                view.cullingMask=battle.cullingMask;
                view.clearFlags=battle.clearFlags;
                view.backgroundColor=battle.backgroundColor;
                view.nearClipPlane=Mathf.Min(battle.nearClipPlane,.05f);
                view.farClipPlane=battle.farClipPlane;
                view.allowHDR=false;
                view.allowMSAA=false;
                view.fieldOfView=90;
                view.aspect=1;
                holder.transform.position=centre;
                var capture=holder.AddComponent<Capture>();
                capture.view=view;
                capture.source=battle;
                capture.centre=centre;
                capture.light=new Lighting(battle);
                capture.startFrame=Time.frameCount+1;
                return capture;
            }

            internal void Add(IEnumerable<Transform> roots,Action<PcSceneProbe> ready)
            {
                leaveOut.AddRange(roots.Where(t=>t));
                if (ready!=null) waiting.Add(ready);
            }

            void LateUpdate()
            {
                if (completed || Time.frameCount<startFrame) return;
                if (!source || !Matches(source)) { Done(null); return; }
                var clock=Stopwatch.StartNew();
                string step;
                try
                {
                    if (face<6)
                    {
                        step="faces "+face;
                        for (int n=0;n<FacesPerFrame && face<6;n++) Render(face++);
                        step+="-"+(face-1);
                    }
                    else if (readError!=null) throw new InvalidOperationException(readError);
                    else if (pixels.All(p=>p!=null)) { step="build"; Build(); }
                    else return;
                }
                catch (Exception e) { Fail(e); return; }
                spent+=clock.Elapsed.TotalMilliseconds;
                if (Diag) Debug.Log($"[SV move] probe_diag: arena probe {step}, frame {Time.frameCount}, {clock.Elapsed.TotalMilliseconds:F2} ms");
            }

            /// <summary>Every step left, in this frame.</summary>
            internal void Finish()
            {
                try
                {
                    var clock=Stopwatch.StartNew();
                    while (face<6) Render(face++);
                    for (int f=0;f<6;f++) if (pixels[f]==null) reads[f].WaitForCompletion();       // (runs Received)
                    if (readError!=null) throw new InvalidOperationException(readError);
                    Build();
                    spent+=clock.Elapsed.TotalMilliseconds;
                }
                catch (Exception e) { Fail(e); }
            }

            void Render(int f)
            {
                var hidden=new List<Renderer>();
                foreach (var r in Object.FindObjectsByType<Renderer>())
                    if (!r.forceRenderingOff && (r is SkinnedMeshRenderer or ParticleSystemRenderer or TrailRenderer or LineRenderer ||
                        r.GetComponentInParent<PcBattleModel>(true) || leaveOut.Any(t=>t && r.transform.IsChildOf(t))))
                    {
                        r.forceRenderingOff=true;
                        hidden.Add(r);
                    }
                hiddenCount=Math.Max(hiddenCount,hidden.Count);
                try
                {
                    // Camera.RenderToCubemap draws every face the same under URP (seen in a b2 player: six identical floor
                    // views), so each face is its own render request. The view looks along the face's axis with the up vector
                    // that puts SceneProbeMath.Direction's rows (top to bottom) and columns on the picture.
                    var forward=M.Direction(f,Size/2,Size/2,Size+1);
                    var top=M.Direction(f,Size/2,0,Size+1);
                    view.transform.rotation=Quaternion.LookRotation(new Vector3(forward.X,forward.Y,forward.Z),new Vector3(top.X,top.Y,top.Z));
                    targets[f]=new RenderTexture(Size,Size,24,RenderTextureFormat.ARGB32);
                    var request=new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest{destination=targets[f]};
                    if (!RenderPipeline.SupportsRenderRequest(view,request))
                        throw new InvalidOperationException("The arena probe could not be captured");
                    RenderPipeline.SubmitRenderRequest(view,request);
                }
                finally
                {
                    foreach (var r in hidden) if (r) r.forceRenderingOff=false;
                }
                // Read back in the target's own format (a converting read-back of the sRGB target fails on Vulkan): its raw
                // 8-bit values, as ReadPixels gave them. The data is valid only in the frame the read-back completes, so the
                // callback copies it then (a request read frames later reports an error).
                if (SystemInfo.supportsAsyncGPUReadback)
                {
                    var format=targets[f].graphicsFormat;
                    if (GraphicsFormatUtility.GetBlockSize(format)!=4 || GraphicsFormatUtility.GetComponentCount(format)!=4)
                        throw new InvalidOperationException("Unexpected arena probe format "+format);
                    int face=f;
                    pending[f]=true;
                    reads[f]=AsyncGPUReadback.Request(targets[f],0,format,request=>Received(face,format,request));
                }
                else
                {
                    var read=new Texture2D(Size,Size,TextureFormat.RGBA32,false);
                    var previous=RenderTexture.active;
                    RenderTexture.active=targets[f];
                    read.ReadPixels(new Rect(0,0,Size,Size),0,0,false);
                    RenderTexture.active=previous;
                    pixels[f]=read.GetPixels32();
                    Object.Destroy(read);
                }
            }

            // A face's read-back is in: its pixels as RGBA (BGRA storage swapped).
            void Received(int f,GraphicsFormat format,AsyncGPUReadbackRequest request)
            {
                pending[f]=false;
                if (completed) return;
                if (request.hasError) { readError??="The arena probe could not be read back ("+format+")"; return; }
                var data=request.GetData<Color32>().ToArray();
                if (format is GraphicsFormat.B8G8R8A8_SRGB or GraphicsFormat.B8G8R8A8_UNorm)
                    for (int i=0;i<data.Length;i++) (data[i].r,data[i].b)=(data[i].b,data[i].r);
                pixels[f]=data;
            }

            void Build()
            {
                var faces=new Color[6][];
                var linear=new N[6][];
                string dump=Diag ? PcSettingsIni.Get("probe_dump") : null;     // TEST-ONLY: the six faces as PNG
                for (int f=0;f<6;f++)
                {
                    var bottomUp=pixels[f];         // (rows bottom to top, as Unity reads a render target)
                    faces[f]=new Color[Size*Size];
                    linear[f]=new N[Size*Size];
                    // The face pixels, rows top to bottom, decoded to linear light (BDSP draws display-encoded values).
                    for (int y=0;y<Size;y++)
                        for (int x=0;x<Size;x++)
                        {
                            var c=bottomUp[(Size-1-y)*Size+x];
                            var l=new N(M.Linear(c.r/255f),M.Linear(c.g/255f),M.Linear(c.b/255f));
                            linear[f][y*Size+x]=l;
                            faces[f][y*Size+x]=new Color(l.X,l.Y,l.Z,1);
                        }
                    if (!string.IsNullOrEmpty(dump))
                    {
                        var image=new Texture2D(Size,Size,TextureFormat.RGBA32,false);
                        image.SetPixels32(bottomUp);
                        image.Apply(false);
                        Directory.CreateDirectory(dump);
                        File.WriteAllBytes(System.IO.Path.Combine(dump,$"face{f}.png"),image.EncodeToPNG());
                        Object.Destroy(image);
                    }
                }
                var probe=new PcSceneProbe();
                probe.Specular=new Cubemap(Size,TextureFormat.RGBAHalf,true){name="Lustre arena probe (specular)"};
                for (int f=0;f<6;f++) probe.Specular.SetPixels(faces[f],Faces[f]);
                probe.Specular.Apply(true,true);
                var sh=M.Project(linear,Size);
                probe.Diffuse=new Cubemap(DiffuseSize,TextureFormat.RGBAHalf,false){name="Lustre arena probe (diffuse)"};
                for (int f=0;f<6;f++)
                {
                    var irradiance=new Color[DiffuseSize*DiffuseSize];
                    for (int y=0;y<DiffuseSize;y++)
                        for (int x=0;x<DiffuseSize;x++)
                        {
                            var e=M.DiffuseAt(sh,M.Direction(f,x,y,DiffuseSize));
                            irradiance[y*DiffuseSize+x]=new Color(e.X,e.Y,e.Z,1);
                        }
                    probe.Diffuse.SetPixels(irradiance,Faces[f]);
                }
                probe.Diffuse.Apply(false,true);
                var ambient=M.Ambient(sh);
                probe.Ambient=new Vector3(ambient.X,ambient.Y,ambient.Z);
                var mean=sh[0]*.282095f;
                Install(probe,light);
                Debug.Log($"[SV move] arena probe at {centre}: mean radiance ({mean.X:F3},{mean.Y:F3},{mean.Z:F3}) linear, " +
                    $"{hiddenCount} moving or move renderers left out, frames {startFrame}-{Time.frameCount}, {spent:F1} ms on the main thread before this step");
                if (Diag && PcSettingsIni.Get("probe_cost")=="1") Cost();
                Done(probe);
            }

            // TEST-ONLY (probe_diag=1 with probe_cost=1): one face rendered and read back with the GPU idle before it, six
            // times: submit time and the wait for the GPU, an upper bound of a face's GPU time. Adds a hitch of its own.
            void Cost()
            {
                var target=new RenderTexture(Size,Size,24,RenderTextureFormat.ARGB32);
                try
                {
                    AsyncGPUReadback.Request(target,0,target.graphicsFormat).WaitForCompletion();       // (the GPU's queue drained first)
                    var log=new System.Text.StringBuilder("[SV move] probe_diag: arena probe cost per face (submit + GPU wait, ms):");
                    for (int f=0;f<6;f++)
                    {
                        var clock=Stopwatch.StartNew();
                        var forward=M.Direction(f,Size/2,Size/2,Size+1);
                        var top=M.Direction(f,Size/2,0,Size+1);
                        view.transform.rotation=Quaternion.LookRotation(new Vector3(forward.X,forward.Y,forward.Z),new Vector3(top.X,top.Y,top.Z));
                        RenderPipeline.SubmitRenderRequest(view,new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest{destination=target});
                        double submit=clock.Elapsed.TotalMilliseconds;
                        AsyncGPUReadback.Request(target,0,target.graphicsFormat).WaitForCompletion();
                        log.Append($" {submit:F2}+{clock.Elapsed.TotalMilliseconds-submit:F2}");
                    }
                    Debug.Log(log.ToString());
                }
                finally
                {
                    target.Release();
                    Object.Destroy(target);
                }
            }

            void Fail(Exception e)
            {
                Debug.LogWarning("[SV move] The arena probe could not be captured: "+e.Message);
                Done(null);
            }

            void ReleaseTargets()
            {
                for (int i=0;i<targets.Length;i++)
                {
                    var target=targets[i];
                    if (!target) continue;
                    if (pending[i] && !reads[i].done) reads[i].WaitForCompletion();
                    targets[i]=null;
                    target.Release();
                    Object.Destroy(target);
                }
            }

            void OnDestroy()
            {
                if (running==this) running=null;
                completed=true;
                waiting.Clear();
                ReleaseTargets();
            }

            void Done(PcSceneProbe probe)
            {
                if (completed) return;
                completed=true;
                if (running==this) running=null;
                var ready=waiting.ToArray();
                waiting.Clear();
                ReleaseTargets();
                Destroy(gameObject);
                foreach (var r in ready)
                {
                    try { r(probe); }
                    catch (Exception e) { Debug.LogWarning("[SV move] arena probe user failed: "+e); }
                }
            }
        }
    }
}
#endif
