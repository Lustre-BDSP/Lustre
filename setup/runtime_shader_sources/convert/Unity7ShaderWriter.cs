// Lustre in-player shader converter: the Unity 7 Shader object (Vulkan programs) built from a Switch one.
// Owned code: the layout comes from Unity7ShaderTree (Unity's own class layout); the content is the user's dump at first start.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using PcConvert;

namespace Lustre.ShaderConvert
{
    /// <summary>Pass-level changes to the converted shader (the URP rules).</summary>
    public interface IPassEdits
    {
        /// <summary>The passes that replace one converted pass, in order (the pass itself, copies, extra UsePasses), or none to drop it.</summary>
        /// <param name="programs">makes (progVertex, progFragment) values for new programs of an added pass</param>
        IEnumerable<Dictionary<string, object>> Expand(string shaderName, Dictionary<string, object> pass,
            Func<List<BuiltProgram>, (Dictionary<string, object> Vertex, Dictionary<string, object> Fragment)> programs);

        /// <summary>Changes to the shader's property list (m_ParsedForm.m_PropInfo.m_Props, SerializedProperty records);
        /// newProperty makes an empty record of the tree's shape.</summary>
        void EditProperties(string shaderName, List<object> properties, Func<Dictionary<string, object>> newProperty);
    }

    public static class Unity7ShaderWriter
    {
        public const int VulkanPlatform = 18;
        static TypeNode tree;
        static readonly object treeGate = new object();

        public static TypeNode Tree
        {
            get
            {
                lock (treeGate)
                {
                    if (tree != null) return tree;
                    var flat = new List<TypeNode>(Unity7ShaderTree.Nodes.Length);
                    int i = 0;
                    foreach (var line in Unity7ShaderTree.Nodes)
                    {
                        var f = line.Split('|');
                        flat.Add(new TypeNode
                        {
                            Level = int.Parse(f[0], CultureInfo.InvariantCulture), Type = f[1], Name = f[2], ByteSize = int.Parse(f[3], CultureInfo.InvariantCulture),
                            Version = ushort.Parse(f[4], CultureInfo.InvariantCulture), TypeFlags = byte.Parse(f[5], CultureInfo.InvariantCulture),
                            MetaFlag = uint.Parse(f[6], CultureInfo.InvariantCulture), Index = i++,
                        });
                    }
                    return tree = TypeNode.FromFlat(flat);
                }
            }
        }

        public static byte[] TypeHash => Enumerable.Range(0, 16).Select(i => Convert.ToByte(Unity7ShaderTree.TypeHash.Substring(i * 2, 2), 16)).ToArray();

        static Exception Bad(string what) => new InvalidDataException("shader writer: " + what);

        // ---------------------------------------------------------------- generic value conforming

        /// <summary>A value of the tree node's shape: the old value's fields where the names match, defaults elsewhere.</summary>
        public static object Conform(object old, TypeNode n)
        {
            switch (n.Type)
            {
                case "SInt8": case "UInt8": case "char": case "short": case "SInt16": case "unsigned short": case "UInt16":
                case "int": case "SInt32": case "unsigned int": case "UInt32": case "Type*": case "long long": case "SInt64":
                case "unsigned long long": case "UInt64": case "FileSize": case "float": case "double":
                    return old ?? 0;
                case "bool": return old ?? false;
                case "string": return old as string ?? "";
                case "TypelessData": return old as byte[] ?? Array.Empty<byte>();
                case "pair":
                {
                    var a = old as object[];
                    return new object[] { Conform(a?[0], n.Children[0]), Conform(a?[1], n.Children[1]) };
                }
            }
            if (n.IsArray)
            {
                var sub = n.Children[0].Children[1];
                if (!(old is IList l) || l.Count == 0) return new List<object>();
                if (IsPrimitive(sub.Type) && !(old is List<object>)) return old;   // typed primitive arrays keep their form
                var r = new List<object>(l.Count);
                foreach (var e in l) r.Add(Conform(e, sub));
                return r;
            }
            var d = old as Dictionary<string, object>;
            var v = new Dictionary<string, object>(n.Children.Count);
            foreach (var c in n.Children) v[c.Name] = Conform(d != null && d.TryGetValue(c.Name, out var x) ? x : null, c);
            return v;
        }

        static bool IsPrimitive(string t) => t != "pair" && t != "string" && t != "TypelessData" && !t.Contains("Serialized") &&
            (t.Contains("int") || t.Contains("Int") || t == "float" || t == "double" || t == "bool" || t == "char" || t == "short" || t == "long long" || t == "unsigned long long");

