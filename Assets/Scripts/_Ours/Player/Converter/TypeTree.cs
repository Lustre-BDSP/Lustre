// Type trees: the field layout every object of a type entry is serialized with.
// Blob format (serialized format 12+): node count, string-buffer size, 32-byte nodes (format 19+: u16 version, u8 level,
// u8 type flags, u32 type, u32 name, i32 byte size, i32 index, u32 meta flags, u64 ref type hash), the string buffer.
// A name or type with bit 31 set is an offset into Unity's built-in string table (CommonStrings).
using System;
using System.Collections.Generic;
using System.Text;

namespace PcConvert
{
    public sealed class TypeNode
    {
        public string Type, Name;
        public int Level, ByteSize, Index;
        public ushort Version;
        public byte TypeFlags;
        public uint MetaFlag;
        public ulong RefTypeHash;
        public readonly List<TypeNode> Children = new List<TypeNode>();

        public const uint AlignBytes = 0x4000;
        public bool Aligned => (MetaFlag & AlignBytes) != 0;
        public bool IsArray => Children.Count > 0 && Children[0].Type == "Array";

        public TypeNode Child(string name)
        {
            foreach (var c in Children) if (c.Name == name) return c;
            return null;
        }

        public IEnumerable<TypeNode> Walk()
        {
            yield return this;
            foreach (var c in Children) foreach (var n in c.Walk()) yield return n;
        }

        /// <summary>Builds the tree from flat nodes in pre-order (levels give the nesting).</summary>
        public static TypeNode FromFlat(List<TypeNode> flat)
        {
            if (flat.Count == 0) throw new ConvertException("empty type tree");
            var stack = new List<TypeNode>();
            TypeNode root = null;
            foreach (var n in flat)
            {
                while (stack.Count > 0 && stack[stack.Count - 1].Level >= n.Level) stack.RemoveAt(stack.Count - 1);
                if (stack.Count > 0) stack[stack.Count - 1].Children.Add(n);
                else if (root == null) root = n;
                else throw new ConvertException("type tree with two roots");
                stack.Add(n);
            }
            return root;
        }

        static string Str(byte[] sbuf, uint v)
        {
            if ((v & 0x80000000u) != 0)
                return CommonStrings.ByOffset.TryGetValue(v & 0x7fffffffu, out var s) ? s : (v & 0x7fffffffu).ToString();
            int e = Array.IndexOf(sbuf, (byte)0, (int)v);
            if (e < 0) throw new ConvertException("type tree string without end");
            return Encoding.UTF8.GetString(sbuf, (int)v, e - (int)v);
        }

        /// <summary>Format 12-21 blob (classic node order).</summary>
        public static TypeNode ReadBlob(BinReader r, int version)
        {
            int count = r.S32(), sbSize = r.S32();
            int nodeSize = version >= 19 ? 32 : 24;
            if (count < 0 || sbSize < 0 || count > r.Remaining / nodeSize || sbSize > r.Remaining - count * nodeSize)
                throw new ConvertException($"type tree of {count} nodes / {sbSize} string bytes past the end");
            int nodesAt = r.Pos;
            r.Pos += count * nodeSize;
            var sbuf = r.Bytes(sbSize);
            int after = r.Pos;
            r.Pos = nodesAt;
            var flat = new List<TypeNode>(count);
            for (int i = 0; i < count; i++)
            {
                var n = new TypeNode();
                n.Version = r.U16();
                n.Level = r.U8();
                n.TypeFlags = r.U8();
                n.Type = Str(sbuf, r.U32());
                n.Name = Str(sbuf, r.U32());
                n.ByteSize = r.S32();
                n.Index = r.S32();
                n.MetaFlag = r.U32();
                if (version >= 19) n.RefTypeHash = r.U64();
                flat.Add(n);
            }
            r.Pos = after;
            return FromFlat(flat);
        }

        /// <summary>Writes the blob the way UnityPy does (offset 0 of the common table, "AABB", is written as a local string).</summary>
        public void WriteBlob(BinWriter w, int version)
        {
            var nodes = new BinWriter(1024, w.Big);
            var strings = new BinWriter(256);
            var offsets = new Dictionary<string, uint>();
            uint StrOff(string s)
            {
                if (offsets.TryGetValue(s, out var o)) return o;
                if (CommonStrings.TryOffset(s, out var c) && c != 0) o = c | 0x80000000u;
                else { o = (uint)strings.Length; strings.CString(s); }
                offsets[s] = o;
                return o;
            }
            int count = 0;
            foreach (var n in Walk())
            {
                nodes.U16(n.Version);
                nodes.U8((byte)n.Level);
                nodes.U8(n.TypeFlags);
                nodes.U32(StrOff(n.Type));
                nodes.U32(StrOff(n.Name));
                nodes.S32(n.ByteSize);
                nodes.S32(n.Index);
                nodes.U32(n.MetaFlag);
                if (version >= 19) nodes.U64(n.RefTypeHash);
                count++;
            }
            w.S32(count);
            w.S32(strings.Length);
            w.Bytes(nodes.Span);
            w.Bytes(strings.Span);
        }

        /// <summary>Re-levels and re-indexes a tree (after it was built from another file's nodes).</summary>
        public void Renumber()
        {
            int i = 0;
            void Rec(TypeNode n, int level) { n.Level = level; n.Index = i++; foreach (var c in n.Children) Rec(c, level + 1); }
            Rec(this, 0);
        }
    }
}
