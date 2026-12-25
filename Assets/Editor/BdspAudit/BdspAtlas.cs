// SpriteAtlas rebuild + probe, editor-only PC tooling - not game code.
// AssetRipper exported no SpriteAtlas (73 shipped objects); tools/spriteatlas_spec.py reads them from the Switch bundles and writes
// ../work/s32/spriteatlas_spec.json. The editor writes each atlas's header/settings. Editors exposing the packed fields receive
// them through SerializedObject; newer editors keep their lists as YAML metadata for setup/stages/atlas_index.py (PcAtlas).
//   BdspAtlas.BuildAndProbe (-executeMethod): build the atlases named in ../work/s32/atlas_filter.txt (one substring of the target
//       path per line; empty / missing file = all), probe them in edit mode, enter Play mode on an empty scene, probe again
//       (GetSprite, the packed sprite's own texture = late binding, a SpriteRenderer render), leave Play mode, re-hash the files
//       (did the editor's packer rewrite them?), write ../work/s32/atlas_probe_<time>.txt and quit.
//   ../work/s32/atlas_packer_mode.txt (optional, one int): EditorSettings.spritePackerMode for the run (restored at the end).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.U2D;

[InitializeOnLoad]
public static class BdspAtlas
{
    [Serializable] public class Spec { public AtlasSpec[] atlases; }
    [Serializable] public class AtlasSpec
    {
        public string target, container, bundle, name, tag; public bool isVariant;
        public string[] packedNames, packedSprites; public RD[] renderData;
    }
    [Serializable] public class RD
    {
        public long[] key; public long fileID; public string texture, alphaTexture;
        public float[] textureRect, textureRectOffset, atlasRectOffset, uvTransform; public float downscaleMultiplier; public long settingsRaw;
    }

    const string Phase = "bdsp_atlas_phase", Targets = "bdsp_atlas_targets", OldMode = "bdsp_atlas_oldmode", Failed = "bdsp_atlas_failed";
    static int frames;