        static TypeNode Path(TypeNode root, params string[] names)
        {
            var n = root;
            foreach (var name in names)
            {
                n = name == "[]" ? n.Children[0].Children[1] : n.Child(name);
                if (n == null) throw Bad("tree has no " + string.Join("/", names));
            }
            return n;
        }

        // ---------------------------------------------------------------- the shader

        public sealed class Result
        {
            public Dictionary<string, object> Value;
            public int Programs, Passes;
        }

        /// <summary>Builds the Unity 7 Shader value. programs(pass, keywords table) gives each normal pass's programs.</summary>
        public static Result Write(SwitchShader s, Func<SwitchPass, List<BuiltProgram>> programs, Func<string, string> keyword, IPassEdits passEdits)
        {
            var root = Tree;
            var v = (Dictionary<string, object>)Conform(s.Value, root);
            var pfNode = root.Child("m_ParsedForm");
            var pf = (Dictionary<string, object>)v["m_ParsedForm"];
            var passNode = Path(pfNode, "m_SubShaders", "[]", "m_Passes", "[]");
            var propsNode = Path(pfNode, "m_PropInfo", "m_Props", "[]");
            passEdits.EditProperties(s.Name, (List<object>)((Dictionary<string, object>)pf["m_PropInfo"])["m_Props"],
                () => (Dictionary<string, object>)Conform(null, propsNode));
            var progNode = passNode.Child("progVertex");

            var keywordNames = new List<string>();
            var keywordIndex = new Dictionary<string, int>(StringComparer.Ordinal);
            ushort Index(string k)
            {
                k = keyword(k);
                if (!keywordIndex.TryGetValue(k, out int i)) { i = keywordNames.Count; keywordNames.Add(k); keywordIndex[k] = i; }
                return checked((ushort)i);
            }

            var entries = new List<byte[]>();
            var paramIndex = new Dictionary<string, uint>(StringComparer.Ordinal);
            uint Entry(byte[] b)
            {
                entries.Add(b);
                return (uint)(entries.Count - 1);
            }
            uint Param(byte[] b)
            {
                string k; using (var sha = System.Security.Cryptography.SHA256.Create()) k = Convert.ToBase64String(sha.ComputeHash(b));
                if (!paramIndex.TryGetValue(k, out uint i)) paramIndex[k] = i = Entry(b);
                return i;
            }

            (Dictionary<string, object>, Dictionary<string, object>) Programs(List<BuiltProgram> built)
            {
                List<object> players = new List<object>(), fragments = new List<object>();
                List<uint> blobs = new List<uint>(), fragmentBlobs = new List<uint>();
                var mask = new SortedSet<ushort>();
                Dictionary<string, object> Player(byte[] program, ushort[] kw, uint type) => new Dictionary<string, object>
                {
                    ["m_BlobIndex"] = Entry(program), ["m_KeywordIndices"] = kw,
                    ["m_ShaderRequirements"] = ProgramBuilder.Requirements, ["m_GpuProgramType"] = (sbyte)type,
                };
                foreach (var b in built)
                {
                    var kw = b.Keywords.Select(Index).OrderBy(x => x).ToArray();
                    foreach (var k in kw) mask.Add(k);
                    // (a Vulkan program holds both stages and stands under progVertex; Metal has one per stage)
                    players.Add(Player(b.Program, kw, b.FragmentProgram == null ? ProgramBuilder.ProgramType : MetalPrograms.VertexType));
                    blobs.Add(Param(b.Parameters));
                    if (b.FragmentProgram == null) continue;
                    fragments.Add(Player(b.FragmentProgram, kw, MetalPrograms.FragmentType));
                    fragmentBlobs.Add(Param(b.FragmentParameters));
                }
                var vp = (Dictionary<string, object>)Conform(null, progNode);
                vp["m_PlayerSubPrograms"] = new List<object> { new List<object>(), new List<object>(), new List<object>(), players };
                vp["m_ParameterBlobIndices"] = new List<object> { new uint[0], new uint[0], new uint[0], blobs.ToArray() };
                vp["m_SerializedKeywordStateMask"] = mask.ToArray();
                var fp = (Dictionary<string, object>)Conform(null, progNode);
                if (fragments.Count > 0)
                {
                    fp["m_PlayerSubPrograms"] = new List<object> { new List<object>(), new List<object>(), new List<object>(), fragments };
                    fp["m_ParameterBlobIndices"] = new List<object> { new uint[0], new uint[0], new uint[0], fragmentBlobs.ToArray() };
                }
                fp["m_SerializedKeywordStateMask"] = mask.ToArray();
                return (vp, fp);
            }

            var result = new Result { Value = v };
            var subShaders = (List<object>)pf["m_SubShaders"];
            for (int si = 0; si < subShaders.Count; si++)
            {
                var ss = (Dictionary<string, object>)subShaders[si];
                ss["version"] = 70000000u;
                var oldPasses = (List<object>)ss["m_Passes"];
                var newPasses = new List<object>();
                for (int pi = 0; pi < oldPasses.Count; pi++)
                {
                    var pass = (Dictionary<string, object>)oldPasses[pi];
                    var src = s.SubShaders[si][pi];
                    var state = (Dictionary<string, object>)pass["m_State"];
                    state["conservative"] = new Dictionary<string, object> { ["val"] = 0f, ["name"] = "<noninit>" };
                    pass["m_NameIndices"] = new List<object>();
                    pass["m_SerializedDynamicBranchKeywordMask"] = new List<object>();
                    if (src.Type == 0)
                    {
                        var built = programs(src);
                        result.Programs += built.Count;
                        var (vp, fp) = Programs(built);
                        pass["progVertex"] = vp;
                        pass["progFragment"] = fp;
                    }
                    else
                    {
                        foreach (var name in new[] { "progVertex", "progFragment" }) pass[name] = Conform(null, progNode);
                    }
                    foreach (var name in new[] { "progGeometry", "progHull", "progDomain", "progRayTracing" }) pass[name] = Conform(null, progNode);
                    foreach (var p in passEdits.Expand(s.Name, pass, b => { result.Programs += b.Count; return Programs(b); })) newPasses.Add(p);
                }
                for (int pi = 0; pi < newPasses.Count; pi++)
                {
                    var p = (Dictionary<string, object>)newPasses[pi];
                    ((Dictionary<string, object>)p["m_State"])["gpuProgramID"] = ProgramId(s.Name, si, pi, p, entries);
                }
                ss["m_Passes"] = newPasses;
                result.Passes += newPasses.Count;
            }
            // Unity's compiler declares the stereo keywords in (nearly) every shader's keyword space; with an empty space the
            // player draws some passes as the error shader (Custom/DepthOfField's blit: magenta frame). They are appended after
            // the shader's own keywords (indices unchanged) and no variant uses them: off outside XR, they select nothing.
            foreach (var k in StereoKeywords) if (!keywordNames.Contains(k)) keywordNames.Add(k);
            pf["m_KeywordNames"] = keywordNames.ToArray();
            pf["m_KeywordFlags"] = new byte[keywordNames.Count];
            pf["m_CustomEditorForRenderPipelines"] = new List<object>();

            var writer = Pack(entries);
            foreach (var kv in writer) v[kv.Key] = kv.Value;
            v["stageCounts"] = new uint[] { ShaderTarget.Metal ? 2u : 1u };
            v["m_ShaderIsBaked"] = true;
            var g = new uint[4];   // 128-bit hash of the name: a GUID shaped like the editor's, one per shader
            for (int w = 0; w < 4; w++)
            {
                uint h = 2166136261u ^ (uint)(w * 0x9E3779B9u);
                foreach (char c in "Lustre.Shader:" + s.Name) { h ^= c; h *= 16777619u; }
                h ^= h >> 15; h *= 0x2C1B3C6Du; h ^= h >> 12;
                g[w] = h;
            }
            v["m_AssetGUID"] = new Dictionary<string, object> { ["data[0]"] = g[0], ["data[1]"] = g[1], ["data[2]"] = g[2], ["data[3]"] = g[3] };
            v["m_AssetLocalIdentifierInFile"] = 4800000L;
            return result;
        }

