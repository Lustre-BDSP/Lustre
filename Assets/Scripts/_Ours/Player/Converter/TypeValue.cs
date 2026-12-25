// Object data read and written through a type tree (the port of UnityPy's read_value / read_value_array).
// Values: Dictionary<string, object> for classes; boxed primitives; string; byte[] for TypelessData and UInt8/char
// arrays; typed arrays (int[], float[], ...) for other primitive arrays; object[2] for a pair; List<object> otherwise.
// An array whose element type carries the align flag is read as a block and aligned once after it (UnityPy's rule);
// the writer mirrors the reader, so an object written back unchanged is byte-identical (checked over the whole dump).
using System;
using System.Collections;
using System.Collections.Generic;

namespace PcConvert
{
    public static class TypeValue
    {
        enum P { None, S8, U8, S16, U16, S32, U32, S64, U64, F32, F64, Bool, Str, Typeless }

        static P Prim(string t)
        {
            switch (t)
            {
                case "SInt8": return P.S8;
                case "UInt8": case "char": return P.U8;
                case "short": case "SInt16": return P.S16;
                case "unsigned short": case "UInt16": return P.U16;
                case "int": case "SInt32": return P.S32;
                case "unsigned int": case "UInt32": case "Type*": return P.U32;
                case "long long": case "SInt64": return P.S64;
                case "unsigned long long": case "UInt64": case "FileSize": return P.U64;
                case "float": return P.F32;
                case "double": return P.F64;
                case "bool": return P.Bool;
                case "string": return P.Str;
                case "TypelessData": return P.Typeless;
                default: return P.None;
            }
        }

        static object ReadPrim(P p, BinReader r)
        {
            switch (p)
            {
                case P.S8: return r.S8();
                case P.U8: return r.U8();
                case P.S16: return r.S16();
                case P.U16: return r.U16();
                case P.S32: return r.S32();
                case P.U32: return r.U32();
                case P.S64: return r.S64();
                case P.U64: return r.U64();
                case P.F32: return r.F32();
                case P.F64: return r.F64();
                case P.Bool: return r.Bool();
                case P.Str: return r.AlignedString();
                case P.Typeless: return r.Bytes(r.S32());
            }
            throw new ConvertException("not a primitive");
        }

        public static object Read(TypeNode n, BinReader r)
        {
            bool align = n.Aligned;
            object v;
            var p = Prim(n.Type);
            if (p != P.None) v = ReadPrim(p, r);
            else if (n.Type == "pair") v = new object[] { Read(n.Children[0], r), Read(n.Children[1], r) };
            else if (n.Type == "ReferencedObject" || n.Type == "ManagedReferencesRegistry")
                throw new ConvertException($"{n.Name}: SerializeReference data is not handled yet");
            else if (n.IsArray)
            {
                if (n.Children[0].Aligned) align = true;
                int size = r.S32();
                if (size < 0) throw new ConvertException($"{n.Name}: negative array length");
                var sub = n.Children[0].Children[1];
                if (sub.Aligned) v = ReadArray(sub, r, size);
                else if (Prim(sub.Type) != P.None && Prim(sub.Type) != P.Str && Prim(sub.Type) != P.Typeless) v = ReadPrimArray(Prim(sub.Type), r, size);
                else
                {
                    var l = new List<object>(Math.Min(size, 1 << 16));
                    for (int i = 0; i < size; i++) l.Add(Read(sub, r));
                    v = l;
                }
            }
            else
            {
                var d = new Dictionary<string, object>(n.Children.Count);
                foreach (var c in n.Children) d[c.Name] = Read(c, r);
                v = d;
            }
            if (align) r.Align(4);
            return v;
        }

        static int Width(P p) => p == P.S64 || p == P.U64 || p == P.F64 ? 8 : p == P.S32 || p == P.U32 || p == P.F32 ? 4
            : p == P.S16 || p == P.U16 ? 2 : 1;