    // the automated setup (setup/setup.py) passes its work folder in BDSP_SETUP_WORK; without it the workspace layout ../work/s32
    static string Work()
    {
        var setup = Environment.GetEnvironmentVariable("BDSP_SETUP_WORK");
        var d = string.IsNullOrEmpty(setup) ? Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "..", "work", "s32"))
                                            : Path.Combine(setup, "atlas");
        Directory.CreateDirectory(d); return d;
    }
    static string ReportPath() => Path.Combine(Work(), "atlas_probe_" + SessionState.GetString("bdsp_atlas_stamp", "x") + ".txt");
    static void Log(string s) { File.AppendAllText(ReportPath(), s + "\n"); Debug.Log("[BdspAtlas] " + s); }
    // failure paths: an unwritable report must not skip the packer-mode restore or the exit request
    static void TryLog(string s)
    {
        try { Log(s); }
        catch (Exception e) { Debug.LogError("[BdspAtlas] " + s + " (report not written: " + e.Message + ")"); }
    }
    static string Sha1(string path) { using (var h = SHA1.Create()) return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant(); }
    static string Inv(float f) => f.ToString("R", System.Globalization.CultureInfo.InvariantCulture);

    static BdspAtlas() { EditorApplication.update += Tick; SpriteAtlasManager.atlasRequested += OnAtlasRequested; }

    static int atlasRequests;
    static void OnAtlasRequested(string tag, Action<SpriteAtlas> action) { atlasRequests++; if (atlasRequests <= 20) Debug.Log("[BdspAtlas] atlasRequested " + tag); }

    // the sprite's UV bounds in texels of its texture (compare with textureRect: equal for a FullRect mesh)
    static string UvTexels(Sprite s)
    {
        if (s.texture == null || s.uv.Length == 0) return "-";
        float x0 = s.uv.Min(u => u.x) * s.texture.width, x1 = s.uv.Max(u => u.x) * s.texture.width, y0 = s.uv.Min(u => u.y) * s.texture.height, y1 = s.uv.Max(u => u.y) * s.texture.height;
        return string.Format("[{0:F2},{1:F2}]x[{2:F2},{3:F2}] tex {4}x{5}", x0, x1, y0, y1, s.texture.width, s.texture.height);
    }

    // "Include in Build" (SpriteAtlasExtensions has only the setter in 2019.4)
    static string BindAsDefault(SerializedObject so) { var p = so.FindProperty("m_EditorData.bindAsDefault"); return p == null ? "n/a" : p.boolValue.ToString(); }

    public static Spec LoadSpec() => JsonUtility.FromJson<Spec>(File.ReadAllText(Path.Combine(Work(), "spriteatlas_spec.json")));

    // Pure text handling: preserve the editor's schema, local file ID and settings; add only the lists atlas_index.py reads.
    // Unity 7 no longer exposes these fields through SerializedObject and ignores them when loading the atlas itself.
    internal static class PackedAtlasText
    {
        static readonly string[] Fields = { "m_PackedSprites", "m_PackedSpriteNamesToIndex", "m_Tag", "m_IsVariant" };

        static string Quote(string value)
        {
            value = value ?? "";
            if (value.Any(char.IsControl)) throw new ArgumentException("An atlas name/tag contains a control character");
            return "'" + value.Replace("'", "''") + "'";
        }

        public static List<string> Items(string yaml, string key)
        {
            var result = new List<string>(); bool inside = false;
            foreach (var line in yaml.Replace("\r\n", "\n").Split('\n'))
            {
                if (line.StartsWith("  " + key + ":", StringComparison.Ordinal))
                { inside = line.TrimEnd().EndsWith(":", StringComparison.Ordinal); continue; }
                if (!inside) continue;
                if (!line.StartsWith("  - ", StringComparison.Ordinal)) break;
                result.Add(line.Substring(4).TrimEnd());
            }
            return result;
        }

        public static string Unquote(string value) => value.Length >= 2 && value[0] == '\'' && value[value.Length - 1] == '\''
            ? value.Substring(1, value.Length - 2).Replace("''", "'") : value;

        public static string Rewrite(string yaml, string[] references, string[] names, string tag, bool variant)
        {
            if (references.Length != names.Length) throw new ArgumentException("Atlas references and names have different lengths");
            var lines = new List<string>(); bool omit = false;
            foreach (var line in yaml.Replace("\r\n", "\n").Split('\n'))
            {
                // A root field starts at column 2; root sequence items start with '-' at that column instead.
                if (line.Length > 2 && line.StartsWith("  ", StringComparison.Ordinal) && line[2] != ' ' && line[2] != '-')
                    omit = Fields.Any(key => line.StartsWith("  " + key + ":", StringComparison.Ordinal));
                if (!omit) lines.Add(line);
            }
            while (lines.Count > 0 && lines[lines.Count - 1].Length == 0) lines.RemoveAt(lines.Count - 1);
            var text = new StringBuilder(string.Join("\n", lines)).Append('\n');
            text.Append("  m_PackedSprites:").Append(references.Length == 0 ? " []\n" : "\n");
            foreach (var reference in references) text.Append("  - ").Append(reference).Append('\n');
            text.Append("  m_PackedSpriteNamesToIndex:").Append(names.Length == 0 ? " []\n" : "\n");
            foreach (var name in names) text.Append("  - ").Append(Quote(name)).Append('\n');
            text.Append("  m_Tag: ").Append(Quote(tag)).Append('\n');
            text.Append("  m_IsVariant: ").Append(variant ? '1' : '0').Append('\n');
            return text.ToString();
        }
    }

    static bool HasPackedProperties(SerializedObject atlas) => atlas.FindProperty("m_Tag") != null
        && atlas.FindProperty("m_IsVariant") != null && atlas.FindProperty("m_PackedSprites") != null
        && atlas.FindProperty("m_PackedSpriteNamesToIndex") != null;

    static string SpriteReference(Sprite sprite)
    {
        string guid; long fileID;
        if (sprite == null || !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(sprite, out guid, out fileID) || string.IsNullOrEmpty(guid))
            throw new InvalidOperationException("An atlas sprite has no asset GUID/local file ID");
        return "{fileID: " + fileID.ToString(System.Globalization.CultureInfo.InvariantCulture) + ", guid: " + guid
            + ", type: " + (AssetDatabase.IsNativeAsset(sprite) ? "2" : "3") + "}";
    }

    static bool CheckPackedText(AtlasSpec spec, out int count, out int textured)
    {
        string yaml = File.ReadAllText(spec.target);
        var references = PackedAtlasText.Items(yaml, "m_PackedSprites");
        var names = PackedAtlasText.Items(yaml, "m_PackedSpriteNamesToIndex").Select(PackedAtlasText.Unquote).ToArray();
        count = references.Count; textured = 0;
        bool same = count == spec.packedSprites.Length && names.SequenceEqual(spec.packedNames);
        for (int i = 0; i < spec.packedSprites.Length; i++)
        {
            var sprite = string.IsNullOrEmpty(spec.packedSprites[i]) ? null : AssetDatabase.LoadAssetAtPath<Sprite>(spec.packedSprites[i]);
            if (sprite != null && sprite.texture != null) textured++;
            if (sprite == null || i >= count || references[i] != SpriteReference(sprite)) same = false;
        }
        return same && textured == spec.packedSprites.Length;
    }

    // Builds (or rebuilds in place, keeping the GUID) every atlas whose target matches the filter. Returns the built target paths.
    public static List<string> Build(Spec spec, string[] filter)
    {
        var built = new List<string>();
        var packedFallbacks = new List<KeyValuePair<AtlasSpec, string[]>>();
        foreach (var a in spec.atlases)
        {
            if (filter.Length > 0 && !filter.Any(f => a.target.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0)) continue;
            if (a.packedSprites == null || a.packedNames == null || a.packedSprites.Length != a.packedNames.Length)
                throw new InvalidOperationException(a.target + ": the packed sprite and name lists do not match");
            var dir = Path.GetDirectoryName(a.target).Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(dir)) { Directory.CreateDirectory(dir); AssetDatabase.ImportAsset(dir); }
            var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(a.target);
            if (atlas == null) { atlas = new SpriteAtlas(); AssetDatabase.CreateAsset(atlas, a.target); atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(a.target); }
            atlas.name = a.name;
            atlas.SetIncludeInBuild(false); // shipped: late binding (packed sprites carry no texture; UIManager.OnAtlasRequested binds)
            var so = new SerializedObject(atlas);
            if (!HasPackedProperties(so))
            {
                var references = a.packedSprites.Select(path => SpriteReference(string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<Sprite>(path))).ToArray();
                EditorUtility.SetDirty(atlas);
                packedFallbacks.Add(new KeyValuePair<AtlasSpec, string[]>(a, references));
                built.Add(a.target);
                Log(string.Format("BUILD {0} name={1} tag={2} packed={3} (YAML metadata for PcAtlas)", a.target, a.name, a.tag, references.Length));
                continue;
            }
            so.FindProperty("m_Tag").stringValue = a.tag;
            so.FindProperty("m_IsVariant").boolValue = a.isVariant;
            var ps = so.FindProperty("m_PackedSprites"); ps.arraySize = a.packedSprites.Length;
            int missing = 0;
            for (int i = 0; i < a.packedSprites.Length; i++)
            {
                var sp = string.IsNullOrEmpty(a.packedSprites[i]) ? null : AssetDatabase.LoadAssetAtPath<Sprite>(a.packedSprites[i]);
                if (sp == null) missing++;
                ps.GetArrayElementAtIndex(i).objectReferenceValue = sp;
            }
            var pn = so.FindProperty("m_PackedSpriteNamesToIndex"); pn.arraySize = a.packedNames.Length;
            for (int i = 0; i < a.packedNames.Length; i++) pn.GetArrayElementAtIndex(i).stringValue = a.packedNames[i];
            var rd = so.FindProperty("m_RenderDataMap");
            if (rd == null) Log("BUILD " + a.target + ": m_RenderDataMap NOT a serialized property in the editor");
            else
            {
                rd.arraySize = a.renderData.Length;
                for (int i = 0; i < a.renderData.Length; i++)
                {
                    var e = rd.GetArrayElementAtIndex(i); var r = a.renderData[i];
                    var g = e.FindPropertyRelative("first.first");
                    for (int w = 0; w < 4; w++) g.FindPropertyRelative("data[" + w + "]").longValue = r.key[w];
                    e.FindPropertyRelative("first.second").longValue = r.fileID;
                    var v = e.FindPropertyRelative("second");
                    v.FindPropertyRelative("texture").objectReferenceValue = string.IsNullOrEmpty(r.texture) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(r.texture);
                    v.FindPropertyRelative("alphaTexture").objectReferenceValue = string.IsNullOrEmpty(r.alphaTexture) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(r.alphaTexture);
                    v.FindPropertyRelative("textureRect").rectValue = new Rect(r.textureRect[0], r.textureRect[1], r.textureRect[2], r.textureRect[3]);
                    v.FindPropertyRelative("textureRectOffset").vector2Value = new Vector2(r.textureRectOffset[0], r.textureRectOffset[1]);
                    v.FindPropertyRelative("atlasRectOffset").vector2Value = new Vector2(r.atlasRectOffset[0], r.atlasRectOffset[1]);
                    v.FindPropertyRelative("uvTransform").vector4Value = new Vector4(r.uvTransform[0], r.uvTransform[1], r.uvTransform[2], r.uvTransform[3]);
                    v.FindPropertyRelative("downscaleMultiplier").floatValue = r.downscaleMultiplier;
                    v.FindPropertyRelative("settingsRaw").longValue = r.settingsRaw;
                }
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(atlas);
            built.Add(a.target);
            Log(string.Format("BUILD {0} name={1} tag={2} packed={3} (missing {4}) rd={5}", a.target, a.name, a.tag, a.packedSprites.Length, missing, a.renderData.Length));
        }
        AssetDatabase.SaveAssets();
        // Finish all editor-authored headers before writing unknown packed fields: a later SaveAssets could discard them.
        // Do not dirty or save the reimported atlases; atlas_index.py reads these exact lists on disk next.
        foreach (var item in packedFallbacks)
        {
            var a = item.Key;
            var yaml = PackedAtlasText.Rewrite(File.ReadAllText(a.target), item.Value, a.packedNames, a.tag, a.isVariant);
            File.WriteAllText(a.target, yaml, new UTF8Encoding(false));
            AssetDatabase.ImportAsset(a.target, ImportAssetOptions.ForceUpdate);
        }
        return built;
    }

    static void Probe(string when, Spec spec, IEnumerable<string> targets)
    {
        foreach (var t in targets)
        {
            var a = spec.atlases.First(x => x.target == t);
            var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(t);
            if (atlas == null) { Log(when + " " + t + ": LOAD FAILED"); continue; }
            var so = new SerializedObject(atlas); var rd = so.FindProperty("m_RenderDataMap");
            var packed = so.FindProperty("m_PackedSprites"); var names = so.FindProperty("m_PackedSpriteNamesToIndex");
            string yaml = packed == null || names == null ? File.ReadAllText(t) : null;
            Log(string.Format("{0} {1}: spriteCount={2} tag={3} includeInBuild={4} packedSprites={5} names={6} renderDataMap={7}", when, t, atlas.spriteCount, atlas.tag,
                BindAsDefault(so), packed == null ? PackedAtlasText.Items(yaml, "m_PackedSprites").Count : packed.arraySize,
                names == null ? PackedAtlasText.Items(yaml, "m_PackedSpriteNamesToIndex").Count : names.arraySize, rd == null ? "n/a" : rd.arraySize.ToString()));
            var all = new Sprite[Math.Max(1, atlas.spriteCount)]; int got = atlas.spriteCount > 0 ? atlas.GetSprites(all) : 0;
            Log(string.Format("   GetSprites -> {0} (non-null {1}, with texture {2})", got, all.Count(s => s != null), all.Count(s => s != null && s.texture != null)));
            for (int i = 0; i < Math.Min(3, a.packedNames.Length); i++)
            {
                var s = atlas.GetSprite(a.packedNames[i]);
                Log(s == null ? "   GetSprite(" + a.packedNames[i] + ") = null" : string.Format("   GetSprite({0}) = '{1}' texture={2} packed={3} textureRect={4} rect={5} uv0={6} uvTexels={7}",
                    a.packedNames[i], s.name, s.texture == null ? "null" : s.texture.name, s.packed, s.textureRect, s.rect, s.uv.Length > 0 ? s.uv[0].ToString("F4") : "-", UvTexels(s)));
                var asset = string.IsNullOrEmpty(a.packedSprites[i]) ? null : AssetDatabase.LoadAssetAtPath<Sprite>(a.packedSprites[i]);
                if (asset != null) Log(string.Format("   asset {0}: texture={1} packed={2} uv0={3}", a.packedSprites[i], asset.texture == null ? "null" : asset.texture.name, asset.packed, asset.uv.Length > 0 ? asset.uv[0].ToString("F4") : "-"));
            }
            if (EditorApplication.isPlaying && a.packedNames.Length > 0) RenderTest(atlas, a);
        }
    }

    // Draws GetSprite(first name) and the packed sprite asset with a SpriteRenderer into a 256x256 RT; reports covered pixels + mean.
    static void RenderTest(SpriteAtlas atlas, AtlasSpec a)
    {
        var sprites = new List<KeyValuePair<string, Sprite>>();
        sprites.Add(new KeyValuePair<string, Sprite>("GetSprite", atlas.GetSprite(a.packedNames[0])));
        sprites.Add(new KeyValuePair<string, Sprite>("asset", string.IsNullOrEmpty(a.packedSprites[0]) ? null : AssetDatabase.LoadAssetAtPath<Sprite>(a.packedSprites[0])));
        foreach (var kv in sprites)
        {
            if (kv.Value == null) { Log("   RENDER " + kv.Key + ": sprite null"); continue; }
            var camGo = new GameObject("BdspAtlasCam"); var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true; cam.orthographicSize = Mathf.Max(kv.Value.bounds.extents.x, kv.Value.bounds.extents.y) * 1.1f + 0.01f;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0, 0, 0, 0); cam.transform.position = new Vector3(0, 0, -10);
            var go = new GameObject("BdspAtlasSprite"); var sr = go.AddComponent<SpriteRenderer>(); sr.sprite = kv.Value;
            go.transform.position = -kv.Value.bounds.center;
            var rt = RenderTexture.GetTemporary(256, 256, 24, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(256, 256, TextureFormat.RGBA32, false);
            var prev = RenderTexture.active;
            try
            {
                cam.targetTexture = rt; cam.Render();
                RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, 256, 256), 0, 0); tex.Apply(); RenderTexture.active = prev;
                var px = tex.GetPixels32(); int cover = px.Count(p => p.a > 0); double r = 0, g = 0, b = 0; foreach (var p in px) if (p.a > 0) { r += p.r; g += p.g; b += p.b; }
                Log(string.Format("   RENDER {0}: sprite '{1}' texture={2} covered={3}/65536 mean=({4:F1},{5:F1},{6:F1})", kv.Key, kv.Value.name, kv.Value.texture == null ? "null" : kv.Value.texture.name, cover,
                    cover > 0 ? r / cover : 0, cover > 0 ? g / cover : 0, cover > 0 ? b / cover : 0));
                File.WriteAllBytes(Path.Combine(Work(), "atlas_render_" + a.name + "_" + kv.Key + ".png"), tex.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = prev; cam.targetTexture = null; RenderTexture.ReleaseTemporary(rt);
                UnityEngine.Object.DestroyImmediate(go); UnityEngine.Object.DestroyImmediate(camGo); UnityEngine.Object.DestroyImmediate(tex);
            }
        }
    }

    // Packed fields are checked through GetSprites on older editors, through the exact index input lists on newer editors.
    [MenuItem("BDSP/Atlas/Build all")]
    public static void BuildAll() => BuildAndCheck(new string[0]);

    // A focused setup check without entering Play mode; requires at least one path substring in <work>/atlas/atlas_filter.txt.
    public static void BuildFiltered()
    {
        var filter = File.ReadAllLines(Path.Combine(Work(), "atlas_filter.txt")).Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
        if (filter.Length == 0) throw new InvalidOperationException("The focused atlas check needs a nonempty atlas_filter.txt");
        BuildAndCheck(filter);
    }

    static void BuildAndCheck(string[] filter)
    {
        SessionState.SetString("bdsp_atlas_stamp", "buildall_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", System.Globalization.CultureInfo.InvariantCulture));
        Log("BDSP atlas build-all, unity " + Application.unityVersion + ", spritePackerMode " + EditorSettings.spritePackerMode);
        var spec = LoadSpec();
        var built = Build(spec, filter);
        int ok = 0;
        foreach (var t in built)
        {
            var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(t);
            var expected = spec.atlases.First(a => a.target == t);
            if (atlas != null && !HasPackedProperties(new SerializedObject(atlas)))
            {
                int count, textured;
                bool valid = CheckPackedText(expected, out count, out textured);
                if (valid) ok++;
                Log(string.Format("CHECK {0}: packed metadata={1} expected={2} withTexture={3} valid={4} sha1={5}",
                    t, count, expected.packedNames.Length, textured, valid, Sha1(t)));
                continue;
            }
            var all = new Sprite[Math.Max(1, atlas == null ? 0 : atlas.spriteCount)];
            int got = atlas == null || atlas.spriteCount == 0 ? 0 : atlas.GetSprites(all);
            int tex = all.Count(s => s != null && s.texture != null);
            if (atlas != null && got == expected.packedSprites.Length && tex == got) ok++;
            Log(string.Format("CHECK {0}: spriteCount={1} GetSprites={2} withTexture={3} sha1={4}", t, atlas == null ? -1 : atlas.spriteCount, got, tex, Sha1(t)));
        }
        Log(string.Format("BUILT {0} atlases, {1} valid sprite lists with textures", built.Count, ok));
        if (built.Count == 0 || ok != built.Count) { EditorApplication.Exit(1); return; }
        Log("BDSP_ATLAS_BUILD_DONE");
        EditorApplication.Exit(0);
    }

    [MenuItem("BDSP/Atlas/Build + probe")]
    public static void BuildAndProbe()
    {
        SessionState.SetString("bdsp_atlas_stamp", DateTime.Now.ToString("yyyyMMdd_HHmmss", System.Globalization.CultureInfo.InvariantCulture));
        SessionState.EraseInt(OldMode);
        SessionState.EraseBool(Failed);
        Log("BDSP atlas probe, unity " + Application.unityVersion + ", spritePackerMode " + EditorSettings.spritePackerMode);
        try
        {
            var modeFile = Path.Combine(Work(), "atlas_packer_mode.txt");
            if (File.Exists(modeFile))
            {
                var mode = (SpritePackerMode)int.Parse(File.ReadAllText(modeFile).Trim());
                SessionState.SetInt(OldMode, (int)EditorSettings.spritePackerMode);
                EditorSettings.spritePackerMode = mode;
                Log("spritePackerMode for this run -> " + EditorSettings.spritePackerMode);
            }
            var filterFile = Path.Combine(Work(), "atlas_filter.txt");
            var filter = File.Exists(filterFile) ? File.ReadAllLines(filterFile).Select(l => l.Trim()).Where(l => l.Length > 0).ToArray() : new string[0];
            var spec = LoadSpec();
            var built = Build(spec, filter);
            foreach (var t in built) { Log("HASH after build " + Sha1(t) + " " + t); }
            if (built.Count > 0) File.WriteAllText(Path.Combine(Work(), "atlas_yaml_sample.txt"), File.ReadAllText(built[0]));
            Probe("EDIT", spec, built);
            SessionState.SetString(Targets, string.Join("\n", built));
            SessionState.SetString(Phase, "play");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorApplication.EnterPlaymode();
        }
        catch (Exception e)
        {
            SessionState.SetString(Phase, "");
            TryLog("PROBE SETUP EXCEPTION " + e);
            RestorePackerMode();
            TryLog("BDSP_ATLAS_PROBE_FAILED");
            EditorApplication.Exit(1);
        }
    }

    static void RestorePackerMode()
    {
        if (SessionState.GetInt(OldMode, -1) < 0) return;
        EditorSettings.spritePackerMode = (SpritePackerMode)SessionState.GetInt(OldMode, 4);
        SessionState.EraseInt(OldMode);
        TryLog("spritePackerMode restored -> " + EditorSettings.spritePackerMode);
    }

    static void Tick()
    {
        var phase = SessionState.GetString(Phase, "");
        if (phase == "") return;
        if (phase == "play" && EditorApplication.isPlaying)
        {
            if (++frames < 30) return;
            var spec = LoadSpec(); var targets = SessionState.GetString(Targets, "").Split('\n').Where(x => x.Length > 0).ToList();
            try { Probe("PLAY", spec, targets); } catch (Exception e) { TryLog("PLAY PROBE EXCEPTION " + e); SessionState.SetBool(Failed, true); }
            TryLog("atlasRequested callbacks during play: " + atlasRequests);
            SessionState.SetString(Phase, "exit");
            EditorApplication.ExitPlaymode();
        }
        else if (phase == "exit" && !EditorApplication.isPlayingOrWillChangePlaymode)
        {
            SessionState.SetString(Phase, "");
            try
            {
                var spec = LoadSpec(); var targets = SessionState.GetString(Targets, "").Split('\n').Where(x => x.Length > 0).ToList();
                foreach (var t in targets) { AssetDatabase.ImportAsset(t, ImportAssetOptions.ForceUpdate); Log("HASH after play " + Sha1(t) + " " + t); }
                try { Probe("AFTER", spec, targets); } catch (Exception e) { TryLog("AFTER PROBE EXCEPTION " + e); SessionState.SetBool(Failed, true); }
            }
            catch (Exception e) { TryLog("AFTER PLAY EXCEPTION " + e); SessionState.SetBool(Failed, true); }
            finally { RestorePackerMode(); }
            if (SessionState.GetBool(Failed, false))
            {
                TryLog("BDSP_ATLAS_PROBE_FAILED");
                EditorApplication.Exit(1);
                return;
            }
            // the done marker is the success signal: if it cannot be written the run fails
            try { Log("BDSP_ATLAS_PROBE_DONE"); }
            catch (Exception e) { Debug.LogError("[BdspAtlas] BDSP_ATLAS_PROBE_FAILED: report not written: " + e.Message); EditorApplication.Exit(1); return; }
            EditorApplication.Exit(0);
        }
    }
}