        static readonly string[] StereoKeywords = { "STEREO_INSTANCING_ON", "UNITY_SINGLE_PASS_STEREO", "STEREO_MULTIVIEW_ON", "STEREO_CUBEMAP_RENDER_ON" };

        /// <summary>The pass's gpuProgramID. Unity identifies a pass's GPU programs by it, so it must not be the Switch value (it can
        /// equal an unrelated shader's ID in this player) nor be shared by our added passes (DepthOnly, MotionVectors) with the
        /// pass they copy. Derived from the shader name, the pass's place and its programs, parameters and keywords, above the
        /// range Unity's compiler hands out. A pass without programs (UsePass) keeps its value.</summary>
        static int ProgramId(string shader, int subShader, int pass, Dictionary<string, object> p, List<byte[]> entries)
        {
            ulong h = 14695981039346656037UL;
            void Mix(byte b) { h ^= b; h *= 1099511628211UL; }
            void MixInt(long v) { for (int i = 0; i < 8; i++) Mix((byte)(v >> (8 * i))); }
            foreach (char c in shader) MixInt(c);
            MixInt(subShader); MixInt(pass);
            bool any = false;
            foreach (var stage in new[] { "progVertex", "progFragment" })
            {
                var prog = (Dictionary<string, object>)p[stage];
                var tiers = (List<object>)prog["m_PlayerSubPrograms"];
                var blobs = (List<object>)prog["m_ParameterBlobIndices"];
                for (int t = 0; t < tiers.Count; t++)
                {
                    var players = (List<object>)tiers[t];
                    var paramIdx = ((IEnumerable)blobs[t]).Cast<object>().Select(Convert.ToInt32).ToList();
                    for (int k = 0; k < players.Count; k++)
                    {
                        var sp = (Dictionary<string, object>)players[k];
                        any = true;
                        MixInt(t); MixInt(k);
                        foreach (var b in entries[Convert.ToInt32(sp["m_BlobIndex"])]) Mix(b);
                        foreach (var b in entries[paramIdx[k]]) Mix(b);
                        foreach (var kw in (IEnumerable)sp["m_KeywordIndices"]) MixInt(Convert.ToInt64(kw));
                    }
                }
            }
            if (!any) return Convert.ToInt32(((Dictionary<string, object>)p["m_State"])["gpuProgramID"]);
            // Two different passes on one ID would run each other's programs, in one bundle or two. On a collision the pass probes
            // further IDs made from its own hash and a counter (never from process order). GpuProgramIds keeps the IDs of every
            // bundle of the data folder, also those converted by an earlier prepare or import.
            for (ulong probe = 0; probe < 64; probe++)
            {
                ulong k = h;
                if (probe != 0) { k ^= probe * 0x9E3779B97F4A7C15UL; k *= 1099511628211UL; k ^= k >> 29; }
                int id = (int)(0x10000000UL + (k ^ (k >> 32)) % 0x6FFFFFFFUL);
                if (GpuProgramIds.Claim(id, h)) return id;
                Console.WriteLine($"[Shader convert] {shader}: pass {subShader}.{pass}: gpuProgramID {id} is another pass's, probing again");
            }
            throw new InvalidDataException($"{shader}: pass {subShader}.{pass} finds no free gpuProgramID");
        }

