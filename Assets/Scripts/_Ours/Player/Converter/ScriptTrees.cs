// Type trees of MonoBehaviour / ScriptableObject scripts (class 114) as Unity 2019.4 (the Switch build) writes them, generated
// from the game's generated assemblies (metadata only, read with AsmResolver: nothing in them is loaded or run).
// resources.assets has no type trees, and 40 of its 64 scripts appear in no Switch bundle, so their trees are built here.
//
// Checked 2026-12-11 against every distinct script tree in the Switch bundles (StreamingAssets/AssetAssistant, 14052 bundles,
// 694 trees of 686 scripts): 680 node-for-node exact (type, name, level, byte size, index, version, type flags, meta flags);
// the other 6 are scripts or fields the shipped code does not have (bundles built with debug classes, Unity.Polybrush).
// All 203 script objects of resources.assets read through these trees consume exactly their bytes.
// The rules, as the trees show them:
//  - fields: instance, not const/readonly/[NonSerialized], public or [SerializeField]; base classes' first (generic bases with
//    their arguments, e.g. SingletonMonoBehaviour<T>; a [Serializable] class's base fields count even when the base is not
//    [Serializable]); [HideInInspector] = meta 0x1 on the field and everything under it.
//  - bool = UInt8 meta 0x4100; 1- and 2-byte types align (0x4000); enums = their underlying type (byte enums UInt8 + align).
//  - string: string(0x8000) / Array(0x4001) / int size, char data (0x1).
//  - UnityEngine.Object refs: PPtr<$Class> (the field's declared class), children 0x800001.
//  - T[] and List<T> alike. Primitive, string and Unity-native elements: "vector", Array aligned (0x4000), and a small element's
//    flags (0x4000, bool's 0x100) on the vector; PPtr elements: "vector", nothing aligned; [Serializable] class elements: the
//    container node is named after the class, nothing aligned.
//  - [Serializable] classes/structs inline, named by their CLR name; size = sum of children or -1; any aligned descendant
//    sets 0x8000. No generic instance is serialized except List<T>, ExposedReference<T> and enums nested in generic classes.
//  - Unity's native structs (Vector*, Quaternion, Color, Color32, Rect, Matrix4x4, Bounds, LayerMask, Vector*Int, RectOffset,
//    AnimationCurve, PropertyName) as Unity writes them, built in Native(); the UnityEvent family, TextCore and UI structs are
//    ordinary [Serializable] classes in the generated module copies and go the generic way.
// Not seen in any Switch tree, so these throw ScriptTreeException (naming the field) rather than guess: char fields, empty
// [Serializable] classes, nesting past MaxDepth, [SerializeReference], generic UnityEngine.Object refs, Gradient / GUIStyle and
// the other native types in UnsupportedNative. None of them occurs in the 64 scripts of resources.assets.
using System;
using System.Collections.Generic;
using System.IO;
using AsmResolver.DotNet;
using AsmResolver.DotNet.Signatures;
using AsmResolver.PE.DotNet.Metadata.Tables;
using Directory = PcConvert.PackFolders;

namespace PcConvert
{
    /// <summary>A script whose serialized layout cannot be told exactly (names the field), rather than a guessed tree.</summary>
    public sealed class ScriptTreeException : ConvertException
    {
        public ScriptTreeException(string message) : base(message) { }
    }

    public sealed class ScriptTrees
    {
        // TransferMetaFlags
        const uint HideInEditor = 0x1, TreatAsBool = 0x100, Align = 0x4000, AnyChildAligns = 0x8000, IgnoreInMeta = 0x80000,
            FlowMapping = 0x200000, BitwiseDiff = 0x400000, DontAnimate = 0x800000, StrongPPtr = 0x40;

        /// <summary>Optional: told (rule, field path) at each decision that drops a field or picks a less common layout.</summary>
        public Action<string, string> Trace;
        void Note(string rule, string path) => Trace?.Invoke(rule, path);

