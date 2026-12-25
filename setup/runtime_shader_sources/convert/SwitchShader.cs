// Lustre in-player shader converter: the game's Switch (Unity 2019.4, NVN) Shader object as the converter reads it.
// Owned code; reads the user's own dump at first start. No game data in this repository.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PcConvert;

namespace Lustre.ShaderConvert
{
    public sealed class CbVariable
    {
        public string Name;
        public int Offset, ArraySize, Type, Dim;   // Dim = vector size, or row count of a matrix
        public bool Matrix;
    }

    public sealed class CbStruct
    {
        public string Name;
        public int Offset, ArraySize, StructSize;
        public List<CbVariable> Members = new List<CbVariable>();
    }

    public sealed class CbLayout
    {
        public string Name;
        public int Size;
        public List<CbVariable> Variables = new List<CbVariable>();
        public List<CbStruct> Structs = new List<CbStruct>();
        public string Key => Name + "|" + Size + "|" + string.Join(";", Variables.Select(v => $"{v.Name},{v.Offset},{v.ArraySize},{v.Type},{v.Dim},{v.Matrix}"))
            + "|" + string.Join(";", Structs.Select(s => $"{s.Name},{s.Offset},{s.ArraySize},{s.StructSize}:" +
                string.Join(",", s.Members.Select(v => $"{v.Name}/{v.Offset}/{v.ArraySize}/{v.Type}/{v.Dim}/{v.Matrix}"))));
    }

    public sealed class TextureSlot
    {
        public string Name;
        public int Index, SamplerIndex, Dim;
        // Unity NVN and VFXB use different first texture words in c2.
        public int HandleBase = 0x5a;
        public bool Multisampled;
    }

    /// <summary>One Switch stage program (a 2019.4 SerializedSubProgram with its blob entry).</summary>
    public sealed class SwitchProgram
    {
        public bool NativePixelCoordinates;
        public int Stage;                     // 0 vertex, 1 fragment
        public int BlobIndex, Tier, Requirements;
        public string[] GlobalKeywords = Array.Empty<string>(), LocalKeywords = Array.Empty<string>();
        public byte[] Entry;                  // the whole blob entry
        public byte[] Code = Array.Empty<byte>(), C1 = Array.Empty<byte>();   // SPH onwards (c1 included), and c1
        public List<(int Source, int Target)> Channels = new List<(int, int)>();
        public int SourceMap;
        public List<CbLayout> Buffers = new List<CbLayout>();
        public Dictionary<string, int> BufferBindings = new Dictionary<string, int>(StringComparer.Ordinal);   // name -> Unity index
        public List<TextureSlot> Textures = new List<TextureSlot>();
        public List<(string Name, int Index)> StorageBuffers = new List<(string, int)>();
        public List<(uint Sampler, int BindPoint)> Samplers = new List<(uint, int)>();
        public int UavCount;
        public IEnumerable<string> Keywords => GlobalKeywords.Concat(LocalKeywords);
        public HashSet<string> KeywordSet => new HashSet<string>(Keywords, StringComparer.Ordinal);
    }

    public sealed class SwitchPass
    {
        public int Index, Type;               // 0 normal, 1 UsePass, 2 GrabPass
        public Dictionary<string, object> Value;
        public List<SwitchProgram> Vertex = new List<SwitchProgram>(), Fragment = new List<SwitchProgram>();
        public string StateName => (Value["m_State"] as Dictionary<string, object>)?["m_Name"] as string ?? "";
    }

    /// <summary>Reads a Switch Shader object: parsed form (type-tree value) and its NVN program blob.</summary>
    public sealed class SwitchShader
    {
        public const int SwitchPlatform = 19;
        public Dictionary<string, object> Value;
        public TypeNode Tree;
        public string Name;
        public List<List<SwitchPass>> SubShaders = new List<List<SwitchPass>>();

        const long MaxBlobBytes = 256L << 20;   // decompressed program blob of one shader

        static Exception Bad(string what) => new InvalidDataException("Switch shader: " + what);
        internal static IList L(object o) => o as IList ?? throw Bad("expected an array");
        internal static Dictionary<string, object> D(object o) => o as Dictionary<string, object> ?? throw Bad("expected a record");
        internal static int I(object o) => Convert.ToInt32(o);
        internal static uint U(object o) => Convert.ToUInt32(o);

