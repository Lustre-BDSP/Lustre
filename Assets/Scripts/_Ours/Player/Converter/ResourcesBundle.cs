// The game's Resources (Switch romfs/Data/resources.assets) as one Switch-format asset bundle, which the bundle converter then
// turns into a bundle our player loads (PcResources answers Resources.Load from it). Part of the first start of a player that
// ships no game content (the product, docs/PLAYER_PACKAGING.md).
//
// resources.assets has no type trees, keeps its MonoScripts in globalgamemanagers.assets, and is named by the Resources paths
// of globalgamemanagers' ResourceManager. So this:
//  - gives every type its 2019.4 tree: Unity's classes from the Switch bundles (ClassTrees), scripts from the generated
//    assemblies (ScriptTrees), TextAsset (in no bundle) built here; every object must read to exactly its length;
//  - copies the MonoScripts it uses into the file, each naming the assembly that holds its class in our player (Wwise in
//    AkWwise, the game's own libraries flattened into Assembly-CSharp: the caller decides);
//  - leaves out shaders the shader pack has no build of (their materials keep no shader) and says which, and the Switch-only
//    scripts (SwitchOnlyScripts);
//  - renumbers the objects from 2 and adds the AssetBundle object (path ID 1) whose container names are the Resources paths,
//    each with its preload closure;
//  - puts the file and its .resS into a Switch UnityFS archive under its own CAB name.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcConvert
{
    public static class ResourcesBundle
    {
        public const string Cab = "CAB-lustre-resources", Container = "lustre/resources", BundleName = "lustre_resources";
        const int Switch = 38, MonoBehaviour = 114, MonoScript = 115, AssetBundle = 142, TextAsset = 49, Shader = 48, ResourceManager = 147;

        /// <summary>Script classes only the Switch uses, left out of the bundle. AkSwitchSettings: Wwise's Switch platform settings
        /// (AkWwiseInitializationSettings.PlatformSettingsList skips a null entry); its constructor writes a field that the
        /// supplied Wwise source keeps private, so building it throws FieldAccessException (the start-up settings object's preload reaches it
        /// through the game's manager prefab and its Wwise settings).</summary>
        static readonly HashSet<string> SwitchOnlyScripts = new HashSet<string>(StringComparer.Ordinal) { "AkSwitchSettings" };

        public sealed class Result
        {
            public byte[] Archive;
            public int Objects, Scripts, Paths;
            public List<string> DroppedShaders = new List<string>();
            public List<string> Notes = new List<string>();
        }

        /// <summary>The classes whose trees the build needs from the bundles (for ClassTrees.Missing / Scan).</summary>
        public static List<int> NeededClasses(string dataDir, out string unityVersion)
        {
            var res = SerializedFile.Read(File.ReadAllBytes(Path.Combine(dataDir, "resources.assets")), "resources.assets");
            unityVersion = res.UnityVersion;
            var l = new List<int> { MonoScript, AssetBundle };
            foreach (var t in res.Types) if (t.ClassId != MonoBehaviour && t.ClassId != TextAsset && !l.Contains(t.ClassId)) l.Add(t.ClassId);
            return l;
        }

        /// <param name="dataDir">the dump's romfs/Data</param>
        /// <param name="assemblyFor">(Switch assembly, namespace, class) -> the assembly file name that holds the class here</param>
        /// <param name="shaderKnown">the shader pack has a build of this shader name</param>
        public static Result Build(string dataDir, ClassTrees classes, ScriptTrees scripts, Func<string, string, string, string> assemblyFor,
            Func<string, bool> shaderKnown)
        {
            var result = new Result();
            var res = SerializedFile.Read(File.ReadAllBytes(Path.Combine(dataDir, "resources.assets")), "resources.assets");
            var gga = SerializedFile.Read(File.ReadAllBytes(Path.Combine(dataDir, "globalgamemanagers.assets")), "globalgamemanagers.assets");
            var ggm = SerializedFile.Read(File.ReadAllBytes(Path.Combine(dataDir, "globalgamemanagers")), "globalgamemanagers");
            string resSPath = Path.Combine(dataDir, "resources.assets.resS");
            byte[] resS = File.Exists(resSPath) ? File.ReadAllBytes(resSPath) : null;
            if (res.TargetPlatform != Switch) throw new ConvertException($"resources.assets: target platform {res.TargetPlatform}, expected Switch");
            if (res.RefTypes.Count > 0) throw new ConvertException("resources.assets: SerializeReference types are not handled");
            string ver = res.UnityVersion;
            bool big = res.BigEndianData;

            // 1. the Resources paths: globalgamemanagers' ResourceManager, entries pointing into resources.assets
            var rm = ggm.TableOrder.FirstOrDefault(o => o.ClassId == ResourceManager) ?? throw new ConvertException("globalgamemanagers: no ResourceManager");
            var paths = new List<(string name, long pid)>();
            {
                var r = new BinReader(rm.Data, ggm.BigEndianData);
                int n = r.S32();
                for (int i = 0; i < n; i++)
                {
                    string name = r.AlignedString();
                    int fid = r.S32();
                    long pid = r.S64();
                    if (fid > 0 && ggm.ExternalFileName(fid) == "resources.assets") paths.Add((name, pid));
                }
            }
            foreach (var (name, pid) in paths)
                if (!res.Objects.ContainsKey(pid)) throw new ConvertException($"Resources path {name}: object {pid} is not in resources.assets");
            if (paths.Count == 0) throw new ConvertException("globalgamemanagers: the ResourceManager names nothing in resources.assets");

            // 2. trees
            var problems = new List<string>();
            int ggaIndex = res.ExternalIndex("globalgamemanagers.assets");
            int msType = gga.Types.FindIndex(t => t.ClassId == MonoScript);
            if (ggaIndex == 0 || msType < 0) throw new ConvertException("resources.assets: its MonoScripts are not where expected");
            var msTree = classes.Tree(ver, MonoScript, out _) ?? throw new ConvertException($"no {ver} MonoScript tree");
            gga.Types[msType].Tree = msTree;
            gga.HasTypeTree = true;
            var scriptNames = new Dictionary<long, (string asm, string ns, string cls)>();
            (string asm, string ns, string cls) ScriptOf(long pid)
            {
                if (scriptNames.TryGetValue(pid, out var s)) return s;
                if (!gga.Objects.TryGetValue(pid, out var o) || o.ClassId != MonoScript) throw new ConvertException($"globalgamemanagers.assets: no MonoScript {pid}");
                var v = TypeValue.ReadObject(o);
                return scriptNames[pid] = ((string)v["m_AssemblyName"], (string)v["m_Namespace"], (string)v["m_ClassName"]);
            }
            for (int ti = 0; ti < res.Types.Count; ti++)
            {
                var st = res.Types[ti];
                try
                {
                    if (st.ClassId == MonoBehaviour)
                    {
                        if (st.ScriptTypeIndex < 0) { problems.Add($"type {ti}: a MonoBehaviour without a script"); continue; }
                        var (fi, pid) = res.ScriptTypes[st.ScriptTypeIndex];
                        if (fi != ggaIndex) { problems.Add($"type {ti}: script in file {fi}"); continue; }
                        var (asm, ns, cls) = ScriptOf(pid);
                        st.Tree = scripts.For(asm, ns, cls);
                    }
                    else if (st.ClassId == TextAsset) st.Tree = TextAssetTree();
                    else st.Tree = classes.Tree(ver, st.ClassId, out _) ?? throw new ConvertException($"no {ver} tree of class {st.ClassId}");
                }
                catch (ConvertException x) { problems.Add($"type {ti} (class {st.ClassId}): {x.Message}"); }
            }
            if (problems.Count > 0) throw new ConvertException("resources.assets: " + string.Join("; ", problems.Take(8)) + (problems.Count > 8 ? $" (+{problems.Count - 8})" : ""));
            res.HasTypeTree = true;

            // every object reads to exactly its length (a wrong tree shows here, not in the player)
            var values = new Dictionary<long, Dictionary<string, object>>();
            foreach (var o in res.TableOrder)
            {
                try { values[o.PathId] = TypeValue.ReadObject(o); }
                catch (TrailingBytesException x) { problems.Add($"{o.Type.Tree.Type} {o.PathId}: read {x.Read} of {x.Size} bytes"); }
                catch (ConvertException x) { problems.Add($"{o.Type.Tree.Type} {o.PathId}: {x.Message}"); }
            }
            if (problems.Count > 0) throw new ConvertException("resources.assets: " + string.Join("; ", problems.Take(8)) + (problems.Count > 8 ? $" (+{problems.Count - 8})" : ""));

            // type names the game resolves by Type.GetType (assembly-qualified names in the start-up settings
            // object's initialise methods): the assembly that holds the type in this player (setup/stages/startup.py does the same for the editor)
            var requalified = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var v in values.Values) Requalify(v, assemblyFor, requalified);
            foreach (var kv in requalified.OrderBy(k => k.Key, StringComparer.Ordinal))
                result.Notes.Add($"{kv.Value} serialized type names {kv.Key}");

            // 3. what stays: every object but the shaders we have no build of and the Switch-only scripts (their pointers cleared)
            var drop = new HashSet<long>();
            var switchOnly = new SortedDictionary<string, int>(StringComparer.Ordinal);
            foreach (var o in res.TableOrder)
            {
                if (o.ClassId == MonoBehaviour)
                {
                    var (sfi, spid) = res.ScriptTypes[o.Type.ScriptTypeIndex];
                    string cls = sfi == ggaIndex ? ScriptOf(spid).cls : null;
                    if (cls != null && SwitchOnlyScripts.Contains(cls))
                    {
                        drop.Add(o.PathId);
                        switchOnly[cls] = switchOnly.TryGetValue(cls, out var c) ? c + 1 : 1;
                    }
                    continue;
                }
                if (o.ClassId != Shader) continue;
                string name = ShaderPack.ShaderName(o);
                if (!shaderKnown(name)) { drop.Add(o.PathId); result.DroppedShaders.Add(name); }
            }
            foreach (var kv in switchOnly) result.Notes.Add($"{kv.Value} {kv.Key} left out (Switch only)");
            var map = new Dictionary<long, long>();                     // old local path ID -> new
            long next = 2;
            foreach (var pid in res.Objects.Keys) if (!drop.Contains(pid)) map[pid] = next++;
            var scriptMap = new Dictionary<long, long>();               // globalgamemanagers.assets MonoScript -> new
            foreach (var (fi, pid) in res.ScriptTypes)
                if (fi == ggaIndex && !scriptMap.ContainsKey(pid)) { ScriptOf(pid); scriptMap[pid] = next++; }

            // 4. pointers: local ones renumbered, the MonoScripts now local, the other externals one lower
            var externals = new List<FileIdentifier>(res.Externals);
            externals.RemoveAt(ggaIndex - 1);
            int dangling = 0;
            string streamPath = "archive:/" + Cab + "/" + Cab + ".resS";
            var links = new Dictionary<long, List<long>>();             // new path ID -> the local objects it points at
            void Remap(object v, List<long> outLinks)
            {
                if (v is Dictionary<string, object> d)
                {
                    if (d.Count == 2 && d.TryGetValue("m_FileID", out var f) && d.TryGetValue("m_PathID", out var p))
                    {
                        int fid = Convert.ToInt32(f);
                        long pid = Convert.ToInt64(p);
                        if (fid == 0 && pid == 0) return;
                        if (fid == 0) pid = map.TryGetValue(pid, out var np) ? np : DanglingPid(ref dangling);
                        else if (fid == ggaIndex) { pid = scriptMap.TryGetValue(pid, out var sp) ? sp : DanglingPid(ref dangling); fid = 0; }
                        else if (fid > ggaIndex) fid--;
                        d["m_FileID"] = fid;
                        d["m_PathID"] = pid;
                        if (fid == 0 && pid != 0) outLinks.Add(pid);
                        return;
                    }
                    if (d.TryGetValue("path", out var sp2) && sp2 is string s && s.Length > 0 && d.ContainsKey("offset") && d.ContainsKey("size"))
                        d["path"] = streamPath;
                    foreach (var k in d.Keys.ToList()) Remap(d[k], outLinks);
                }
                else if (v is List<object> l) foreach (var x in l) Remap(x, outLinks);
                else if (v is object[] pair) foreach (var x in pair) Remap(x, outLinks);
            }

            var types = new List<SerializedType>(res.Types);
            var outF = new SerializedFile
            {
                Name = Cab, Version = res.Version, BigEndianData = big, Reserved = res.Reserved, UnityVersion = ver,
                TargetPlatform = res.TargetPlatform, HasTypeTree = true, Types = types, Externals = externals,
                UserInformation = res.UserInformation,
            };
            var objects = new List<SerializedObject>();
            foreach (var o in res.TableOrder)
            {
                if (drop.Contains(o.PathId)) continue;
                var v = values[o.PathId];
                var l = new List<long>();
                Remap(v, l);
                links[map[o.PathId]] = l;
                // a TextAsset as it was: its m_Script may be any bytes (a string value would turn invalid UTF-8 into U+FFFD), and it
                // holds no pointer to renumber (it read to exactly its length above, in this file's byte order)
                byte[] data = o.ClassId == TextAsset ? o.Data : TypeValue.WriteObject(v, o.Type.Tree, big);
                objects.Add(new SerializedObject { PathId = map[o.PathId], TypeIndex = o.TypeIndex, Data = data });
            }
            foreach (var (fi, pid) in res.ScriptTypes)
                outF.ScriptTypes.Add(fi == ggaIndex ? (0, scriptMap[pid]) : (fi > ggaIndex ? fi - 1 : fi, pid));

            // 5. the MonoScripts, naming the assembly that holds the class in this player
            int msIndex = types.Count;
            types.Add(new SerializedType { ClassId = MonoScript, OldTypeHash = (byte[])gga.Types[msType].OldTypeHash.Clone(), Tree = msTree });
            foreach (var kv in scriptMap)
            {
                var v = TypeValue.ReadObject(gga.Objects[kv.Key]);
                var (asm, ns, cls) = scriptNames[kv.Key];
                string here = assemblyFor(asm, ns, cls);
                if (here != asm) { v["m_AssemblyName"] = here; result.Notes.Add($"{(ns.Length > 0 ? ns + "." : "")}{cls}: {asm} -> {here}"); }
                objects.Add(new SerializedObject { PathId = kv.Value, TypeIndex = msIndex, Data = TypeValue.WriteObject(v, msTree, big) });
                links[kv.Value] = new List<long>();
            }

            // 6. the AssetBundle object: the Resources paths with their preload closures
            var abTree = classes.Tree(ver, AssetBundle, out var abHash) ?? throw new ConvertException($"no {ver} AssetBundle tree");
            int abIndex = types.Count;
            types.Add(new SerializedType { ClassId = AssetBundle, OldTypeHash = abHash, Tree = abTree });
            var ab = (Dictionary<string, object>)ScriptPack.Zero(abTree);
            var preload = new List<object>();
            var container = new List<object>();
            foreach (var (name, oldPid) in paths.OrderBy(p => p.name, StringComparer.Ordinal).ThenBy(p => p.pid))
            {
                if (!map.TryGetValue(oldPid, out var pid)) { result.Notes.Add($"Resources path {name}: its object was left out"); continue; }
                var closure = new List<long>();
                var seen = new HashSet<long>();
                var stack = new Stack<long>();
                stack.Push(pid);
                while (stack.Count > 0)
                {
                    long x = stack.Pop();
                    if (!seen.Add(x)) continue;
                    closure.Add(x);
                    if (links.TryGetValue(x, out var outs)) for (int i = outs.Count - 1; i >= 0; i--) stack.Push(outs[i]);
                }
                int start = preload.Count;
                foreach (var x in closure) preload.Add(PPtr(x));
                var info = (Dictionary<string, object>)ScriptPack.Zero(abTree.Child("m_MainAsset"));
                info["preloadIndex"] = start;
                info["preloadSize"] = closure.Count;
                info["asset"] = PPtr(pid);
                container.Add(new object[] { name, info });
            }
            ab["m_Name"] = BundleName;
            ab["m_AssetBundleName"] = BundleName;
            ab["m_PreloadTable"] = preload;
            ab["m_Container"] = container;
            if (ab.ContainsKey("m_RuntimeCompatibility")) ab["m_RuntimeCompatibility"] = 1u;
            if (ab.ContainsKey("m_PathFlags")) ab["m_PathFlags"] = 7;
            objects.Add(new SerializedObject { PathId = 1, TypeIndex = abIndex, Data = TypeValue.WriteObject(ab, abTree, big) });

            foreach (var o in objects.OrderBy(o => o.PathId)) outF.Add(o);
            if (dangling > 0) result.Notes.Add($"{dangling} pointers to objects not in the file cleared");

            // 7. the archive
            var a = new UnityFs { Version = 7, EngineVersion = ver };
            a.Entries.Add(new ArchiveEntry { Name = Cab, Flags = 4, Data = outF.Write() });
            if (resS != null) a.Entries.Add(new ArchiveEntry { Name = Cab + ".resS", Flags = 0, Data = resS });
            result.Archive = a.Write();
            result.Objects = objects.Count;
            result.Scripts = scriptMap.Count;
            result.Paths = container.Count;
            return result;
        }

        /// <summary>Points every SerializedMethod type name ("Ns.Type, Assembly, Version=...") at the assembly that holds the type
        /// here; the game's libraries are flattened into the game assembly, where the shipped name finds nothing.</summary>
        internal static void Requalify(object v, Func<string, string, string, string> assemblyFor, Dictionary<string, int> changed)
        {
            if (v is Dictionary<string, object> d)
            {
                if (d.TryGetValue("_assemblyQualifiedName", out var q) && q is string aqn && Requalified(aqn, assemblyFor) is string now)
                {
                    d["_assemblyQualifiedName"] = now;
                    string key = AssemblyOf(aqn) + " -> " + AssemblyOf(now);
                    changed[key] = changed.TryGetValue(key, out int n) ? n + 1 : 1;
                }
                foreach (var x in d.Values) Requalify(x, assemblyFor, changed);
            }
            else if (v is List<object> l) foreach (var x in l) Requalify(x, assemblyFor, changed);
            else if (v is object[] pair) foreach (var x in pair) Requalify(x, assemblyFor, changed);
        }

        static string AssemblyOf(string aqn) { int i = aqn.IndexOf(", ", StringComparison.Ordinal); string r = aqn.Substring(i + 2); int j = r.IndexOf(','); return j < 0 ? r : r.Substring(0, j); }

        /// <summary>The name with its assembly replaced, or null when it stays (generic names are left as they are).</summary>
        internal static string Requalified(string aqn, Func<string, string, string, string> assemblyFor)
        {
            if (string.IsNullOrEmpty(aqn) || aqn.IndexOf('[') >= 0) return null;
            int i = aqn.IndexOf(", ", StringComparison.Ordinal);
            if (i <= 0) return null;
            string type = aqn.Substring(0, i), asm = AssemblyOf(aqn);
            int dot = type.LastIndexOf('.');
            string ns = dot < 0 ? "" : type.Substring(0, dot), cls = (dot < 0 ? type : type.Substring(dot + 1)).Replace('+', '/');
            string here = assemblyFor(asm + ".dll", ns, cls);
            if (here.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) here = here.Substring(0, here.Length - 4);
            // the version goes with the shipped assembly's name: a bare name binds to the assembly of that name this player loaded
            return here == asm ? null : type + ", " + here;
        }

        static long DanglingPid(ref int n) { n++; return 0; }

        static Dictionary<string, object> PPtr(long pid) => new Dictionary<string, object> { ["m_FileID"] = 0, ["m_PathID"] = pid };

        /// <summary>TextAsset (2019.4): m_Name, m_Script. In no Switch bundle.</summary>
        static TypeNode TextAssetTree()
        {
            var root = new TypeNode { Type = "TextAsset", Name = "Base", ByteSize = -1, Version = 1 };
            root.Children.Add(StringNode("m_Name"));
            root.Children.Add(StringNode("m_Script"));
            root.Renumber();
            return root;
        }

        static TypeNode StringNode(string name)
        {
            var s = new TypeNode { Type = "string", Name = name, ByteSize = -1, Version = 1, MetaFlag = 0x8000 };
            var arr = new TypeNode { Type = "Array", Name = "Array", ByteSize = -1, Version = 1, TypeFlags = 1, MetaFlag = 0x4001 };
            arr.Children.Add(new TypeNode { Type = "int", Name = "size", ByteSize = 4, Version = 1, MetaFlag = 1 });
            arr.Children.Add(new TypeNode { Type = "char", Name = "data", ByteSize = 1, Version = 1, MetaFlag = 1 });
            s.Children.Add(arr);
            return s;
        }
    }
}