        /// <summary>Nesting of [Serializable] classes past which For throws: the game's scripts nest at most a few levels, so where
        /// 2019.4 cuts (its "Serialization depth limit" warning) never shows in the Switch trees and is not reproduced.</summary>
        public int MaxDepth = 7;

        readonly Dictionary<string, Dictionary<string, TypeDefinition>> byAssembly =
            new Dictionary<string, Dictionary<string, TypeDefinition>>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, TypeDefinition> anyAssembly = new Dictionary<string, TypeDefinition>(StringComparer.Ordinal);
        readonly Dictionary<TypeDefinition, string> assemblyOf = new Dictionary<TypeDefinition, string>();

        public ScriptTrees(string generatedDir)
        {
            foreach (var path in Directory.GetFiles(generatedDir, "*.dll"))
            {
                // metadata only: the module is parsed, never loaded into the runtime
                var module = ModuleDefinition.FromFile(path);
                string asm = Path.GetFileName(path);
                var types = new Dictionary<string, TypeDefinition>(StringComparer.Ordinal);
                foreach (var t in module.GetAllTypes())
                {
                    string key = Key(t);
                    types[key] = t;
                    assemblyOf[t] = asm;
                    if (!anyAssembly.ContainsKey(key)) anyAssembly[key] = t;
                }
                byAssembly[asm] = types;
            }
            if (!byAssembly.ContainsKey("UnityEngine.CoreModule.dll"))
                throw new ScriptTreeException($"{generatedDir}: no UnityEngine.CoreModule.dll among the generated assemblies");
        }

        /// <summary>The full class-114 tree of a script, as MonoScript names it (m_AssemblyName, m_Namespace, m_ClassName).
        /// Nested classes: "Outer/Inner" or "Outer+Inner".</summary>
        public TypeNode For(string assemblyName, string nameSpace, string className)
        {
            if (!assemblyName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) assemblyName += ".dll";
            if (!byAssembly.TryGetValue(assemblyName, out var types))
                throw new ScriptTreeException($"{assemblyName}: not among the generated assemblies");
            string key = (string.IsNullOrEmpty(nameSpace) ? "" : nameSpace + ".") + className.Replace('+', '/');
            if (!types.TryGetValue(key, out var td)) throw new ScriptTreeException($"{assemblyName}: no class {key}");
            return For(td);
        }

        public TypeNode For(TypeDefinition script)
        {
            string path = script.FullName;
            if (script.GenericParameters.Count != 0) throw new ScriptTreeException($"{path}: a generic script class");
            var root = new TypeNode { Type = "MonoBehaviour", Name = "Base", ByteSize = -1, Version = 1 };
            root.Children.Add(PPtr("m_GameObject", "GameObject", StrongPPtr | HideInEditor, StrongPPtr | HideInEditor));
            root.Children.Add(Leaf("UInt8", "m_Enabled", 1, Align | TreatAsBool | HideInEditor));
            root.Children.Add(PPtr("m_Script", "MonoScript", 0, DontAnimate | HideInEditor));
            root.Children.Add(StringNode("m_Name", IgnoreInMeta | HideInEditor, IgnoreInMeta | HideInEditor | Align, IgnoreInMeta | HideInEditor));
            bool unityObject = false;
            for (var t = script; t != null; t = BaseDefinition(t, path))
                if (IsNativeObjectBase(t)) { unityObject = t.FullName == "UnityEngine.MonoBehaviour" || t.FullName == "UnityEngine.ScriptableObject"; break; }
            if (!unityObject) throw new ScriptTreeException($"{path}: not a MonoBehaviour or ScriptableObject");
            AddFields(root, script.ToTypeSignature(), 0, 0, path);
            Finish(root);
            root.Renumber();
            return root;
        }

        // ------------------------------------------------------------------ fields

