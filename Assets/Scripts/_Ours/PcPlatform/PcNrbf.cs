// PC platform layer: a reader + writer of the .NET binary serialization format (MS-NRBF, what BinaryFormatter writes). NOT shipped.
//
// The game keeps its asset bundle manifest (StreamingAssets/AssetAssistant/Dpr.bin, SmartPoint.AssetAssistant.AssetBundleDownloadManifest)
// in that format, written and read with BinaryFormatter. BinaryFormatter is disabled in modern .NET and removed in .NET 9 - the
// scripting runtime of Unity 7 (CoreCLR) - so from Unity 6.7 on the game reads and writes the format with this class instead
// (SmartPoint.AssetAssistant.StreamExtensions, INL1.PacketReader/Writer). Same files, same object graph: in a Unity version that
// still has BinaryFormatter, the editor check BdspNrbfCheck reads every manifest both ways and compares them field by field.
//
// What it handles - every record BinaryFormatter writes for plain [Serializable] classes and structs: primitives, strings, DateTime,
// TimeSpan, decimal, enums, single-dimension arrays (primitive, string, object, class), nulls, shared and forward references,
// base class fields (Mono's naming). DateTime in the primitive encoding: as a member typed DateTime, and boxed in an object
// member or object[] slot (a MemberPrimitiveTyped record, read back by this reader and by BinaryFormatter); not as the root.
// Not handled (NotSupportedException): ISerializable types (Dictionary, List, ...), surrogates,
// multi-dimension / jagged / offset arrays, remoting method calls. Like the game's IgnoreVersionBinder, types bind by name and
// ignore the assembly version; a member the type does not have is skipped, a field the stream does not have keeps its default.
// Objects are created without running a constructor, as BinaryFormatter does ([NonSerialized] fields stay null / 0). A struct
// with reference fields (written inline, its references after it) is filled once the stream is read, then copied into its parent.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;

namespace PcPlatform
{
    public static class PcNrbf
    {
        enum Rec : byte
        {
            Header = 0, ClassWithId = 1, SystemClassWithMembers = 2, ClassWithMembers = 3, SystemClassWithMembersAndTypes = 4,
            ClassWithMembersAndTypes = 5, BinaryObjectString = 6, BinaryArray = 7, MemberPrimitiveTyped = 8, MemberReference = 9,
            ObjectNull = 10, MessageEnd = 11, BinaryLibrary = 12, ObjectNullMultiple256 = 13, ObjectNullMultiple = 14,
            ArraySinglePrimitive = 15, ArraySingleObject = 16, ArraySingleString = 17
        }
        enum BType : byte { Primitive = 0, String = 1, Object = 2, SystemClass = 3, Class = 4, ObjectArray = 5, StringArray = 6, PrimitiveArray = 7 }
        enum PType : byte
        {
            None = 0, Boolean = 1, Byte = 2, Char = 3, Decimal = 5, Double = 6, Int16 = 7, Int32 = 8, Int64 = 9, SByte = 10, Single = 11,
            TimeSpan = 12, DateTime = 13, UInt16 = 14, UInt32 = 15, UInt64 = 16, Null = 17, String = 18
        }

        // ---------------------------------------------------------------- shared helpers

        static readonly Dictionary<Type, PType> primitives = new Dictionary<Type, PType>
        {
            { typeof(bool), PType.Boolean }, { typeof(byte), PType.Byte }, { typeof(char), PType.Char }, { typeof(decimal), PType.Decimal },
            { typeof(double), PType.Double }, { typeof(short), PType.Int16 }, { typeof(int), PType.Int32 }, { typeof(long), PType.Int64 },
            { typeof(sbyte), PType.SByte }, { typeof(float), PType.Single }, { typeof(TimeSpan), PType.TimeSpan },
            { typeof(DateTime), PType.DateTime }, { typeof(ushort), PType.UInt16 }, { typeof(uint), PType.UInt32 }, { typeof(ulong), PType.UInt64 }
        };

        static PType PrimitiveOf(Type t)
        {
            PType p;
            return t != null && primitives.TryGetValue(t, out p) ? p : PType.None;
        }

        // the members BinaryFormatter serializes, in its order ([NonSerialized] fields left out); see LayoutOfLocked
        class Layout
        {
            public string[] names;
            public FieldInfo[] fields;
            public Dictionary<string, FieldInfo> byName;
        }
        static readonly Dictionary<Type, Layout> layouts = new Dictionary<Type, Layout>();

        static Layout LayoutOf(Type t)
        {
            lock (layouts)
                return LayoutOfLocked(t);
        }

