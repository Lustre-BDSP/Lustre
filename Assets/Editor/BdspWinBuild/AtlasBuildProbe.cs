// BDSP PC rebuild - Windows build. Editor only, Experiment, nothing runs by itself:
// `-executeMethod BdspWinBuild.AtlasBuildProbe.Run` (the editor exits 0 / 1).
//
// Why: a build of the subset bundles had every packed sprite of a Windows-built bundle WITHOUT its texture (shareduiassets/sharedui: 322/322
// m_RD.texture null) and the SpriteAtlas WITHOUT render data / pages (shipped: 322 + 2 pages). The build late-binds the sprites to an
// atlas the packer never packed (packer Disabled). This builds ONLY shareduiassets/sharedui under three variants, each into
// ../work/winbuild/atlas_probe/<variant>/, to learn what makes the build keep the sprite's own (baked) page texture:
//   P1_tagsCleared      the sprite assets' serialized m_AtlasTags emptied (AssetRipper wrote the runtime tags into the .asset files)
//   P2_includeInBuild   the atlas's "Include in Build" (m_EditorData.bindAsDefault) on, sprites as they are
//   P3_both             both
// Every touched file (the atlas + the bundle's sprite .asset files) is backed up first, written back byte for byte after each variant
// and re-imported; the report ends with the restore check. Report ../work/winbuild/atlas_probe/report_<stamp>.txt, marker
// BDSP_ATLASPROBE_DONE OK|FAILED.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.U2D;

namespace BdspWinBuild
{
    public static class AtlasBuildProbe
    {
        const string Bundle = "shareduiassets/sharedui";
        static readonly Regex Tags = new Regex(@"(?m)^  m_AtlasTags:(\r?\n)(?:  - [^\r\n]*\r?\n)+");

        static string Project { get { return Path.GetFullPath(Directory.GetCurrentDirectory()); } }
        static string Root { get { return Path.GetFullPath(Path.Combine(Project, "..")); } }