        /// <summary>The serialized fields of `type` (a closed signature): its base classes' first.</summary>
        void AddFields(TypeNode parent, TypeSignature type, uint inherit, int depth, string path)
        {
            var td = Resolve(type, path);
            var args = type is GenericInstanceTypeSignature gi ? gi.TypeArguments : null;
            var baseSig = td.BaseType == null ? null : Close(td.BaseType.ToTypeSignature(false), args);
            if (baseSig != null)
            {
                var bd = Resolve(baseSig, path);
                if (!IsNativeObjectBase(bd) && bd.FullName != "System.Object" && bd.FullName != "System.ValueType")
                {
                    if (depth > 0 && !bd.IsSerializable) Note("class-base-not-serializable", path + ":" + bd.FullName);
                    AddFields(parent, baseSig, inherit, depth, path);
                }
            }
            foreach (var f in td.Fields)
            {
                if (f.IsStatic || f.IsLiteral) continue;
                if (f.IsInitOnly || f.IsNotSerialized)
                {
                    if (Trace != null && (f.IsPublic || HasAttribute(f, "UnityEngine.SerializeField")))
                        Note(f.IsInitOnly ? "skip-readonly" : "skip-nonserialized", path + "." + f.Name);
                    continue;
                }
                bool serializeField = false, hide = false;
                foreach (var a in f.CustomAttributes)
                {
                    string an = a.Constructor?.DeclaringType?.FullName;
                    if (an == "UnityEngine.SerializeField") serializeField = true;
                    else if (an == "UnityEngine.HideInInspector") hide = true;
                    else if (an == "UnityEngine.SerializeReference")
                        throw new ScriptTreeException($"{path}.{f.Name}: [SerializeReference] (managed references are not generated)");
                }
                if (!f.IsPublic && !serializeField) continue;
                var fsig = Close(f.Signature.FieldType, args);
                var n = Node(f.Name, fsig, inherit | (hide ? HideInEditor : 0), depth, path + "." + f.Name);
                if (n != null) parent.Children.Add(n);
            }
        }

        static ScriptTreeException Unsure(string path, string what) => new ScriptTreeException($"{path}: {what}");

        static bool HasAttribute(FieldDefinition f, string name)
        {
            foreach (var a in f.CustomAttributes) if (a.Constructor?.DeclaringType?.FullName == name) return true;
            return false;
        }

        enum Kind { None, Primitive, String, Native, PPtr, Class }

        /// <summary>The node of a field of type `t` (closed), or null when Unity 2019.4 does not serialize such a field.</summary>
        TypeNode Node(string name, TypeSignature t, uint inherit, int depth, string path)
        {
            var kind = KindOf(t, path, out var elem);
            switch (kind)
            {
                case Kind.None: return null;
                case Kind.Primitive: return Primitive(name, t, inherit, path);
                case Kind.String: return StringNode(name, inherit, Align | HideInEditor | inherit, HideInEditor | inherit);
                case Kind.Native: return Native(name, Resolve(t, path), inherit, path);
                case Kind.PPtr: return PPtr(name, PPtrName(Resolve(t, path)), inherit, DontAnimate | HideInEditor | inherit);
                case Kind.Class:
                    if (depth >= MaxDepth) throw Unsure(path, $"classes nested deeper than {MaxDepth} (the game's scripts never reach the limit, so where 2019.4 cuts is unchecked)");
                    var n = new TypeNode { Type = Resolve(t, path).Name, Name = name, Version = 1, MetaFlag = inherit };
                    AddFields(n, t, inherit, depth + 1, path);
                    if (n.Children.Count == 0) throw Unsure(path, $"{n.Type} has no serialized field (no Switch tree shows how 2019.4 writes an empty class)");
                    return n;
            }
            // arrays: T[] and List<T>
            var ek = KindOf(elem, path, out _);
            if (ek == Kind.None) return null;
            uint outerFlags = inherit;
            if (ek == Kind.Primitive) outerFlags |= PrimitiveFlags(elem, path);
            uint inner = outerFlags & ~(Align | AnyChildAligns);
            TypeNode data;
            if (ek == Kind.Class)
            {
                if (depth >= MaxDepth) throw Unsure(path, $"classes nested deeper than {MaxDepth} (the game's scripts never reach the limit, so where 2019.4 cuts is unchecked)");
                data = new TypeNode { Type = Resolve(elem, path).Name, Name = "data", Version = 1, MetaFlag = inner };
                AddFields(data, elem, inner, depth + 1, path);
                if (data.Children.Count == 0) throw Unsure(path, $"{data.Type} has no serialized field (no Switch tree shows how 2019.4 writes an empty class)");
            }
            else data = Node("data", elem, inner, depth, path + "[]");
            data.MetaFlag &= ~Align;
            bool basic = ek == Kind.Primitive || ek == Kind.String || ek == Kind.Native;
            var array = new TypeNode { Type = "Array", Name = "Array", ByteSize = -1, Version = 1, TypeFlags = 1, MetaFlag = inner | (basic ? Align : 0) };
            array.Children.Add(Leaf("int", "size", 4, inner));
            array.Children.Add(data);
            var outer = new TypeNode { Type = ek == Kind.Class ? data.Type : "vector", Name = name, ByteSize = -1, Version = 1, MetaFlag = outerFlags };
            outer.Children.Add(array);
            return outer;
        }