        /// <summary>An array length from the data checked against the bytes left (each element takes at least `minBytes`)
        /// before anything is allocated for it.</summary>
        static void CheckCount(BinReader r, int size, int minBytes)
        {
            if (size < 0 || size > r.Remaining / minBytes) throw new ConvertException($"array of {size} past the end of the data");
        }

        static object ReadPrimArray(P p, BinReader r, int size)
        {
            CheckCount(r, size, Width(p));
            switch (p)
            {
                case P.U8: return r.Bytes(size);
                case P.S8: { var a = new sbyte[size]; for (int i = 0; i < size; i++) a[i] = r.S8(); return a; }
                case P.S16: { var a = new short[size]; for (int i = 0; i < size; i++) a[i] = r.S16(); return a; }
                case P.U16: { var a = new ushort[size]; for (int i = 0; i < size; i++) a[i] = r.U16(); return a; }
                case P.S32: { var a = new int[size]; for (int i = 0; i < size; i++) a[i] = r.S32(); return a; }
                case P.U32: { var a = new uint[size]; for (int i = 0; i < size; i++) a[i] = r.U32(); return a; }
                case P.S64: { var a = new long[size]; for (int i = 0; i < size; i++) a[i] = r.S64(); return a; }
                case P.U64: { var a = new ulong[size]; for (int i = 0; i < size; i++) a[i] = r.U64(); return a; }
                case P.F32: { var a = new float[size]; for (int i = 0; i < size; i++) a[i] = r.F32(); return a; }
                case P.F64: { var a = new double[size]; for (int i = 0; i < size; i++) a[i] = r.F64(); return a; }
                case P.Bool: { var a = new bool[size]; for (int i = 0; i < size; i++) a[i] = r.Bool(); return a; }
            }
            throw new ConvertException("not a primitive array");
        }

        /// <summary>UnityPy's read_value_array: the elements of an array whose element type is aligned; one align at the end.</summary>
        static object ReadArray(TypeNode n, BinReader r, int size)
        {
            bool align = n.Aligned;
            object v;
            var p = Prim(n.Type);
            if (size < 0) throw new ConvertException($"{n.Name}: negative array length");
            if (p == P.Str || p == P.Typeless) CheckCount(r, size, 4);    // (each starts with its 4-byte length)
            if (p == P.Str) { var a = new string[size]; for (int i = 0; i < size; i++) a[i] = r.AlignedString(); v = a; }
            else if (p == P.Typeless) { var l = new List<object>(Math.Min(size, 1 << 16)); for (int i = 0; i < size; i++) l.Add(r.Bytes(r.S32())); v = l; }
            else if (p != P.None) v = ReadPrimArray(p, r, size);
            else if (n.Type == "pair")
            {
                var l = new List<object>(Math.Min(size, 1 << 16));
                for (int i = 0; i < size; i++) l.Add(new object[] { Read(n.Children[0], r), Read(n.Children[1], r) });
                v = l;
            }
            else if (n.IsArray)
            {
                if (n.Children[0].Aligned) align = true;
                var sub = n.Children[0].Children[1];
                var l = new List<object>(Math.Min(size, 1 << 16));
                for (int i = 0; i < size; i++)
                {
                    int m = r.S32();
                    if (m < 0) throw new ConvertException($"{n.Name}: negative array length");
                    if (sub.Aligned) l.Add(ReadArray(sub, r, m));
                    else { var e = new List<object>(Math.Min(m, 1 << 16)); for (int j = 0; j < m; j++) e.Add(Read(sub, r)); l.Add(e); }
                }
                v = l;
            }
            else
            {
                var l = new List<object>(Math.Min(size, 1 << 16));
                for (int i = 0; i < size; i++)
                {
                    var d = new Dictionary<string, object>(n.Children.Count);
                    foreach (var c in n.Children) d[c.Name] = Read(c, r);
                    l.Add(d);
                }
                v = l;
            }
            if (align) r.Align(4);
            return v;
        }

