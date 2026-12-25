#if !SWITCH
// PC platform layer: the water options' run-time side (PcWaterOptions: Water Reflections, Water Quality).
//
// The game's water is three shader families:
//   Delphis/Map/FlowmapBumpWater  lakes, ponds, rivers, cave pools        -> Hidden/Lustre/WaterBump
//   Delphis/Map/FlowmapWater      the sea (Route 213, Sunyshore, Canalave) -> Hidden/Lustre/WaterFlow
//   Delphis/Map/Water             SeaWater_01, the Grand Underground       -> Hidden/Lustre/WaterGrab
// The Lustre shaders are clean-room replacements that keep each family's look and add the planar reflection and the
// Realistic look (Water Quality), switched by globals. While either option is on, the WATER materials of those families get the Lustre shader
// (the material keeps its values: same property names) and get their own shader back when both are at their default - so the
// default is the game's own shader, untouched. Until a Lustre shader exists in the build (Shader.Find null) its family keeps the
// game shader.
//
// Which materials are water: one of the three shaders, a blue water colour (_WaterColor blue above red and at least green - the
// lava materials of the same shaders are orange) and a flat, horizontal renderer (bounds height under a fifth of its width - the
// crystals of Map/Water are not). A material that fails once stays the game's.
//
// Water Reflections On: once per frame, before rendering (Application.onBeforeRender, as MirrorPlane under URP), the main camera's
// view mirrored in the height of the visible water covering most of the view is rendered into one texture (_PcWaterReflTex; the
// reflected view matrix, an oblique near plane at the water so nothing below it shows, inverted culling through PcUrpCameras jobs;
// water and the WaterInteraction ripple plane hidden from it). Size: half the 3D view's resolution; Mirror Reflections High = the
// full 3D view (PcQualityOptions), at most 2048 on the long side. The shaders sample it in screen space where the water is at that
// height (_PcWaterReflPlane.x) and keep their own reflection colour elsewhere and where the mirrored view saw nothing (black).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PcPlatform
{
    public static class PcWater
    {
        static readonly string[] GameShaders = { "Delphis/Map/FlowmapBumpWater", "Delphis/Map/FlowmapWater", "Delphis/Map/Water" };
        static readonly string[] OurShaders = { "Hidden/Lustre/WaterBump", "Hidden/Lustre/WaterFlow", "Hidden/Lustre/WaterGrab" };
        const string RipplePlaneShader = "Delphis/WaterSimulation/WaterSurface";     // WaterInteraction: hidden from the reflection only
        const int HideOnly = 3;
        const float ScanSeconds = 10f;              // a new renderer snapshot this often (and 0.3 s, 1.8 s, 3.3 s after a zone change or a
                                                    // finished field load - when the areas, and their water, come and go) ...
        const int ScanSlice = 1500;                 // ... looked through this many renderers per frame (verdicts cached per renderer)
        const float ClipOffset = 0.05f;             // the oblique near plane this far above the water (no water-line seam)

        static readonly int IdReflOn = Shader.PropertyToID("_PcWaterReflOn");
        static readonly int IdReflTex = Shader.PropertyToID("_PcWaterReflTex");
        static readonly int IdReflPlane = Shader.PropertyToID("_PcWaterReflPlane");
        static readonly int IdEnhanced = Shader.PropertyToID("_PcWaterEnhanced");
        static readonly int IdLook = Shader.PropertyToID("_PcWaterLook");
        static readonly int IdAbsorb = Shader.PropertyToID("_PcWaterAbsorb");
        static readonly int IdReflStyle = Shader.PropertyToID("_PcWaterReflStyle");
        static readonly int IdReflSize = Shader.PropertyToID("_PcWaterReflSize");
        static readonly int IdWaterColor = Shader.PropertyToID("_WaterColor");

        // tuning (PcTest `water` / `waterlook` steps can change them for screenshots)
        public static float Distortion = 0.03f;
        public static bool FlipV;
        public static Vector4 Look = new Vector4(0.6f, 1f, 0.6f, 0.15f);   // foam width, foam strength, refraction, glint (0.15: a sun glitter path on calm lakes; 1 blew out to white - screenshots 2026-12-04)
        public static Vector4 Absorb = new Vector4(1.2f, 0.35f, 0.25f, 5f);    // Realistic: absorption r g b per _TransDistance, strength (5: deep water reads as water, not as the brown bed - screenshots 2026-12-04)
        public static Camera ViewOverride;          // PcTest's `viewcam`: the reflection follows that camera (low-angle shots)
        public static float ClearStretch = 2f;      // Clear: depth stretch of the mirrored scene (PcTest `waterstretch`; 2 = a tree line in Lake Verity, 4+ = giant upside-down trees - screenshots 2026-12-04)

        sealed class WaterMat
        {
            public Shader game;
            public int family;
            public int queue;
            public bool swapped;
        }

        static readonly Dictionary<Material, WaterMat> mats = new Dictionary<Material, WaterMat>();
        static readonly HashSet<Material> notWater = new HashSet<Material>();
        static readonly List<Renderer> water = new List<Renderer>();          // renderers of water materials (this scan)
        static readonly List<Renderer> hideOnly = new List<Renderer>();       // the ripple plane(s)
        static readonly List<Material> tmpMats = new List<Material>();
        static Shader[] ours;
        static float nextScan;
        static bool installed, wasActive;
        public static double LastScanMs { get; private set; }       // the longest frame's share of the last full pass
        public static double LastFindMs { get; private set; }       // its renderer snapshot (FindObjectsByType)
        public static int LastScanRenderers { get; private set; }
        // the scan is spread over frames: a snapshot of the scene's mesh renderers, ScanSlice of them per frame; each renderer's
        // verdict (0 not water, 1 water, 2 ripple plane) is kept, so a renderer is looked at once (the field has ~6000: looking
        // at all of them in one frame cost 4-20 ms every pass)
        static MeshRenderer[] snapshot;
        static int snapshotAt;
        static Dictionary<Renderer, byte> verdicts = new Dictionary<Renderer, byte>(), verdictsNext = new Dictionary<Renderer, byte>();
        static readonly List<Renderer> waterNext = new List<Renderer>(), hideOnlyNext = new List<Renderer>();
        static double passMaxMs;
        static ZoneID lastZone = ZoneID.UNKNOWN;
        static bool lastLoading;
        static int burst;

        // a zone change or the end of a field load: new areas (and water) - scan soon, then twice more while they finish loading
        static void WatchField()
        {
            ZoneID zone;
            bool loading;
            try
            {
                zone = PlayerWork.zoneID;
                loading = FieldConnector.IsSetupOperationRunning;
            }
            catch (Exception)
            {
                return;
            }
            if (zone != lastZone || (lastLoading && !loading))
            {
                nextScan = Math.Min(nextScan, Time.realtimeSinceStartup + 0.3f);
                burst = 2;
            }
            lastZone = zone;
            lastLoading = loading;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (installed || !PcWaterOptions.Supported)
                return;
            installed = true;
            Application.onBeforeRender += BeforeRender;
            Shader.SetGlobalFloat(IdReflOn, 0f);
            Shader.SetGlobalFloat(IdEnhanced, 0f);
        }

        static bool Active => PcWaterOptions.Reflections || PcWaterOptions.Enhanced;

        static void BeforeRender()
        {
            if (!PcUrpCameras.Active)
                return;
            bool active = Active;
            if (!active)
            {
                if (wasActive)
                {
                    RestoreAll();
                    ReleaseReflection();
                    Shader.SetGlobalFloat(IdReflOn, 0f);
                    Shader.SetGlobalFloat(IdEnhanced, 0f);
                    wasActive = false;
                    UnityEngine.Debug.Log("[PcPlatform] water: options at default - the game's water shaders back");
                }
                return;
            }
            WatchField();
            if (!wasActive)
            {
                snapshot = null;
                ScanStep(int.MaxValue);             // the first pass at once
            }
            else
                ScanStep(ScanSlice);
            wasActive = true;
            Shader.SetGlobalFloat(IdEnhanced, PcWaterOptions.Enhanced ? 1f : 0f);
            Shader.SetGlobalVector(IdLook, Look);
            Shader.SetGlobalVector(IdAbsorb, Absorb);
            if (PcWaterOptions.Reflections)
                RenderReflection();
            else
            {
                Shader.SetGlobalFloat(IdReflOn, 0f);
                ReleaseReflection();
            }
        }

        // ---- the water materials --------------------------------------------------------------------------------------------------
        static int FamilyOf(Shader s)
        {
            if (s == null)
                return -1;
            string n = s.name;
            for (int i = 0; i < GameShaders.Length; i++)
                if (n == GameShaders[i] || n == OurShaders[i])
                    return i;
            return n == RipplePlaneShader ? HideOnly : -1;
        }

        static bool IsWater(Material m, Renderer r)
        {
            if (!m.HasProperty(IdWaterColor))
                return false;
            Color c = m.GetColor(IdWaterColor);
            if (!(c.b > c.r && c.b >= c.g))
                return false;                       // lava (orange) on the same shaders
            Vector3 size = r.bounds.size;
            return size.y <= 0.2f * Mathf.Max(size.x, size.z);    // crystals on Map/Water are not flat
        }

        static void LookUpShaders()
        {
            if (ours != null)
                return;
            ours = new Shader[OurShaders.Length];
            for (int i = 0; i < ours.Length; i++)
            {
                ours[i] = Shader.Find(OurShaders[i]);
                UnityEngine.Debug.Log("[PcPlatform] water: " + OurShaders[i] + (ours[i] != null ? (ours[i].isSupported ? " found" : " found, NOT supported")
                    : " not in this build - " + GameShaders[i] + " stays"));
                if (ours[i] != null && !ours[i].isSupported)
                    ours[i] = null;
            }
        }

        // one renderer: 0 not water, 1 water (its material registered), 2 the ripple plane
        static byte Judge(MeshRenderer r)
        {
            r.GetSharedMaterials(tmpMats);
            foreach (var m in tmpMats)
            {
                if (m == null || notWater.Contains(m))
                    continue;
                if (mats.ContainsKey(m))
                    return 1;
                int fam = FamilyOf(m.shader);
                if (fam == HideOnly)
                    return 2;
                if (fam < 0 || !IsWater(m, r))
                {
                    notWater.Add(m);
                    continue;
                }
                mats[m] = new WaterMat { game = m.shader, family = fam, queue = m.renderQueue };
                return 1;
            }
            return 0;
        }

        // up to `budget` renderers of the current snapshot; a finished pass replaces the water lists and swaps new materials
        static void ScanStep(int budget)
        {
            LookUpShaders();
            var sw = Stopwatch.StartNew();
            if (snapshot == null || snapshotAt >= snapshot.Length)
            {
                if (snapshot != null && Time.realtimeSinceStartup < nextScan)
                    return;
                snapshot = UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude);
                snapshotAt = 0;
                LastFindMs = sw.Elapsed.TotalMilliseconds;
                passMaxMs = 0;
                verdictsNext.Clear();
                waterNext.Clear();
                hideOnlyNext.Clear();
            }
            int end = (int)Math.Min((long)snapshotAt + budget, snapshot.Length);
            for (; snapshotAt < end; snapshotAt++)
            {
                var r = snapshot[snapshotAt];
                if (r == null || !r.enabled)
                    continue;
                if (!verdicts.TryGetValue(r, out byte v))
                    v = Judge(r);
                verdictsNext[r] = v;
                if (v == 1) waterNext.Add(r);
                else if (v == 2) hideOnlyNext.Add(r);
            }
            passMaxMs = Math.Max(passMaxMs, sw.Elapsed.TotalMilliseconds);
            if (snapshotAt < snapshot.Length)
                return;
            // pass complete
            var swap = verdicts; verdicts = verdictsNext; verdictsNext = swap;
            water.Clear(); water.AddRange(waterNext);
            hideOnly.Clear(); hideOnly.AddRange(hideOnlyNext);
            List<Material> gone = null;
            foreach (var kv in mats)
                if (kv.Key == null)
                    (gone ??= new List<Material>()).Add(kv.Key);
            if (gone != null)
                foreach (var m in gone)
                    mats.Remove(m);
            if (notWater.Count > 20000)
                notWater.Clear();
            ApplyShaders();
            LastScanMs = passMaxMs;
            if (snapshot.Length != LastScanRenderers)
                UnityEngine.Debug.Log("[PcPlatform] water: scan " + snapshot.Length + " renderers (find " + LastFindMs.ToString("0.00") + " ms, longest frame "
                    + passMaxMs.ToString("0.00") + " ms): " + water.Count + " water, " + mats.Count + " water materials");
            LastScanRenderers = snapshot.Length;
            nextScan = Time.realtimeSinceStartup + (burst > 0 ? 1.5f : ScanSeconds);
            if (burst > 0)
                burst--;
        }

        /// <summary>The bounds of the scene's water renderers (as PcWater judges them, options or not) - PcTest's `shore`.</summary>
        public static List<Bounds> WaterBounds()
        {
            var list = new List<Bounds>();
            foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
                if (r != null && r.enabled && Judge(r) == 1)
                    list.Add(r.bounds);
            return list;
        }

        static void ApplyShaders()
        {
            foreach (var kv in mats)
            {
                var m = kv.Key;
                var wm = kv.Value;
                if (m == null)
                    continue;
                Shader target = ours[wm.family];
                if (target == null || wm.swapped)
                    continue;
                m.shader = target;
                m.renderQueue = wm.queue;
                wm.swapped = true;
            }
        }

        static void RestoreAll()
        {
            foreach (var kv in mats)
            {
                if (kv.Key == null || !kv.Value.swapped)
                    continue;
                kv.Key.shader = kv.Value.game;
                kv.Key.renderQueue = kv.Value.queue;
                kv.Value.swapped = false;
            }
        }

        // ---- the planar reflection ------------------------------------------------------------------------------------------------
        static Camera reflCam;
        static RenderTexture reflTex;
        static readonly List<PcUrpCameras.Job> reflJobs = new List<PcUrpCameras.Job>();
        static readonly Plane[] frustum = new Plane[6];
        static readonly List<Vector2> heights = new List<Vector2>();          // x = water height, y = summed view score
        static readonly List<Renderer> hidden = new List<Renderer>();
        public static bool HasPlane { get; private set; }
        public static float PlaneHeight { get; private set; }
        public static double LastRenderMs { get; private set; }
        public static RenderTexture ReflectionTexture => reflTex;

        static bool PickPlane(Camera view, out float height)
        {
            height = 0f;
            GeometryUtility.CalculateFrustumPlanes(view, frustum);
            Vector3 eye = view.transform.position;
            heights.Clear();
            foreach (var r in water)
            {
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy)
                    continue;
                Bounds b = r.bounds;
                if (b.size.y > 0.05f || !GeometryUtility.TestPlanesAABB(frustum, b))
                    continue;               // (a water mesh with several levels never sets the plane; its matching parts still reflect)
                float y = b.center.y;
                if (eye.y < y + 0.1f)
                    continue;               // seen from below or level: no reflection
                float d2 = Mathf.Max(1f, (b.ClosestPoint(eye) - eye).sqrMagnitude);
                float score = b.size.x * b.size.z / d2;
                int k = 0;
                for (; k < heights.Count; k++)
                    if (Mathf.Abs(heights[k].x - y) < 0.1f)
                    {
                        heights[k] = new Vector2(heights[k].x, heights[k].y + score);
                        break;
                    }
                if (k == heights.Count)
                    heights.Add(new Vector2(y, score));
            }
            float best = 0f;
            foreach (var h in heights)
                if (h.y > best)
                {
                    best = h.y;
                    height = h.x;
                }
            return best > 0f;
        }

        static void RenderReflection()
        {
            var view = ViewOverride != null && ViewOverride.isActiveAndEnabled ? ViewOverride : Camera.main;
            HasPlane = view != null && view.isActiveAndEnabled && PickPlane(view, out float y) && Prepare(view, y);
            if (!HasPlane)
            {
                Shader.SetGlobalFloat(IdReflOn, 0f);
                return;
            }
            PlaneHeight = reflPlaneY;
            var sw = Stopwatch.StartNew();
            Shader.SetGlobalFloat(IdReflOn, 0f);       // nothing samples the texture while it is drawn
            hidden.Clear();
            foreach (var r in water)
                if (r != null && !r.forceRenderingOff)
                {
                    r.forceRenderingOff = true;
                    hidden.Add(r);
                }
            foreach (var r in hideOnly)
                if (r != null && !r.forceRenderingOff)
                {
                    r.forceRenderingOff = true;
                    hidden.Add(r);
                }
            bool ok;
            try
            {
                ok = PcUrpCameras.RenderInto(reflCam, reflTex);
            }
            finally
            {
                foreach (var r in hidden)
                    if (r != null)
                        r.forceRenderingOff = false;
                hidden.Clear();
            }
            LastRenderMs = sw.Elapsed.TotalMilliseconds;
            Shader.SetGlobalTexture(IdReflTex, reflTex);
            Shader.SetGlobalVector(IdReflSize, new Vector4(1f / reflTex.width, 1f / reflTex.height, reflTex.width, reflTex.height));
            Shader.SetGlobalVector(IdReflPlane, new Vector4(reflPlaneY, Distortion, FlipV ? 1f : 0f, 0f));
            Shader.SetGlobalFloat(IdReflStyle, PcWaterOptions.ReflectionLevel >= 2 ? 1f : 0f);      // 0 Subtle, 1 Clear
            Shader.SetGlobalFloat(IdReflOn, ok ? 1f : 0f);
        }

        static float reflPlaneY;

        // the reflection camera for `view` mirrored in the horizontal plane at height y; false when it cannot render
        static bool Prepare(Camera view, float y)
        {
            // Seen from below, or from within the clip distance, the water has no mirror image.
            if (!AboveMirror(view, y))
                return false;
            reflPlaneY = y;
            if (reflCam == null)
            {
                var go = new GameObject("PcWater Reflection Camera");
                go.hideFlags = HideFlags.HideAndDontSave;
                UnityEngine.Object.DontDestroyOnLoad(go);
                reflCam = go.AddComponent<Camera>();
                reflCam.enabled = false;
                var data = reflCam.GetUniversalAdditionalCameraData();     // (adds it: a new camera has none)
                data.renderPostProcessing = false;
                data.antialiasing = AntialiasingMode.None;
                data.requiresColorOption = CameraOverrideOption.Off;      // water, the only reader, is hidden from it
                PcUrpCameras.Remove(reflJobs);
                reflJobs.Add(PcUrpCameras.InvertCulling(reflCam, true, RenderPassEvent.BeforeRenderingOpaques));
                reflJobs.Add(PcUrpCameras.InvertCulling(reflCam, false, RenderPassEvent.AfterRenderingTransparents));
            }
            // size: the 3D view (screen x render scale), halved unless Mirror Reflections is High; at most 2048 on the long side
            float scale = PcUpscaling.RenderScale * (PcQualityOptions.MirrorHigh ? 1f : 0.5f);
            int w = Mathf.Max(64, Mathf.RoundToInt(Screen.width * scale)), h = Mathf.Max(64, Mathf.RoundToInt(Screen.height * scale));
            int longSide = Mathf.Max(w, h);
            if (longSide > PcQualityOptions.MirrorMaxSize)
            {
                w = Mathf.RoundToInt(w * (float)PcQualityOptions.MirrorMaxSize / longSide);
                h = Mathf.RoundToInt(h * (float)PcQualityOptions.MirrorMaxSize / longSide);
            }
            if (reflTex == null || reflTex.width != w || reflTex.height != h)
            {
                ReleaseTexture();
                reflTex = new RenderTexture(w, h, 24, RenderTextureFormat.ARGBHalf)
                {
                    name = "__PcWaterReflection",
                    useMipMap = false,
                    autoGenerateMips = false,
                    hideFlags = HideFlags.DontSave,
                };
                reflTex.Create();
                UnityEngine.Debug.Log("[PcPlatform] water: reflection texture " + w + " x " + h);
            }
            reflCam.CopyFrom(view);                 // projection settings, culling mask, depth texture mode...
            reflCam.enabled = false;
            reflCam.targetTexture = reflTex;
            reflCam.clearFlags = CameraClearFlags.SolidColor;
            reflCam.backgroundColor = new Color(0f, 0f, 0f, 0f);      // black = "nothing seen": the shaders keep their own colour
            reflCam.cullingMask = view.cullingMask & ~(1 << 4);       // (layer 4 "Water", as MirrorPlane)
            reflCam.aspect = view.aspect;
            // mirror in the plane y = h: x' = x, y' = h - s (y - h), z' = z. Subtle: s = 1, the true mirror image. Clear: s =
            // ClearStretch - the mirrored scene is stretched in depth, as if seen from a lower camera. From the steep field camera
            // a true mirror sees almost only sky over the water (the reflected rays go up steeply; shore objects reflect onto
            // the land in front of them - reflection-texture dumps of Lake Verity, Sunyshore, Route 213, 2026-12-04), so Clear
            // would have nothing to show. Stretched, the far shore's trees, buildings and characters hang down into the water.
            float s = PcWaterOptions.ReflectionLevel >= 2 ? Mathf.Max(1f, ClearStretch) : 1f;
            var mirror = Matrix4x4.identity;
            mirror.m11 = -s;
            mirror.m13 = (1f + s) * y;
            reflCam.worldToCameraMatrix = view.worldToCameraMatrix * mirror;
            reflCam.transform.position = mirror.MultiplyPoint(view.transform.position);
            // oblique near plane: the water plane (slightly raised), in the reflection camera's space, facing up
            Matrix4x4 w2c = reflCam.worldToCameraMatrix;
            Vector3 p = w2c.MultiplyPoint(new Vector3(0f, y + ClipOffset, 0f));
            Vector3 n = w2c.MultiplyVector(Vector3.up).normalized;
            reflCam.projectionMatrix = view.projectionMatrix;
            Matrix4x4 proj = reflCam.CalculateObliqueMatrix(new Vector4(n.x, n.y, n.z, -Vector3.Dot(p, n)));
            reflCam.projectionMatrix = proj;
            return true;
        }

        /// <summary>Whether the camera is above the plane at which the mirror image of the water is cut off.</summary>
        static bool AboveMirror(Camera view, float y)
        {
            return view.transform.position.y > y + ClipOffset;
        }

        static void ReleaseTexture()
        {
            if (reflTex == null)
                return;
            if (reflCam != null && reflCam.targetTexture == reflTex)
                reflCam.targetTexture = null;
            reflTex.Release();
            UnityEngine.Object.Destroy(reflTex);
            reflTex = null;
        }

        static void ReleaseReflection()
        {
            HasPlane = false;
            ReleaseTexture();
        }

        // ---- tests --------------------------------------------------------------------------------------------------------------
        public static string Describe()
        {
            int swapped = 0;
            var names = new List<string>();
            foreach (var kv in mats)
            {
                if (kv.Key == null)
                    continue;
                if (kv.Value.swapped)
                    swapped++;
                if (names.Count < 12)
                    names.Add(kv.Key.name + " (" + GameShaders[kv.Value.family].Substring(11) + (kv.Value.swapped ? ", swapped" : "") + ")");
            }
            return "reflections " + new[] { "off", "subtle", "clear" }[PcWaterOptions.ReflectionLevel] + ", quality " + (PcWaterOptions.Enhanced ? "realistic" : "original")
                + ", " + water.Count + " water renderers, " + mats.Count + " water materials (" + swapped + " on Lustre shaders), ripple planes "
                + hideOnly.Count + ", scan " + LastScanRenderers + " renderers (find " + LastFindMs.ToString("0.00") + " ms, longest frame " + LastScanMs.ToString("0.00") + " ms), plane "
                + (HasPlane ? PlaneHeight.ToString("0.00") : "-") + ", texture " + (reflTex != null ? reflTex.width + "x" + reflTex.height : "-")
                + ", render CPU " + LastRenderMs.ToString("0.00") + " ms | " + string.Join("; ", names);
        }

        /// <summary>The reflection texture as a PNG (8-bit, tone as stored), for tests.</summary>
        public static bool SaveReflection(string path)
        {
            if (reflTex == null)
                return false;
            var prev = RenderTexture.active;                 // (before the Blit: it leaves tmp active)
            var tmp = RenderTexture.GetTemporary(reflTex.width, reflTex.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Texture2D tex = null;
            try
            {
                Graphics.Blit(reflTex, tmp);
                RenderTexture.active = tmp;
                tex = new Texture2D(tmp.width, tmp.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, tmp.width, tmp.height), 0, 0);
                tex.Apply();
            }
            finally
            {
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(tmp);
            }
            try { System.IO.File.WriteAllBytes(path, tex.EncodeToPNG()); }
            finally { UnityEngine.Object.Destroy(tex); }
            return true;
        }
    }
}
#endif