        public static void Run()
        {
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", System.Globalization.CultureInfo.InvariantCulture);
            string outBase = Path.Combine(Root, "work", "winbuild", "atlas_probe");
            Directory.CreateDirectory(outBase);
            var rep = new StringBuilder();
            Action<string> say = s => { rep.Append(s).Append('\n'); UnityEngine.Debug.Log("[AtlasProbe] " + s); };
            bool ok = false, variantFailed = false;
            var backup = new Dictionary<string, byte[]>();
            try
            {
                say("atlas build probe " + stamp + ", spritePackerMode " + EditorSettings.spritePackerMode);
                string[] paths = null, keys = null;
                foreach (var line in File.ReadAllLines(Path.Combine(Root, "work", "winbuild", "bundle_plan_subset.tsv"), Encoding.UTF8).Skip(1))
                {
                    var c = line.Split('\t');
                    if (c.Length < 5 || c[1] != Bundle) continue;
                    int n = int.Parse(c[4]);
                    paths = Enumerable.Range(0, n).Select(k => c[5 + 2 * k]).ToArray();
                    keys = Enumerable.Range(0, n).Select(k => c[6 + 2 * k]).ToArray();
                }
                if (paths == null) { say("ERROR " + Bundle + " not in bundle_plan_subset.tsv"); return; }
                string atlasPath = paths.Single(p => p.EndsWith(".spriteatlas", StringComparison.OrdinalIgnoreCase));
                var spritePaths = paths.Where(p => p.EndsWith(".asset", StringComparison.OrdinalIgnoreCase)).Distinct().ToArray();
                say(string.Format("{0}: {1} assets, atlas {2}, sprite assets {3}", Bundle, paths.Length, atlasPath, spritePaths.Length));

                // backup (memory + disk)
                string bdir = Path.Combine(outBase, "backup_" + stamp);
                foreach (var p in new[] { atlasPath }.Concat(spritePaths))
                {
                    backup[p] = File.ReadAllBytes(Path.Combine(Project, p));
                    string dst = Path.Combine(bdir, p);
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    File.WriteAllBytes(dst, backup[p]);
                }
                say("backed up " + backup.Count + " files to " + bdir);

                foreach (var variant in new[] { "P1_tagsCleared", "P2_includeInBuild", "P3_both" })
                {
                    bool clearTags = variant != "P2_includeInBuild", include = variant != "P1_tagsCleared";
                    if (clearTags)
                    {
                        int edited = 0;
                        AssetDatabase.StartAssetEditing();
                        try
                        {
                            foreach (var p in spritePaths)
                            {
                                string text = Encoding.UTF8.GetString(backup[p]);
                                string now = Tags.Replace(text, m => "  m_AtlasTags: []" + m.Groups[1].Value, 1);   // keeps the file's line ending
                                if (now == text) continue;
                                File.WriteAllBytes(Path.Combine(Project, p), new UTF8Encoding(false).GetBytes(now));
                                AssetDatabase.ImportAsset(p, ImportAssetOptions.ForceUpdate);
                                edited++;
                            }
                        }
                        finally { AssetDatabase.StopAssetEditing(); }
                        say(variant + ": m_AtlasTags emptied in " + edited + " sprite files");
                    }
                    if (include)
                    {
                        var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(atlasPath);
                        atlas.SetIncludeInBuild(true);
                        EditorUtility.SetDirty(atlas);
                        AssetDatabase.SaveAssets();
                        say(variant + ": Include in Build on");
                    }
                    var probe = AssetDatabase.LoadAssetAtPath<Sprite>(spritePaths[0]);
                    say(string.Format("  editor sprite {0}: texture {1}, packed {2}", spritePaths[0], probe == null || probe.texture == null ? "null" : probe.texture.name, probe != null && probe.packed));

                    string dir = Path.Combine(outBase, variant);
                    if (Directory.Exists(dir)) Directory.Delete(dir, true);       // a fresh folder: no earlier run's bundle can pass for this one
                    Directory.CreateDirectory(dir);
                    var t0 = DateTime.Now;
                    var m = BuildPipeline.BuildAssetBundles(dir, new[] { new AssetBundleBuild { assetBundleName = Bundle, assetNames = paths, addressableNames = keys } },
                        BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.StrictMode, BuildTarget.StandaloneWindows64);
                    var f = new FileInfo(Path.Combine(dir, Bundle));
                    say(string.Format("  built {0} in {1:F1} s: manifest {2}, file {3}", variant, (DateTime.Now - t0).TotalSeconds, m != null, f.Exists ? f.Length + " bytes" : "MISSING"));
                    if (m == null || !f.Exists) { variantFailed = true; say("ERROR " + variant + ": the build failed"); }

                    Restore(backup, atlasPath, say);
                }
                ok = !variantFailed;
            }
            catch (Exception e)
            {
                say("ERROR exception " + e);
            }
            finally
            {
                // final restore check: every file byte-identical to the backup; one failing file does not stop the others
                int same = 0, differ = 0;
                var unrestored = new List<string>();
                foreach (var kv in backup)
                {
                    try
                    {
                        string p = Path.Combine(Project, kv.Key);
                        if (File.Exists(p) && File.ReadAllBytes(p).SequenceEqual(kv.Value)) { same++; continue; }
                        differ++;
                        File.WriteAllBytes(p, kv.Value);
                        AssetDatabase.ImportAsset(kv.Key, ImportAssetOptions.ForceUpdate);
                    }
                    catch (Exception e)
                    {
                        unrestored.Add(kv.Key);
                        say("ERROR restore " + kv.Key + ": " + e.Message);
                    }
                }
                say(string.Format("restore check: {0} byte-identical, {1} rewritten now, {2} NOT restored", same, differ, unrestored.Count));
                foreach (var u in unrestored) say("  STILL NEEDS RESTORE " + u + " (copy it back from backup_" + stamp + ")");
                if (differ > 0 || unrestored.Count > 0) ok = false;
                string path = Path.Combine(Path.Combine(Root, "work", "winbuild", "atlas_probe"), "report_" + stamp + ".txt");
                File.WriteAllText(path, rep.ToString(), new UTF8Encoding(false));
                UnityEngine.Debug.Log("BDSP_ATLASPROBE_DONE " + (ok ? "OK" : "FAILED") + " report " + path);
                EditorApplication.Exit(ok ? 0 : 1);
            }
        }