        public static SwitchShader Read(SerializedObject o)
        {
            var s = new SwitchShader { Value = TypeValue.ReadObject(o), Tree = o.Type.Tree };
            var pf = D(s.Value["m_ParsedForm"]);
            s.Name = pf["m_Name"] as string ?? "";
            var entries = Entries(s.Value);
            foreach (var sso in L(pf["m_SubShaders"]))
            {
                var passes = new List<SwitchPass>();
                int pi = 0;
                foreach (var po in L(D(sso)["m_Passes"]))
                {
                    var pv = D(po);
                    var pass = new SwitchPass { Index = pi++, Type = I(pv["m_Type"]), Value = pv };
                    if (pass.Type == 0)
                    {
                        var names = new Dictionary<int, string>();
                        foreach (var pair in L(pv["m_NameIndices"]))
                        {
                            var p = (object[])pair;
                            names[I(p[1])] = (string)p[0];
                        }
                        foreach (var sp in L(D(pv["progVertex"])["m_SubPrograms"])) pass.Vertex.Add(Program(D(sp), 0, names, entries));
                        foreach (var sp in L(D(pv["progFragment"])["m_SubPrograms"])) pass.Fragment.Add(Program(D(sp), 1, names, entries));
                    }
                    passes.Add(pass);
                }
                s.SubShaders.Add(passes);
            }
            return s;
        }

        /// <summary>The Switch platform's program entries (2019.4: one or more lz4 segments, entry table in the first).</summary>
        static List<byte[]> Entries(Dictionary<string, object> v)
        {
            var platforms = L(v["platforms"]);
            int pl = -1;
            for (int i = 0; i < platforms.Count; i++) if (U(platforms[i]) == SwitchPlatform) pl = i;
            if (pl < 0) throw Bad("no Switch program blob");
            var offsets = L(L(v["offsets"])[pl]); var packed = L(L(v["compressedLengths"])[pl]); var sizes = L(L(v["decompressedLengths"])[pl]);
            var blob = v["compressedBlob"] as byte[] ?? throw Bad("blob is not bytes");
            if (offsets.Count == 0 || packed.Count != offsets.Count || sizes.Count != offsets.Count) throw Bad("segment tables differ in length");
            var segments = new List<byte[]>();
            long total = 0;
            for (int i = 0; i < offsets.Count; i++)
            {
                long off = (long)U(offsets[i]), n = (long)U(packed[i]), size = (long)U(sizes[i]);
                if (off > blob.Length || n > blob.Length - off) throw Bad("segment outside the blob");
                // lz4 expands at most 255:1; the cap keeps a malformed shader from asking for gigabytes
                if (size > n * 255 + 16 || (total += size) > MaxBlobBytes) throw Bad("segment size out of range");
                segments.Add(Lz4.Decode(blob, (int)off, (int)n, (int)size));
            }
            var r = new BinReader(segments[0]);
            int count = r.S32();
            if (count < 0 || count > (segments[0].Length - 4) / 12) throw Bad("entry count out of range");
            var result = new List<byte[]>(count);
            long copied = 0;
            for (int i = 0; i < count; i++)
            {
                int off = r.S32(), size = r.S32(), seg = r.S32();
                if (seg < 0 || seg >= segments.Count || off < 0 || size < 0 || off > segments[seg].Length - size) throw Bad("entry outside its segment");
                // entries may point at the same bytes: cap their copies too, as the segments are capped
                if ((copied += size) > MaxBlobBytes) throw Bad("entries exceed the blob budget");
                var e = new byte[size];
                Buffer.BlockCopy(segments[seg], off, e, 0, size);
                result.Add(e);
            }
            return result;
        }

        static uint W(byte[] b, int at) => BitConverter.ToUInt32(b, at);

        static string[] Strings(byte[] e, ref int p)
        {
            int n = checked((int)W(e, p)); p += 4;
            if (n < 0 || n > (e.Length - p) / 4) throw Bad("string count out of range");
            var r = new string[n];
            for (int i = 0; i < n; i++)
            {
                int len = checked((int)W(e, p)); p += 4;
                r[i] = System.Text.Encoding.UTF8.GetString(e, p, len);
                p += (len + 3) & ~3;
            }
            return r;
        }