        // ------------------------------------------------------------------ writing

        static void WritePrim(P p, object v, BinWriter w)
        {
            switch (p)
            {
                case P.S8: w.S8(Convert.ToSByte(v)); return;
                case P.U8: w.U8(Convert.ToByte(v)); return;
                case P.S16: w.S16(Convert.ToInt16(v)); return;
                case P.U16: w.U16(Convert.ToUInt16(v)); return;
                case P.S32: w.S32(Convert.ToInt32(v)); return;
                case P.U32: w.U32(Convert.ToUInt32(v)); return;
                case P.S64: w.S64(Convert.ToInt64(v)); return;
                case P.U64: w.U64(Convert.ToUInt64(v)); return;
                case P.F32: w.F32(Convert.ToSingle(v)); return;
                case P.F64: w.F64(Convert.ToDouble(v)); return;
                case P.Bool: w.Bool(Convert.ToBoolean(v)); return;
                case P.Str: w.AlignedString((string)v ?? ""); return;
                case P.Typeless: { var b = (byte[])v ?? Array.Empty<byte>(); w.S32(b.Length); w.Bytes(b); return; }
            }
        }

        public static void Write(object v, TypeNode n, BinWriter w)
        {
            bool align = n.Aligned;
            var p = Prim(n.Type);
            if (p != P.None) WritePrim(p, v, w);
            else if (n.Type == "pair") { var a = (object[])v; Write(a[0], n.Children[0], w); Write(a[1], n.Children[1], w); }
            else if (n.IsArray)
            {
                if (n.Children[0].Aligned) align = true;
                var sub = n.Children[0].Children[1];
                var list = AsList(v);
                w.S32(list.Count);
                if (sub.Aligned) WriteArray(list, sub, w);
                else
                {
                    // a primitive array as its own element type, also when the element is not aligned (vector<UInt8>: a clip's
                    // muscle-clip blob went byte by byte, each boxed - 1212 s of worker time in the allocation lock, 2026-11-21)
                    var sp = Prim(sub.Type);
                    if (sp == P.None || sp == P.Typeless || !WritePrimArray(sp, list, w))
                        foreach (var e in list) Write(e, sub, w);
                }
            }
            else
            {
                var d = (Dictionary<string, object>)v;
                foreach (var c in n.Children)
                {
                    if (!d.TryGetValue(c.Name, out var cv)) throw new ConvertException($"{n.Type}: no value for {c.Name}");
                    Write(cv, c, w);
                }
            }
            if (align) w.Align(4);
        }

        static void WriteArray(IList list, TypeNode n, BinWriter w)
        {
            bool align = n.Aligned;
            var p = Prim(n.Type);
            if (p != P.None) { if (!WritePrimArray(p, list, w)) foreach (var e in list) WritePrim(p, e, w); }
            else if (n.Type == "pair") foreach (var e in list) { var a = (object[])e; Write(a[0], n.Children[0], w); Write(a[1], n.Children[1], w); }
            else if (n.IsArray)
            {
                if (n.Children[0].Aligned) align = true;
                var sub = n.Children[0].Children[1];
                foreach (var e in list)
                {
                    var inner = AsList(e);
                    w.S32(inner.Count);
                    if (sub.Aligned) WriteArray(inner, sub, w);
                    else foreach (var x in inner) Write(x, sub, w);
                }
            }
            else
                foreach (var e in list)
                {
                    var d = (Dictionary<string, object>)e;
                    foreach (var c in n.Children) Write(d[c.Name], c, w);
                }
            if (align) w.Align(4);
        }