        // `-executeMethod BdspWinBuild.AtlasBuildProbe.RuntimeCheck`: loads Windows-built bundles the way the player does
        // (AssetBundle.LoadFromFile, ../build/bundles_win64_subset unless ../work/winbuild/atlas_probe/runtime_dir.txt names another),
        // takes every SpriteAtlas in them, and for each: GetSprites count / with texture, GetSprite on the first 3 packed names, and a
        // SpriteRenderer render of GetSprite(first) into a 128x128 RT (non-black pixels). Marker BDSP_ATLASRUNTIME_DONE OK|FAILED;
        // report ../work/winbuild/atlas_probe/runtime_<stamp>.txt + one PNG per atlas.
        public static void RuntimeCheck()
        {
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", System.Globalization.CultureInfo.InvariantCulture);
            string outBase = Path.Combine(Root, "work", "winbuild", "atlas_probe");
            Directory.CreateDirectory(outBase);
            var rep = new StringBuilder();
            Action<string> say = s => { rep.Append(s).Append('\n'); UnityEngine.Debug.Log("[AtlasRuntime] " + s); };
            bool ok = false;
            var loaded = new List<AssetBundle>();
            try
            {
                string dirFile = Path.Combine(outBase, "runtime_dir.txt");
                string dir = File.Exists(dirFile) ? File.ReadAllText(dirFile).Trim() : Path.Combine(Root, "build", "bundles_win64_subset");
                var names = new[] { "shareduiassets/sharedui", "shareduiassets/battle_lang.en" };
                say("runtime atlas check " + stamp + " in " + dir + ", spritePackerMode " + EditorSettings.spritePackerMode);
                int atlases = 0, bad = 0;
                foreach (var n in names)
                {
                    var ab = AssetBundle.LoadFromFile(Path.Combine(dir, n));
                    if (ab == null) { say("ERROR cannot load " + n); bad++; continue; }
                    loaded.Add(ab);
                    var inBundle = ab.LoadAllAssets<SpriteAtlas>();
                    // sharedui must hold its own atlas: another bundle's atlas cannot stand in for it in the total
                    if (n == Bundle && inBundle.Length == 0) { say("ERROR " + n + " holds no SpriteAtlas"); bad++; }
                    foreach (var atlas in inBundle)
                    {
                        atlases++;
                        var all = new Sprite[Math.Max(1, atlas.spriteCount)];
                        int got = atlas.spriteCount > 0 ? atlas.GetSprites(all) : 0;
                        int tex = all.Count(s => s != null && s.texture != null);
                        say(string.Format("{0}: atlas '{1}' tag {2} spriteCount {3} GetSprites {4} with texture {5}", n, atlas.name, atlas.tag, atlas.spriteCount, got, tex));
                        if (got == 0 || tex != got) bad++;
                        Sprite first = null;
                        foreach (var s in all.Where(x => x != null).Take(3))
                        {
                            string key = s.name.EndsWith("(Clone)", StringComparison.Ordinal) ? s.name.Substring(0, s.name.Length - 7) : s.name;
                            var g = atlas.GetSprite(key);
                            if (first == null) first = g;
                            say(g == null ? "   GetSprite(" + key + ") = null" : string.Format("   GetSprite({0}) texture {1} {2}x{3} textureRect {4} uv0 {5}", key,
                                g.texture == null ? "null" : g.texture.name, g.texture == null ? 0 : g.texture.width, g.texture == null ? 0 : g.texture.height, g.textureRect,
                                g.uv.Length > 0 ? g.uv[0].ToString("F4") : "-"));
                            if (g == null || g.texture == null) bad++;
                        }
                        if (first != null && first.texture != null)
                        {
                            int cover = Render(first, Path.Combine(outBase, "runtime_" + stamp + "_" + atlas.name + ".png"));
                            say(cover < 0 ? "   RENDER GetSprite(" + first.name + "): no background pixel kept either clear colour - the camera did not render"
                                          : "   RENDER GetSprite(" + first.name + "): covered " + cover + "/16384");
                            if (cover <= 0) bad++;
                        }
                    }
                }
                say(string.Format("atlases {0}, problems {1}", atlases, bad));
                ok = atlases > 0 && bad == 0;
            }
            catch (Exception e)
            {
                say("ERROR exception " + e);
            }
            finally
            {
                foreach (var ab in loaded) ab.Unload(true);
                string path = Path.Combine(outBase, "runtime_" + stamp + ".txt");
                File.WriteAllText(path, rep.ToString(), new UTF8Encoding(false));
                UnityEngine.Debug.Log("BDSP_ATLASRUNTIME_DONE " + (ok ? "OK" : "FAILED") + " report " + path);
                EditorApplication.Exit(ok ? 0 : 1);
            }
        }