        const Kind ArrayKind = (Kind)100;

        Kind KindOf(TypeSignature t, string path, out TypeSignature elem)
        {
            elem = null;
            switch (t)
            {
                case CorLibTypeSignature c:
                    if (c.ElementType == ElementType.String) return Kind.String;
                    if (PrimitiveName(c.ElementType) != null) return Kind.Primitive;
                    Note("skip-corlib-" + c.ElementType, path);
                    return Kind.None;
                case SzArrayTypeSignature sz:
                    elem = sz.BaseType;
                    if (IsArrayLike(elem)) { Note("skip-nested-array", path); return Kind.None; }
                    return ArrayKind;
                case GenericInstanceTypeSignature gi:
                {
                    string gn = gi.GenericType.FullName;
                    if (gn == "System.Collections.Generic.List`1")
                    {
                        elem = gi.TypeArguments[0];
                        if (IsArrayLike(elem)) { Note("skip-nested-array", path); return Kind.None; }
                        return ArrayKind;
                    }
                    if (gn == "UnityEngine.ExposedReference`1") { Note("exposed-reference", path); return Kind.Class; }
                    if (UnsupportedNative.Contains(gn))
                        throw new ScriptTreeException($"{path}: {gn} is serialized natively and its tree is not built here");
                    var gd = Resolve(gi, path);
                    if (IsEnum(gd)) { Note("enum-in-generic", path); return Kind.Primitive; }   // BUIButtonBase<T>.TransitionType
                    if (IsUnityObject(gd, path)) throw Unsure(path, $"a reference to the generic UnityEngine.Object class {gn}");
                    Note("skip-generic-instance:" + gn, path);
                    return Kind.None;                         // 2019.4 serializes no other generic instance
                }
                case TypeDefOrRefSignature _:
                {
                    var td = Resolve(t, path);
                    if (IsEnum(td))
                    {
                        if (Trace != null) { var u = PrimitiveType(t, path); if (u != ElementType.I4) Note("enum-" + u, path); }
                        return Kind.Primitive;
                    }
                    if (NativeTypes.Contains(td.FullName)) return Kind.Native;
                    if (UnsupportedNative.Contains(td.FullName))
                        throw new ScriptTreeException($"{path}: {td.FullName} is serialized natively and its tree is not built here");
                    if (IsUnityObject(td, path)) return Kind.PPtr;
                    if (IsDelegate(td)) { Note("skip-delegate", path); return Kind.None; }
                    if (td.IsInterface) { Note("skip-interface", path); return Kind.None; }
                    if (!td.IsSerializable) { Note("skip-not-serializable", path + ":" + td.FullName); return Kind.None; }
                    if (td.IsAbstract) { Note("skip-abstract", path); return Kind.None; }
                    if (td.GenericParameters.Count != 0) { Note("skip-open-generic", path); return Kind.None; }
                    if (IsSystemAssembly(td)) { Note("skip-system-type:" + td.FullName, path); return Kind.None; }
                    if (Trace != null && assemblyOf.TryGetValue(td, out var ta) && ta.StartsWith("UnityEngine", StringComparison.Ordinal))
                        Note("unity-class:" + td.FullName, path);
                    return Kind.Class;
                }
                default:
                    Note("skip-signature-" + t.GetType().Name, path);
                    return Kind.None;                         // pointers, multi-dimensional arrays, generic parameters left open
            }
        }

