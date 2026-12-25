// The in-player converter: a mod's changes to the player's own UI (its resources.assets).
//
// The game's resources.assets is part of the player (built by our editor), so a mod's copy of it cannot be used. What a known
// mod changes there is read out of the mod's file at import - which objects is listed in its ModImport.Known entry, the values
// come from the player's own download - and written to mods/<id>/player/ui.json plus one .rgba file per picture; the player
// applies them when the UI they belong to is created (PcPlatform.PcMods.ApplyPlayerUi). Luminescent Platinum 2.2F: the "Now
// loading" screen's three pictures (Start_cmn_load_icon_01..03) and four of its frames.
// The Switch resources.assets carries no type trees: the trees come from the Switch bundles (the mod's own, else the converted
// game's), matched by Unity's type hash - built-in classes of one Unity version share them.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcConvert
{
    public static class PlayerUi
    {
        static readonly int[] Classes = { 1, 4, 224, 28, 213 };     // GameObject, Transform, RectTransform, Texture2D, Sprite

        /// <summary>The (class, type hash) keys of resources.assets' types that need a tree from the bundles.</summary>
        public static HashSet<string> Needed(byte[] resourcesAssets)
        {
            var keys = new HashSet<string>();
            foreach (var t in SerializedFile.Read(resourcesAssets, "resources.assets").Types)
                if (t.Tree == null && Array.IndexOf(Classes, t.ClassId) >= 0) keys.Add(Key(t.ClassId, t.OldTypeHash));
            return keys;
        }

        /// <summary>Type trees of the classes needed, by class and type hash, from the bundles given (stops once all are found:
        /// every key of `needed`, or without it a tree of each class).</summary>
        public static Dictionary<string, TypeNode> Trees(IEnumerable<Func<byte[]>> bundles, HashSet<string> needed = null)
        {
            var trees = new Dictionary<string, TypeNode>();
            var wanted = new HashSet<int>(Classes);
            foreach (var get in bundles)
            {
                byte[] b;
                try { b = get(); } catch (Exception) { continue; }
                if (b == null) continue;
                UnityFs a;
                try { a = UnityFs.Read(b); } catch (Exception) { continue; }
                foreach (var e in a.Entries)
                {
                    if (e.IsStream) continue;
                    SerializedFile sf;
                    try { sf = SerializedFile.Read(e.Data, e.Name); } catch (Exception) { continue; }
                    foreach (var t in sf.Types)
                        if (t.Tree != null && wanted.Contains(t.ClassId))
                        {
                            string k = Key(t.ClassId, t.OldTypeHash);
                            if (!trees.ContainsKey(k)) trees[k] = t.Tree;
                        }
                }
                if (needed != null)
                {
                    if (needed.IsSubsetOf(trees.Keys)) break;
                    continue;
                }
                int have = 0;
                foreach (var c in Classes) foreach (var k in trees.Keys) if (k.StartsWith(c + ":")) { have++; break; }
                if (have == Classes.Length) break;
            }
            return trees;
        }

        static string Key(int cls, byte[] hash) => cls + ":" + (hash == null ? "" : BitConverter.ToString(hash));

        /// <summary>Reads the named frames (RectTransforms under the GameObject `root`) and pictures (Texture2D + Sprite) out of a
        /// mod's resources.assets into outDir (ui.json, &lt;name&gt;.rgba). False and a reason when nothing could be read.</summary>
        public static bool Extract(byte[] resourcesAssets, Dictionary<string, TypeNode> trees, string root, string[] rects, string[] sprites,
                                   string outDir, out string problem)
        {
            problem = null;
            var sf = SerializedFile.Read(resourcesAssets, "resources.assets");
            foreach (var t in sf.Types)
                if (t.Tree == null && trees.TryGetValue(Key(t.ClassId, t.OldTypeHash), out var tree)) t.Tree = tree;

            var goName = new Dictionary<long, string>();
            var parentOfGo = new Dictionary<long, long>();               // GameObject -> its parent's GameObject
            var rectOfGo = new Dictionary<long, Dictionary<string, object>>();
            var goOfTransform = new Dictionary<long, long>();
            var fatherOfGo = new Dictionary<long, long>();               // GameObject -> father Transform
            var textures = new Dictionary<string, Dictionary<string, object>>();
            var spriteData = new Dictionary<string, Dictionary<string, object>>();
            var wanted = new HashSet<string>(sprites);
            foreach (var o in sf.TableOrder)
            {
                int c = o.ClassId;
                if (Array.IndexOf(Classes, c) < 0) continue;
                if (o.Type.Tree == null) { problem = "no type tree for class " + c + " (its bundles were not found)"; return false; }
                Dictionary<string, object> v;
                try { v = TypeValue.ReadObject(o); } catch (TrailingBytesException x) { v = x.Value; }
                if (c == 1) goName[o.PathId] = (string)v["m_Name"];
                else if (c == 4 || c == 224)
                {
                    long go = PathId(v["m_GameObject"]);
                    goOfTransform[o.PathId] = go;
                    fatherOfGo[go] = PathId(v["m_Father"]);
                    if (c == 224) rectOfGo[go] = v;
                }
                else if (c == 28 && wanted.Contains((string)v["m_Name"])) textures[(string)v["m_Name"]] = v;
                else if (c == 213 && wanted.Contains((string)v["m_Name"])) spriteData[(string)v["m_Name"]] = v;
            }
            foreach (var kv in fatherOfGo)
                if (goOfTransform.TryGetValue(kv.Value, out var p)) parentOfGo[kv.Key] = p;

            Directory.CreateDirectory(outDir);
            var json = new StringBuilder("{\n  \"root\": ").Append(Q(root)).Append(",\n  \"rects\": [");
            int nRects = 0;
            foreach (var kv in rectOfGo)
            {
                if (!goName.TryGetValue(kv.Key, out var name) || Array.IndexOf(rects, name) < 0 || !Under(kv.Key, root, goName, parentOfGo)) continue;
                var size = (Dictionary<string, object>)kv.Value["m_SizeDelta"];
                var pos = (Dictionary<string, object>)kv.Value["m_AnchoredPosition"];
                if (!Finite(size["x"], size["y"], pos["x"], pos["y"])) continue;     // (JSON has no NaN: the frame is left out)
                json.Append(nRects++ > 0 ? ",\n    " : "\n    ").Append("{ \"name\": ").Append(Q(name))
                    .Append(", \"size\": [").Append(F(size["x"])).Append(", ").Append(F(size["y"]))
                    .Append("], \"pos\": [").Append(F(pos["x"])).Append(", ").Append(F(pos["y"])).Append("] }");
            }
            json.Append("\n  ],\n  \"sprites\": [");
            int nSprites = 0;
            foreach (var name in sprites)
            {
                if (!textures.TryGetValue(name, out var tex)) continue;
                int w = Convert.ToInt32(tex["m_Width"]), h = Convert.ToInt32(tex["m_Height"]), fmt = Convert.ToInt32(tex["m_TextureFormat"]);
                if (w <= 0 || h <= 0 || w > 16384 || h > 16384) continue;     // (no texture is larger)
                int length = w * h * 4;
                Dictionary<string, object> r = null, pv = null;
                if (spriteData.TryGetValue(name, out var sp))
                {
                    r = (Dictionary<string, object>)sp["m_Rect"];
                    pv = (Dictionary<string, object>)sp["m_Pivot"];
                    if (!Finite(r["x"], r["y"], r["width"], r["height"], pv["x"], pv["y"], sp["m_PixelsToUnits"])) continue;
                }
                byte[] data = (byte[])tex["image data"];
                if (fmt != 4 || data.Length < length)
                {
                    var conv = Textures.Convert(fmt, w, h, 1, 1, data, false);
                    if (conv.fmt != 4 || conv.data.Length < length) continue;      // (a picture kept in a stream file the mod lacks)
                    data = conv.data;
                }
                var top = new byte[length];
                Mem.Copy(data, 0, top, 0, top.Length);                  // the full-size level only
                File.WriteAllBytes(Path.Combine(outDir, name + ".rgba"), top);
                json.Append(nSprites++ > 0 ? ",\n    " : "\n    ").Append("{ \"name\": ").Append(Q(name))
                    .Append(", \"file\": ").Append(Q(name + ".rgba")).Append(", \"width\": ").Append(w).Append(", \"height\": ").Append(h);
                if (sp != null)
                {
                    json.Append(", \"rect\": [").Append(F(r["x"])).Append(", ").Append(F(r["y"])).Append(", ").Append(F(r["width"])).Append(", ")
                        .Append(F(r["height"])).Append("], \"pivot\": [").Append(F(pv["x"])).Append(", ").Append(F(pv["y"]))
                        .Append("], \"ppu\": ").Append(F(sp["m_PixelsToUnits"]));
                }
                json.Append(" }");
            }
            json.Append("\n  ]\n}\n");
            if (nRects == 0 && nSprites == 0) { problem = "none of the listed objects is in it"; return false; }
            File.WriteAllText(Path.Combine(outDir, "ui.json"), json.ToString());
            return true;
        }

        static bool Under(long go, string root, Dictionary<long, string> names, Dictionary<long, long> parent)
        {
            for (int guard = 0; guard < 64 && parent.TryGetValue(go, out var p); guard++)
            {
                if (names.TryGetValue(p, out var n) && n == root) return true;
                go = p;
            }
            return false;
        }

        static long PathId(object pptr) => Convert.ToInt64(((Dictionary<string, object>)pptr)["m_PathID"]);

        static bool Finite(params object[] vs)
        {
            foreach (var v in vs) { double d = Convert.ToDouble(v); if (double.IsNaN(d) || double.IsInfinity(d)) return false; }
            return true;
        }

        static string F(object v) => Convert.ToDouble(v).ToString("0.###", CultureInfo.InvariantCulture);

        static string Q(string s) => "\"" + (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
    }
}