        // Covered pixels: the camera writes alpha 1 everywhere, so the sprite is rendered over two clear colours (black, then
        // white); a pixel the sprite covers differs from the clear colour in at least one of them - a black sprite counts too.
        // The frame has a margin around the sprite, so some pixel must show both clear colours exactly; if none does, the camera
        // did not render (the built-in pipeline renders black on Unity 7000+) and -1 is returned.
        static int Render(Sprite sprite, string png)
        {
            var camGo = new GameObject("AtlasProbeCam");
            var go = new GameObject("AtlasProbeSprite");
            var rt = RenderTexture.GetTemporary(128, 128, 24, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(128, 128, TextureFormat.RGBA32, false);
            var prev = RenderTexture.active;
            Camera cam = null;
            try
            {
                cam = camGo.AddComponent<Camera>();
                cam.orthographic = true;
                cam.orthographicSize = Mathf.Max(sprite.bounds.extents.x, sprite.bounds.extents.y) * 1.1f + 0.01f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.transform.position = new Vector3(0, 0, -10);
                go.AddComponent<SpriteRenderer>().sprite = sprite;
                go.transform.position = -sprite.bounds.center;
                cam.targetTexture = rt;
                Color32[] RenderOver(Color clear)
                {
                    cam.backgroundColor = clear;
                    cam.Render();
                    RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0, 0, 128, 128), 0, 0);
                    tex.Apply();
                    RenderTexture.active = prev;
                    return tex.GetPixels32();
                }
                var overWhite = RenderOver(new Color(1, 1, 1, 0));
                var overBlack = RenderOver(new Color(0, 0, 0, 0));    // last: the PNG shows the sprite over black, as before
                File.WriteAllBytes(png, tex.EncodeToPNG());
                int cover = 0, background = 0;
                for (int i = 0; i < overBlack.Length; i++)
                {
                    if (overBlack[i].r + overBlack[i].g + overBlack[i].b > 0 || overWhite[i].r + overWhite[i].g + overWhite[i].b < 3 * 255)
                        cover++;
                    else
                        background++;
                }
                return background == 0 ? -1 : cover;
            }
            finally
            {
                RenderTexture.active = prev;
                if (cam != null) cam.targetTexture = null;
                RenderTexture.ReleaseTemporary(rt);
                UnityEngine.Object.DestroyImmediate(go);
                UnityEngine.Object.DestroyImmediate(camGo);
                UnityEngine.Object.DestroyImmediate(tex);
            }
        }

        // one failing file does not stop the others; the files still to restore are named, and the run fails (the final check in
        // Run retries them)
        static void Restore(Dictionary<string, byte[]> backup, string atlasPath, Action<string> say)
        {
            int n = 0;
            var failed = new List<string>();
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var kv in backup)
                {
                    try
                    {
                        string p = Path.Combine(Project, kv.Key);
                        if (File.Exists(p) && File.ReadAllBytes(p).SequenceEqual(kv.Value)) continue;
                        File.WriteAllBytes(p, kv.Value);
                        AssetDatabase.ImportAsset(kv.Key, ImportAssetOptions.ForceUpdate);
                        n++;
                    }
                    catch (Exception e)
                    {
                        failed.Add(kv.Key);
                        say("  ERROR restore " + kv.Key + ": " + e.Message);
                    }
                }
            }
            finally { AssetDatabase.StopAssetEditing(); }
            say("  restored " + n + " files" + (failed.Count > 0 ? ", " + failed.Count + " still need recovery: " + string.Join(", ", failed) : ""));
            if (failed.Count > 0) throw new IOException(failed.Count + " files could not be restored");
        }
    }
}