        static SwitchProgram Program(Dictionary<string, object> sp, int stage, Dictionary<int, string> names, List<byte[]> entries)
        {
            string Name(object index) => names.TryGetValue(I(index), out var n) ? n : throw Bad("unknown name index " + index);
            var p = new SwitchProgram
            {
                Stage = stage, BlobIndex = I(sp["m_BlobIndex"]), Tier = I(sp["m_ShaderHardwareTier"]), Requirements = I(sp["m_ShaderRequirements"]),
            };
            if (p.BlobIndex < 0 || p.BlobIndex >= entries.Count) throw Bad("blob index out of range");
            var e = p.Entry = entries[p.BlobIndex];
            if (W(e, 0) != 201806140 || W(e, 4) != 26) throw Bad("unknown program entry version/type");
            int at = 24;
            p.GlobalKeywords = Strings(e, ref at);
            p.LocalKeywords = Strings(e, ref at);
            int codeBytes = checked((int)W(e, at)); at += 4;
            if (codeBytes < 0x8c0 || codeBytes > e.Length - at) throw Bad("program code length");
            int code = at;
            if (W(e, code) != (uint)stage) throw Bad("program stage slot");
            int control = checked((int)W(e, code + 8)), areaBytes = checked((int)W(e, code + 12));
            int area = code + 16 + control;
            if (control != 0x880 || W(e, code + 16) != 0x98761234 || W(e, area) != 0x12345678 || area + areaBytes != code + codeBytes)
                throw Bad("NVN program sections");
            if (W(e, code + 16 + 0x708) != 0x30) throw Bad("NVN shader header placement");
            for (int off = 0x748; off < 0x760; off += 4) if (W(e, code + 16 + off) != 0) throw Bad("NVN VertexA/B program");
            int c1First = checked((int)W(e, code + 16 + 0x700)), c1Last = checked((int)W(e, code + 16 + 0x704));
            if (c1First < 0x80 || c1First > c1Last || c1Last != areaBytes) throw Bad("NVN c1 range");
            p.Code = new byte[areaBytes - 0x30];
            Buffer.BlockCopy(e, area + 0x30, p.Code, 0, p.Code.Length);
            p.C1 = new byte[c1Last - c1First];
            Buffer.BlockCopy(e, area + c1First, p.C1, 0, p.C1.Length);

            var ch = D(sp["m_Channels"]);
            p.SourceMap = I(ch["m_SourceMap"]);
            foreach (var c in L(ch["m_Channels"])) { var cv = D(c); p.Channels.Add((I(cv["source"]), I(cv["target"]))); }
            if (L(sp["m_VectorParams"]).Count != 0 || L(sp["m_MatrixParams"]).Count != 0) throw Bad("parameters outside constant buffers");
            foreach (var cbo in L(sp["m_ConstantBuffers"]))
            {
                var cb = D(cbo);
                var layout = new CbLayout { Name = Name(cb["m_NameIndex"]), Size = I(cb["m_Size"]) };
                foreach (var v in L(cb["m_VectorParams"])) layout.Variables.Add(Var(D(v), false, Name));
                foreach (var v in L(cb["m_MatrixParams"])) layout.Variables.Add(Var(D(v), true, Name));
                foreach (var so in L(cb["m_StructParams"]))
                {
                    var sv = D(so);
                    var st = new CbStruct { Name = Name(sv["m_NameIndex"]), Offset = I(sv["m_Index"]), ArraySize = I(sv["m_ArraySize"]), StructSize = I(sv["m_StructSize"]) };
                    foreach (var v in L(sv["m_VectorMembers"])) st.Members.Add(Var(D(v), false, Name));
                    foreach (var v in L(sv["m_MatrixMembers"])) st.Members.Add(Var(D(v), true, Name));
                    layout.Structs.Add(st);
                }
                layout.Variables.Sort((a, b) => a.Offset.CompareTo(b.Offset));
                p.Buffers.Add(layout);
            }
            foreach (var bo in L(sp["m_ConstantBufferBindings"])) { var b = D(bo); p.BufferBindings[Name(b["m_NameIndex"])] = I(b["m_Index"]); }
            foreach (var to in L(sp["m_TextureParams"]))
            {
                var t = D(to);
                p.Textures.Add(new TextureSlot
                {
                    Name = Name(t["m_NameIndex"]), Index = I(t["m_Index"]), SamplerIndex = I(t["m_SamplerIndex"]),
                    Dim = I(t["m_Dim"]), Multisampled = Convert.ToBoolean(t["m_MultiSampled"]),
                });
            }
            foreach (var bo in L(sp["m_BufferParams"])) { var b = D(bo); p.StorageBuffers.Add((Name(b["m_NameIndex"]), I(b["m_Index"]))); }
            foreach (var so in L(sp["m_Samplers"])) { var s = D(so); p.Samplers.Add((U(s["sampler"]), I(s["bindPoint"]))); }
            p.UavCount = L(sp["m_UAVParams"]).Count;
            return p;
        }

        static CbVariable Var(Dictionary<string, object> v, bool matrix, Func<object, string> name) => new CbVariable
        {
            Name = name(v["m_NameIndex"]), Offset = I(v["m_Index"]), ArraySize = I(v["m_ArraySize"]), Type = I(v["m_Type"]),
            Dim = I(matrix ? v["m_RowCount"] : v["m_Dim"]), Matrix = matrix,
        };
    }
}