        static bool IsArrayLike(TypeSignature t) =>
            t is SzArrayTypeSignature || t is ArrayTypeSignature ||
            (t is GenericInstanceTypeSignature g && g.GenericType.FullName == "System.Collections.Generic.List`1");

        // ------------------------------------------------------------------ primitives

        static string PrimitiveName(ElementType e)
        {
            switch (e)
            {
                case ElementType.Boolean: return "UInt8";
                case ElementType.Char: return "UInt16";
                case ElementType.I1: return "SInt8";
                case ElementType.U1: return "UInt8";
                case ElementType.I2: return "SInt16";
                case ElementType.U2: return "UInt16";
                case ElementType.I4: return "int";
                case ElementType.U4: return "unsigned int";
                case ElementType.I8: return "SInt64";
                case ElementType.U8: return "UInt64";
                case ElementType.R4: return "float";
                case ElementType.R8: return "double";
            }
            return null;
        }

        static int PrimitiveSize(ElementType e)
        {
            switch (e)
            {
                case ElementType.Boolean: case ElementType.I1: case ElementType.U1: return 1;
                case ElementType.Char: case ElementType.I2: case ElementType.U2: return 2;
                case ElementType.I8: case ElementType.U8: case ElementType.R8: return 8;
                default: return 4;
            }
        }

        ElementType PrimitiveType(TypeSignature t, string path)
        {
            if (t is CorLibTypeSignature c) return c.ElementType;
            var td = Resolve(t, path);
            // enums: the underlying type's own layout (checked: byte enums are UInt8 + align in the Switch trees)
            foreach (var f in td.Fields)
                if (!f.IsStatic && f.Signature.FieldType is CorLibTypeSignature u) return u.ElementType;
            throw new ScriptTreeException($"{path}: enum {td.FullName} without an underlying type");
        }

        uint PrimitiveFlags(TypeSignature t, string path)
        {
            var e = PrimitiveType(t, path);
            if (e == ElementType.Char) throw Unsure(path, "a char field (no Switch tree shows its layout)");
            if (e == ElementType.Boolean) return Align | TreatAsBool;
            return PrimitiveSize(e) < 4 ? Align : 0;
        }

        TypeNode Primitive(string name, TypeSignature t, uint inherit, string path)
        {
            var e = PrimitiveType(t, path);
            return Leaf(PrimitiveName(e), name, PrimitiveSize(e), PrimitiveFlags(t, path) | inherit);
        }

        // ------------------------------------------------------------------ Unity's native types

        static readonly HashSet<string> NativeTypes = new HashSet<string>(StringComparer.Ordinal)
        {
            "UnityEngine.Vector2", "UnityEngine.Vector3", "UnityEngine.Vector4", "UnityEngine.Quaternion", "UnityEngine.Color",
            "UnityEngine.Color32", "UnityEngine.Rect", "UnityEngine.Matrix4x4", "UnityEngine.Bounds", "UnityEngine.LayerMask",
            "UnityEngine.Vector2Int", "UnityEngine.Vector3Int", "UnityEngine.RectOffset", "UnityEngine.AnimationCurve",
            "UnityEngine.PropertyName",
        };

        /// <summary>Serialized natively by 2019.4, layout not reproduced here (not used by the game's scripts' fields so far).</summary>
        static readonly HashSet<string> UnsupportedNative = new HashSet<string>(StringComparer.Ordinal)
        {
            "UnityEngine.Gradient", "UnityEngine.GUIStyle", "UnityEngine.RectInt", "UnityEngine.BoundsInt", "UnityEngine.Hash128",
            "UnityEngine.Rendering.SphericalHarmonicsL2", "UnityEngine.GUIContent", "UnityEngine.LazyLoadReference`1",
        };