        /// <summary>The platform blob: an entry table segment, then entries in LZ4 segments of at most 16 MiB.</summary>
        static Dictionary<string, object> Pack(List<byte[]> entries)
        {
            const int SegmentLimit = 16 * 1024 * 1024;
            var index = new BinWriter(4 + entries.Count * 12, false);
            index.U32((uint)entries.Count);
            var segments = new List<byte[]>();
            var payload = new MemoryStream();
            foreach (var entry in entries)
            {
                if (entry.Length > SegmentLimit || (entry.Length & 3) != 0) throw Bad("entry size " + entry.Length);
                if (payload.Length > 0 && payload.Length + entry.Length > SegmentLimit) { segments.Add(payload.ToArray()); payload = new MemoryStream(); }
                index.U32((uint)payload.Length); index.U32((uint)entry.Length); index.U32((uint)(segments.Count + 1));
                payload.Write(entry, 0, entry.Length);
            }
            if (payload.Length > 0) segments.Add(payload.ToArray());
            segments.Insert(0, index.ToArray());
            var offsets = new uint[segments.Count]; var packed = new uint[segments.Count]; var lengths = new uint[segments.Count];
            var blob = new MemoryStream();
            for (int i = 0; i < segments.Count; i++)
            {
                var raw = segments[i];
                var lz = Lz4.Encode(raw, 0, raw.Length);
                offsets[i] = (uint)blob.Length; packed[i] = (uint)lz.Length; lengths[i] = (uint)raw.Length;
                blob.Write(lz, 0, lz.Length);
            }
            return new Dictionary<string, object>
            {
                ["platforms"] = new uint[] { ShaderTarget.Metal ? (uint)MetalPrograms.Platform : VulkanPlatform },
                ["offsets"] = new List<object> { offsets },
                ["compressedLengths"] = new List<object> { packed },
                ["decompressedLengths"] = new List<object> { lengths },
                ["compressedBlob"] = blob.ToArray(),
            };
        }
    }
}