        static Layout LayoutOfLocked(Type t)
        {
            Layout l;
            if (layouts.TryGetValue(t, out l))
                return l;
            if (typeof(ISerializable).IsAssignableFrom(t))
                throw new NotSupportedException("PcNrbf: ISerializable type " + t.FullName + " is not supported");
            var names = new List<string>();
            var fields = new List<FieldInfo>();
            // Mono's BinaryFormatter (Unity's, which wrote the game's files): every instance field the type sees - its own and the
            // public / protected ones it inherits - under the plain name, then each serializable base class's non-public fields
            // again as "<BaseName>+<field>" (a protected field so appears twice, as Mono writes it)
            const BindingFlags All = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            foreach (var f in t.GetFields(All))
            {
                if (f.IsNotSerialized)
                    continue;
                names.Add(f.Name);
                fields.Add(f);
            }
            for (Type c = t.BaseType; c != null && c != typeof(object) && c != typeof(ValueType); c = c.BaseType)
            {
                if (!c.IsSerializable)
                    break;
                foreach (var f in c.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (f.IsNotSerialized)
                        continue;
                    names.Add(c.Name + "+" + f.Name);
                    fields.Add(f);
                }
            }
            l = new Layout { names = names.ToArray(), fields = fields.ToArray(), byName = new Dictionary<string, FieldInfo>() };
            for (int i = 0; i < l.names.Length; i++)
                l.byName[l.names[i]] = l.fields[i];
            layouts[t] = l;
            return l;
        }

#pragma warning disable 618, SYSLIB0050
        static object NewUninitialized(Type t) { return FormatterServices.GetUninitializedObject(t); }
#pragma warning restore 618, SYSLIB0050

        // ================================================================= reader

        public static object Deserialize(Stream stream, Func<string, string, Type> bind = null)
        {
            return new Reader(new BinaryReader(stream, Encoding.UTF8), bind ?? DefaultBind).Run();
        }

        // the game's IgnoreVersionBinder: the type by its name, any version; this assembly first (where the game's types live)
        public static Type DefaultBind(string assembly, string typeName)
        {
            var t = typeof(PcNrbf).Assembly.GetType(typeName, false);
            if (t != null)
                return t;
            t = Type.GetType(typeName, false);
            if (t != null)
                return t;
            if (!string.IsNullOrEmpty(assembly))
            {
                t = Type.GetType(typeName + ", " + assembly, false);
                if (t != null)
                    return t;
            }
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                t = a.GetType(typeName, false);
                if (t != null)
                    return t;
            }
            return null;
        }

        sealed class ClassMeta
        {
            public Type type;
            public string[] names;
            public BType[] btypes;
            public object[] extra;      // PType for Primitive / PrimitiveArray, class name for SystemClass / Class, else null
            public bool typed;
        }

        sealed class Fixup
        {
            public object target;       // object whose field / array slot waits for a forward reference
            public FieldInfo field;
            public int index = -1;
            public int id;
            public object value;        // (late: an array converted to the field's / slot's type once its own slots are filled)
        }

        sealed class Ref                // a MemberReference read before its object
        {
            public int id;
        }