        TypeNode Native(string name, TypeDefinition td, uint inh, string path)
        {
            TypeNode Floats(string type, uint flags, params string[] names)
            {
                var n = new TypeNode { Type = type, Name = name, Version = 1, MetaFlag = flags | inh };
                if (type == "ColorRGBA") flags |= HideInEditor;          // r, g, b, a are hidden; the color node is not
                foreach (var c in names) n.Children.Add(Leaf("float", c, 4, flags | inh));
                return n;
            }
            switch (td.FullName)
            {
                case "UnityEngine.Vector2": return Floats("Vector2f", FlowMapping, "x", "y");
                case "UnityEngine.Vector3": return Floats("Vector3f", FlowMapping, "x", "y", "z");
                case "UnityEngine.Vector4": return Floats("Vector4f", FlowMapping, "x", "y", "z", "w");
                case "UnityEngine.Quaternion": return Floats("Quaternionf", FlowMapping, "x", "y", "z", "w");
                case "UnityEngine.Color": return Floats("ColorRGBA", FlowMapping, "r", "g", "b", "a");
                case "UnityEngine.Rect": { var n = Floats("Rectf", 0, "x", "y", "width", "height"); n.Version = 2; return n; }
                case "UnityEngine.Matrix4x4":
                {
                    var names = new string[16];
                    for (int i = 0; i < 16; i++) names[i] = "e" + (i / 4) + (i % 4);
                    return Floats("Matrix4x4f", 0, names);
                }
                case "UnityEngine.Color32":
                {
                    var n = new TypeNode { Type = "ColorRGBA", Name = name, Version = 2, MetaFlag = inh };
                    n.Children.Add(Leaf("unsigned int", "rgba", 4, HideInEditor | inh));
                    return n;
                }
                case "UnityEngine.LayerMask":
                {
                    var n = new TypeNode { Type = "BitField", Name = name, Version = 2, MetaFlag = inh };
                    n.Children.Add(Leaf("unsigned int", "m_Bits", 4, BitwiseDiff | HideInEditor | inh));
                    return n;
                }
                case "UnityEngine.Bounds":
                {
                    var n = new TypeNode { Type = "AABB", Name = name, Version = 1, MetaFlag = inh };
                    n.Children.Add(Native("m_Center", Find("UnityEngine.Vector3", path), inh, path));
                    n.Children.Add(Native("m_Extent", Find("UnityEngine.Vector3", path), inh, path));
                    return n;
                }
                case "UnityEngine.Vector2Int":
                case "UnityEngine.Vector3Int":
                {
                    bool three = td.FullName.EndsWith("3Int", StringComparison.Ordinal);
                    var n = new TypeNode { Type = three ? "int3_storage" : "int2_storage", Name = name, Version = 1, MetaFlag = FlowMapping | inh };
                    n.Children.Add(Leaf("int", "x", 4, FlowMapping | inh));
                    n.Children.Add(Leaf("int", "y", 4, FlowMapping | inh));
                    if (three) n.Children.Add(Leaf("int", "z", 4, FlowMapping | inh));
                    return n;
                }
                case "UnityEngine.RectOffset":
                {
                    var n = new TypeNode { Type = "RectOffset", Name = name, Version = 1, MetaFlag = inh };
                    foreach (var c in new[] { "m_Left", "m_Right", "m_Top", "m_Bottom" }) n.Children.Add(Leaf("int", c, 4, inh));
                    return n;
                }
                case "UnityEngine.AnimationCurve":
                {
                    uint h = HideInEditor | inh;
                    var n = new TypeNode { Type = "AnimationCurve", Name = name, Version = 2, MetaFlag = inh };
                    var key = new TypeNode { Type = "Keyframe", Name = "data", Version = 3, MetaFlag = h };
                    foreach (var c in new[] { "time", "value", "inSlope", "outSlope" }) key.Children.Add(Leaf("float", c, 4, h));
                    key.Children.Add(Leaf("int", "weightedMode", 4, h));
                    key.Children.Add(Leaf("float", "inWeight", 4, h));
                    key.Children.Add(Leaf("float", "outWeight", 4, h));
                    var array = new TypeNode { Type = "Array", Name = "Array", ByteSize = -1, Version = 1, TypeFlags = 1, MetaFlag = Align | h };
                    array.Children.Add(Leaf("int", "size", 4, h));
                    array.Children.Add(key);
                    var curve = new TypeNode { Type = "vector", Name = "m_Curve", ByteSize = -1, Version = 1, MetaFlag = h };
                    curve.Children.Add(array);
                    n.Children.Add(curve);
                    n.Children.Add(Leaf("int", "m_PreInfinity", 4, h));
                    n.Children.Add(Leaf("int", "m_PostInfinity", 4, h));
                    n.Children.Add(Leaf("int", "m_RotationOrder", 4, h));
                    return n;
                }
                case "UnityEngine.PropertyName":
                {
                    // checked against ExposedReference<T>.exposedName in the Timeline trees: a "string" node holding the string "id"
                    var n = new TypeNode { Type = "string", Name = name, ByteSize = -1, Version = 1, MetaFlag = inh };
                    n.Children.Add(StringNode("id", Align | inh, Align | HideInEditor | inh, HideInEditor | inh));
                    return n;
                }
            }
            throw new ScriptTreeException($"{path}: native type {td.FullName} not handled");
        }

