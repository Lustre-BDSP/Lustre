#if !SWITCH
// PC platform layer: the start menu's Characters page shows the character being chosen as a turning 3D model.
//
// The character's field model (an outfit's, or a character
// pack's converted bundle - PcCharacters) is loaded from its file beside the game's own loading: first the shared bundles the
// protagonists' models depend on (the manifest's dependencies of persons/field/fc0001_00, through the AssetManager, kept
// loaded), then the model's bundle itself with AssetBundle.LoadFromFileAsync (not through the AssetManager: a slot's bundle name
// may already stand for another character, and the same model twice would clash). It stands far from everything on its own
// layer, in front of its own camera rendering into a texture the page shows, posed by its own idle clip (wait_f) and turning.
// Every new character unloads the previous one's bundle.
using System;
using System.Collections;
using System.IO;
using UnityEngine;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcPlatform
{
    public static class PcCharacterPreview
    {
        const int Layer = 31;
        const float StartAngle = 330f, TurnSpeed = 20f;          // (degrees: facing the camera, a little turned; per second)
        static readonly Vector3 Spot = new Vector3(5000f, -5000f, 5000f);

        static RenderTexture rt;
        static Camera cam;
        static Light light;
        static Host host;
        static GameObject model;
        static AssetBundle bundle;
        static AnimationClip idle, lastIdle;            // (lastIdle: the last model's, for a model that brings none)
        static bool lastIdleCopy;                        // lastIdle is our copy (destroyed when replaced)
        static GameObject animRoot;                      // what the clip is sampled on (the model's Animator's object)
        static string showing, wanted;
        static bool depsLoaded, loading;
        static readonly System.Collections.Generic.List<AssetBundle> deps = new System.Collections.Generic.List<AssetBundle>();
        static int logs;
        static bool borrowed;                                         // the model's bundle is not ours to close

        static PcCharacters.PackChar FindPackCharSafe(string who) => who != null && who.IndexOf('/') >= 0 ? PcCharacters.FindPackChar(who) : null;

        /// <summary>The picture (null until something is shown).</summary>
        public static Texture Texture => model != null ? rt : null;

        /// <summary>Shows a character: an outfit's field graphic (fc0001_12) or a pack character ("<pack id>/<c>").</summary>
        public static void Show(string who)
        {
            wanted = who;
            if (who == showing && model != null) return;
            Setup();
            if (logs++ < 40) UnityEngine.Debug.Log("[PcCharacterPreview] show " + who + (loading ? " (after the one loading)" : ""));
            if (!loading) host.StartCoroutine(Load());
        }

        public static void Hide()
        {
            wanted = null;
            if (loading) return;                                       // (the load ends with nothing wanted: it clears then)
            Close();
        }

        // the model and the dependencies opened here closed (the game opens them itself later)
        static void Close()
        {
            Clear();
            foreach (var b in deps) if (b != null) b.Unload(true);
            deps.Clear();
            depsLoaded = false;
            if (cam != null) cam.enabled = false;
            if (light != null) light.enabled = false;      // (else, in a scene with no sun, PcBuiltinLighting could take it as the main light)
        }

        static void Setup()
        {
            if (host != null) { cam.enabled = true; light.enabled = true; return; }
            var root = new GameObject("PcCharacterPreview");
            UnityEngine.Object.DontDestroyOnLoad(root);
            root.transform.position = Spot;
            host = root.AddComponent<Host>();
            rt = new RenderTexture(512, 768, 24, RenderTextureFormat.ARGB32) { name = "PcCharacterPreview", antiAliasing = 4 };
            var camGo = new GameObject("Camera");
            camGo.transform.SetParent(root.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 0.95f, 3.6f);
            camGo.transform.localRotation = Quaternion.Euler(2f, 180f, 0f);
            cam = camGo.AddComponent<Camera>();
            cam.cullingMask = 1 << Layer;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.fieldOfView = 34f;                                   // (up to 1.9 m: the tallest hats)
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 20f;
            cam.targetTexture = rt;
            cam.depth = -50;
            var lightGo = new GameObject("Light");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localRotation = Quaternion.Euler(35f, 160f, 0f);
            light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.1f;
            light.cullingMask = 1 << Layer;
            light.shadows = LightShadows.None;
        }

        // The characters' shader is lit by globals the field's EnvironmentController sets (black before any field has run, as at
        // the start menu): its defaults (EnvironmentSettings' parameters) while the preview camera renders, the others' after
        // (URP's begin/endCameraRendering for the preview camera, subscribed while the Host is enabled).
        static readonly (string name, Color value)[] LitColors =
        {
            ("_CharacterLightColor", Color.white * 1.2f), ("_CharacterReflectorColor", Color.gray), ("_ShadowColor", new Color(0.3125f, 0.3125f, 0.3125f)),
        };
        static readonly (string name, float value)[] LitFloats =
        {
            ("_VertexColorScale", 1f), ("_GlobalLightPower", 0f), ("_GlobalBumpScale", 1f), ("_CloudShadowBase", 1f), ("_CloudShadowScale", 0f),
        };
        static readonly Color[] savedColors = new Color[LitColors.Length];
        static readonly float[] savedFloats = new float[LitFloats.Length];
        static Texture savedEnv, savedCloud;
        static bool lit;

        static void Lit(bool on)
        {
            if (on == lit) return;
            lit = on;
            for (int i = 0; i < LitColors.Length; i++)
            {
                if (on) savedColors[i] = Shader.GetGlobalColor(LitColors[i].name);
                Shader.SetGlobalColor(LitColors[i].name, on ? LitColors[i].value : savedColors[i]);
            }
            for (int i = 0; i < LitFloats.Length; i++)
            {
                if (on) savedFloats[i] = Shader.GetGlobalFloat(LitFloats[i].name);
                Shader.SetGlobalFloat(LitFloats[i].name, on ? LitFloats[i].value : savedFloats[i]);
            }
            if (on) { savedEnv = Shader.GetGlobalTexture("_EnvironmentMap"); savedCloud = Shader.GetGlobalTexture("_CloudShadowTex"); }
            Shader.SetGlobalTexture("_EnvironmentMap", on ? (savedEnv != null ? savedEnv : Texture2D.whiteTexture) : savedEnv);
            Shader.SetGlobalTexture("_CloudShadowTex", on ? Texture2D.blackTexture : savedCloud);
        }

        static void Clear()
        {
            if (model != null) UnityEngine.Object.Destroy(model);
            model = null;
            idle = null;
            showing = null;
            if (bundle != null && !borrowed) bundle.Unload(true);
            bundle = null;
            borrowed = false;
        }

        static Vector2 footing;                          // the patch of ground under the model: how wide and how long, in its own directions
        static float ahead;                              // how far its middle is in front of the model's (the toes are, not the heels)

        /// <summary>Where a point of the ground under the model is in the picture (0..1, from its lower left): across and along
        /// -1..1 over the patch it stands on, turned with it. The page draws its soft shadow there.</summary>
        public static Vector2 OnGround(float across, float along)
        {
            if (model == null || cam == null) return Vector2.zero;
            return cam.WorldToViewportPoint(model.transform.position + model.transform.rotation * new Vector3(across * footing.x / 2f, 0f, ahead + along * footing.y / 2f));
        }

        static string FileOf(string who)
        {
            var pc = PcCharacters.FindPackChar(who);
            return pc != null ? pc.Model("field") : PcMods.Resolve(Path.Combine(PcData.Root, "AssetAssistant/Characters/persons/field/" + who));
        }

        static IEnumerator Load()
        {
            loading = true;
            try
            {
                if (!depsLoaded)
                {
                    // the shared bundles every protagonist model depends on (persons/field/fc0001_11, pc_parts, shaders): from their
                    // files too - the AssetManager does not take requests while the start menu holds the game - unless one is open
                    // already; the ones opened here close with the preview (the game loads them itself later)
                    var manifest = SmartPoint.AssetAssistant.AssetManager.defaultDownloadManifest;
                    var record = manifest?.GetAssetBundleRecord("persons/field/fc0001_00");
                    UnityEngine.Debug.Log("[PcCharacterPreview] dependencies: " + (record == null ? "no manifest record" : string.Join(", ", record.allDependencies)));
                    var open = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var b in AssetBundle.GetAllLoadedAssetBundles()) open.Add(b.name);
                    if (record != null)
                        foreach (var dep in record.allDependencies)
                        {
                            if (open.Contains(dep)) continue;
                            var depRecord = manifest.GetAssetBundleRecord(dep);
                            if (depRecord == null) continue;
                            string path = PcMods.Resolve(Path.Combine(PcData.Root, "AssetAssistant", depRecord.projectName, dep));
                            var dreq = PcBundles.LoadAsync(path);
                            while (!dreq.isDone) yield return null;
                            if (dreq.assetBundle != null) deps.Add(dreq.assetBundle);
                            else UnityEngine.Debug.LogWarning("[PcCharacterPreview] dependency " + dep + " did not load (" + path + ")");
                        }
                    depsLoaded = true;
                }
                while (wanted != null && wanted != showing)
                {
                    string who = wanted;
                    Clear();
                    string path = FileOf(who);
                    if (logs++ < 40) UnityEngine.Debug.Log("[PcCharacterPreview] loading " + path);
                    // (a failure ends the loop only while that one is still wanted: another chosen meanwhile is loaded next)
                    if (!File.Exists(path)) { UnityEngine.Debug.LogWarning("[PcCharacterPreview] no file for " + who + ": " + path); showing = who; continue; }
                    // (an outfit whose bundle is open already - one of the dependencies, fc0001_11 - is read from that one)
                    AssetBundle openOne = null;
                    if (FindPackCharSafe(who) == null)
                        foreach (var b in AssetBundle.GetAllLoadedAssetBundles())
                            if (string.Equals(b.name, "persons/field/" + who, StringComparison.OrdinalIgnoreCase)) { openOne = b; break; }
                    if (openOne != null) { bundle = openOne; borrowed = true; }
                    else
                    {
                        var req = PcBundles.LoadAsync(path);
                        while (!req.isDone) yield return null;
                        bundle = req.assetBundle;
                        borrowed = false;
                    }
                    if (bundle == null) { UnityEngine.Debug.LogWarning("[PcCharacterPreview] " + who + ": the bundle did not load"); showing = who; continue; }
                    var all = bundle.LoadAllAssetsAsync();
                    while (!all.isDone) yield return null;
                    if (wanted != who) continue;                      // (another one chosen meanwhile)
                    GameObject prefab = null;
                    foreach (var a in all.allAssets)
                    {
                        if (a is GameObject g && g.transform.parent == null && (prefab == null || g.GetComponentInChildren<SkinnedMeshRenderer>(true) != null)) prefab = g;
                        if (a is AnimationClip c && (c.name == "wait_f" || c.name == "bike_wait_f" || (idle == null && c.name == "idling_f"))) idle = c;
                    }
                    bool ownIdle = idle != null && !borrowed;               // (in the model's own bundle: unloaded with it by Clear)
                    if (prefab == null) { UnityEngine.Debug.LogWarning("[PcCharacterPreview] " + who + ": no model in the bundle"); showing = who; continue; }
                    // (a protagonist's model enters itself as the field's player as it is made: with one, GameManager takes the start
                    // menu for the field, and its scene switching ends at the zone that is not there)
                    var player = EntityManager.activeFieldPlayer;
                    model = UnityEngine.Object.Instantiate(prefab, host.transform, false);
                    foreach (var e in model.GetComponentsInChildren<BaseEntity>(true)) e.Unregister();
                    EntityManager.activeFieldPlayer = player;
                    model.name = "Model";
                    model.transform.localPosition = Vector3.zero;
                    model.transform.localRotation = Quaternion.Euler(0f, StartAngle, 0f);
                    // its idle: the field character's own clips (FieldCharacterEntity's AnimationPlayer, from the shared bundles - not in
                    // the model's bundle); a model without any (a character pack's) takes the last one's
                    var entity = model.GetComponentInChildren<FieldCharacterEntity>(true);
                    var clips = entity != null ? entity.GetAnimationPlayer()?.clips : null;
                    if (idle == null && clips != null)
                    {
                        foreach (var c in clips)
                            if (c != null && (c.name.IndexOf("wait", StringComparison.OrdinalIgnoreCase) >= 0 || c.name.IndexOf("idle", StringComparison.OrdinalIgnoreCase) >= 0)) { idle = c; break; }
                        if (idle == null) foreach (var c in clips) if (c != null) { idle = c; break; }
                    }
                    if (idle == null) idle = lastIdle;
                    if (idle != null && idle != lastIdle)
                    {
                        // the fallback outlives this model: a clip of its own bundle is kept as a copy of ours (Clear's Unload(true)
                        // destroys the bundle's)
                        if (lastIdleCopy && lastIdle != null) UnityEngine.Object.Destroy(lastIdle);
                        lastIdle = ownIdle ? UnityEngine.Object.Instantiate(idle) : idle;
                        lastIdleCopy = ownIdle;
                    }
                    foreach (var t in model.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
                    foreach (var b in model.GetComponentsInChildren<Behaviour>(true))
                        if (!(b is Animator)) b.enabled = false;           // (the game's own components: nothing of the field runs here)
                    var anim = model.GetComponentInChildren<Animator>(true);
                    if (anim != null) anim.enabled = false;                // (the clip is sampled below)
                    if (anim == null)
                    {
                        // (the outfit for the Bicycle has no Animator: the game hangs it into the protagonist as "Bicycle", and its
                        // clips are made for that place)
                        var holder = new GameObject("Model");
                        holder.transform.SetParent(host.transform, false);
                        model.name = "Bicycle";
                        model.transform.SetParent(holder.transform, false);
                        model.transform.localRotation = Quaternion.identity;
                        model.transform.localScale = Vector3.one * 0.8f;               // (a bicycle is longer than the picture is wide)
                        model.transform.localPosition = new Vector3(0f, 0f, -0.1f);     // (its middle, not the rider, is what turns)
                        model = holder;
                        holder.AddComponent<Animator>().enabled = false;
                    }
                    animRoot = anim != null ? anim.gameObject : model;
                    footing = anim == null ? new Vector2(0.6f, 1.75f) : new Vector2(0.86f, 0.74f);
                    ahead = anim == null ? 0f : 0.07f;
                    host.time = 0f;
                    host.angle = StartAngle;
                    host.heldUntil = 0f;
                    showing = who;
                    UnityEngine.Debug.Log("[PcCharacterPreview] " + who + (idle != null ? " (" + idle.name + ")" : ""));
                }
            }
            finally
            {
                loading = false;
                if (wanted == null) Close();
            }
        }

        sealed class Host : MonoBehaviour
        {
            public float time, angle, heldUntil;

            void OnEnable()
            {
                UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += BeginCamera;
                UnityEngine.Rendering.RenderPipelineManager.endCameraRendering += EndCamera;
            }

            void OnDisable()
            {
                UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering -= BeginCamera;
                UnityEngine.Rendering.RenderPipelineManager.endCameraRendering -= EndCamera;
            }

            static void BeginCamera(UnityEngine.Rendering.ScriptableRenderContext context, Camera c)
            {
                if (c == cam) Lit(true);
            }

            static void EndCamera(UnityEngine.Rendering.ScriptableRenderContext context, Camera c)
            {
                if (c == cam) Lit(false);
            }

            void Update()
            {
                if (model == null) return;
                float dt = Time.unscaledDeltaTime;
                time += dt;
                if (idle != null && idle.length > 0f) idle.SampleAnimation(animRoot != null ? animRoot : model, time % idle.length);
                if (AutoTurn && Time.unscaledTime >= heldUntil) angle += dt * TurnSpeed;   // (turns by itself, except just after being turned)
                model.transform.localRotation = Quaternion.Euler(0f, angle, 0f);
            }
        }

        static int autoTurn = -1;

        /// <summary>The model turns by itself (settings.ini preview_turn=0: it stands still, turned by hand only;
        /// the start menu's Y switches it).</summary>
        public static bool AutoTurn
        {
            get
            {
                if (autoTurn < 0) autoTurn = PcSettingsIni.Get("preview_turn") == "0" ? 0 : 1;
                return autoTurn == 1;
            }
            set
            {
                autoTurn = value ? 1 : 0;
                PcSettingsIni.Set("# the start menu's character preview turns by itself (1) or only by hand (0)", "preview_turn=" + autoTurn);
            }
        }

        /// <summary>Turns the model by hand (the right stick, a drag): degrees, positive to its left; the turning by itself waits a
        /// moment after.</summary>
        public static void Turn(float degrees)
        {
            if (host == null || model == null || degrees == 0f) return;
            host.angle += degrees;
            host.heldUntil = Time.unscaledTime + 2f;
        }
    }
}
#endif