        sealed class ByReference : IEqualityComparer<object>     // (boxed structs by their box, not their value)
        {
            bool IEqualityComparer<object>.Equals(object a, object b) => ReferenceEquals(a, b);
            public int GetHashCode(object o) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o);
        }

        sealed class Reader
        {
            readonly BinaryReader r;
            readonly Func<string, string, Type> bind;
            readonly Dictionary<int, string> libraries = new Dictionary<int, string>();
            readonly Dictionary<int, ClassMeta> metas = new Dictionary<int, ClassMeta>();
            readonly Dictionary<int, object> objects = new Dictionary<int, object>();
            readonly List<Fixup> fixups = new List<Fixup>();
            readonly List<Fixup> late = new List<Fixup>();     // array conversions (object[] -> string[] ...) and structs: copied last
            // structs (boxed) with a field still waiting (a forward reference, a late copy): copied into their parent last, once filled
            readonly HashSet<object> unfinished = new HashSet<object>(new ByReference());
            int nullRun;                // nulls still owed by an ObjectNullMultiple record

            public Reader(BinaryReader r, Func<string, string, Type> bind) { this.r = r; this.bind = bind; }

            public object Run()
            {
                var rec = (Rec)r.ReadByte();
                if (rec != Rec.Header)
                    throw new SerializationException("PcNrbf: no stream header (record " + (int)rec + ")");
                int root = r.ReadInt32();
                r.ReadInt32();          // header id
                int major = r.ReadInt32(), minor = r.ReadInt32();
                if (major != 1 || minor != 0)
                    throw new SerializationException("PcNrbf: format version " + major + "." + minor);
                bool topNull = false;   // (a null record at the top level: a writer's null root)
                while (true)
                {
                    rec = (Rec)r.ReadByte();
                    if (rec == Rec.MessageEnd)
                        break;
                    if (rec == Rec.ObjectNull)
                        topNull = true;
                    ReadRecord(rec);    // top level: the root and the objects members referenced ahead
                }
                // the arrays' slots first, then the fields, then the copies the reading deferred. A reference that needs a copy
                // (an array converted to the field's type, a struct still being filled) joins the copies: copied now, a struct
                // inside it could still miss a reference filled later
                int deferred = 0;
                for (int pass = 0; pass < 2; pass++)
                    foreach (var f in fixups)
                    {
                        if ((f.field == null) != (pass == 0))
                            continue;
                        object v;
                        if (!objects.TryGetValue(f.id, out v))
                            throw new SerializationException("PcNrbf: reference to missing object " + f.id);
                        Type to = f.field != null ? f.field.FieldType : f.target.GetType().GetElementType();
                        if ((v is Array && !to.IsInstanceOfType(v)) || (v != null && unfinished.Contains(v)))
                        {
                            late.Add(new Fixup { target = f.target, field = f.field, index = f.index, value = v });
                            deferred++;
                            continue;
                        }
                        if (f.field != null)
                            f.field.SetValue(f.target, Fit(v, to));
                        else
                            ((Array)f.target).SetValue(Fit(v, to), f.index);
                    }
                // (copies are taken in reading order, the inner ones first; each deferred one may leave one level stale until the
                // next round, so with deferred ones the copies are taken again - each round copies the filled state)
                for (int round = 0; round <= Math.Min(deferred, 16); round++)
                    foreach (var f in late)
                    {
                        if (f.field != null)
                            f.field.SetValue(f.target, Fit(f.value, f.field.FieldType));
                        else
                        {
                            var a = (Array)f.target;
                            a.SetValue(Fit(f.value, a.GetType().GetElementType()), f.index);
                        }
                    }
                if (root == 0)
                    return null;        // (a null graph: Serialize writes root id 0 and no records)
                object rootObj;
                if (!objects.TryGetValue(root, out rootObj) && !topNull)
                    throw new SerializationException("PcNrbf: the stream does not define its root object " + root);
                return rootObj;
            }

            static string Lps(BinaryReader r)
            {
                // MS-NRBF LengthPrefixedString: at most 5 bytes of 7 bits; the fifth has only its low 3 bits (a length < 2^31)
                int len = 0;
                for (int k = 0; ; k++)
                {
                    byte b = r.ReadByte();
                    if (k == 4 && (b & 0xf8) != 0)
                        throw new SerializationException("PcNrbf: string length out of range");
                    len |= (b & 0x7f) << (7 * k);
                    if ((b & 0x80) == 0)
                        break;
                }
                var bytes = r.ReadBytes(len);
                if (bytes.Length != len)
                    throw new SerializationException("PcNrbf: string cut short (" + bytes.Length + " of " + len + " bytes)");
                return Encoding.UTF8.GetString(bytes);
            }

            object Primitive(PType p)
            {
                switch (p)
                {
                    case PType.Boolean: return r.ReadBoolean();
                    case PType.Byte: return r.ReadByte();
                    case PType.Char: return r.ReadChar();
                    case PType.Decimal: return decimal.Parse(Lps(r), System.Globalization.CultureInfo.InvariantCulture);
                    case PType.Double: return r.ReadDouble();
                    case PType.Int16: return r.ReadInt16();
                    case PType.Int32: return r.ReadInt32();
                    case PType.Int64: return r.ReadInt64();
                    case PType.SByte: return r.ReadSByte();
                    case PType.Single: return r.ReadSingle();
                    case PType.TimeSpan: return new TimeSpan(r.ReadInt64());
                    case PType.DateTime:
                        long v = r.ReadInt64();
                        int kind = (int)((ulong)v >> 62);      // 3 = local, ambiguous in daylight saving
                        return new DateTime(v & 0x3FFFFFFFFFFFFFFF, kind == 3 ? DateTimeKind.Local : (DateTimeKind)kind);
                    case PType.UInt16: return r.ReadUInt16();
                    case PType.UInt32: return r.ReadUInt32();
                    case PType.UInt64: return r.ReadUInt64();
                    case PType.String: return Lps(r);
                    case PType.Null: return null;
                }
                throw new SerializationException("PcNrbf: primitive type " + (int)p);
            }

            Type Bind(string typeName, int library)
            {
                string lib;
                libraries.TryGetValue(library, out lib);
                var t = bind(lib, typeName);
                if (t == null)
                    throw new SerializationException("PcNrbf: unknown type " + typeName + (lib != null ? ", " + lib : ""));
                return t;
            }

            ClassMeta ReadClassInfo(bool typed, bool system)
            {
                int id = r.ReadInt32();
                var m = new ClassMeta { typed = typed };
                string name = Lps(r);
                int n = r.ReadInt32();
                m.names = new string[n];
                for (int i = 0; i < n; i++)
                    m.names[i] = Lps(r);
                m.btypes = new BType[n];
                m.extra = new object[n];
                if (typed)
                {
                    for (int i = 0; i < n; i++)
                        m.btypes[i] = (BType)r.ReadByte();
                    for (int i = 0; i < n; i++)
                        m.extra[i] = ReadAdditional(m.btypes[i]);
                }
                int library = system ? -1 : r.ReadInt32();
                m.type = system ? Bind(name, -1) : Bind(name, library);
                metas[id] = m;
                objectIdOfMeta = id;
                return m;
            }
            int objectIdOfMeta;

            object ReadAdditional(BType b)
            {
                switch (b)
                {
                    case BType.Primitive:
                    case BType.PrimitiveArray:
                        return (PType)r.ReadByte();
                    case BType.SystemClass:
                        return new KeyValuePair<string, int>(Lps(r), -1);
                    case BType.Class:
                        string n = Lps(r);
                        return new KeyValuePair<string, int>(n, r.ReadInt32());
                }
                return null;
            }

            // one record: returns the value it stands for (an object, a Ref for a reference not read yet, or null)
            object ReadRecord(Rec rec)
            {
                switch (rec)
                {
                    case Rec.BinaryLibrary:
                    {
                        int id = r.ReadInt32();
                        libraries[id] = Lps(r);
                        return ReadRecord((Rec)r.ReadByte());       // a library record precedes the record that needs it
                    }
                    case Rec.ClassWithMembersAndTypes:
                    {
                        var m = ReadClassInfo(true, false);
                        return ReadMembers(objectIdOfMeta, m);
                    }
                    case Rec.SystemClassWithMembersAndTypes:
                    {
                        var m = ReadClassInfo(true, true);
                        return ReadMembers(objectIdOfMeta, m);
                    }
                    case Rec.ClassWithMembers:
                    {
                        var m = ReadClassInfo(false, false);
                        return ReadMembers(objectIdOfMeta, m);
                    }
                    case Rec.SystemClassWithMembers:
                    {
                        var m = ReadClassInfo(false, true);
                        return ReadMembers(objectIdOfMeta, m);
                    }
                    case Rec.ClassWithId:
                    {
                        int id = r.ReadInt32();
                        int metaId = r.ReadInt32();
                        ClassMeta m;
                        if (!metas.TryGetValue(metaId, out m))
                            throw new SerializationException("PcNrbf: class metadata " + metaId + " not read yet");
                        return ReadMembers(id, m);
                    }
                    case Rec.BinaryObjectString:
                    {
                        int id = r.ReadInt32();
                        var s = Lps(r);
                        objects[id] = s;
                        return s;
                    }
                    case Rec.MemberPrimitiveTyped:
                        return Primitive((PType)r.ReadByte());
                    case Rec.MemberReference:
                    {
                        int id = r.ReadInt32();
                        object o;
                        return objects.TryGetValue(id, out o) ? o : new Ref { id = id };
                    }
                    case Rec.ObjectNull:
                        return null;
                    case Rec.ObjectNullMultiple256:
                        nullRun = r.ReadByte() - 1;
                        return null;
                    case Rec.ObjectNullMultiple:
                        nullRun = r.ReadInt32() - 1;
                        return null;
                    case Rec.ArraySinglePrimitive:
                    {
                        int id = r.ReadInt32();
                        int n = r.ReadInt32();
                        var p = (PType)r.ReadByte();
                        Type et = null;
                        foreach (var kv in primitives)
                            if (kv.Value == p)
                                et = kv.Key;
                        if (et == null)
                            throw new SerializationException("PcNrbf: primitive array of " + (int)p);
                        Array a;
                        if (p == PType.Byte)
                            a = r.ReadBytes(n);
                        else
                        {
                            a = Array.CreateInstance(et, n);
                            for (int i = 0; i < n; i++)
                                a.SetValue(Primitive(p), i);
                        }
                        objects[id] = a;
                        return a;
                    }
                    case Rec.ArraySingleObject:
                    {
                        int id = r.ReadInt32();
                        var a = new object[r.ReadInt32()];
                        objects[id] = a;
                        FillArray(a);
                        return a;
                    }
                    case Rec.ArraySingleString:
                    {
                        int id = r.ReadInt32();
                        var a = new string[r.ReadInt32()];
                        objects[id] = a;
                        FillArray(a);
                        return a;
                    }
                    case Rec.BinaryArray:
                    {
                        int id = r.ReadInt32();
                        byte kind = r.ReadByte();
                        int rank = r.ReadInt32();
                        if (kind != 0 || rank != 1)
                            throw new NotSupportedException("PcNrbf: array kind " + kind + " rank " + rank);
                        int n = r.ReadInt32();
                        var bt = (BType)r.ReadByte();
                        var extra = ReadAdditional(bt);
                        Type et = ElementType(bt, extra);
                        var a = Array.CreateInstance(et, n);
                        objects[id] = a;
                        if (bt == BType.Primitive)
                            for (int i = 0; i < n; i++)
                                a.SetValue(Primitive((PType)extra), i);
                        else
                            FillArray(a);
                        return a;
                    }
                }
                throw new NotSupportedException("PcNrbf: record type " + (int)rec);
            }

            Type ElementType(BType bt, object extra)
            {
                switch (bt)
                {
                    case BType.Primitive:
                    {
                        foreach (var kv in primitives)
                            if (kv.Value == (PType)extra)
                                return kv.Key;
                        throw new SerializationException("PcNrbf: primitive " + extra);
                    }
                    case BType.String: return typeof(string);
                    case BType.Object: return typeof(object);
                    case BType.ObjectArray: return typeof(object[]);
                    case BType.StringArray: return typeof(string[]);
                    case BType.PrimitiveArray:
                    {
                        foreach (var kv in primitives)
                            if (kv.Value == (PType)extra)
                                return kv.Key.MakeArrayType();
                        throw new SerializationException("PcNrbf: primitive array " + extra);
                    }
                    case BType.SystemClass:
                    case BType.Class:
                    {
                        var kv = (KeyValuePair<string, int>)extra;
                        return Bind(kv.Key, kv.Value);
                    }
                }
                throw new SerializationException("PcNrbf: element type " + (int)bt);
            }

            void FillArray(Array a)
            {
                for (int i = 0; i < a.Length; i++)
                {
                    if (nullRun > 0)
                    {
                        nullRun--;
                        continue;
                    }
                    var v = ReadRecord((Rec)r.ReadByte());
                    var rf = v as Ref;
                    if (rf != null)
                        fixups.Add(new Fixup { target = a, index = i, id = rf.id });
                    else if ((v is Array && !a.GetType().GetElementType().IsInstanceOfType(v)) || (v != null && unfinished.Contains(v)))
                        late.Add(new Fixup { target = a, index = i, value = v });       // (its slots / fields may wait for references)
                    else if (v != null)
                        a.SetValue(Fit(v, a.GetType().GetElementType()), i);
                }
                if (nullRun > 0)
                    throw new SerializationException("PcNrbf: null run past the end of an array");
            }

            object ReadMembers(int id, ClassMeta m)
            {
                var t = m.type;
                if (t.IsEnum)
                {
                    // an enum is a class record with one member, value__
                    object raw = m.typed && m.btypes[0] == BType.Primitive ? Primitive((PType)m.extra[0]) : ReadRecord((Rec)r.ReadByte());
                    var e = Enum.ToObject(t, raw);
                    objects[id] = e;
                    return e;
                }
                var layout = LayoutOf(t);
                object o = NewUninitialized(t);
                if (!t.IsValueType)
                    objects[id] = o;
                bool waits = false;     // (a struct: a field is filled after the reading - its parent then copies it last)
                for (int i = 0; i < m.names.Length; i++)
                {
                    object v = m.typed && m.btypes[i] == BType.Primitive ? Primitive((PType)m.extra[i]) : ReadRecord((Rec)r.ReadByte());
                    FieldInfo f;
                    if (!layout.byName.TryGetValue(m.names[i], out f))
                        continue;       // a member this version of the type does not have
                    var rf = v as Ref;
                    if (rf != null)
                    {
                        fixups.Add(new Fixup { target = o, field = f, id = rf.id });    // (a struct's box: set in place)
                        waits = true;
                    }
                    else if ((v is Array && !f.FieldType.IsInstanceOfType(v)) || (v != null && unfinished.Contains(v)))
                    {
                        late.Add(new Fixup { target = o, field = f, value = v });       // (its slots / fields may wait for references)
                        waits = true;
                    }
                    else
                        f.SetValue(o, Fit(v, f.FieldType));
                }
                if (t.IsValueType)
                {
                    objects[id] = o;
                    if (waits)
                        unfinished.Add(o);
                }
                return o;
            }

            static object Fit(object v, Type to)
            {
                if (v == null || to.IsInstanceOfType(v))
                    return v;
                if (to.IsEnum)
                    return Enum.ToObject(to, v);
                var src = v as Array;
                if (src != null && to.IsArray && to.GetArrayRank() == 1)
                {
                    var et = to.GetElementType();
                    var dst = Array.CreateInstance(et, src.Length);
                    for (int i = 0; i < src.Length; i++)
                        dst.SetValue(Fit(src.GetValue(i), et), i);
                    return dst;
                }
                if (v is IConvertible && typeof(IConvertible).IsAssignableFrom(to))
                    return Convert.ChangeType(v, to, System.Globalization.CultureInfo.InvariantCulture);
                throw new SerializationException("PcNrbf: a " + v.GetType().FullName + " does not fit a " + to.FullName + " field");
            }
        }

        // ================================================================= writer

        public static void Serialize(Stream stream, object graph)
        {
            new Writer(new BinaryWriter(stream, new UTF8Encoding(false))).Run(graph);
        }

        public static byte[] Serialize(object graph)
        {
            using (var ms = new MemoryStream())
            {
                Serialize(ms, graph);
                return ms.ToArray();
            }
        }

        sealed class RefEq : IEqualityComparer<object>
        {
            public static readonly RefEq I = new RefEq();
            public new bool Equals(object a, object b) { return ReferenceEquals(a, b); }
            public int GetHashCode(object o) { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o); }
        }

        sealed class Writer
        {
            readonly BinaryWriter w;
            readonly Dictionary<object, int> ids = new Dictionary<object, int>(RefEq.I);
            readonly Queue<object> pending = new Queue<object>();
            readonly Dictionary<string, int> libraryIds = new Dictionary<string, int>();
            readonly Dictionary<Type, int> metaIds = new Dictionary<Type, int>();
            int nextId = 1;

            public Writer(BinaryWriter w) { this.w = w; }

            int IdOf(object o, out bool isNew)
            {
                int id;
                isNew = !ids.TryGetValue(o, out id);
                if (isNew)
                {
                    id = nextId++;
                    ids[o] = id;
                }
                return id;
            }

            public void Run(object graph)
            {
                w.Write((byte)Rec.Header);
                w.Write(graph == null ? 0 : 1);     // root id
                w.Write(-1);                        // header id
                w.Write(1);
                w.Write(0);
                if (graph != null)
                {
                    bool isNew;
                    IdOf(graph, out isNew);
                    pending.Enqueue(graph);
                    while (pending.Count > 0)
                        WriteObject(pending.Dequeue());
                }
                w.Write((byte)Rec.MessageEnd);
                w.Flush();
            }

            static void Lps(BinaryWriter w, string s)
            {
                var b = Encoding.UTF8.GetBytes(s);
                uint n = (uint)b.Length;
                while (n >= 0x80)
                {
                    w.Write((byte)(n | 0x80));
                    n >>= 7;
                }
                w.Write((byte)n);
                w.Write(b);
            }

            void Primitive(PType p, object v)
            {
                switch (p)
                {
                    case PType.Boolean: w.Write((bool)v); return;
                    case PType.Byte: w.Write((byte)v); return;
                    case PType.Char: w.Write((char)v); return;
                    case PType.Decimal: Lps(w, ((decimal)v).ToString(System.Globalization.CultureInfo.InvariantCulture)); return;
                    case PType.Double: w.Write((double)v); return;
                    case PType.Int16: w.Write((short)v); return;
                    case PType.Int32: w.Write((int)v); return;
                    case PType.Int64: w.Write((long)v); return;
                    case PType.SByte: w.Write((sbyte)v); return;
                    case PType.Single: w.Write((float)v); return;
                    case PType.TimeSpan: w.Write(((TimeSpan)v).Ticks); return;
                    case PType.DateTime:
                        var d = (DateTime)v;
                        w.Write((long)((ulong)d.Ticks | ((ulong)d.Kind << 62)));
                        return;
                    case PType.UInt16: w.Write((ushort)v); return;
                    case PType.UInt32: w.Write((uint)v); return;
                    case PType.UInt64: w.Write((ulong)v); return;
                }
                throw new NotSupportedException("PcNrbf: primitive " + p);
            }

            static bool IsSystem(Type t) { return t.Assembly == typeof(object).Assembly; }

            int Library(Type t)
            {
                string name = t.Assembly.FullName;
                int id;
                if (libraryIds.TryGetValue(name, out id))
                    return id;
                id = nextId++;
                libraryIds[name] = id;
                w.Write((byte)Rec.BinaryLibrary);
                w.Write(id);
                Lps(w, name);
                return id;
            }

            // how a member of declared type t is typed in the class record
            void TypeOf(Type t, out BType bt, out object extra)
            {
                extra = null;
                var p = PrimitiveOf(t.IsEnum ? Enum.GetUnderlyingType(t) : t);    // an enum member is its underlying primitive
                if (p != PType.None) { bt = BType.Primitive; extra = p; return; }
                if (t == typeof(string)) { bt = BType.String; return; }
                if (t == typeof(object)) { bt = BType.Object; return; }
                if (t == typeof(string[])) { bt = BType.StringArray; return; }
                if (t == typeof(object[])) { bt = BType.ObjectArray; return; }
                if (t.IsArray && t.GetArrayRank() == 1 && PrimitiveOf(t.GetElementType()) != PType.None)
                {
                    bt = BType.PrimitiveArray;
                    extra = PrimitiveOf(t.GetElementType());
                    return;
                }
                if (IsSystem(t)) { bt = BType.SystemClass; extra = t.FullName; return; }
                bt = BType.Class;
                extra = t;      // library id written with the type info (the library record goes out before the class record)
            }

            void WriteObject(object o)
            {
                var t = o.GetType();
                bool isNew;
                int id = IdOf(o, out isNew);
                if (t == typeof(string))
                {
                    w.Write((byte)Rec.BinaryObjectString);
                    w.Write(id);
                    Lps(w, (string)o);
                    return;
                }
                if (t.IsArray)
                {
                    WriteArray(id, (Array)o);
                    return;
                }
                WriteClass(id, o);
            }

            void WriteClass(int id, object o)
            {
                var t = o.GetType();
                if (t == typeof(DateTime))
                    throw new NotSupportedException("PcNrbf: a DateTime is supported as a member (typed DateTime or object), not as the root");
                if (t.IsEnum)
                {
                    var under = Enum.GetUnderlyingType(t);
                    WriteClassHead(id, t, new[] { "value__" }, new[] { under });
                    Primitive(PrimitiveOf(under), Convert.ChangeType(o, under, System.Globalization.CultureInfo.InvariantCulture));
                    return;
                }
                var l = LayoutOf(t);
                var types = new Type[l.fields.Length];
                for (int i = 0; i < types.Length; i++)
                    types[i] = l.fields[i].FieldType;
                WriteClassHead(id, t, l.names, types);
                for (int i = 0; i < l.fields.Length; i++)
                    WriteMember(types[i], l.fields[i].GetValue(o));
            }

            void WriteClassHead(int id, Type t, string[] names, Type[] types)
            {
                int metaId;
                if (metaIds.TryGetValue(t, out metaId))
                {
                    w.Write((byte)Rec.ClassWithId);
                    w.Write(id);
                    w.Write(metaId);
                    return;
                }
                bool system = IsSystem(t);
                var bts = new BType[types.Length];
                var extras = new object[types.Length];
                for (int i = 0; i < types.Length; i++)
                    TypeOf(types[i], out bts[i], out extras[i]);
                // every library this record names is written before it
                int lib = system ? -1 : Library(t);
                var classLibs = new int[types.Length];
                for (int i = 0; i < types.Length; i++)
                    if (bts[i] == BType.Class)
                        classLibs[i] = Library((Type)extras[i]);
                w.Write((byte)(system ? Rec.SystemClassWithMembersAndTypes : Rec.ClassWithMembersAndTypes));
                w.Write(id);
                Lps(w, t.FullName);
                w.Write(names.Length);
                foreach (var n in names)
                    Lps(w, n);
                foreach (var b in bts)
                    w.Write((byte)b);
                for (int i = 0; i < bts.Length; i++)
                {
                    switch (bts[i])
                    {
                        case BType.Primitive:
                        case BType.PrimitiveArray:
                            w.Write((byte)(PType)extras[i]);
                            break;
                        case BType.SystemClass:
                            Lps(w, (string)extras[i]);
                            break;
                        case BType.Class:
                            Lps(w, ((Type)extras[i]).FullName);
                            w.Write(classLibs[i]);
                            break;
                    }
                }
                if (!system)
                    w.Write(lib);
                metaIds[t] = id;
            }

            // a member value: primitives raw, value types inline, everything else a reference to an object written later
            void WriteMember(Type declared, object v)
            {
                if (declared.IsEnum)
                {
                    var under = Enum.GetUnderlyingType(declared);
                    Primitive(PrimitiveOf(under), Convert.ChangeType(v, under, System.Globalization.CultureInfo.InvariantCulture));
                    return;
                }
                var p = PrimitiveOf(declared);
                if (p != PType.None)
                {
                    Primitive(p, v);
                    return;
                }
                WriteValue(v);
            }

            void WriteValue(object v)
            {
                if (v == null)
                {
                    w.Write((byte)Rec.ObjectNull);
                    return;
                }
                var t = v.GetType();
                var p = PrimitiveOf(t);
                if (p != PType.None)
                {
                    w.Write((byte)Rec.MemberPrimitiveTyped);
                    w.Write((byte)p);
                    Primitive(p, v);
                    return;
                }
                if (t.IsValueType)
                {
                    bool isNew;
                    WriteClass(IdOf(new object(), out isNew), v);   // a struct: inline, an id of its own (never referenced)
                    return;
                }
                bool fresh;
                int id = IdOf(v, out fresh);
                if (t == typeof(string) && fresh)
                {
                    w.Write((byte)Rec.BinaryObjectString);
                    w.Write(id);
                    Lps(w, (string)v);
                    return;
                }
                w.Write((byte)Rec.MemberReference);
                w.Write(id);
                if (fresh)
                    pending.Enqueue(v);
            }

            void WriteArray(int id, Array a)
            {
                var et = a.GetType().GetElementType();
                if (a.Rank != 1)
                    throw new NotSupportedException("PcNrbf: multi-dimension array " + a.GetType());
                var p = PrimitiveOf(et);
                if (p != PType.None)
                {
                    w.Write((byte)Rec.ArraySinglePrimitive);
                    w.Write(id);
                    w.Write(a.Length);
                    w.Write((byte)p);
                    if (p == PType.Byte)
                        w.Write((byte[])a);
                    else
                        for (int i = 0; i < a.Length; i++)
                            Primitive(p, a.GetValue(i));
                    return;
                }
                if (et == typeof(string) || et == typeof(object))
                {
                    w.Write((byte)(et == typeof(string) ? Rec.ArraySingleString : Rec.ArraySingleObject));
                    w.Write(id);
                    w.Write(a.Length);
                }
                else
                {
                    BType bt;
                    object extra;
                    if (et.IsEnum)
                    {
                        // (its elements are enum class records: the array names the enum, not its underlying primitive)
                        bt = IsSystem(et) ? BType.SystemClass : BType.Class;
                        extra = bt == BType.SystemClass ? (object)et.FullName : et;
                    }
                    else
                        TypeOf(et, out bt, out extra);
                    int lib = bt == BType.Class ? Library(et) : -1;
                    w.Write((byte)Rec.BinaryArray);
                    w.Write(id);
                    w.Write((byte)0);       // single
                    w.Write(1);             // rank
                    w.Write(a.Length);
                    w.Write((byte)bt);
                    switch (bt)
                    {
                        case BType.PrimitiveArray:
                            w.Write((byte)(PType)extra);
                            break;
                        case BType.SystemClass:
                            Lps(w, (string)extra);
                            break;
                        case BType.Class:
                            Lps(w, et.FullName);
                            w.Write(lib);
                            break;
                    }
                }
                int nulls = 0;
                for (int i = 0; i < a.Length; i++)
                {
                    var v = a.GetValue(i);
                    if (v == null)
                    {
                        nulls++;
                        continue;
                    }
                    FlushNulls(ref nulls);
                    WriteValue(v);
                }
                FlushNulls(ref nulls);
            }

            void FlushNulls(ref int n)
            {
                if (n == 0)
                    return;
                if (n == 1)
                    w.Write((byte)Rec.ObjectNull);
                else if (n < 256)
                {
                    w.Write((byte)Rec.ObjectNullMultiple256);
                    w.Write((byte)n);
                }
                else
                {
                    w.Write((byte)Rec.ObjectNullMultiple);
                    w.Write(n);
                }
                n = 0;
            }
        }
    }
}