        // ------------------------------------------------------------------ node helpers

        static TypeNode Leaf(string type, string name, int size, uint meta) =>
            new TypeNode { Type = type, Name = name, ByteSize = size, Version = 1, MetaFlag = meta };

        static TypeNode StringNode(string name, uint meta, uint arrayMeta, uint elemMeta)
        {
            var array = new TypeNode { Type = "Array", Name = "Array", ByteSize = -1, Version = 1, TypeFlags = 1, MetaFlag = arrayMeta };
            array.Children.Add(Leaf("int", "size", 4, elemMeta));
            array.Children.Add(Leaf("char", "data", 1, elemMeta));
            var s = new TypeNode { Type = "string", Name = name, ByteSize = -1, Version = 1, MetaFlag = meta };
            s.Children.Add(array);
            return s;
        }

        static TypeNode PPtr(string name, string target, uint meta, uint childMeta)
        {
            var n = new TypeNode { Type = "PPtr<" + target + ">", Name = name, ByteSize = 12, Version = 1, MetaFlag = meta };
            n.Children.Add(Leaf("int", "m_FileID", 4, childMeta));
            n.Children.Add(Leaf("SInt64", "m_PathID", 8, childMeta));
            return n;
        }

        static string PPtrName(TypeDefinition td) => "$" + td.Name;

        /// <summary>Byte sizes of classes (sum of the children, -1 if one varies) and the any-child-aligns flag, bottom-up.</summary>
        static void Finish(TypeNode n)
        {
            if (n.Children.Count == 0) return;
            int size = 0;
            bool aligns = false;
            foreach (var c in n.Children)
            {
                Finish(c);
                if (c.ByteSize < 0 || size < 0) size = -1; else size += c.ByteSize;
                if ((c.MetaFlag & (Align | AnyChildAligns)) != 0) aligns = true;
            }
            if (n.Type != "Array" && n.Type != "vector" && n.Type != "string" && !n.IsArray) n.ByteSize = size;
            if (aligns) n.MetaFlag |= AnyChildAligns;
        }

        // ------------------------------------------------------------------ type resolution (own tables, no runtime resolver)

        static string Key(TypeDefinition t)
        {
            if (t.DeclaringType != null) return Key(t.DeclaringType) + "/" + t.Name;
            string ns = t.Namespace;
            return string.IsNullOrEmpty(ns) ? t.Name : ns + "." + t.Name;
        }