        // A primitive array as its own element type (what ReadPrimArray made): no boxing. Through IList every element of a mesh's
        // index or vertex array was boxed and converted back - an allocation each, and IL2CPP's allocator is one lock for all
        // workers. Same bytes as WritePrim. False: another kind of list (an edited value), written element by element.
        static bool WritePrimArray(P p, IList list, BinWriter w)
        {
            switch (list)
            {
                case byte[] a when p == P.U8: w.Bytes(a); return true;
                case sbyte[] a when p == P.S8: w.Bytes(System.Runtime.InteropServices.MemoryMarshal.AsBytes(a.AsSpan())); return true;
                case short[] a when p == P.S16: if (Raw(w)) w.Bytes(System.Runtime.InteropServices.MemoryMarshal.AsBytes(a.AsSpan())); else foreach (var x in a) w.S16(x); return true;
                case ushort[] a when p == P.U16: if (Raw(w)) w.Bytes(System.Runtime.InteropServices.MemoryMarshal.AsBytes(a.AsSpan())); else foreach (var x in a) w.U16(x); return true;
                case int[] a when p == P.S32: if (Raw(w)) w.Bytes(System.Runtime.InteropServices.MemoryMarshal.AsBytes(a.AsSpan())); else foreach (var x in a) w.S32(x); return true;
                case uint[] a when p == P.U32: if (Raw(w)) w.Bytes(System.Runtime.InteropServices.MemoryMarshal.AsBytes(a.AsSpan())); else foreach (var x in a) w.U32(x); return true;
                case long[] a when p == P.S64: if (Raw(w)) w.Bytes(System.Runtime.InteropServices.MemoryMarshal.AsBytes(a.AsSpan())); else foreach (var x in a) w.S64(x); return true;
                case ulong[] a when p == P.U64: if (Raw(w)) w.Bytes(System.Runtime.InteropServices.MemoryMarshal.AsBytes(a.AsSpan())); else foreach (var x in a) w.U64(x); return true;
                case float[] a when p == P.F32: if (Raw(w)) w.Bytes(System.Runtime.InteropServices.MemoryMarshal.AsBytes(a.AsSpan())); else foreach (var x in a) w.F32(x); return true;
                case double[] a when p == P.F64: if (Raw(w)) w.Bytes(System.Runtime.InteropServices.MemoryMarshal.AsBytes(a.AsSpan())); else foreach (var x in a) w.F64(x); return true;
                case bool[] a when p == P.Bool: foreach (var x in a) w.Bool(x); return true;
                case string[] a when p == P.Str: foreach (var x in a) w.AlignedString(x ?? ""); return true;
            }
            return false;
        }

        // the writer's byte order is the machine's: an integer array's memory is its serialized form
        static bool Raw(BinWriter w) => w.Big == !BitConverter.IsLittleEndian;

        static IList AsList(object v)
        {
            if (v is IList l) return l;
            if (v is string s) return System.Text.Encoding.UTF8.GetBytes(s);
            throw new ConvertException($"expected an array, got {v?.GetType().Name ?? "null"}");
        }

        // ------------------------------------------------------------------ helpers

        public static Dictionary<string, object> ReadObject(SerializedObject o)
        {
            var t = o.Type.Tree ?? throw new ConvertException("no type tree");
            var r = new BinReader(o.Data, o.File.BigEndianData);
            var v = Read(t, r) as Dictionary<string, object> ?? throw new ConvertException("object root is not a class");
            if (r.Offset != o.Data.Length) throw new TrailingBytesException(r.Offset, o.Data.Length, v);
            return v;
        }

        public static byte[] WriteObject(Dictionary<string, object> v, TypeNode tree, bool big)
        {
            var w = new BinWriter(1024, big);
            Write(v, tree, w);
            return w.ToArray();
        }
    }

    /// <summary>An object longer than its type tree describes (Luminescent's rebuilt meshes end with zero bytes).</summary>
    public sealed class TrailingBytesException : ConvertException
    {
        public readonly int Read, Size;
        public readonly Dictionary<string, object> Value;
        public TrailingBytesException(int read, int size, Dictionary<string, object> value)
            : base($"object read {read} of {size} bytes") { Read = read; Size = size; Value = value; }
    }
}
