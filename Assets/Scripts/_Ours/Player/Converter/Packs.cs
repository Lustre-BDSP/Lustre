// The two packs a player ships next to its converter, made from that player's own build (converter/udpr_convert):
//  - shader pack: our compiled Shader objects (Unity 7000) by (container, name), put into converted Switch files under
//    the Switch path IDs (every reference to a shader stays valid); their dependencies stored by meaning;
//  - script pack: our layout of every script whose serialized layout changed since 2019.4 (TextMeshPro, uGUI, ...), with
//    the values our build stores most often, so those MonoBehaviours are rebuilt in our layout and read natively.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace PcConvert
{
    static class PackUtil
    {
        public static TypeNode TreeOf(List<object> nodes)
        {
            var flat = new List<TypeNode>(nodes.Count);
            int i = 0;
            foreach (List<object> n in nodes)
                flat.Add(new TypeNode
                {
                    Level = Convert.ToInt32(n[0]), Type = (string)n[1], Name = (string)n[2], ByteSize = Convert.ToInt32(n[3]),
                    Version = Convert.ToUInt16(n[4]), TypeFlags = Convert.ToByte(n[5]), MetaFlag = Convert.ToUInt32(n[6]), Index = i++,
                });
            return TypeNode.FromFlat(flat);
        }

        public static byte[] Hex(string s)
        {
            var b = new byte[s.Length / 2];
            for (int i = 0; i < b.Length; i++) b[i] = Convert.ToByte(s.Substring(i * 2, 2), 16);
            return b;
        }
    }

    public sealed class ShaderPack : IShaderRewriter
    {
        public sealed class Ref { public int At; public string Kind, Name, Path; public long PathId; public byte[] Guid; public int Type; }

        public sealed class Entry
        {
            public string Container, Name, TypeHash;
            public long PathId;
            public int Offset, Size;
            public List<object> Nodes;
            public List<Ref> Refs = new List<Ref>();
        }

        readonly byte[] data;
        readonly int dataBase;
        readonly Dictionary<(string, string), Entry> entries = new Dictionary<(string, string), Entry>();
        readonly Dictionary<string, Entry> byName = new Dictionary<string, Entry>();

        public ShaderPack(byte[] file)
        {
            data = file;
            if (Encoding.ASCII.GetString(file, 0, 8) != "UDPRSHP1") throw new ConvertException("not a Lustre shader pack");
            int n = BitConverter.ToInt32(file, 8);
            var idx = (Dictionary<string, object>)Json.Parse(Encoding.UTF8.GetString(file, 12, n));
            if (Convert.ToInt32(idx["version"]) != 1) throw new ConvertException($"shader pack version {idx["version"]}, this converter reads 1");
            dataBase = 12 + n;
            var list = new List<Entry>();
            foreach (Dictionary<string, object> e in (List<object>)idx["entries"])
            {
                var en = new Entry
                {
                    Container = (string)e["container"], Name = (string)e["name"], PathId = Convert.ToInt64(e["path_id"]),
                    Offset = Convert.ToInt32(e["offset"]), Size = Convert.ToInt32(e["size"]), TypeHash = (string)e["type_hash"],
                    Nodes = (List<object>)e["nodes"],
                };
                foreach (Dictionary<string, object> r in (List<object>)e["refs"])
                    en.Refs.Add(new Ref
                    {
                        At = Convert.ToInt32(r["at"]), Kind = (string)r["kind"],
                        Name = r.TryGetValue("name", out var nm) ? (string)nm : null,
                        Path = r.TryGetValue("path", out var pa) ? (string)pa : null,
                        PathId = r.TryGetValue("path_id", out var pi) ? Convert.ToInt64(pi) : 0,
                        Guid = r.TryGetValue("guid", out var g) ? PackUtil.Hex((string)g) : null,
                        Type = r.TryGetValue("type", out var ty) ? Convert.ToInt32(ty) : 0,
                    });
                entries[(en.Container, en.Name)] = en;
                list.Add(en);
            }
            list.Sort((a, b) =>
            {
                int ka = a.Container == "Dpr/shaders" ? 0 : 1, kb = b.Container == "Dpr/shaders" ? 0 : 1;
                return ka != kb ? ka - kb : string.CompareOrdinal(a.Container, b.Container);
            });
            foreach (var e in list) if (!byName.ContainsKey(e.Name)) byName[e.Name] = e;
        }

        /// <summary>Our build of a shader for a container; a container the pack was not made for (a mod's) gets the build in
        /// Dpr/shaders, else the first container holding it.</summary>
        public Entry Find(string container, string name, out bool exact)
        {
            exact = entries.TryGetValue((container, name), out var e);
            if (exact) return e;
            if (byName.TryGetValue(name, out e)) return e;
            throw new ConvertException($"no build of shader \"{name}\" (for {container}) in the shader pack");
        }

        public byte[] Raw(Entry e)
        {
            var b = new byte[e.Size];
            Mem.Copy(data, dataBase + e.Offset, b, 0, e.Size);
            return b;
        }

        public static string ShaderName(SerializedObject o)
        {
            Dictionary<string, object> v;
            try { v = TypeValue.ReadObject(o); } catch (TrailingBytesException x) { v = x.Value; }
            return (string)((Dictionary<string, object>)v["m_ParsedForm"])["m_Name"];
        }

        static int ExternalIndex(SerializedFile sf, Ref r)
        {
            for (int i = 0; i < sf.Externals.Count; i++) if (sf.Externals[i].Path == r.Path) return i + 1;
            if (sf.Externals.Count == 0) throw new ConvertException($"{sf.Name}: no external to copy a FileIdentifier layout from");
            sf.Externals.Add(new FileIdentifier { TempEmpty = sf.Externals[0].TempEmpty, Path = r.Path, Guid = r.Guid, Type = r.Type });
            return sf.Externals.Count;
        }

        /// <summary>Replaces every Shader object of a format-21 file with our build of the same name (path ID kept), gives the
        /// Shader type entry our tree and hash, adds the local dependencies the file lacks, patches dependency references.</summary>
        public int Apply(SerializedFile sf, string container, Dictionary<string, int> stats)
        {
            var shaders = new List<SerializedObject>();
            foreach (var o in sf.TableOrder) if (o.ClassId == 48) shaders.Add(o);
            if (shaders.Count == 0) return 0;
            // (our builds are little-endian bodies with references patched in that order: a big-endian file would read them wrong)
            if (sf.BigEndianData) throw new ConvertException($"{container}: a big-endian file holds Shader objects");
            int ti = shaders[0].TypeIndex;
            foreach (var o in shaders) if (o.TypeIndex != ti) throw new ConvertException($"{container}: Shader objects under more than one type entry");
            var placed = new List<(SerializedObject obj, Entry e)>();
            foreach (var o in shaders)
            {
                var e = Find(container, ShaderName(o), out bool exact);
                placed.Add((o, e));
                Stats.Add(stats, "shaders");
                if (!exact) Stats.Add(stats, "shaders_by_name");
            }
            var hash = placed[0].e.TypeHash;
            foreach (var p in placed) if (p.e.TypeHash != hash) throw new ConvertException($"{container}: our shaders for it come with different type trees");
            var st = sf.Types[ti];
            st.Tree = PackUtil.TreeOf(placed[0].e.Nodes);
            st.OldTypeHash = PackUtil.Hex(hash);
            st.TypeDependencies = Array.Empty<int>();
            var byNameHere = new Dictionary<string, long>();
            foreach (var p in placed) if (!byNameHere.ContainsKey(p.e.Name)) byNameHere[p.e.Name] = p.obj.PathId;
            var todo = new Stack<Entry>();
            foreach (var p in placed) todo.Push(p.e);
            while (todo.Count > 0)
            {
                var e = todo.Pop();
                foreach (var r in e.Refs)
                {
                    if (r.Kind != "local" || byNameHere.ContainsKey(r.Name)) continue;
                    var dep = Find(container, r.Name, out _);
                    if (dep.TypeHash != hash) throw new ConvertException($"{container}: added shader {dep.Name} comes with another type tree");
                    if (sf.Objects.ContainsKey(dep.PathId)) throw new ConvertException($"{container}: path ID {dep.PathId} of added shader {dep.Name} is taken");
                    var twin = new SerializedObject { PathId = dep.PathId, TypeIndex = ti, Data = Array.Empty<byte>() };
                    sf.Add(twin);
                    placed.Add((twin, dep));
                    byNameHere[dep.Name] = dep.PathId;
                    todo.Push(dep);
                    Stats.Add(stats, "shaders_added");
                }
            }
            foreach (var p in placed)
            {
                var raw = Raw(p.e);
                foreach (var r in p.e.Refs)
                {
                    int fid; long pid;
                    if (r.Kind == "local") { fid = 0; pid = byNameHere[r.Name]; }
                    else { fid = ExternalIndex(sf, r); pid = r.PathId; }
                    BitConverter.GetBytes(fid).CopyTo(raw, r.At);
                    BitConverter.GetBytes(pid).CopyTo(raw, r.At + 4);
                }
                p.obj.Data = raw;
            }
            return shaders.Count;
        }
    }

    public sealed class ScriptPack
    {
        public sealed class Entry
        {
            public List<object> Nodes;
            public byte[] Hashes;
            public Dictionary<string, object> Defaults, MonoScript;
            public TypeNode Tree;
        }

        const string LegacyAnimationKey = "Assembly-CSharp|DG.Tweening|DOTweenAnimation";
        const string SceneTweenKey = "Lustre.Player|Lustre.Animation|SceneTween";
        const string LegacyLifecycleKey = "DOTweenPro|DG.Tweening|DOTweenVisualManager";
        const string SceneLifecycleKey = "Lustre.Player|Lustre.Animation|SceneTweenLifecycle";

        // Serialized SceneTween.property values, also used by the Editor YAML migration.
        enum SceneProperty
        {
            AnchoredPosition = 0, LocalScale = 1, CanvasOpacity = 2, ImageColor = 3, ImageOpacity = 4,
            LocalPosition = 5, WorldRotation = 6, LocalRotation = 7, AnchoredShake = 8,
        }

        // DOTween Standard 1.3.055 serializes Ease through INTERNAL_Custom. The converter reads the integer.
        const int CustomEase = 37;

        readonly Dictionary<string, Entry> scripts = new Dictionary<string, Entry>();

        /// <summary>The pack is for a player with the free DOTween (setup/lib/tween_route.py): it has the layouts of Lustre's own animation
        /// components, and the game's become those. Without them (DOTween Pro, every released Lustre) they stay what they are.</summary>
        public bool MigratesAnimation => scripts.ContainsKey(SceneTweenKey);

        /// <summary>Engine classes in our layout (optional "classes" section, 2026-11-21): class ID -> tree + hashes. 74 AnimationClip:
        /// ClipUpgrade writes converted clips in it (the muscle clip as Unity 7's blob).</summary>
        readonly Dictionary<int, Entry> classes = new Dictionary<int, Entry>();
        static readonly Dictionary<string, Dictionary<string, string>> Renames = new Dictionary<string, Dictionary<string, string>>
        {
            { "TMP_FontAsset", new Dictionary<string, string> { { "material", "m_Material" } } },
            { "TMP_SpriteAsset", new Dictionary<string, string> { { "material", "m_Material" }, { "m_SpriteGlyphTable", "m_GlyphTable" } } },
            { "*TMP_Text", new Dictionary<string, string> { { "m_enableWordWrapping", "m_TextWrappingMode" }, { "m_isRightToLeft", "m_TextDirection" } } },
        };

        public ScriptPack(byte[] file)
        {
            string text;
            if (file.Length > 2 && file[0] == 0x78)                 // zlib: 2-byte header, deflate data, adler32
                using (var z = new DeflateStream(new MemoryStream(file, 2, file.Length - 6), CompressionMode.Decompress))
                using (var sr = new StreamReader(z, Encoding.UTF8)) text = sr.ReadToEnd();
            else text = Encoding.UTF8.GetString(file);
            var d = (Dictionary<string, object>)Json.Parse(text);
            if (Convert.ToInt32(d["version"]) != 1) throw new ConvertException($"script pack version {d["version"]}, this converter reads 1");
            foreach (var kv in (Dictionary<string, object>)d["scripts"])
            {
                var e = (Dictionary<string, object>)kv.Value;
                scripts[kv.Key] = new Entry
                {
                    Nodes = (List<object>)e["nodes"], Hashes = PackUtil.Hex((string)e["hashes"]), Defaults = (Dictionary<string, object>)e["defaults"],
                    MonoScript = e.TryGetValue("mono_script", out var identity) ? (Dictionary<string, object>)identity : null,
                };
            }
            if (d.TryGetValue("classes", out var cl) && cl is Dictionary<string, object> cd)
                foreach (var kv in cd)
                {
                    var e = (Dictionary<string, object>)kv.Value;
                    var nodes = (List<object>)e["nodes"];
                    classes[int.Parse(kv.Key, System.Globalization.CultureInfo.InvariantCulture)] = new Entry
                    {
                        Nodes = nodes, Hashes = PackUtil.Hex((string)e["hashes"]), Tree = PackUtil.TreeOf(nodes),   // built now: shared by the workers
                    };
                }
        }

        /// <summary>Our layout of an engine class (null when the pack has none): its tree; hashes = the type entry's hashes.</summary>
        public TypeNode ClassTree(int classId, out byte[] hashes)
        {
            hashes = null;
            if (!classes.TryGetValue(classId, out var e)) return null;
            hashes = e.Hashes;
            return e.Tree;
        }

        public static string Key(string assembly, string ns, string cls)
        {
            if (assembly.EndsWith(".dll", StringComparison.Ordinal)) assembly = assembly.Substring(0, assembly.Length - 4);
            return assembly + "|" + ns + "|" + cls;
        }

        /// <summary>MonoScripts of one file: (file name, path ID) -> (script key, class name).</summary>
        public static Dictionary<(string, long), (string key, string cls)> MonoScripts(SerializedFile sf)
        {
            var d = new Dictionary<(string, long), (string, string)>();
            foreach (var o in sf.TableOrder)
            {
                if (o.ClassId != 115) continue;
                Dictionary<string, object> m;
                try { m = TypeValue.ReadObject(o); } catch (TrailingBytesException x) { m = x.Value; }
                d[(sf.Name, o.PathId)] = (Key((string)m["m_AssemblyName"], (string)m["m_Namespace"], (string)m["m_ClassName"]), (string)m["m_ClassName"]);
            }
            return d;
        }

        internal static object Zero(TypeNode n)
        {
            if (n.IsArray) return n.Children[0].Children[1].Type == "char" ? (object)"" : new List<object>();
            switch (n.Type)
            {
                case "string": return "";
                case "float": case "double": return 0.0;
                case "bool": return false;
            }
            if (n.Children.Count == 0) return 0L;
            var d = new Dictionary<string, object>();
            foreach (var c in n.Children) d[c.Name] = Zero(c);
            return d;
        }

        static object Coerce(object v, TypeNode n)
        {
            switch (n.Type)
            {
                case "float": case "double": return Convert.ToDouble(v);
                case "bool": return Convert.ToBoolean(v);
                case "unsigned long long": case "UInt64": case "FileSize": return Convert.ToUInt64(v);   // (past long's range too)
            }
            if (n.Children.Count == 0 && !(v is string) && !(v is byte[])) return Convert.ToInt64(v);
            return v;
        }

        internal static object Rebuild(object old, TypeNode n, Dictionary<string, object> defaults, string path, Dictionary<string, string> renames)
        {
            if (n.Type == "string" || n.Children.Count == 0)
            {
                if (old == null) return defaults != null && defaults.TryGetValue(path, out var dv) ? dv : Zero(n);
                return Coerce(old, n);
            }
            if (n.IsArray)
            {
                if (old == null)
                    return defaults != null && defaults.TryGetValue(path, out var dv) && dv is List<object> l && l.Count == 0 ? dv : Zero(n);
                var elem = n.Children[0].Children[1];
                if (elem.Type == "char" || elem.Children.Count == 0) return old;   // primitive elements: written as they are
                var list = new List<object>();
                foreach (var x in (System.Collections.IList)old)
                    list.Add(x is Dictionary<string, object> ? Rebuild(x, elem, null, "", null) : x);
                return list;
            }
            if (n.Type == "pair") return old ?? new object[] { Zero(n.Children[0]), Zero(n.Children[1]) };
            var src = old as Dictionary<string, object> ?? new Dictionary<string, object>();
            var back = new Dictionary<string, string>();
            if (renames != null) foreach (var kv in renames) back[kv.Value] = kv.Key;
            var outd = new Dictionary<string, object>(n.Children.Count);
            foreach (var c in n.Children)
            {
                string p = path.Length == 0 ? c.Name : path + "/" + c.Name;
                object v = src.TryGetValue(c.Name, out var sv) ? sv : back.TryGetValue(c.Name, out var o) && src.TryGetValue(o, out var rv) ? rv : null;
                outd[c.Name] = Rebuild(v, c, defaults, p, null);
            }
            return outd;
        }

        /// <summary>A type's own tree with today's names of its renamed fields (a player does not know a field's former name:
        /// FormerlySerializedAs works in the Editor only). The data stays as it is.</summary>
        internal static bool RenameFields(SerializedType st, Dictionary<string, string> names)
        {
            var flat = new List<TypeNode>();
            bool any = false;
            foreach (var n in st.Tree.Walk())
            {
                var c = new TypeNode
                {
                    Type = n.Type, Name = n.Name, Level = n.Level, ByteSize = n.ByteSize, Index = n.Index, Version = n.Version, TypeFlags = n.TypeFlags,
                    MetaFlag = n.MetaFlag, RefTypeHash = n.RefTypeHash,
                };
                if (n.Level == st.Tree.Level + 1 && names.TryGetValue(n.Name, out string today) && st.Tree.Child(today) == null) { c.Name = today; any = true; }
                flat.Add(c);
            }
            if (any) st.Tree = TypeNode.FromFlat(flat);
            return any;
        }

        /// <summary>Rebuilds, in our layout, the MonoBehaviours whose script the pack lists. index: MonoScripts of the bundle's
        /// other files and of other bundles.</summary>
        public int Apply(SerializedFile sf, Dictionary<(string, long), (string key, string cls)> index, Dictionary<string, int> stats,
            Func<string, Dictionary<(string, long), (string key, string cls)>> otherFile = null,
            Func<string, long, string> targetScript = null)
        {
            var mine = MonoScripts(sf);
            bool migrateAnimation = scripts.TryGetValue(SceneTweenKey, out var animation);
            scripts.TryGetValue(SceneLifecycleKey, out var lifecycle);

            string TargetScript(int fileId, long id)
            {
                string file = sf.ExternalFileName(fileId);
                if (file != sf.Name || !sf.Objects.TryGetValue(id, out var target))
                    return targetScript?.Invoke(file, id);
                if (target.ClassId != 114 || target.Type.ScriptTypeIndex < 0)
                    return "";
                var (sourceFile, scriptId) = sf.ScriptTypes[target.Type.ScriptTypeIndex];
                return FindScript((sf.ExternalFileName(sourceFile), scriptId), mine, index, otherFile).key;
            }

            int n = 0;
            for (int ti = 0; ti < sf.Types.Count; ti++)
            {
                var st = sf.Types[ti];
                if (st.ClassId != 114 || st.ScriptTypeIndex < 0 || st.Tree == null && !migrateAnimation) continue;
                var (fi, lid) = sf.ScriptTypes[st.ScriptTypeIndex];
                var script = FindScript((sf.ExternalFileName(fi), lid), mine, index, otherFile);
                if (script.key == null) continue;
                // The MonoScript can come from an already converted lower mod layer. Identify the stored layout separately.
                bool legacyTweenLayout = st.Tree?.Child("animationType") != null || st.Tree?.Child("targetType") != null;
                bool legacyLifecycleLayout = st.Tree?.Child("preset") != null || st.Tree?.Child("onEnableBehaviour") != null
                    || st.Tree?.Child("onDisableBehaviour") != null;
                bool migrateTween = migrateAnimation && (script.key == LegacyAnimationKey ||
                    (script.key == SceneTweenKey && legacyTweenLayout));
                bool migrateLifecycle = migrateAnimation && (script.key == LegacyLifecycleKey ||
                    (script.key == SceneLifecycleKey && legacyLifecycleLayout));
                if (migrateAnimation && script.key == SceneTweenKey && !migrateTween &&
                    (st.Tree?.Child("property") == null || st.Tree.Child("subject") == null || st.Tree.Child("seconds") == null))
                    throw new ConvertException($"{sf.Name}: unrecognized scene tween layout");
                if (migrateAnimation && script.key == SceneLifecycleKey && !migrateLifecycle &&
                    (st.Tree?.Child("m_Enabled") == null || st.Tree.Child("m_GameObject") == null))
                    throw new ConvertException($"{sf.Name}: unrecognized scene lifecycle layout");
                bool migrate = migrateTween || migrateLifecycle;
                if (migrateAnimation && !migrateLifecycle &&
                    (script.key.EndsWith("|DG.Tweening|DOTweenVisualManager", StringComparison.Ordinal) ||
                    script.key.EndsWith("|DG.Tweening|DOTweenPath", StringComparison.Ordinal)))
                    throw new ConvertException($"{sf.Name}: no verified migration for {script.key}");
                if (st.Tree == null)
                {
                    if (migrate) throw new ConvertException($"{sf.Name}: missing original scene animation layout");
                    continue;
                }
                var entry = migrateLifecycle ? lifecycle : animation;
                if (migrate && entry == null)
                    throw new ConvertException($"scripts.pack has no Unity-generated destination for {script.key}");
                if (!migrate && !scripts.TryGetValue(script.key, out entry))
                {
                    // (no layout of ours: the player reads it by its own, by field names, so those must be today's)
                    if (script.cls != null && Renames.TryGetValue(script.cls, out var names) && RenameFields(st, names))
                        Stats.Add(stats, "fields renamed " + script.cls, 1);
                    continue;
                }
                var objs = new List<SerializedObject>();
                foreach (var o in sf.TableOrder) if (o.TypeIndex == ti) objs.Add(o);
                var oldFields = new HashSet<string>();
                foreach (var c in st.Tree.Children) oldFields.Add(c.Name);
                var renames = new Dictionary<string, string>();
                if (Renames.TryGetValue(script.cls, out var r1)) foreach (var kv in r1) renames[kv.Key] = kv.Value;
                if (oldFields.Contains("m_enableWordWrapping") || oldFields.Contains("m_isRightToLeft"))
                    foreach (var kv in Renames["*TMP_Text"]) renames[kv.Key] = kv.Value;
                var olds = new List<Dictionary<string, object>>();
                foreach (var o in objs)
                {
                    try
                    {
                        var old = TypeValue.ReadObject(o);
                        if (migrateTween)
                        {
                            old = SceneAnimation(old, sf.Name, o.PathId);
                            RewriteSceneEvents(old, TargetScript, $"{sf.Name}: scene animation {o.PathId}");
                        }
                        olds.Add(migrateLifecycle ? SceneLifecycle(old, sf.Name, o.PathId) : old);
                    }
                    catch (TrailingBytesException x) when (!migrate) { olds.Add(x.Value); }
                    catch (KeyNotFoundException x) when (migrate)
                    {
                        throw new ConvertException($"{sf.Name}: scene animation {o.PathId} has an incomplete source layout ({x.Message})");
                    }
                }
                entry.Tree = entry.Tree ?? PackUtil.TreeOf(entry.Nodes);
                st.Tree = entry.Tree;
                st.ScriptId = new byte[16]; Mem.Copy(entry.Hashes, 0, st.ScriptId, 0, 16);
                st.OldTypeHash = new byte[16]; Mem.Copy(entry.Hashes, 16, st.OldTypeHash, 0, 16);
                st.TypeDependencies = Array.Empty<int>();
                for (int i = 0; i < objs.Count; i++)
                {
                    var value = (Dictionary<string, object>)Rebuild(olds[i], entry.Tree, entry.Defaults, "", renames);
                    var raw = TypeValue.WriteObject(value, entry.Tree, sf.BigEndianData);
                    var back = TypeValue.ReadObject(new SerializedObject { Data = raw, File = sf, TypeIndex = ti });
                    if (back.Count != value.Count) throw new ConvertException($"{script.key}: rebuilt object does not read back");
                    objs[i].Data = raw;
                    n++;
                }
                Stats.Add(stats, "migrated " + script.cls, objs.Count);
            }
            if (migrateAnimation)
            {
                foreach (var o in sf.TableOrder)
                {
                    if (o.ClassId != 115 || !mine.TryGetValue((sf.Name, o.PathId), out var script)) continue;
                    if (script.key != LegacyAnimationKey && script.key != LegacyLifecycleKey) continue;
                    var replacement = script.key == LegacyLifecycleKey ? lifecycle : animation;
                    if (replacement?.MonoScript == null)
                        throw new ConvertException($"scripts.pack has no Unity-generated MonoScript identity for {script.key}");
                    var value = TypeValue.ReadObject(o);
                    foreach (var field in replacement.MonoScript) value[field.Key] = field.Value;
                    o.Data = TypeValue.WriteObject(value, o.Type.Tree, sf.BigEndianData);
                }
            }
            return n;
        }

        internal static (string key, string cls) FindScript((string file, long id) pointer,
            Dictionary<(string, long), (string key, string cls)> mine,
            Dictionary<(string, long), (string key, string cls)> index,
            Func<string, Dictionary<(string, long), (string key, string cls)>> otherFile)
        {
            if (mine != null && mine.TryGetValue(pointer, out var script)) return script;
            if (index != null && index.TryGetValue(pointer, out script)) return script;
            var other = otherFile?.Invoke(pointer.file);
            return other != null && other.TryGetValue(pointer, out script) ? script : default;
        }

        // Serialized component pointers, kept separately from MonoScript definitions across files and mod layers.
        internal static void IndexComponents(SerializedFile sf, Dictionary<(string, long), (string file, long id)> index)
        {
            foreach (var obj in sf.TableOrder)
                if (obj.ClassId == 114 && obj.Type.ScriptTypeIndex >= 0)
                {
                    var (file, id) = sf.ScriptTypes[obj.Type.ScriptTypeIndex];
                    index[(sf.Name, obj.PathId)] = (sf.ExternalFileName(file), id);
                }
        }

        // This is the serialized callback subset of the independently implemented SceneTween controls.
        static readonly Dictionary<string, string> SceneControls = new Dictionary<string, string>
        {
            ["DOComplete"] = "Complete", ["DOKill"] = "Stop", ["DOPlayBackwards"] = "Reverse",
            ["DOPlayForward"] = "Play", ["DORestart"] = "Restart", ["DORewind"] = "Rewind",
        };

        internal static void RewriteSceneEvents(Dictionary<string, object> animation, Func<int, long, string> targetScript, string where)
        {
            foreach (string field in new[] { "completed", "rewound" })
            {
                if (animation[field] == null) continue;
                if (animation[field] is not Dictionary<string, object> evt ||
                    !evt.TryGetValue("m_PersistentCalls", out var persistent) || persistent is not Dictionary<string, object> listeners ||
                    !listeners.TryGetValue("m_Calls", out var calls) || calls is not List<object> list)
                    throw new ConvertException($"{where}: unreadable {field} persistent calls");
                foreach (var item in list)
                {
                    if (item is not Dictionary<string, object> call || !call.TryGetValue("m_Target", out var value) ||
                        value is not Dictionary<string, object> pointer)
                        throw new ConvertException($"{where}: unreadable {field} callback target");
                    long id = Convert.ToInt64(pointer["m_PathID"]);
                    if (id == 0 || (call.TryGetValue("m_CallState", out var state) && Convert.ToInt32(state) == 0)) continue;
                    string target = targetScript(Convert.ToInt32(pointer["m_FileID"]), id);
                    call.TryGetValue("m_TargetAssemblyTypeName", out var type);
                    string name = (type as string)?.Split(',')[0].Trim();
                    bool tween = target == LegacyAnimationKey || target == SceneTweenKey ||
                        (target == null && (name == "DG.Tweening.DOTweenAnimation" || name == "Lustre.Animation.SceneTween"));
                    bool manager = target == LegacyLifecycleKey || target == SceneLifecycleKey ||
                        (target == null && (name == "DG.Tweening.DOTweenVisualManager" || name == "Lustre.Animation.SceneTweenLifecycle"));
                    if (!tween && !manager) continue;
                    string method = call.TryGetValue("m_MethodName", out var methodValue) ? methodValue as string : null;
                    if (string.IsNullOrEmpty(method)) continue; // blank listeners have no action to migrate
                    if (!call.TryGetValue("m_Mode", out var mode) || Convert.ToInt32(mode) is not (0 or 1) || manager)
                        throw new ConvertException($"{where}: unsupported {field} callback {method} on a migrated component");
                    if (!SceneControls.TryGetValue(method, out var replacement))
                    {
                        if (!SceneControls.ContainsValue(method))
                            throw new ConvertException($"{where}: unsupported {field} callback {method} on a migrated component");
                        replacement = method;
                    }
                    call["m_MethodName"] = replacement;
                    call["m_TargetAssemblyTypeName"] = "Lustre.Animation.SceneTween, Lustre.Player";
                }
            }
        }

        static Dictionary<string, object> SceneLifecycle(Dictionary<string, object> old, string file, long path)
        {
            if (Convert.ToInt32(old["preset"]) != 0 || Convert.ToInt32(old["onEnableBehaviour"]) != 0 ||
                Convert.ToInt32(old["onDisableBehaviour"]) != 0)
                throw new ConvertException($"{file}: scene lifecycle {path} has unverified activation settings");
            return new Dictionary<string, object>
            {
                ["m_GameObject"] = old["m_GameObject"], ["m_Enabled"] = old["m_Enabled"],
                ["m_Script"] = old["m_Script"], ["m_Name"] = old["m_Name"],
            };
        }

        // These input codes are scoped to observed Switch asset bindings. The destination uses its own property enum.
        internal static Dictionary<string, object> SceneAnimation(Dictionary<string, object> old, string file, long path)
        {
            int Integer(string key) => Convert.ToInt32(old[key]);
            bool Flag(string key) => Integer(key) != 0;
            var mode = (Integer("animationType"), Integer("targetType"), Integer("forcedTargetType"));
            ConvertException Unverified(string reason) =>
                new ConvertException($"{file}: scene animation {path} (binding {mode}): {reason}");
            var property = mode switch
            {
                (1, 5, 0) when !Flag("optionalBool0") => SceneProperty.AnchoredPosition,
                (2, 11, 0) when !Flag("optionalBool0") => SceneProperty.LocalPosition,
                (3, 11, 0) => SceneProperty.WorldRotation,
                (4, 11, 0) => SceneProperty.LocalRotation,
                (5, 11, 0) when Flag("optionalBool0") => SceneProperty.LocalScale,
                // Both values of the stored color option produce the same Image RGBA tween.
                (6, 3, 0) => SceneProperty.ImageColor,
                (7, 2, 0) or (7, 3, 2) => SceneProperty.CanvasOpacity,
                (7, 3, 0) or (7, 3, 3) => SceneProperty.ImageOpacity,
                (12, 5, 0) when !Flag("isFrom") && !Flag("isRelative") && Integer("optionalInt0") >= 2 =>
                    SceneProperty.AnchoredShake,
                _ => throw Unverified("unsupported animation kind or options"),
            };
            if (!Flag("isActive") || !Flag("isValid") || !Flag("tweenTargetIsTargetGO")
                || Flag("isSpeedBased") || Flag("useTargetAsV3") || Integer("updateType") != 0)
                throw Unverified("unsupported timing or target settings");
            // These are the contiguous Ease, LoopType and RotateMode values in the pinned Standard ZIP.
            int easing = Integer("easeType");
            if (easing is < 0 or > CustomEase || Integer("loopType") is < 0 or > 2 ||
                Integer("optionalRotationMode") is < 0 or > 3)
                throw Unverified("unknown standard DOTween enum value");
            foreach (var name in new[] { "hasOnStart", "hasOnPlay", "hasOnUpdate", "hasOnStepComplete", "hasOnTweenCreated" })
                if (Flag(name)) throw Unverified("unsupported UnityEvent " + name);
            if (old["target"] is not Dictionary<string, object> target || Convert.ToInt64(target["m_PathID"]) == 0)
                throw Unverified("missing animation target");
            if (!Flag("targetIsSelf") && (old["targetGO"] is not Dictionary<string, object> targetObject ||
                Convert.ToInt64(targetObject["m_PathID"]) == 0))
                throw Unverified("missing external target GameObject");

            var vector = old["endValueV3"];
            if (property == SceneProperty.LocalScale)
            {
                var scale = old["endValueFloat"];
                vector = new Dictionary<string, object> { ["x"] = scale, ["y"] = scale, ["z"] = scale };
            }
            bool shake = property == SceneProperty.AnchoredShake;
            return new Dictionary<string, object>
            {
                ["m_GameObject"] = old["m_GameObject"], ["m_Enabled"] = old["m_Enabled"],
                ["m_Script"] = old["m_Script"], ["m_Name"] = old["m_Name"],
                ["property"] = (int)property, ["subject"] = target, ["vectorDestination"] = vector,
                ["opacityDestination"] = old["endValueFloat"], ["colorDestination"] = old["endValueColor"],
                ["seconds"] = old["duration"], ["wait"] = old["delay"], ["easing"] = old["easeType"],
                ["useEasingCurve"] = easing == CustomEase,
                ["easingCurve"] = old["easeCurve"],
                ["rotationMode"] = old["optionalRotationMode"], ["playOnStart"] = old["autoPlay"],
                ["shakeVibrato"] = shake ? old["optionalInt0"] : null,
                ["shakeRandomness"] = shake ? old["optionalFloat0"] : null,
                ["shakeSnapping"] = shake && Flag("optionalBool0"),
                ["relative"] = old["isRelative"], ["from"] = old["isFrom"],
                ["unscaledTime"] = old["isIndependentUpdate"], ["autoKill"] = old["autoKill"],
                ["tweenId"] = old["id"],
                ["loops"] = old["loops"], ["loopType"] = old["loopType"],
                ["completed"] = Flag("hasOnComplete") ? old["onComplete"] : null,
                ["rewound"] = Flag("hasOnRewind") ? old["onRewind"] : null,
            };
        }
    }

    public static class Stats
    {
        public static void Add(Dictionary<string, int> s, string k, int n = 1)
        {
            if (s == null) return;
            s.TryGetValue(k, out int v);
            s[k] = v + n;
        }
    }
}