        static string Key(ITypeDefOrRef t, out string assembly)
        {
            assembly = null;
            if (t is TypeReference r)
            {
                if (r.Scope is TypeReference outer) return Key(outer, out assembly) + "/" + r.Name;
                if (r.Scope is AssemblyReference ar) assembly = ar.Name + ".dll";
                string ns = r.Namespace;
                return string.IsNullOrEmpty(ns) ? r.Name : ns + "." + r.Name;
            }
            if (t is TypeDefinition d) return Key(d);
            throw new ScriptTreeException($"{t.FullName}: not a type definition or reference");
        }

        TypeDefinition Find(string fullName, string path) =>
            anyAssembly.TryGetValue(fullName, out var td) ? td : throw new ScriptTreeException($"{path}: no type {fullName}");

        TypeDefinition Resolve(ITypeDefOrRef t, string path)
        {
            if (t is TypeDefinition d) return d;
            if (t is TypeSpecification ts) return Resolve(ts.Signature, path);
            string key = Key(t, out string asm);
            if (asm != null && byAssembly.TryGetValue(asm, out var types) && types.TryGetValue(key, out var td)) return td;
            if (anyAssembly.TryGetValue(key, out td)) return td;
            throw new ScriptTreeException($"{path}: type {key} ({asm ?? "?"}) is in none of the generated assemblies");
        }

        TypeDefinition Resolve(TypeSignature s, string path)
        {
            switch (s)
            {
                case GenericInstanceTypeSignature gi: return Resolve(gi.GenericType, path);
                case TypeDefOrRefSignature tr: return Resolve(tr.Type, path);
                case CorLibTypeSignature c: return Find(c.Type.FullName, path);
            }
            throw new ScriptTreeException($"{path}: cannot resolve {s.FullName}");
        }

        TypeDefinition BaseDefinition(TypeDefinition t, string path) => t.BaseType == null ? null : Resolve(t.BaseType, path);

        /// <summary>Replaces the declaring type's generic parameters (e.g. T of SingletonMonoBehaviour&lt;T&gt;) by its arguments.</summary>
        static TypeSignature Close(TypeSignature s, IList<TypeSignature> args)
        {
            switch (s)
            {
                case GenericParameterSignature gp when gp.ParameterType == GenericParameterType.Type:
                    return args != null && gp.Index < args.Count ? args[gp.Index] : s;
                case SzArrayTypeSignature sz:
                    return new SzArrayTypeSignature(Close(sz.BaseType, args));
                case GenericInstanceTypeSignature gi:
                {
                    var closed = new TypeSignature[gi.TypeArguments.Count];
                    for (int i = 0; i < closed.Length; i++) closed[i] = Close(gi.TypeArguments[i], args);
                    return new GenericInstanceTypeSignature(gi.GenericType, gi.IsValueType, closed);
                }
            }
            return s;
        }

        static bool IsNativeObjectBase(TypeDefinition t)
        {
            switch (t.FullName)
            {
                case "UnityEngine.Object": case "UnityEngine.Component": case "UnityEngine.Behaviour":
                case "UnityEngine.MonoBehaviour": case "UnityEngine.ScriptableObject":
                    return true;
            }
            return false;
        }

        bool IsUnityObject(TypeDefinition t, string path)
        {
            for (var c = t; c != null; c = BaseDefinition(c, path))
                if (c.FullName == "UnityEngine.Object") return true;
            return false;
        }

        static bool IsEnum(TypeDefinition t) => t.BaseType?.FullName == "System.Enum";

        static bool IsDelegate(TypeDefinition t) =>
            t.BaseType?.FullName == "System.MulticastDelegate" || t.BaseType?.FullName == "System.Delegate";

        bool IsSystemAssembly(TypeDefinition t)
        {
            string a = assemblyOf.TryGetValue(t, out var s) ? s : "";
            return a == "mscorlib.dll" || a.StartsWith("System", StringComparison.Ordinal) || a == "Mono.Security.dll";
        }
    }
}
