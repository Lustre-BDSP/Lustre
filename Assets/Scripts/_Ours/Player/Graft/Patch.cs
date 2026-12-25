// Lustre.Graft: Patch.cs - applies the edit layer to the generated game assembly.
// One copy for the player's first-run conversion (Lustre.Player) and the developers' edit layer tools
// (tools/editlayer): change it here, never in a second copy.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AsmResolver;
using AsmResolver.DotNet;
using AsmResolver.DotNet.Cloning;
using AsmResolver.DotNet.Code.Cil;
using AsmResolver.DotNet.Signatures;
using AsmResolver.PE.DotNet.Cil;
using AsmResolver.PE.DotNet.Metadata.Tables;

namespace Lustre.Graft;

// The edit layer: uDPR's and our deliberate changes to game methods, applied on top of the GENERATED game
// assembly (Cpp2IL's Assembly-CSharp from the user's dump) - one Assembly-CSharp.dll for CoreCLR (desktop) and HybridCLR (phones).
//
//   graft patch <generated dll> <patch dll> <descriptors.tsv> <out dll>
//       merge the patch assembly (our game-side code + patch_<Type> classes, compiled against `publicize`'s reference) into the
//       generated assembly and apply the descriptors. Every edit is anchored semantically - method entry, before each return, the
//       n-th call to a named method, the whole body, a member, a type - never by IL offset, so it survives generator changes.
//   graft patch publicize <generated dll> <out ref dll> [<aot dll>...]
//       the reference the patch assembly compiles against: the generated assembly with every type and member public (protected
//       virtuals stay protected), classes unsealed with a parameterless constructor (so patch_<Type> may derive from its target),
//       `in` modreqs and [DefaultMember] put back, the AOT assemblies' duplicate types moved aside. Named Assembly-CSharp.Generated:
//       the patch compiles AS Assembly-CSharp (InternalsVisibleTo of Lustre.Player / AkWwise apply to it as to the result).
//   graft patch augment <publicized ref> <declarations dll> <descriptors.tsv> <out ref dll>
//       the publicized reference plus the members the patch classes add (from the patch's first, declarations-only compile:
//       editlayer/classify decl), declared on their game types: the patch's second compile references it, so our code may use
//       added members on game types (item.isPcRow); graft binds those references to the patch members' clones
//   graft patch hybridcheck <dll> [<keys>]
//       P/Invokes, Reflection.Emit and value-type instances of AOT-side generics in (the listed methods of) an assembly
//   graft patch sig <dll> <key substring>
//       full signatures of matching methods (custom modifiers, parameter attributes)
//   graft patch keys <dll> <out.tsv>
//       every method key (graft's Keys.Of), field and type of an assembly: what descriptors and the inventory may name
//
// Descriptors (tab-separated, # comments): kind  target  anchor  hook
//   type        <target type>   -            <patch type>   members of the patch type move INTO the target type: hooks (so they
//                                                            reach its private members legally in any runtime) and added members
//   entry       <method key>    -            <hook>         call hook(self?, args...) first (a constructor: after its base call)
//   entry_skip  <method key>    -            <hook>         bool hook(self?, args..., [ref R result]): true -> return (result)
//   exit        <method key>    all          <hook>         before every return: R hook(self?, args..., R value) replaces the
//                                                            value (void hook(self?, args...) for a void method)
//   before_call <method key>    Name#n       <hook>         call hook(self?, args...) right before the n-th call to Name
//                                                            (0-based, Type::Name#n to pin the callee's type); the call's own
//                                                            arguments are already evaluated
//   before_call_skip <key>      Name#n       <hook>         bool hook(self?, args..., [out R]) where the statement making that
//                                                            call begins (stack empty, no call evaluated yet): true -> return
//   after_call  <method key>    Name#n       <hook>         call hook(self?, args...) right after it (its result stays on the stack)
//   wrap_call   <method key>    Name#n       <hook>         the n-th call to Name calls hook instead: same stack arguments
//                                                            (+ the caller's self when the hook has one more parameter; + self and
//                                                            all the caller's parameters when it has 1 + their count more), same result
//                                                            - the hook decides whether and how to call the original callee
//   condition   <method key>    Name#n       <hook>         an if's condition: bool hook(self?, args..., bool cond) gives the
//                                                            value its branch tests. The anchor is the then-part's first call;
//                                                            the branch is the conditional branch (brtrue / brfalse) one side of
//                                                            which alone reaches it, without passing another such branch
//                                                            (refused unless exactly one)
//   store_value <method key>    =F#k/N | set_P#k/N | =&x#k/N <hook>  the value the k-th of N stores of field F (a setter's value, an
//                                                            iterator's hoisted local x) writes: T hook(self?, args..., locals...,
//                                                            T value) returns ours. Placed right before the store, or where the
//                                                            value is made when the generated code reuses it (dup, the one stloc
//                                                            reaching the stored local)
//   value_skip  <method key>    Start=>after:End | Start=>Join=>%Use%%slot  <hook>  bool hook(self?, args..., locals..., out T).
//                                                            True supplies the expression's result local and jumps to its join;
//                                                            false keeps the generated expression, including its guards. End must
//                                                            store its result straight to a local; %Use names a call argument local.
//                                                            Empty stack, dominance, EH and skipped-live-local checks are mandatory.
//   wrap_op     <method key>    op:div#k/N | op:rem#k/N  <hook>  the k-th integer division / remainder calls static R hook(A, B)
//   check_divs  <method key>    all          -              no change: every integer div / rem of the generated body is guarded for a
//                                                            zero (and -1) divisor - the source's PcIntDiv.Div / Rem edit (the shipped
//                                                            AArch64 results) is already the generated code's behaviour; refused if not
//   insert_yield <key>@MoveNext Name#n | =F#k/N  <hook>  a yield our source inserts into an iterator, at the start of the
//                                                            anchored statement: bool hook(self?, locals..., int k, out object value)
//                                                            (true: yield value, resume back at the hook; false: the statement runs;
//                                                            see InsertYield)
//   drop_call   <method key>    Name#n       -              the call goes (a statement the source deleted): its stack arguments are
//                                                            popped, a result becomes default(T); applied after the method's other hooks
// wrap_call also takes `.ctor:T#k/N` (a newobj: the hook returns the object; a struct initialized in place, `call T::.ctor` on an
// address: the hook returns the value and stobj stores it) and get_P#k/N (a getter call, or the ldfld / ldsfld of the auto-property's
// <P>k__BackingField IL2CPP inlined it to: the hook takes the object). before_call / before_call_skip / after_call also take store
// anchors (=F#k/N, set_P#k/N): before a store statement = where its value's evaluation starts (a straight run, else refused).
// before_call / before_call_skip refuse an anchor that is a later operand of && / || / ?: / ?? in its statement (the hook would run
// only when the earlier operands let it: AnchorGuard), unless the anchor ends with `~in_condition` (our lines are inside that
// condition in the source on purpose).
//   replace     <method key>    -            <hook>         the whole body becomes `return hook(self?, args...)`
//   replace_ctor <.ctor key>    <body hook|-> <init hook>   an instance constructor (any parameters) becomes init(this); the generated
//                                                            body's base .ctor() call; body(this) - a clean-room constructor (ReplaceCtor)
//   init        <type>          .ctor|.cctor <hook>         hook(self) at the end of every constructor that does not chain to
//                                                            this(...) (.cctor: hook() at the end of the static constructor, made
//                                                            if missing) - field initializers
//   enum_value  <enum type>     <value>      <name>         a new enum member (an enum cannot be derived from)
//   redirect_call <key | *>     Type::Name   <hook>         every call to that callee (in one method, or in all game methods)
//                                                            calls the hook instead (same stack shape): the string hash
//   retype      <method key>    <old type>   <new type>     in that method, newobj / isinst / castclass / locals of the old type
//                                                            use the new one (PatchRetype.cs, Lustre's own; refused unless contained)
// A 5th column `locals` (before_call, before_call_skip, after_call, wrap_call, exit) hands the hook values of the ORIGINAL's
// locals it reads, read-only: `;`-separated call anchors (as above), one per local, in the hook's parameter order. A source local
// `var x = F(...)` (assigned nowhere else; also `new C(...)`, a property read `a.P` = get_P, a cast of one) is the generated local
// the call's result is stored to right after the call (`call F; [one conversion;] stloc V`); graft refuses unless V is stored exactly once, its address is only taken for reads, the store dominates the hook
// site, and V's type is the hook parameter's. The hook takes them after the method's parameters (before the result / value slot;
// a wrap hook: after the stack arguments and self).
// An entry hook on a constructor goes after its base/this .ctor call; one without (IL2CPP drops an empty Object::.ctor call) is
// refused unless the anchor is `start` - nothing marks where the field initializers end.
// <hook> is PatchType::Method (the method's name in the patch assembly; a hook in a `type` patch class is moved into the target).
// self = the target's `this` (a class: T; a struct: ref T) when the hook is static and the target is an instance method; an
// instance hook (a member of the target's patch class, moved into the target) gets it as its own `this`. Then the first k of the
// method's parameters, k = what the hook declares.
public static class Patch
{
    public static void Run(string[] args)
    {
        switch (args[1])
        {
            case "publicize": Publicize(args[2], args[3], args.Skip(4).ToArray()); return;
            case "keys": Keys_(args[2], args[3]); return;
            case "hybridcheck":
            {
                // graft patch hybridcheck <dll> [<new keys file>]: what HybridCLR (the interpreter on phones) cannot take - P/Invokes
                // (bridge-less native calls), System.Reflection.Emit - and the generic instances over value types of types / methods
                // defined OUTSIDE the assembly (each needs AOT metadata: LoadMetadataForAOTAssembly), counted in the listed methods
                var module = Modules.Load(args[2]);
                var only = args.Length > 3 ? File.ReadAllLines(args[3]).ToHashSet() : null;
                int pinvoke = 0, emit = 0;
                var aotGenerics = new SortedSet<string>();
                foreach (var t in module.GetAllTypes())
                    foreach (var m in t.Methods)
                    {
                        if (only != null && !only.Contains(Keys.Of(m))) continue;
                        if (m.IsPInvokeImpl) { pinvoke++; Console.WriteLine("pinvoke: " + Keys.Of(m)); }
                        if (m.CilMethodBody == null) continue;
                        foreach (var i in m.CilMethodBody.Instructions)
                        {
                            if (i.Operand is IMemberDescriptor md && md.FullName.Contains("System.Reflection.Emit")) { emit++; Console.WriteLine("emit: " + Keys.Of(m)); }
                            var sigText = i.Operand switch
                            {
                                MethodSpecification ms when ms.Method?.DeclaringType?.Scope?.GetAssembly()?.Name != module.Assembly!.Name
                                    && ms.Signature!.TypeArguments.Any(a => a.IsValueType) => ms.FullName,
                                MemberReference { Parent: TypeSpecification { Signature: GenericInstanceTypeSignature g } } mr
                                    when g.GenericType.Scope?.GetAssembly()?.Name != module.Assembly!.Name && g.TypeArguments.Any(a => a.IsValueType) => g.FullName,
                                _ => null,
                            };
                            if (sigText != null) aotGenerics.Add(sigText);
                        }
                    }
                Console.WriteLine($"{pinvoke} P/Invokes, {emit} Reflection.Emit uses, {aotGenerics.Count} distinct value-type generic instances of AOT-side generics (need AOT metadata / SuperSet)");
                return;
            }
            case "retarget": Environment.Exit(Retarget.Run(args[2], args[3], args[4])); return;
            case "augment": Environment.Exit(Augment(args[2], args[3], args[4], args[5]) == 0 ? 0 : 1); return;
            case "sig":
                // graft patch sig <dll> <key substring>: the full signatures (custom modifiers, attributes) of matching methods
                foreach (var t in Modules.Load(args[2]).GetAllTypes())
                    foreach (var m in t.Methods.Where(m => Keys.Of(m).Contains(args[3])))
                        Console.WriteLine(Keys.Of(m) + "  " + m.FullName + "  params: " + string.Join("; ", m.ParameterDefinitions.Select(p =>
                            p.Name + " " + p.Attributes + " [" + string.Join(",", p.CustomAttributes.Select(a => a.Constructor?.DeclaringType?.Name)) + "]")));
                return;
            default:
                var failures = Apply(args[1], args[2], args[3], args[4]);
                Environment.Exit(failures == 0 ? 0 : 1);
                return;
        }
    }

    // ---------------------------------------------------------------------------------------------------------------- publicize
    internal static void Publicize(string input, string output, string[] dropDuplicatesOf)
    {
        var module = Modules.Load(input);
        // types another (AOT) assembly also defines - the Wwise integration, which Lustre compiles as AkWwise: moved aside in the
        // reference (namespace Generated.*), so the patch binds to the AOT copy. The generated game's own references to its copies
        // still need retargeting to AkWwise in the merged result
        foreach (var other in dropDuplicatesOf)
        {
            var names = Modules.Load(other).TopLevelTypes.Select(t => t.FullName).ToHashSet();
            var drop = module.TopLevelTypes.Where(t => names.Contains(t.FullName) && !t.Name!.ToString().StartsWith("<")).ToList();
            foreach (var t in drop) t.Namespace = string.IsNullOrEmpty(t.Namespace) ? "Generated" : "Generated." + t.Namespace;
            Console.WriteLine($"moved aside {drop.Count} types {Path.GetFileName(other)} defines");
        }
        int types = 0, members = 0, inParams = 0, indexers = 0, backing = 0;
        var corlib = module.CorLibTypeFactory.CorLibScope;
        var inAttribute = new TypeReference(module, corlib, "System.Runtime.InteropServices", "InAttribute");
        MemberReference fixedBufferCtor = null; int fixedBuffers = 0;
        var defaultMember = new MemberReference(new TypeReference(module, corlib, "System.Reflection", "DefaultMemberAttribute"), ".ctor",
            MethodSignature.CreateInstance(module.CorLibTypeFactory.Void, new TypeSignature[] { module.CorLibTypeFactory.String }));
        foreach (var type in module.GetAllTypes())
        {
            // C# reads an `in` parameter of a virtual method / delegate only with modreq(InAttribute), which IL2CPP metadata does
            // not keep (the generated Invoke has [In] + IsReadOnly only): CS0570 "not supported by the language" - added back here.
            // The merge matches signatures without modifiers, so the patch's references still bind to the generated methods.
            foreach (var m in type.Methods.Where(m => m.IsVirtual || m.IsAbstract || type.IsDelegate))
                foreach (var pd in m.ParameterDefinitions.Where(pd => pd.CustomAttributes.Any(a => a.Constructor?.DeclaringType?.Name == "IsReadOnlyAttribute")))
                {
                    int i = pd.Sequence - 1;
                    if (i < 0 || i >= m.Signature!.ParameterTypes.Count || m.Signature.ParameterTypes[i] is not ByReferenceTypeSignature byRef) continue;
                    m.Signature.ParameterTypes[i] = new CustomModifierTypeSignature(inAttribute, true, byRef);
                    inParams++;
                }
            // an indexer reads as one in C# only with [DefaultMember("Item")], which the generated types lack
            if (type.Methods.Any(m => m.Name == "get_Item" || m.Name == "set_Item")
                && !type.CustomAttributes.Any(a => a.Constructor?.DeclaringType?.Name == "DefaultMemberAttribute"))
            {
                type.CustomAttributes.Add(new CustomAttribute(defaultMember, new CustomAttributeSignature(new CustomAttributeArgument(module.CorLibTypeFactory.String, "Item"))));
                indexers++;
            }
            // a fixed buffer (`fixed bool isCaptured[4]`) reads as one in C# only with [FixedBuffer(typeof(elem), n)] on the field,
            // which the generated DLLs lack (BTL_SERVER indexes RAIDBOSS_CAPTURE_RESULT.isCaptured -> CS0021): added back
            // for a field whose type is its nested <name>e__FixedBuffer struct (one FixedElementField; n = layout size / element size)
            foreach (var f in type.Fields)
            {
                if (type.NestedTypes.FirstOrDefault(n => n.Name == "<" + f.Name + ">e__FixedBuffer") is not { } fb || f.Signature?.FieldType.Name != fb.Name) continue;
                if (f.CustomAttributes.Any(a => a.Constructor?.DeclaringType?.Name == "FixedBufferAttribute")) continue;
                var elemField = fb.Fields.FirstOrDefault(x => !x.IsStatic && x.Name == "FixedElementField");
                if (elemField == null || fb.ClassLayout == null) continue;
                var elem = elemField.Signature!.FieldType;
                int es = elem.ElementType switch
                {
                    ElementType.Boolean or ElementType.I1 or ElementType.U1 => 1, ElementType.I2 or ElementType.U2 or ElementType.Char => 2,
                    ElementType.I4 or ElementType.U4 or ElementType.R4 => 4, ElementType.I8 or ElementType.U8 or ElementType.R8 => 8, _ => 0,
                };
                if (es == 0 || fb.ClassLayout.ClassSize < es) continue;
                fixedBufferCtor ??= new MemberReference(new TypeReference(module, corlib, "System.Runtime.CompilerServices", "FixedBufferAttribute"), ".ctor",
                    MethodSignature.CreateInstance(module.CorLibTypeFactory.Void, new TypeSignature[] { new TypeReference(module, corlib, "System", "Type").ToTypeSignature(false), module.CorLibTypeFactory.Int32 }));
                f.CustomAttributes.Add(new CustomAttribute(fixedBufferCtor, new CustomAttributeSignature(
                    new CustomAttributeArgument(new TypeReference(module, corlib, "System", "Type").ToTypeSignature(false), elem),
                    new CustomAttributeArgument(module.CorLibTypeFactory.Int32, (int)(fb.ClassLayout.ClassSize / es)))));
                fixedBuffers++;
            }
            var vis = type.Attributes & TypeAttributes.VisibilityMask;
            var want = type.DeclaringType == null ? TypeAttributes.Public : TypeAttributes.NestedPublic;
            if (vis != want) { type.Attributes = (type.Attributes & ~TypeAttributes.VisibilityMask) | want; types++; }
            // a class (not a static one: abstract + sealed) is unsealed so patch_<Type> may derive from it; one without a
            // parameterless constructor gets one IN THE REFERENCE (patch_<Type>'s implicit constructor calls it; graft drops that)
            bool isClass = !type.IsValueType && !type.IsEnum && !type.IsDelegate && !type.IsInterface && !(type.IsAbstract && type.IsSealed) && type.BaseType != null;
            if (type.IsSealed && isClass)
                type.Attributes &= ~TypeAttributes.Sealed;
            if (isClass && !type.Methods.Any(m => m.IsConstructor && !m.IsStatic && m.Parameters.Count == 0))
            {
                var ctor = new MethodDefinition(".ctor", MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.SpecialName | MethodAttributes.RuntimeSpecialName,
                    MethodSignature.CreateInstance(module.CorLibTypeFactory.Void));
                ctor.CilMethodBody = new CilMethodBody();
                ctor.CilMethodBody.Instructions.Add(CilOpCodes.Ldnull);
                ctor.CilMethodBody.Instructions.Add(CilOpCodes.Throw);
                type.Methods.Add(ctor);
            }
            foreach (var f in type.Fields)
            {
                // a field-like event's backing field (same name as the event) stays as it is: both public makes every use of the
                // event ambiguous (CS0229: FieldManager.OnZoneChangeEvent -= ... in NetUseManager<T>.OnDestroy)
                // (2026-12-05) ... renamed E__backing in the reference instead (public, speakable): a clean-room body that raises the
                // event from a patch class (FureaiPokeController.PlayerNear - CS0079 on the event) reads E__backing; graft's
                // merge maps E__backing back to the field E. Likewise a get-only auto-property's <P>k__BackingField reads P__backing
                // (DigBoard() assigns BuildupMap - CS0200 on the property): the merge maps it to <P>k__BackingField
                if (type.Events.Any(e => e.Name == f.Name) && !type.Fields.Any(x => x.Name == f.Name + "__backing")) { f.Name = f.Name + "__backing"; backing++; }
                else if (type.Events.Any(e => e.Name == f.Name)) continue;
                if (System.Text.RegularExpressions.Regex.Match(f.Name!, @"^<(\w+)>k__BackingField$") is { Success: true } bfm
                    && type.Properties.Any(pp => pp.Name == bfm.Groups[1].Value && pp.SetMethod == null)
                    && !type.Fields.Any(x => x.Name == bfm.Groups[1].Value + "__backing")) { f.Name = bfm.Groups[1].Value + "__backing"; backing++; }
                if ((f.Attributes & FieldAttributes.FieldAccessMask) != FieldAttributes.Public)
                { f.Attributes = (f.Attributes & ~FieldAttributes.FieldAccessMask) | FieldAttributes.Public; members++; }
                if (!f.IsLiteral) f.Attributes &= ~FieldAttributes.InitOnly;
            }
            foreach (var m in type.Methods)
                if ((m.Attributes & MethodAttributes.MemberAccessMask) != MethodAttributes.Public)
                {
                    // an explicit interface implementation keeps its access (its dotted name is no C# member); so does an
                    // overridable protected method - a patch class overriding it must say `protected override`
                    if (m.IsVirtual && m.IsPrivate && m.Name!.ToString().Contains('.')) continue;
                    if (m.IsVirtual && !m.IsFinal && (m.IsFamily || m.IsFamilyOrAssembly)) continue;
                    m.Attributes = (m.Attributes & ~MethodAttributes.MemberAccessMask) | MethodAttributes.Public;
                    members++;
                }
        }
        // the reference is its own assembly (Assembly-CSharp.Generated): the patch assembly compiles AS Assembly-CSharp, so the
        // AOT assemblies' InternalsVisibleTo("Assembly-CSharp") (Lustre.Player, AkWwise) apply to it as to the merged result
        module.Assembly!.Name = RefName(module.Assembly.Name!);
        module.Name = module.Assembly.Name + ".dll";
        module.Write(output);
        Console.WriteLine($"publicized {types} types, {members} members, {inParams} `in` parameters, {indexers} indexers, {fixedBuffers} fixed buffers, {backing} backing fields (X__backing) -> {output}");
    }

    public const string RefSuffix = ".Generated";
    // the publicized reference's name: only Assembly-CSharp is renamed (the patch compiles as Assembly-CSharp); AssetAssistant, nn keep theirs
    public static string RefName(string assembly) => assembly == "Assembly-CSharp" ? assembly + RefSuffix : assembly;

    internal static void Keys_(string input, string output)
    {
        using var w = new StreamWriter(output);
        foreach (var t in Modules.Load(input).GetAllTypes())
        {
            w.WriteLine(TypeKey(t) + "\ttype");
            foreach (var f in t.Fields) w.WriteLine(TypeKey(t) + "::" + f.Name + "\tfield");
            foreach (var m in t.Methods) w.WriteLine(Keys.Of(m) + "\t" + (m.CilMethodBody != null ? "body" : "nobody"));
        }
    }

    // Namespace.Outer.Inner as Keys.Of writes a method's type
    static string TypeKey(TypeDefinition type)
    {
        var names = new List<string>();
        var outer = type;
        for (var t = type; t != null; t = t.DeclaringType) { names.Insert(0, t.Name!); outer = t; }
        return (string.IsNullOrEmpty(outer.Namespace) ? "" : outer.Namespace + ".") + string.Join(".", names);
    }

    // -------------------------------------------------------------------------------------------------------------------- apply
    sealed record Descriptor(int Line, string Kind, string Target, string Anchor, string Hook, string Locals = "");

    static List<Descriptor> ReadDescriptors(string path) => File.ReadAllLines(path).Select((l, i) => (l, i))
        .Where(p => p.l.Trim().Length > 0 && !p.l.TrimStart().StartsWith('#'))
        .Select(p => { var c = p.l.Split('\t'); return new Descriptor(p.i + 1, c[0].Trim(), c[1].Trim(), c.Length > 2 ? c[2].Trim() : "-", c.Length > 3 ? c[3].Trim() : "", c.Length > 4 ? c[4].Trim() : ""); })
        .ToList();

    // graft patch augment <publicized ref> <declarations dll> <descriptors> <out ref>: the reference the patch assembly's SECOND compile
    // uses - the publicized generated assembly plus every member the patch classes add, declared on its game type (signatures only:
    // the declarations dll is the first compile with -refonly, whose bodies are not even bound). So _Ours code can say
    // `item.isPcRow` on a game type though the generated assembly has no such member: graft binds it to patch_<Type>'s clone.
    // Types of the patch assembly itself stay references to assembly Assembly-CSharp - the compilation that reads this reference.
    // kindsFrom: folders that hold the assemblies the target references, for field_type's value type / class (Modules.KindsFrom)
    internal static int Augment(string refPath, string declPath, string descriptorsPath, string output, params string[] kindsFrom)
    {
        var target = Modules.Load(refPath);
        Modules.KindsFrom(target, kindsFrom);
        var decl = Modules.Load(declPath);
        var descriptors = ReadDescriptors(descriptorsPath).Where(d => d.Kind is "type" or "enum_value").ToList();
        int failures = 0;
        void Fail(Descriptor d, string message) { failures++; Console.Error.WriteLine($"descriptor line {d.Line} ({d.Kind} {d.Target}): {message}"); }
        var targetTypes = target.GetAllTypes().ToDictionary(TypeKey, t => t);
        var (_, result, map) = Merge(target, decl, descriptors, target.Assembly!.Name!, targetTypes, Fail, ref failures, ownTypes: false, augmenting: true);
        // field_type: the reference the hooks compile against declares the field with OUR type (the patch decides containment)
        foreach (var d in ReadDescriptors(descriptorsPath).Where(d => d.Kind == "field_type"))
        {
            var (_, ff) = PatchFieldType.Find(targetTypes, d.Target);
            if (ff == null) continue;
            try { ff.Signature = new FieldSignature(PatchFieldType.Parse(target, d.Hook)); Console.WriteLine($"field_type {d.Target}: {d.Hook}"); }
            catch (Exception e) { Fail(d, e.Message); }
        }
        // declared public like the rest of the reference (an added `internal` / private member is used from _Ours / other instances)
        foreach (var m in result.ClonedMembers)
            switch (m)
            {
                case MethodDefinition md when !(md.IsVirtual && !md.IsFinal && (md.IsFamily || md.IsFamilyOrAssembly)):
                    md.Attributes = (md.Attributes & ~MethodAttributes.MemberAccessMask) | MethodAttributes.Public; break;
                case FieldDefinition fd: fd.Attributes = (fd.Attributes & ~FieldAttributes.FieldAccessMask) | FieldAttributes.Public; break;
                case TypeDefinition td when td.DeclaringType != null: td.Attributes = (td.Attributes & ~TypeAttributes.VisibilityMask) | TypeAttributes.NestedPublic; break;
            }
        target.Write(output);
        Console.WriteLine($"augmented reference: {result.ClonedMembers.Count} members declared on {map.Count} game types -> {output}");
        return failures;
    }

    internal static int Apply(string generatedPath, string patchPath, string descriptorsPath, string output, params string[] kindsFrom)
    {
        var target = Modules.Load(generatedPath);
        Modules.KindsFrom(target, kindsFrom);
        var patch = Modules.Load(patchPath);
        // the patch's references to the game: the publicized reference's name (Assembly-CSharp.Generated); its references to its own
        // assembly (it compiles as Assembly-CSharp) are definitions the cloner maps itself
        var selfName = RefName(target.Assembly!.Name!);
        var descriptors = ReadDescriptors(descriptorsPath);
        int failures = 0;
        void Fail(Descriptor d, string message) { failures++; Console.Error.WriteLine($"descriptor line {d.Line} ({d.Kind} {d.Target}): {message}"); }

        var targetTypes = target.GetAllTypes().ToDictionary(TypeKey, t => t);
        var gameTypes = target.GetAllTypes().ToList();   // before the merge: the generated game's own types
        // a generated body keeps its own max stack (a few do not balance - a generator defect the JIT judges, not this step's
        // business; recomputing it on write would throw): hooked bodies get theirs computed in MaxStack
        // ... but never BELOW what its instructions need: a stored value too small is invalid IL (bd245: gap-inline's lifted callers kept
        // the copy's old max stack - XMenuTop.Close 2 for 4, SettingWindow.Close, EvCmd_EFF_SCALE); where the computation succeeds and
        // is higher, it is raised (raising it never changes behaviour). Counted in <out>.maxstack.
        int raised = 0;
        using (var msLog = new StreamWriter(output + ".maxstack"))
            foreach (var t in gameTypes) foreach (var m in t.Methods)
            {
                if (m.CilMethodBody is not { } gb) continue;
                gb.ComputeMaxStackOnBuild = false;
                int need; try { need = gb.ComputeMaxStack(); } catch { continue; }
                if (need > gb.MaxStack) { msLog.WriteLine($"{Keys.Of(m)}\t{gb.MaxStack}\t{need}"); gb.MaxStack = (ushort)need; raised++; }
            }
        if (raised > 0) Console.WriteLine($"max stack raised to the computed value in {raised} generated bodies -> {output}.maxstack");
        var methodsByKey = new Dictionary<string, MethodDefinition>();
        foreach (var t in target.GetAllTypes())
            foreach (var m in t.Methods)
                methodsByKey.TryAdd(Keys.Of(m), m);
        var patchTypes = patch.GetAllTypes().ToDictionary(TypeKey, t => t);
        // <kickoff key>@MoveNext: the state machine the kickoff method creates (newobj of a nested type with MoveNext)
        using (var resolved = new StreamWriter(output + ".resolved"))
            foreach (var target_ in descriptors.Select(d => d.Target).Where(t => t.EndsWith("@MoveNext")).Distinct())
            {
                if (!methodsByKey.TryGetValue(target_[..^9], out var kick) || kick.CilMethodBody == null) continue;
                var sm = kick.CilMethodBody.Instructions.Where(i => i.OpCode.Code == CilCode.Newobj && i.Operand is IMethodDescriptor c && c.DeclaringType is TypeDefinition td
                    && td.DeclaringType == kick.DeclaringType && td.Methods.Any(x => x.Name == "MoveNext")).Select(i => (TypeDefinition)((IMethodDescriptor)i.Operand!).DeclaringType!).Distinct().ToList();
                if (sm.Count != 1) { Console.Error.WriteLine($"{target_}: {sm.Count} state machines created by the kickoff method"); continue; }
                var moveNext = sm[0].Methods.First(x => x.Name == "MoveNext");
                methodsByKey[target_] = moveNext;
                Iterators[moveNext] = (kick, sm[0].Fields.FirstOrDefault(f => f.Name == "<>4__this"));
                resolved.WriteLine(target_ + "\t" + Keys.Of(moveNext));
            }
        // <parent key>@lambda#k/total:params: the k-th distinct <Parent>b__ method the parent's body loads with ldftn along its flow
        using (var resolvedL = new StreamWriter(output + ".resolved", append: true))
            foreach (var target_ in descriptors.Select(d => d.Target).Where(t => t.Contains("@lambda#")).Distinct())
            {
                var at_ = target_.IndexOf("@lambda#", StringComparison.Ordinal);
                if (!methodsByKey.TryGetValue(target_[..at_], out var parent) || parent.CilMethodBody == null) continue;
                var spec = target_[(at_ + 8)..];
                int k = int.Parse(spec[..spec.IndexOf('/')]), total = int.Parse(spec[(spec.IndexOf('/') + 1)..spec.IndexOf(':')]), pc = int.Parse(spec[(spec.IndexOf(':') + 1)..]);
                var lambdas = Linear(parent.CilMethodBody).Where(i => i.OpCode.Code == CilCode.Ldftn && i.Operand is MethodDefinition md && md.Name!.ToString().StartsWith("<" + parent.Name + ">b__"))
                    .Select(i => (MethodDefinition)i.Operand!).Distinct().ToList();
                if (lambdas.Count != total) { Console.Error.WriteLine($"{target_}: the generated parent creates {lambdas.Count} lambdas, the source {total}"); continue; }
                var lm = lambdas[k];
                if (lm.Parameters.Count != pc) { Console.Error.WriteLine($"{target_}: {lm.Name} takes {lm.Parameters.Count} parameters, the source lambda {pc}"); continue; }
                methodsByKey[target_] = lm;
                // self: an instance lambda of the parent's own type is `this`; a display class's lambda reaches it through <>4__this
                var dt = lm.DeclaringType!;
                // (a nested scope's display class reaches it through its CS$<>8__localsN chain to the outer display class)
                Lambdas[lm] = (parent, lm.IsStatic ? null : dt == parent.DeclaringType ? null : ClosurePath(dt, "<>4__this"), !lm.IsStatic && dt == parent.DeclaringType);
                resolvedL.WriteLine(target_ + "\t" + Keys.Of(lm));
            }
        // a lambda named by its own key (one created inside another lambda or an iterator, which the parent's @lambda pairing does not
        // reach): a display class's <...>b__ method gets the same self (<>4__this, through the CS$<>8__localsN chain) and captured-variable
        // (&name) access as a paired one
        foreach (var target_ in descriptors.Select(d => d.Target).Where(t => !t.Contains('@')).Distinct())
        {
            if (!methodsByKey.TryGetValue(target_, out var lm) || lm.IsStatic || Lambdas.ContainsKey(lm)) continue;
            var dt = lm.DeclaringType!;
            if (dt.DeclaringType == null || !dt.Name!.ToString().StartsWith("<>c__DisplayClass") || !lm.Name!.ToString().Contains(">b__")) continue;
            Lambdas[lm] = (null, ClosurePath(dt, "<>4__this"), false);
        }

        // the patch's own types (_Ours) live in Assembly-CSharp; another generated assembly only gets its patch classes' members
        var ownTypes = target.Assembly!.Name == "Assembly-CSharp";
        var (hookByName, result, typeMap) = Merge(target, patch, descriptors, selfName, targetTypes, Fail, ref failures, ownTypes: ownTypes);

        // 3. the hooks. A descriptor whose target this assembly does not have belongs to another generated assembly (graft patch
        // runs once per assembly with the same descriptors; <out>.applied lists what this run applied). The hooks of one method are
        // applied together on a copy of its body: all of them, or none (a partly applied edit is worse than none).
        var applied = new Dictionary<string, int>();
        var replacedIterators = new List<(Descriptor d, MethodDefinition method, TypeDefinition sm)>();
        using var appliedOut = new StreamWriter(output + ".applied");
        using var initLog = new StreamWriter(output + ".inits");   // per init hook: redundant (the generated constructor has it) / applied
        int elsewhere = 0;
        foreach (var d in descriptors.Where(d => d.Kind is "init"))
        {
            if (!targetTypes.TryGetValue(d.Target, out var tt)) { elsewhere++; continue; }
            try
            {
                if (!hookByName.TryGetValue(d.Hook, out var hook)) throw new InvalidOperationException("no such hook in the patch assembly: " + d.Hook);
                // an initializer the generated constructors already carry (uDPR's decompile dropped it, the port restored it): the
                // init hook would only run it again at the END of the constructor, over what the body did - left out, reported
                if (InitRedundant(tt, d.Anchor == ".cctor", hook) is { } why)
                {
                    initLog.WriteLine($"{d.Target}\t{d.Hook}\tredundant\t{why}");
                    applied["init (already generated)"] = applied.GetValueOrDefault("init (already generated)") + 1; appliedOut.WriteLine(d.Line);
                    continue;
                }
                initLog.WriteLine($"{d.Target}\t{d.Hook}\tapplied\t{InitWhy}");
                Init(target, tt, d.Anchor == ".cctor", hook);
                applied["init"] = applied.GetValueOrDefault("init") + 1; appliedOut.WriteLine(d.Line);
            }
            catch (Exception e) { Fail(d, e.Message); }
        }
        // field_type (PatchFieldType): decided before the hooks - a refused one leaves out every hook whose body uses the field
        var ftRefused = new Dictionary<string, string>();   // hook name -> the field
        var ftApply = new List<(Descriptor d, FieldDefinition f, TypeSignature to, List<(CilInstruction, CilLocalVariable)> inits)>();
        var hookSet = new HashSet<MethodDefinition>(hookByName.Values);
        var clonedSet = new HashSet<IMemberDescriptor>(result.ClonedMembers);
        foreach (var d in descriptors.Where(d => d.Kind == "field_type"))
        {
            var (ft, ff) = PatchFieldType.Find(targetTypes, d.Target);
            if (ft == null) { elsewhere++; continue; }
            try
            {
                if (ff == null) throw new InvalidOperationException("no such field");
                var to = PatchFieldType.Parse(target, d.Hook);
                var replaced = descriptors.Where(x => x.Kind == "replace" && hookByName.ContainsKey(x.Hook)).Select(x => x.Target).ToHashSet();
                var inits = new List<(CilInstruction, CilLocalVariable)>(); var blocking = new List<string>();
                foreach (var gt in gameTypes)
                    foreach (var gm in gt.Methods)
                    {
                        if (clonedSet.Contains(gm) || hookSet.Contains(gm) || !PatchFieldType.Uses(gm, ff)) continue;
                        if (replaced.Contains(Keys.Of(gm))) continue;
                        if (PatchFieldType.InitOnly(gm, ff) is { } io) { inits.AddRange(io); continue; }
                        blocking.Add(Keys.Of(gm));
                    }
                if (blocking.Count > 0) throw new InvalidOperationException("not contained: generated methods use the field and are not replaced whole: " + string.Join(", ", blocking));
                ftApply.Add((d, ff, to, inits));
            }
            catch (Exception e)
            {
                Fail(d, e.Message);
                if (ff != null) foreach (var (hn, hm) in hookByName) if (PatchFieldType.Uses(hm, ff)) ftRefused[hn] = d.Target;
            }
        }
        foreach (var group in descriptors.Where(d => d.Kind is not ("type" or "enum_value" or "init" or "redirect_call" or "field_type" or "remove_member" or "layout" or "retype")).GroupBy(d => d.Target))
        {
            if (!methodsByKey.TryGetValue(group.Key, out var method)) { elsewhere += group.Count(); continue; }
            if (group.FirstOrDefault(d => ftRefused.ContainsKey(d.Hook)) is { } fr)
            {
                foreach (var d in group) Fail(d, $"hook {fr.Hook} uses {ftRefused[fr.Hook]}, whose field_type was refused (all {group.Count()} hooks of the method left out)");
                continue;
            }
            var original = method.CilMethodBody;
            var attributes = (method.Attributes, method.ImplAttributes, method.ImplementationMap);
            var stubBodies = new List<(MethodDefinition Stub, CilMethodBody Body)>();   // wrap_method stubs' own bodies, for the rollback
            try
            {
                if (group.Any(d => d.Kind is not ("replace" or "replace_ctor" or "wrap_method")))
                {
                    if (original == null) throw new InvalidOperationException("the generated method has no body");
                    method.CilMethodBody = CopyBody(original, method);
                }
                // exits first (an entry_skip's own early `ret` must not get the exit hook: in the source that return skips the
                // method's end), the call sites, then entries
                // (wrap_method last: the method's other hooks go into the generated body before it moves into the stub - a moved copy's
                // edits)
                var order = new[] { "check_divs", "exit", "condition", "value_skip", "store_value", "wrap_op", "wrap_call", "before_call", "before_call_skip", "after_call", "entry", "entry_skip", "insert_yield", "drop_call", "replace", "replace_ctor", "wrap_method" };
                foreach (var d in group.OrderBy(d => Array.IndexOf(order, d.Kind)))
                {
                    if (d.Kind == "check_divs") { CheckDivs(method); continue; }
                    if (d.Kind == "drop_call") { DropCall(method, d.Anchor); continue; }
                    if (!hookByName.TryGetValue(d.Hook, out var hook)) throw new InvalidOperationException("no such hook in the patch assembly: " + d.Hook);
                    switch (d.Kind)
                    {
                        case "entry" or "entry_skip" or "replace" when d.Locals.Length > 0 && !(d.Kind == "replace" && Lambdas.ContainsKey(method)
                            && d.Locals.Split(';').All(x => x.StartsWith('&') || x.StartsWith('^') || x.StartsWith('$'))): throw new InvalidOperationException(d.Kind + " cannot read the original's locals");
                        case "entry": Entry(method, hook, skip: false, d.Anchor); break;
                        case "entry_skip": Entry(method, hook, skip: true, d.Anchor); break;
                        case "exit": Exit(method, hook, d.Locals); break;
                        case "before_call": AtCall(method, d.Anchor, hook, "before", d.Locals); break;
                        case "before_call_skip": AtCall(method, d.Anchor, hook, "before_skip", d.Locals); break;
                        case "after_call": AtCall(method, d.Anchor, hook, "after", d.Locals); break;
                        case "wrap_call": AtCall(method, d.Anchor, hook, "wrap", d.Locals); break;
                        case "condition": Condition(method, d.Anchor, hook, d.Locals); break;
                        case "value_skip": ValueSkip(method, d.Anchor, hook, d.Locals); break;
                        case "insert_yield": InsertYield(method, d.Anchor, hook, d.Locals); break;
                        case "store_value": StoreValue(method, d.Anchor, hook, d.Locals); break;
                        case "wrap_op": WrapOp(method, d.Anchor, hook); break;
                        case "replace": Replace(method, hook, d.Locals); break;
                        case "replace_ctor": ReplaceCtor(method, original, hook, d.Anchor == "-" ? null : hookByName.TryGetValue(d.Anchor, out var ctorBody) ? ctorBody : throw new InvalidOperationException("no such hook in the patch assembly: " + d.Anchor)); break;
                        case "wrap_method":
                            var wrapStub = hookByName.TryGetValue(d.Anchor, out var stub) ? stub : throw new InvalidOperationException("no such stub in the patch assembly: " + d.Anchor);
                            stubBodies.Add((wrapStub, wrapStub.CilMethodBody));
                            WrapMethod(method, group.Count() > 1 ? method.CilMethodBody : original, wrapStub, hook);
                            break;
                        default: throw new InvalidOperationException("unknown kind " + d.Kind);
                    }
                }
                MaxStack(method.CilMethodBody!, original);
                foreach (var d in group) { applied[d.Kind] = applied.GetValueOrDefault(d.Kind) + 1; appliedOut.WriteLine(d.Line); }
                // a replaced iterator: its generated state machine (the original body's newobj <Name>d__N) is no longer what the
                // method returns - callers' casts to it are retyped after this loop (iterator casts)
                if (original != null && group.FirstOrDefault(d => d.Kind == "replace") is { } rd)
                    foreach (var i in original.Instructions)
                        if (i.OpCode.Code == CilCode.Newobj && i.Operand is IMethodDescriptor nc && nc.DeclaringType is TypeDefinition smd
                            && smd.Name is { } smn && ((string)smn).StartsWith("<" + method.Name + ">d__")
                            && smd.DeclaringType == method.DeclaringType)
                            replacedIterators.Add((rd, method, smd));
            }
            catch (Exception e)
            {
                // the original stays: a fresh copy of it (a body object belongs to one method once assigned)
                if (original != null)
                {
                    var back = CopyBody(original, method);
                    back.ComputeMaxStackOnBuild = false; back.MaxStack = original.MaxStack;
                    method.CilMethodBody = back;
                }
                else method.CilMethodBody = null;
                foreach (var (stubMethod, stubBody) in Enumerable.Reverse(stubBodies))
                    if (!ReferenceEquals(stubMethod.CilMethodBody, stubBody)) stubMethod.CilMethodBody = stubBody;   // (a body is assigned once: one
                                                                                                                     // never replaced stays)
                (method.Attributes, method.ImplAttributes, method.ImplementationMap) = attributes;
                foreach (var d in group) Fail(d, e.Message + (group.Count() > 1 ? $" (all {group.Count()} hooks of the method left out)" : ""));
            }
        }
        // iterator casts: the generator writes a call of an iterator method followed by a castclass to
        // its compiler-generated state machine (`(<OpOpen>d__200)OpOpen(id)` before Sequencer.Start). A replaced iterator returns
        // the clean assembly's own state machine, so that cast throws InvalidCastException. Retyped to the method's declared return
        // type (IEnumerator / IEnumerable) where the caller touches none of the state machine's fields or methods; refused
        // otherwise (CoreCLR does not verify IL: the old members would read the clean object at the old offsets). A local typed as
        // the state machine is kept: it only holds the reference (all 40 generated callers store the cast result in one).
        foreach (var (d, im, sm) in replacedIterators)
        {
            var rt = im.Signature!.ReturnType.ToTypeDefOrRef();
            foreach (var gm in gameTypes.SelectMany(t => t.Methods))
            {
                if (gm.CilMethodBody is not { } gb || gm.DeclaringType == sm) continue;
                var casts = gb.Instructions.Where(i => i.OpCode.Code is CilCode.Castclass or CilCode.Isinst && i.Operand is ITypeDefOrRef ct && ct.FullName == sm.FullName).ToList();
                if (casts.Count == 0) continue;
                if (gb.Instructions.Any(i => i.Operand is IMemberDescriptor f and (IFieldDescriptor or IMethodDescriptor)
                        && f.DeclaringType?.FullName == sm.FullName))
                { Fail(d, $"iterator cast: {Keys.Of(gm)} uses fields or methods of {sm.FullName} after casting to it"); continue; }
                foreach (var ci in casts) ci.Operand = rt;
                applied["iterator_cast"] = applied.GetValueOrDefault("iterator_cast") + casts.Count;
                Console.WriteLine($"iterator_cast {Keys.Of(gm)}: {casts.Count} x {sm.Name} -> {rt.FullName}");
            }
        }
        // layout <type> <field=offset;...[;size=N]>: the type's declaration gets an explicit layout with these
        // field offsets - a struct the generator laid out otherwise than the shipped game (Nintendo.MessageStudio.Lib.LMSFlowNodeData:
        // its union views all at 8; LMSFlowEntry / Event / Jump explicit, their ushort[] at 8). Declarations only: every instance
        // field must be named (an explicit type has no implicit offsets), no other field, value types only; size=N sets the class
        // size (packing kept). Whether CoreCLR loads the result is validate's typecheck.
        foreach (var d in descriptors.Where(d => d.Kind == "layout"))
        {
            if (!targetTypes.TryGetValue(d.Target, out var lt)) { elsewhere++; continue; }
            try
            {
                if (!lt.IsValueType) throw new InvalidOperationException("not a value type");
                var want = new Dictionary<string, uint>(); uint? size = null;
                foreach (var part in d.Anchor.Split(';', StringSplitOptions.RemoveEmptyEntries))
                {
                    var kv = part.Split('=');
                    if (kv.Length != 2) throw new InvalidOperationException("bad layout entry " + part);
                    var v = kv[1].StartsWith("0x") ? Convert.ToUInt32(kv[1][2..], 16) : uint.Parse(kv[1]);
                    if (kv[0] == "size") size = v; else want[kv[0]] = v;
                }
                var inst = lt.Fields.Where(f => !f.IsStatic && !f.IsLiteral).ToList();
                var missing = inst.Where(f => !want.ContainsKey(f.Name!)).Select(f => (string)f.Name!).ToList();
                var extra = want.Keys.Where(k => inst.All(f => f.Name != k)).ToList();
                if (missing.Count > 0 || extra.Count > 0) throw new InvalidOperationException($"fields not named: {string.Join(",", missing)}; no such field: {string.Join(",", extra)}");
                lt.Attributes = (lt.Attributes & ~TypeAttributes.LayoutMask) | TypeAttributes.ExplicitLayout;
                foreach (var f in inst) f.FieldOffset = (int)want[f.Name!];
                if (size != null)
                {
                    if (lt.ClassLayout != null) lt.ClassLayout.ClassSize = size.Value;
                    else lt.ClassLayout = new ClassLayout(0, size.Value);
                }
                Console.WriteLine($"layout {d.Target}: explicit {string.Join(", ", inst.Select(f => f.Name + "@" + f.FieldOffset))}{(size != null ? " size " + size : "")}");
                applied["layout"] = applied.GetValueOrDefault("layout") + 1; appliedOut.WriteLine(d.Line);
            }
            catch (Exception e) { Fail(d, e.Message); }
        }
        // remove_member <key>: a generated method ours drops (a clean-room type that no longer has a Unity message - Unity calls
        // OnPreCull & co. by name, so removing the method is how its message stops). Only when no IL of this assembly names it.
        foreach (var d in descriptors.Where(d => d.Kind == "remove_member"))
        {
            if (!methodsByKey.TryGetValue(d.Target, out var rm)) { elsewhere++; continue; }
            var users = target.GetAllTypes().SelectMany(t => t.Methods).Where(m => m != rm && m.CilMethodBody is { } rb
                && rb.Instructions.Any(i => i.Operand is IMethodDescriptor md && (md is MethodSpecification ms ? ms.Method : md) == rm)).Select(Keys.Of).ToList();
            if (users.Count > 0) { Fail(d, "the method is still called / loaded by: " + string.Join(", ", users.Take(8))); continue; }
            if (rm.IsVirtual && !rm.IsNewSlot) { Fail(d, "an override (removing it changes virtual dispatch)"); continue; }
            foreach (var pr in rm.DeclaringType!.Properties.Where(x => x.Semantics.Any(sm => sm.Method == rm)).ToList()) rm.DeclaringType.Properties.Remove(pr);
            rm.DeclaringType.Methods.Remove(rm);
            Console.WriteLine($"remove_member {d.Target}");
            applied["remove_member"] = applied.GetValueOrDefault("remove_member") + 1; appliedOut.WriteLine(d.Line);
        }
        foreach (var (d, ff, to, _) in ftApply)
        {
            // (the constructors' initializers found again: a hooked body is a copy, its instructions new)
            var inits = gameTypes.SelectMany(t => t.Methods).Where(m => !clonedSet.Contains(m) && !hookSet.Contains(m) && PatchFieldType.Uses(m, ff))
                .Select(m => PatchFieldType.InitOnly(m, ff)).Where(x => x != null).SelectMany(x => x).ToList();
            // after the hooks: no generated method but the initializing constructors may still use the field (a replace that failed)
            var left = gameTypes.SelectMany(t => t.Methods).Where(m => !clonedSet.Contains(m) && !hookSet.Contains(m) && PatchFieldType.Uses(m, ff)
                && PatchFieldType.InitOnly(m, ff) == null).Select(Keys.Of).ToList();
            // hooks of other methods were already put in against the new type: no output is written rather than an inconsistent one
            if (left.Count > 0) throw new InvalidOperationException($"descriptor line {d.Line} (field_type {d.Target}): a replace it needed was not applied - " +
                string.Join(", ", left) + " still use the field, so the hooks using the field would be inconsistent; no output written");
            PatchFieldType.Retype(target, ff, to, inits);
            Console.WriteLine($"field_type {d.Target}: {to.FullName} ({inits.Count} constructor initializer(s) retyped)");
            applied["field_type"] = applied.GetValueOrDefault("field_type") + 1; appliedOut.WriteLine(d.Line);
        }
        foreach (var d in descriptors.Where(d => d.Kind is "enum_value" && targetTypes.ContainsKey(d.Target))) appliedOut.WriteLine(d.Line);
        // redirect_call <method key | *> <Type::Method of the callee> <hook>: every call to that callee in the named game method (or
        // in every game method: the generated types and the members moved into them, not the patch's own types) calls the hook
        // instead - same stack shape (string hash: System.String::GetHashCode -> the original's deterministic hash). A
        // `callvirt System.Object::GetHashCode` whose receiver is pushed as a string right before counts too; a `constrained.`
        // prefix before it goes.
        foreach (var d in descriptors.Where(d => d.Kind == "redirect_call"))
        {
            IMethodDescriptor hook = hookByName.GetValueOrDefault(d.Hook);
            if (hook == null && d.Hook.LastIndexOf("::", StringComparison.Ordinal) is var hc and > 0 && patchTypes.TryGetValue(d.Hook[..hc], out var ht)
                && ht.Methods.FirstOrDefault(x => x.Name == d.Hook[(hc + 2)..]) is { } hm)
                hook = target.DefaultImporter.ImportMethod(hm);   // in another generated assembly: the helper stays in Assembly-CSharp
            if (hook == null) { Fail(d, "no such hook in the patch assembly: " + d.Hook); continue; }
            // anchor forms: Type::Method (every overload) | Type::Method(P1,P2) (that overload: parameter type names) |
            // ldsfld:Type::field / stsfld:Type::field (a static field's load / store -> a getter `T hook()` / setter `void hook(T)`) |
            // ldfld:Type::field / stfld:Type::field (an instance field's: `T hook(owner)` / `void hook(owner, T)` - the owner as the IL
            // pushes it: the object, or `ref S` for a struct's address; a23 moved TMP_FontAsset.m_FaceInfo to its base TMP_Asset)
            // ldflda:Type::field: an instance field's address -> `ref T hook(owner)` (a23 made GridLayoutGroup.m_Spacing unreachable:
            // protected in the UI package, read through an inlined `spacing` getter)
            var anchor = d.Anchor; string op = "call";
            if (anchor.IndexOf(':') is var oc and > 0 && anchor[..oc] is "ldsfld" or "stsfld" or "ldfld" or "ldflda" or "stfld" && anchor[oc + 1] != ':') { op = anchor[..oc]; anchor = anchor[(oc + 1)..]; }
            string pars = null;
            if (anchor.EndsWith(")") && anchor.IndexOf('(') is var lp and > 0) { pars = anchor[(lp + 1)..^1]; anchor = anchor[..lp]; }
            var cut = anchor.LastIndexOf("::", StringComparison.Ordinal);
            string calleeType = anchor[..cut], calleeName = anchor[(cut + 2)..];
            var methods = d.Target == "*" ? gameTypes.SelectMany(t => t.Methods) : methodsByKey.TryGetValue(d.Target, out var one) ? new[] { one } : Array.Empty<MethodDefinition>();
            int n = 0;
            foreach (var m in methods)
                if (m.CilMethodBody is { } body && !ReferenceEquals(m, hook)) n += op == "call" ? Redirect(m, body, calleeType, calleeName, hook, pars) : RedirectField(body, op, calleeType, calleeName, hook);
            Console.WriteLine($"redirect_call {d.Anchor}: {n} calls in {(d.Target == "*" ? "all game methods" : d.Target)}");
            // `*` is one descriptor for all three runs: Assembly-CSharp's run (the one holding the helper) records it
            if (d.Target == "*" ? ownTypes : methodsByKey.ContainsKey(d.Target)) appliedOut.WriteLine(d.Line);
        }
        // retype <method key> <old type> <new type> (PatchRetype, Lustre's own): inside that one method, objects of the old type are made
        // and tested as the new type (Camera.CameraCallback -> Action<Camera> in GameManager.Initialize); refused unless contained
        foreach (var d in descriptors.Where(d => d.Kind == "retype"))
        {
            if (!methodsByKey.TryGetValue(d.Target, out var rm)) { elsewhere++; continue; }
            try
            {
                int n = PatchRetype.Apply(rm, d.Anchor, PatchFieldType.Parse(target, d.Hook));
                Console.WriteLine($"retype {d.Target}: {d.Anchor} -> {d.Hook} ({n} instructions / locals)");
                applied["retype"] = applied.GetValueOrDefault("retype") + 1; appliedOut.WriteLine(d.Line);
            }
            catch (Exception e) { Fail(d, e.Message); }
        }
        if (elsewhere > 0) Console.WriteLine($"{elsewhere} descriptors name methods / types of another assembly"); 
        foreach (var (k, n) in applied.OrderBy(p => p.Key)) Console.WriteLine($"{n,5}  {k}");

        // 4. what the merged code reaches becomes reachable: non-public game members it names become internal (one assembly now)
        int relaxed = Relax(target, result.ClonedMembers.OfType<MethodDefinition>().Concat(hookByName.Values).Distinct());
        // references the patch made to another generated assembly's reference (Assembly-CSharp.Generated) name the real assembly
        foreach (var r in target.AssemblyReferences.Where(r => r.Name!.ToString().EndsWith(RefSuffix)))
            r.Name = r.Name!.ToString()[..^RefSuffix.Length];
        Console.WriteLine($"{relaxed} game members made internal for the merged code");
        target.Write(output);
        Console.WriteLine($"{(failures == 0 ? "ok" : failures + " FAILED")} -> {output}");
        return failures;
    }


    // steps shared by `patch` and `augment`: patch classes -> their targets (type descriptors), the patch assembly cloned in (its own
    // types as new types, the patch classes' members into their targets), enum values added. Returns the hooks by PatchType::Name.
    static (Dictionary<string, MethodDefinition>, MemberCloneResult, Dictionary<TypeDefinition, TypeDefinition>) Merge(ModuleDefinition target,
        ModuleDefinition patch, List<Descriptor> descriptors, string selfName, Dictionary<string, TypeDefinition> targetTypes,
        Action<Descriptor, string> Fail, ref int failures, bool ownTypes = true, bool augmenting = false)
    {
        var helperRename = new List<TypeDefinition>();
        var patchTypes = patch.GetAllTypes().ToDictionary(TypeKey, t => t);
        // 1. patch classes -> their target types
        var typeMap = new Dictionary<TypeDefinition, TypeDefinition>();
        var elsewhereTypes = new HashSet<TypeDefinition>();
        foreach (var d in descriptors.Where(d => d.Kind == "type"))
        {
            if (!patchTypes.TryGetValue(d.Hook, out var pt)) { Fail(d, "no such type in the patch assembly: " + d.Hook); continue; }
            // a patch class for a type of another generated assembly: merged there, not here
            if (!targetTypes.TryGetValue(d.Target, out var tt)) { elsewhereTypes.Add(pt); continue; }
            typeMap[pt] = tt;
        }

        // 2. clone the patch assembly into the generated one: its own types as new types, the patch classes' members (and nested
        //    types) into their targets; references to Assembly-CSharp (the publicized reference) bind to the generated definitions
        var importer = (EditImporter)null!;
        var reverse = typeMap.GroupBy(p => p.Value).ToDictionary(g => g.Key, g => g.Select(p => p.Key).ToList());
        var cloner = new MemberCloner(target, ctx => importer = new EditImporter(ctx, target, typeMap, selfName, targetTypes, reverse));
        var patchMembers = new List<(IMemberDefinition member, TypeDefinition into)>();
        foreach (var type in patch.TopLevelTypes)
        {
            if (type.Name == "<Module>" || typeMap.ContainsKey(type) || elsewhereTypes.Contains(type)) continue;
            // in another generated assembly: only the compiler's helper types (<PrivateImplementationDetails>: array data)
            if (!ownTypes && !type.Name!.ToString().StartsWith("<")) continue;
            if (!ownTypes && augmenting) continue;
            // a helper type the target already has under that name (<PrivateImplementationDetails>): ours is renamed
            if (target.TopLevelTypes.Any(t => t.FullName == type.FullName)) helperRename.Add(type);
            cloner.Include(type, recursive: true);
        }
        foreach (var (pt, tt) in typeMap)
        {
            foreach (var m in pt.Methods.Where(m => !m.IsConstructor))
            { cloner.Include(m); patchMembers.Add((m, tt)); }
            foreach (var f in pt.Fields) { cloner.Include(f); patchMembers.Add((f, tt)); }
            foreach (var p in pt.Properties) { cloner.Include(p); patchMembers.Add((p, tt)); }
            foreach (var e in pt.Events) { cloner.Include(e); patchMembers.Add((e, tt)); }
            foreach (var n in pt.NestedTypes.Where(n => !typeMap.ContainsKey(n))) { cloner.Include(n, recursive: true); patchMembers.Add((n, tt)); }
            // a patch class's constructors only satisfy C# (base(...)): dropped. Field initializers there would be lost - an `init` hook
            if (pt.Methods.FirstOrDefault(m => m.IsConstructor && !m.IsStatic) is { } ctor && ctor.CilMethodBody?.Instructions.Any(i => i.OpCode.Code == CilCode.Stfld) == true)
                Console.Error.WriteLine($"warning: {pt.FullName}'s constructor does more than call its base - dropped (use an init hook)");
            if (pt.Methods.Any(m => m.IsConstructor && m.IsStatic))
                Console.Error.WriteLine($"warning: {pt.FullName} has a static constructor - dropped (use an init .cctor hook)");
        }
        var result = cloner.Clone();
        // nested types of patch classes go into their targets below, not to the top level
        var nestedClones = patchMembers.Where(p => p.member is TypeDefinition).Select(p => result.GetClonedMember(p.member)).ToHashSet();
        foreach (var t in result.ClonedTopLevelTypes.Where(t => !nestedClones.Contains(t)))
        {
            if (helperRename.Any(h => ReferenceEquals(result.GetClonedMember(h), t))) t.Name = t.Name + "_lustre";
            target.TopLevelTypes.Add(t);
        }
        var hookByName = new Dictionary<string, MethodDefinition>();
        var moved = new List<(MethodDefinition method, TypeDefinition into)>();
        foreach (var (member, into) in patchMembers)
        {
            var clone = result.GetClonedMember(member);
            // a compiler-generated member (<>n__0 base-call proxy, <X>k__BackingField, <>c__DisplayClass) the target already has
            // under the same name: ours is renamed (references hold the definition, not the name)
            string Unique(string name, Func<string, bool> taken) { if (!name.StartsWith('<') || !taken(name)) return name; int i = 0; while (taken(name + "_lustre" + i)) i++; return name + "_lustre" + i; }
            switch (clone)
            {
                case MethodDefinition m:
                    m.Name = Unique(m.Name!, n => into.Methods.Any(x => x.Name == n));
                    if (into.Methods.Any(x => x.Name == m.Name && Lookup.Same(x.Signature!, m.Signature!)))
                    { Console.Error.WriteLine($"error: {member.FullName}: the target already has this method"); failures++; continue; }
                    into.Methods.Add(m);
                    moved.Add((m, into));
                    hookByName[TypeKey(((MethodDefinition)member).DeclaringType!) + "::" + m.Name] = m;
                    break;
                case FieldDefinition f:
                    f.Name = Unique(f.Name!, n => into.Fields.Any(x => x.Name == n));
                    if (into.Fields.Any(x => x.Name == f.Name)) { Console.Error.WriteLine($"error: {member.FullName}: the target already has this field"); failures++; continue; }
                    into.Fields.Add(f); break;
                case PropertyDefinition p: into.Properties.Add(p); break;
                case EventDefinition e: into.Events.Add(e); break;
                case TypeDefinition n:
                    n.Name = Unique(n.Name!, x => into.NestedTypes.Any(y => y.Name == x));
                    into.NestedTypes.Add(n);
                    foreach (var nm in Nested(n).SelectMany(t => t.Methods)) moved.Add((nm, into));
                    break;
            }
        }
        // `base.M()` in patch_<T> (derived from T) compiled to a non-virtual call of T::M; in T it must mean T's base: retargeted
        int baseCalls = 0;
        foreach (var (m, into) in moved)
        {
            if (m.CilMethodBody == null) continue;
            foreach (var i in m.CilMethodBody.Instructions.Where(i => i.OpCode.Code == CilCode.Call))
                if (i.Operand is MethodDefinition { IsVirtual: true, IsStatic: false } callee && callee.DeclaringType == into
                    && BaseImplementation(target, into, callee) is { } baseImpl)
                { i.Operand = baseImpl; baseCalls++; }
        }
        if (baseCalls > 0) Console.WriteLine($"{baseCalls} base calls retargeted to the target's base type");
        // a struct cannot be derived from: its patch class is static, and an INSTANCE member it adds is written as a static method
        // whose first parameter is `ref T this_` (accessors named get_X / set_X). Moved into the struct it becomes the instance
        // member: IL-identical, since a struct method's `this` is that managed pointer in argument 0.
        int flipped = 0;
        foreach (var (m, into) in moved.ToList())
        {
            if (!into.IsValueType || !m.IsStatic || m.Signature!.ParameterTypes.Count == 0 || m.ParameterDefinitions.FirstOrDefault(p => p.Sequence == 1)?.Name != "this_"
                || m.Signature.ParameterTypes[0] is not ByReferenceTypeSignature { BaseType: var bt } || bt.FullName != into.FullName) continue;
            var oldParams = m.Parameters.ToList();
            m.Attributes &= ~MethodAttributes.Static;
            m.Signature = new MethodSignature(CallingConventionAttributes.HasThis, m.Signature.ReturnType, m.Signature.ParameterTypes.Skip(1));
            var first = m.ParameterDefinitions.First(p => p.Sequence == 1);
            m.ParameterDefinitions.Remove(first);
            foreach (var pd in m.ParameterDefinitions.Where(p => p.Sequence > 1)) pd.Sequence--;
            m.Parameters.PullUpdatesFromMethodSignature();
            if (m.CilMethodBody != null)
                foreach (var i in m.CilMethodBody.Instructions)
                    if (i.Operand is AsmResolver.DotNet.Collections.Parameter p && oldParams.Contains(p))
                        i.Operand = p.MethodSignatureIndex == 0 ? m.Parameters.ThisParameter : m.Parameters[p.MethodSignatureIndex - 1];
            flipped++;
            // accessors -> a property (an indexer named Item also gets [DefaultMember("Item")])
            var mn = m.Name!.ToString();
            if (mn.StartsWith("get_") || mn.StartsWith("set_"))
            {
                m.IsSpecialName = true;
                var pname = mn[4..];
                var prop = into.Properties.FirstOrDefault(p => p.Name == pname);
                if (prop == null)
                {
                    var ptype = mn.StartsWith("get_") ? m.Signature.ReturnType : m.Signature.ParameterTypes[^1];
                    var pidx = mn.StartsWith("get_") ? m.Signature.ParameterTypes : m.Signature.ParameterTypes.SkipLast(1);
                    prop = new PropertyDefinition(pname, 0, PropertySignature.CreateInstance(ptype, pidx));
                    into.Properties.Add(prop);
                }
                prop.Semantics.Add(new MethodSemantics(m, mn.StartsWith("get_") ? MethodSemanticsAttributes.Getter : MethodSemanticsAttributes.Setter));
            }
        }
        if (flipped > 0) Console.WriteLine($"{flipped} struct members made instance members");
        foreach (var t in patch.GetAllTypes().Where(t => !typeMap.ContainsKey(t)))
            foreach (var m in t.Methods)
                if (Cloned(result, m) is MethodDefinition c)
                    hookByName.TryAdd(TypeKey(t) + "::" + m.Name, c);
        if (importer != null)
            foreach (var missing in importer.Missing.Distinct())
            { Console.Error.WriteLine("error: the patch names a member the generated assembly lacks: " + missing); failures++; }
        Console.WriteLine($"merged {result.ClonedTopLevelTypes.Count} new types, {patchMembers.Count} members into {typeMap.Count} game types");


        // enum values (an enum cannot be derived from: a descriptor names the value): enum_value <enum> <value> <name>
        foreach (var d in descriptors.Where(d => d.Kind == "enum_value"))
        {
            if (!targetTypes.TryGetValue(d.Target, out var en)) continue;   // another assembly's
            if (!en.IsEnum) { Fail(d, "not an enum"); continue; }
            if (en.Fields.Any(f => f.Name == d.Hook)) { Fail(d, "the enum already has " + d.Hook); continue; }
            var underlying = en.GetEnumUnderlyingType()!;
            var value = long.Parse(d.Anchor);
            var constant = underlying.ElementType switch
            {
                ElementType.U1 => Constant.FromValue((byte)value), ElementType.I1 => Constant.FromValue((sbyte)value),
                ElementType.U2 => Constant.FromValue((ushort)value), ElementType.I2 => Constant.FromValue((short)value),
                ElementType.U4 => Constant.FromValue((uint)value), ElementType.I8 => Constant.FromValue(value),
                ElementType.U8 => Constant.FromValue((ulong)value), _ => Constant.FromValue((int)value),
            };
            en.Fields.Add(new FieldDefinition(d.Hook, FieldAttributes.Public | FieldAttributes.Static | FieldAttributes.Literal | FieldAttributes.HasDefault,
                new FieldSignature(en.ToTypeSignature())) { Constant = constant });
        }
        return (hookByName, result, typeMap);
    }

    // the implementation of a virtual method in the target type's base chain (the method `base.M()` in the target calls)
    static IMethodDescriptor BaseImplementation(ModuleDefinition module, TypeDefinition type, MethodDefinition method)
    {
        for (var b = type.BaseType; b != null;)
        {
            if (!b.TryResolve(module.RuntimeContext, out var bd)) return null;
            var found = bd.Methods.FirstOrDefault(x => x.Name == method.Name && !x.IsStatic && Lookup.Same(x.Signature!, method.Signature!));
            if (found != null)
            {
                // a generic base (SingletonMonoBehaviour<T> : ...): the call names the method on the instantiated base type, as csc's
                // `base.M()` would - the open definition is "not fully instantiated" at run time
                if (b is TypeSpecification { Signature: GenericInstanceTypeSignature gi })
                {
                    if (OpenGeneric(gi)) throw new InvalidOperationException($"base.{method.Name}() through a base type with open generic arguments: {b.FullName}");
                    return new MemberReference(module.DefaultImporter.ImportType(b), found.Name, module.DefaultImporter.ImportMethodSignature(found.Signature!));
                }
                return found.DeclaringModule == module ? found : module.DefaultImporter.ImportMethod(found);
            }
            b = bd.BaseType;
        }
        return null;
    }

    static bool OpenGeneric(TypeSignature t) => t switch
    {
        GenericParameterSignature => true,
        GenericInstanceTypeSignature g => g.TypeArguments.Any(OpenGeneric),
        TypeSpecificationSignature s => OpenGeneric(s.BaseType),
        _ => false,
    };

    // short branches become long ones (an insertion may push a target out of a short branch's range); every other instruction of
    // the generated body stays as it was, so a diff of the two bodies shows only the injection
    static void LongBranches(CilMethodBody body)
    {
        foreach (var i in body.Instructions)
            i.OpCode = i.OpCode.Code switch
            {
                CilCode.Br_S => CilOpCodes.Br, CilCode.Brfalse_S => CilOpCodes.Brfalse, CilCode.Brtrue_S => CilOpCodes.Brtrue,
                CilCode.Beq_S => CilOpCodes.Beq, CilCode.Bne_Un_S => CilOpCodes.Bne_Un, CilCode.Bge_S => CilOpCodes.Bge,
                CilCode.Bge_Un_S => CilOpCodes.Bge_Un, CilCode.Bgt_S => CilOpCodes.Bgt, CilCode.Bgt_Un_S => CilOpCodes.Bgt_Un,
                CilCode.Ble_S => CilOpCodes.Ble, CilCode.Ble_Un_S => CilOpCodes.Ble_Un, CilCode.Blt_S => CilOpCodes.Blt,
                CilCode.Blt_Un_S => CilOpCodes.Blt_Un, CilCode.Leave_S => CilOpCodes.Leave, _ => i.OpCode,
            };
    }

    static int RedirectField(CilMethodBody body, string op, string fieldType, string fieldName, IMethodDescriptor hook)
    {
        int n = 0;
        foreach (var i in body.Instructions)
            if (i.OpCode.Code == op switch { "ldsfld" => CilCode.Ldsfld, "stsfld" => CilCode.Stsfld, "ldfld" => CilCode.Ldfld, "ldflda" => CilCode.Ldflda, _ => CilCode.Stfld }
                && i.Operand is IFieldDescriptor f && f.Name == fieldName && f.DeclaringType?.FullName == fieldType)
            { i.OpCode = CilOpCodes.Call; i.Operand = hook; n++; }
        return n;
    }

    static int Redirect(MethodDefinition m, CilMethodBody body, string calleeType, string calleeName, IMethodDescriptor hook, string pars = null)
    {
        var ins = body.Instructions; int n = 0;
        for (int k = 0; k < ins.Count; k++)
        {
            var i = ins[k];
            if (i.OpCode.Code is not (CilCode.Call or CilCode.Callvirt) || i.Operand is not IMethodDescriptor d || d.Name != calleeName) continue;
            if (pars != null && string.Join(",", d.Signature!.ParameterTypes.Select(p => p.Name)) != pars) continue;
            var type = d.DeclaringType?.FullName;
            bool match = type == calleeType;
            // Object::GetHashCode on a receiver pushed right before as the callee's type (string)
            if (!match && type == "System.Object" && k > 0 && Pushes(m, ins[k - 1]) == calleeType) match = true;
            if (!match && type == "System.Object" && k > 1 && ins[k - 1].OpCode.Code == CilCode.Constrained && ins[k - 1].Operand is ITypeDefOrRef ct && ct.FullName == calleeType) match = true;
            if (!match) continue;
            // a generic callee's instantiation goes to a generic hook of the same arity (DOTween's From<T1,T2,TPlugOptions>); decided
            // before anything changes, so a call left as it is keeps its `constrained.` prefix
            bool generic = d is MethodSpecification spec && spec.Signature is { } inst && hook is IMethodDefOrRef gh && gh.Signature?.GenericParameterCount == inst.TypeArguments.Count;
            if (d is MethodSpecification && !generic) { Console.Error.WriteLine($"redirect_call: {Keys.Of(m)} calls a generic {calleeName}, the hook is not generic of its arity - left"); continue; }
            if (k > 0 && ins[k - 1].OpCode.Code == CilCode.Constrained) { ins[k - 1].OpCode = CilOpCodes.Nop; ins[k - 1].Operand = null; }
            if (generic)
            { i.OpCode = CilOpCodes.Call; i.Operand = ((IMethodDefOrRef)hook).MakeGenericInstanceMethod(((MethodSpecification)d).Signature!.TypeArguments.ToArray()); n++; continue; }
            i.OpCode = CilOpCodes.Call; i.Operand = hook; n++;
        }
        return n;
    }

    // the type an instruction pushes, where that is plain to see (string receivers for redirect_call)
    static string Pushes(MethodDefinition m, CilInstruction i) => i.OpCode.Code switch
    {
        CilCode.Ldstr => "System.String",
        CilCode.Call or CilCode.Callvirt when i.Operand is IMethodDescriptor d => d.Signature?.ReturnType.FullName,
        CilCode.Ldfld or CilCode.Ldsfld when i.Operand is IFieldDescriptor f => f.Signature?.FieldType.FullName,
        CilCode.Ldloc or CilCode.Ldloc_S when i.Operand is CilLocalVariable v => v.VariableType.FullName,
        CilCode.Ldloc_0 or CilCode.Ldloc_1 or CilCode.Ldloc_2 or CilCode.Ldloc_3 => m.CilMethodBody!.LocalVariables.ElementAtOrDefault(i.OpCode.Code - CilCode.Ldloc_0)?.VariableType.FullName,
        CilCode.Ldarg or CilCode.Ldarg_S when i.Operand is AsmResolver.DotNet.Collections.Parameter p => p.ParameterType.FullName,
        CilCode.Ldarg_0 or CilCode.Ldarg_1 or CilCode.Ldarg_2 or CilCode.Ldarg_3 => m.Parameters.GetBySignatureIndex(i.OpCode.Code - CilCode.Ldarg_0)?.ParameterType.FullName,
        _ => null,
    };

    // the max stack of a hooked body; a generated body the stack walk cannot balance (a generator defect, the JIT judges it) keeps
    // its own value plus room for the hook's arguments
    static void MaxStack(CilMethodBody body, CilMethodBody original)
    {
        try { body.ComputeMaxStackOnBuild = true; body.MaxStack = body.ComputeMaxStack(); }
        catch { body.ComputeMaxStackOnBuild = false; body.MaxStack = (ushort)Math.Max(body.MaxStack, (original?.MaxStack ?? 8) + 16); }
    }

    // an instruction's index BY IDENTITY (CilInstruction compares by opcode + operand: two `ldarg.0` are Equal)
    static int At(CilMethodBody body, CilInstruction i)
    {
        var ins = body.Instructions;
        for (int k = 0; k < ins.Count; k++) if (ReferenceEquals(ins[k], i)) return k;
        throw new InvalidOperationException("instruction not in the body");
    }

    // LCS alignment of two name sequences: source index -> target index for the matched pairs
    static Dictionary<int, int> Align(string[] a, string[] b)
    {
        var L = new int[a.Length + 1, b.Length + 1];
        for (int i = a.Length - 1; i >= 0; i--)
            for (int j = b.Length - 1; j >= 0; j--)
                L[i, j] = a[i] == b[j] ? L[i + 1, j + 1] + 1 : Math.Max(L[i + 1, j], L[i, j + 1]);
        var map = new Dictionary<int, int>();
        for (int i = 0, j = 0; i < a.Length && j < b.Length;)
        {
            if (a[i] == b[j]) { map[i] = j; i++; j++; }
            else if (L[i + 1, j] >= L[i, j + 1]) i++; else j++;
        }
        return map;
    }

    // the instructions along the control flow: depth first from the entry (then each handler), a block's fall-through before its
    // branch targets - for a structured body that is source order, whatever the layout
    static List<CilInstruction> Linear(CilMethodBody body)
    {
        var ins = body.Instructions;
        var index = new Dictionary<CilInstruction, int>(ReferenceEqualityComparer.Instance);
        for (int i = 0; i < ins.Count; i++) index[ins[i]] = i;
        int Target(ICilLabel l) => l is CilInstructionLabel il && il.Instruction != null && index.TryGetValue(il.Instruction, out var t) ? t : -1;
        var seen = new bool[ins.Count];
        var order = new List<CilInstruction>();
        var stack = new Stack<int>();
        void Walk(int start)
        {
            stack.Push(start);
            while (stack.Count > 0)
            {
                int i = stack.Pop();
                while (i >= 0 && i < ins.Count && !seen[i])
                {
                    seen[i] = true; order.Add(ins[i]);
                    var x = ins[i];
                    var targets = x.Operand switch { ICilLabel l => new[] { Target(l) }, IList<ICilLabel> ls => ls.Select(Target).ToArray(), _ => Array.Empty<int>() };
                    for (int k = targets.Length - 1; k >= 0; k--) if (targets[k] >= 0) stack.Push(targets[k]);
                    var fc = x.OpCode.FlowControl;
                    if (fc is CilFlowControl.Branch or CilFlowControl.Return or CilFlowControl.Throw) break;
                    i++;
                }
            }
        }
        Walk(0);
        foreach (var h in body.ExceptionHandlers)
        {
            if (h.FilterStart != null) Walk(Target(h.FilterStart));
            if (h.HandlerStart != null) Walk(Target(h.HandlerStart));
        }
        for (int i = 0; i < ins.Count; i++) if (!seen[i]) Walk(i);
        return order;
    }

    // a working copy of a body (instructions with their branch targets, locals, handlers) the hooks are applied to
    static CilMethodBody CopyBody(CilMethodBody body, MethodDefinition method)
    {
        var copy = new CilMethodBody { InitializeLocals = body.InitializeLocals, MaxStack = body.MaxStack, ComputeMaxStackOnBuild = body.ComputeMaxStackOnBuild };
        var locals = new Dictionary<CilLocalVariable, CilLocalVariable>();
        foreach (var l in body.LocalVariables) { var n = new CilLocalVariable(l.VariableType); locals[l] = n; copy.LocalVariables.Add(n); }
        var map = new Dictionary<CilInstruction, CilInstruction>(ReferenceEqualityComparer.Instance);
        foreach (var i in body.Instructions) { var c = new CilInstruction(i.OpCode, i.Operand); map[i] = c; copy.Instructions.Add(c); }
        ICilLabel L(ICilLabel l) => l is CilInstructionLabel il && il.Instruction != null && map.TryGetValue(il.Instruction, out var t) ? new CilInstructionLabel(t) : l;
        foreach (var c in copy.Instructions)
            c.Operand = c.Operand switch
            {
                ICilLabel l => L(l),
                IList<ICilLabel> ls => ls.Select(L).ToList(),
                CilLocalVariable v when locals.TryGetValue(v, out var nv) => nv,
                var o => o,
            };
        foreach (var h in body.ExceptionHandlers)
            copy.ExceptionHandlers.Add(new CilExceptionHandler
            {
                HandlerType = h.HandlerType, ExceptionType = h.ExceptionType, TryStart = L(h.TryStart!), TryEnd = L(h.TryEnd!),
                HandlerStart = L(h.HandlerStart!), HandlerEnd = L(h.HandlerEnd!), FilterStart = h.FilterStart == null ? null : L(h.FilterStart),
            });
        return copy;
    }

    static IEnumerable<TypeDefinition> Nested(TypeDefinition t) => new[] { t }.Concat(t.NestedTypes.SelectMany(Nested));

    static IMemberDefinition Cloned(MemberCloneResult r, IMemberDefinition m) { try { return r.GetClonedMember(m); } catch (ArgumentOutOfRangeException) { return null; } }

    static TypeDefinition AsDef(ITypeDefOrRef t) => t switch
    {
        TypeDefinition d => d,
        TypeSpecification { Signature: GenericInstanceTypeSignature g } => g.GenericType as TypeDefinition,
        TypeSpecification { Signature: TypeDefOrRefSignature r } => r.Type as TypeDefinition,
        _ => null,
    };

    // ------------------------------------------------------------------------------------------------------------- injections

    // the arguments a static hook takes from the method it hooks: self (this) when the hook has one more parameter than the
    // method's own, then the method's parameters (a prefix of them may be taken)
    // rule: a static hook on an instance method always takes self first (T, or ref T for a struct); an instance hook (moved into the
    // same type) gets `this` as its receiver; then the first k of the method's parameters (k = what the hook declares, minus
    // `reserved` trailing ones the injection supplies itself: a result slot, the return value)
    static List<CilInstruction> LoadArguments(MethodDefinition method, MethodDefinition hook, int reserved, List<CilInstruction[]> locals = null)
    {
        var list = new List<CilInstruction>();
        int take = hook.Signature!.ParameterTypes.Count - reserved - (locals?.Count ?? 0);
        if (Lambdas.TryGetValue(method, out var lam_))
        {   // a lambda: self (when the hook takes one more than its fields / parameters), then the locals column's loaders
            if (!hook.IsStatic) throw new InvalidOperationException("a lambda hook is static");
            if (take == 1) { list.AddRange(SelfOf(method)); take--; }
            if (take != 0) throw new InvalidOperationException($"lambda hook {hook.Name} takes {take} parameters beyond self and the locals column");
            if (locals != null) foreach (var v in locals) list.AddRange(CloneSeq(v));
            return list;
        }
        if (Iterators.TryGetValue(method, out var it))
        {   // an iterator's MoveNext: self is the kickoff method's `this` (<>4__this); parameters come as fields (locals)
            if (!hook.IsStatic) throw new InvalidOperationException("an iterator hook is static");
            if (take == 1 && !it.kickoff.IsStatic) { list.AddRange(SelfOf(method)); take--; }
            if (take != 0) throw new InvalidOperationException($"iterator hook {hook.Name} takes {take} parameters beyond self and fields");
            if (locals != null) foreach (var v in locals) list.AddRange(CloneSeq(v));
            return list;
        }
        if (!method.IsStatic)
        {
            if (!hook.IsStatic && hook.DeclaringType != method.DeclaringType)
                throw new InvalidOperationException("an instance hook must be a member of the hooked method's type (a `type` patch class)");
            list.Add(new CilInstruction(CilOpCodes.Ldarg_0));
            if (hook.IsStatic) take--;
        }
        else if (!hook.IsStatic) throw new InvalidOperationException("an instance hook on a static method");
        if (take > method.Parameters.Count || take < 0)
            throw new InvalidOperationException($"hook {hook.Name} takes {hook.Signature.ParameterTypes.Count} parameters; the method has {method.Parameters.Count}{(method.IsStatic ? "" : " + self")}");
        for (int i = 0; i < take; i++)
            list.Add(new CilInstruction(CilOpCodes.Ldarg, method.Parameters[i]));
        if (locals != null) foreach (var v in locals) list.AddRange(CloneSeq(v));
        return list;
    }

    static void Entry(MethodDefinition method, MethodDefinition hook, bool skip, string anchor)
    {
        LongBranches(method.CilMethodBody!);
        var body = method.CilMethodBody!;
        var ins = body.Instructions;
        int at = 0;
        // a constructor: after its base(...) / this(...) call - the field initializers run before it, the body after. IL2CPP drops
        // an empty Object::.ctor() call, and then nothing marks where the initializers end: refused (an early return would skip
        // them) unless the descriptor's anchor says `start` on purpose
        if (method.IsConstructor && !method.IsStatic)
        {
            at = -1;
            for (int i = 0; i < ins.Count; i++)
                if (ins[i].OpCode.Code == CilCode.Call && ins[i].Operand is IMethodDescriptor c && c.Name == ".ctor"
                    && (c.DeclaringType?.FullName == method.DeclaringType!.BaseType?.FullName || c.DeclaringType?.FullName == method.DeclaringType.FullName))
                { at = i + 1; break; }
            if (at < 0 && anchor == "start") at = 0;
            if (at < 0) throw new InvalidOperationException("constructor without a base/this call (IL2CPP elided Object::.ctor): where its body starts is unknown - anchor the hook at a call (phase 2)");
        }
        InsertBefore(body, at, HookSequence(method, hook, skip));
    }

    // hook(self?, args..., [out result]) and, for a skip hook, `brfalse go; [ldloc result;] ret; go:`
    // iterators' MoveNext methods (descriptor target <kickoff key>@MoveNext) -> the kickoff method and the state machine's <>4__this
    static readonly Dictionary<MethodDefinition, (MethodDefinition kickoff, FieldDefinition self)> Iterators = new();
    // lambda methods (descriptor target <parent key>@lambda#k/total:params) -> the parent, the display class's <>4__this, whether
    // the lambda is an instance method of the parent's type (its own `this`)
    static readonly Dictionary<MethodDefinition, (MethodDefinition parent, FieldDefinition[] self, bool ownThis)> Lambdas = new();

    // the field path from a display class to its (or an enclosing scope's) field of that name: a nested scope's display class keeps
    // the outer one in a CS$<>8__localsN field (C# compiler naming); null when no chain reaches one (or two do)
    // a field of a generic class read inside it: through the class instantiated over its own parameters (Class`2<!0,!1>::f)
    static IFieldDescriptor SelfField(FieldDefinition f)
    {
        if (f.DeclaringType is not { GenericParameters.Count: > 0 } gt) return f;
        var targs = new TypeSignature[gt.GenericParameters.Count];
        for (int i = 0; i < targs.Length; i++) targs[i] = new GenericParameterSignature(f.DeclaringModule!, GenericParameterType.Type, i);
        return new MemberReference(gt.MakeGenericInstanceType(gt.IsValueType, targs).ToTypeDefOrRef(), f.Name, f.Signature);
    }
    static FieldDefinition[] ClosurePath(TypeDefinition dt, string name, int depth = 0)
    {
        var own = dt.Fields.FirstOrDefault(f => f.Name == name);
        if (own != null) return new[] { own };
        if (depth > 8) return null;
        FieldDefinition[] found = null;
        foreach (var link in dt.Fields.Where(f => !f.IsStatic && f.Name!.ToString().StartsWith("CS$<>8__locals")))
        {
            if (link.Signature!.FieldType is not TypeDefOrRefSignature { Type: TypeDefinition outer }) continue;
            var rest = ClosurePath(outer, name, depth + 1);
            if (rest == null) continue;
            if (found != null) return null;
            found = new[] { link }.Concat(rest).ToArray();
        }
        return found;
    }

    // a lambda's locals column `$<>9__N[=<P>b__N]`: a compiler cache of a delegate, by value - the cached delegate,
    // created over its lambda and stored in the cache when null (C#'s `<>9__N ?? (<>9__N = new D(<P>b__N))`). The cache is a
    // display class's instance field (this closure's or an enclosing scope's, through the CS$<>8__localsN chain; the delegate's
    // target is the closure holding it) or a static field of a `<>c` class of the lambda's outer types (target `<>c.<>9`). Its lambda
    // is named after `=`, else found by the cache's suffix (<>9__4 -> <P>b__4 on the cache's type, exactly one); the lambda's
    // signature must be the delegate's Invoke and the hook's parameter the delegate type. Used by port-clean's helper form when a
    // clean helper takes the host's delegate (UIPofinCase 35_0 b__1 gets b__4 as onSelected).
    static CilInstruction[] CachedDelegate(MethodDefinition method, MethodDefinition hook, string spec, TypeSignature hookType)
    {
        var eq = spec.IndexOf('=');
        var cacheName = eq < 0 ? spec[1..] : spec[1..eq];
        if (!cacheName.StartsWith("<>9__")) throw new InvalidOperationException($"{spec}: not a compiler delegate cache (<>9__N)");
        FieldDefinition[] path = Lambdas[method].ownThis || method.IsStatic ? null : ClosurePath(method.DeclaringType!, cacheName);
        FieldDefinition cache; bool isStatic = false;
        if (path != null) cache = path[^1];
        else
        {   // a static cache of a <>c class nested in one of the lambda's outer types (or the lambda's own <>c)
            var hits = new List<FieldDefinition>();
            for (var t = method.DeclaringType; t != null; t = t.DeclaringType)
            {
                if (t.Name == "<>c") hits.AddRange(t.Fields.Where(f => f.IsStatic && f.Name == cacheName));
                foreach (var c in t.NestedTypes.Where(n => n.Name == "<>c" && n != method.DeclaringType))
                    hits.AddRange(c.Fields.Where(f => f.IsStatic && f.Name == cacheName));
            }
            hits = hits.Distinct().ToList();
            if (hits.Count != 1) throw new InvalidOperationException($"{spec}: {hits.Count} caches of that name (closure chain, <>c statics)");
            cache = hits[0]; isStatic = true;
        }
        if (cache.IsStatic != isStatic) throw new InvalidOperationException($"{spec}: the closure's field is static");
        var dtype = cache.Signature!.FieldType;
        if (HookKey(method, hook, hookType) != Lookup.Key(dtype)) throw new InvalidOperationException($"{spec}: the cache is {dtype.FullName}, the hook takes {hookType.FullName}");
        var owner = cache.DeclaringType!;
        var suffix = cacheName["<>9__".Length..];
        var lms = owner.Methods.Where(m => !m.IsStatic && (eq >= 0 ? m.Name == spec[(eq + 1)..] : m.Name!.ToString().StartsWith("<") && m.Name!.ToString().EndsWith(">b__" + suffix))).ToList();
        if (lms.Count != 1) throw new InvalidOperationException($"{spec}: {lms.Count} lambdas {(eq >= 0 ? spec[(eq + 1)..] : "<P>b__" + suffix)} on {owner.FullName}");
        var lm = lms[0];
        // the delegate's Invoke must be the lambda's signature (type keys; a generic delegate's arguments substituted) - or, when the
        // delegate type does not resolve here (an engine type: graft patch loads no references), the generated code itself must
        // create that delegate over that lambda somewhere in the closure's or its outer types (`ldftn lambda; newobj D::.ctor`)
        var module = method.DeclaringModule!;
        if (dtype.ToTypeDefOrRef().TryResolve(module.RuntimeContext, out var dt))
        {
            var invoke = dt.Methods.FirstOrDefault(m => m.Name == "Invoke") ?? throw new InvalidOperationException($"{spec}: {dtype.FullName} is no delegate");
            var ctx = dtype is GenericInstanceTypeSignature gi ? new GenericContext(gi, null) : new GenericContext();
            var ip = invoke.Signature!.ParameterTypes.Select(p => Lookup.Key(p.InstantiateGenericTypes(ctx))).ToList();
            var lp = lm.Signature!.ParameterTypes.Select(p => Lookup.Key(p)).ToList();
            if (!ip.SequenceEqual(lp) || Lookup.Key(invoke.Signature.ReturnType.InstantiateGenericTypes(ctx)) != Lookup.Key(lm.Signature.ReturnType))
                throw new InvalidOperationException($"{spec}: {lm.Name} does not match {dtype.FullName}.Invoke");
        }
        else
        {
            bool seen = false;
            for (var t = owner; t != null && !seen; t = t.DeclaringType)
                foreach (var m in t.Methods.Concat(t.NestedTypes.SelectMany(n => n.Methods)))
                {
                    if (m.CilMethodBody is not { } mb) continue;
                    var ins = mb.Instructions;
                    for (int i = 0; i + 1 < ins.Count && !seen; i++)
                        seen = ins[i].OpCode.Code == CilCode.Ldftn && ins[i].Operand is IMethodDescriptor f && f.Name == lm.Name
                            && (f == lm || (f.TryResolve(module.RuntimeContext, out MethodDefinition fr) && fr == lm)) && ins[i + 1].OpCode.Code == CilCode.Newobj && ins[i + 1].Operand is IMethodDescriptor c
                            && c.DeclaringType != null && Lookup.Key(c.DeclaringType.ToTypeSignature(module.RuntimeContext)) == Lookup.Key(dtype);
                    if (seen) break;
                }
            if (!seen) throw new InvalidOperationException($"{spec}: the delegate type {dtype.FullName} does not resolve, and no generated code creates it over {lm.Name}");
        }
        var ctor = new MemberReference(dtype.ToTypeDefOrRef(), ".ctor",
            MethodSignature.CreateInstance(module.CorLibTypeFactory.Void, new TypeSignature[] { module.CorLibTypeFactory.Object, module.CorLibTypeFactory.IntPtr }));
        IMethodDescriptor target = lm;
        if (owner.GenericParameters.Count > 0)
        {
            var targs = new TypeSignature[owner.GenericParameters.Count];
            for (int i = 0; i < targs.Length; i++) targs[i] = new GenericParameterSignature(module, GenericParameterType.Type, i);
            target = new MemberReference(owner.MakeGenericInstanceType(owner.IsValueType, targs).ToTypeDefOrRef(), lm.Name, lm.Signature);
        }
        var end = new CilInstruction(CilOpCodes.Nop);
        var res = new List<CilInstruction>();
        if (isStatic)
        {
            var inst = owner.Fields.FirstOrDefault(f => f.IsStatic && f.Name == "<>9") ?? throw new InvalidOperationException($"{spec}: {owner.FullName} keeps no <>9 instance");
            var cf = SelfField(cache); var instf = SelfField(inst);
            res.Add(new(CilOpCodes.Ldsfld, cf)); res.Add(new(CilOpCodes.Dup)); res.Add(new(CilOpCodes.Brtrue, end.CreateLabel())); res.Add(new(CilOpCodes.Pop));
            res.Add(new(CilOpCodes.Ldsfld, instf)); res.Add(new(CilOpCodes.Ldftn, target)); res.Add(new(CilOpCodes.Newobj, ctor));
            res.Add(new(CilOpCodes.Stsfld, cf)); res.Add(new(CilOpCodes.Ldsfld, cf));
        }
        else
        {
            CilInstruction[] Owner() => new[] { new CilInstruction(CilOpCodes.Ldarg_0) }.Concat(path![..^1].Select(x => new CilInstruction(CilOpCodes.Ldfld, SelfField(x)))).ToArray();
            var cf = SelfField(cache);
            res.AddRange(Owner()); res.Add(new(CilOpCodes.Ldfld, cf)); res.Add(new(CilOpCodes.Dup)); res.Add(new(CilOpCodes.Brtrue, end.CreateLabel())); res.Add(new(CilOpCodes.Pop));
            res.AddRange(Owner()); res.AddRange(Owner()); res.Add(new(CilOpCodes.Ldftn, target)); res.Add(new(CilOpCodes.Newobj, ctor));
            res.Add(new(CilOpCodes.Stfld, cf)); res.AddRange(Owner()); res.Add(new(CilOpCodes.Ldfld, cf));
        }
        res.Add(end);
        return res.ToArray();
    }

    static CilInstruction Clone(CilInstruction i) => new(i.OpCode, i.Operand);
    // a loader sequence's copy: branches inside it (the `$` cached-delegate form) target the copies
    static IEnumerable<CilInstruction> CloneSeq(CilInstruction[] seq)
    {
        var map = new Dictionary<CilInstruction, CilInstruction>(ReferenceEqualityComparer.Instance);
        var copy = seq.Select(i => map[i] = Clone(i)).ToList();
        foreach (var c in copy)
            if (c.Operand is CilInstructionLabel { Instruction: { } t } && map.TryGetValue(t, out var nt)) c.Operand = new CilInstructionLabel(nt);
        return copy;
    }

    // wrap hooks -> the callee each replaced (by identity): anchors resolved later in the same method still count it
    static readonly Dictionary<CilInstruction, IMethodDescriptor> Wrapped = new(ReferenceEqualityComparer.Instance);
    internal static void ReleaseStatics()
    {
        Wrapped.Clear(); Wrapped.TrimExcess();
        Iterators.Clear(); Iterators.TrimExcess();
        Lambdas.Clear(); Lambdas.TrimExcess();
    }
    static object Op(CilInstruction i) => Wrapped.TryGetValue(i, out var o) ? o : i.Operand;

    // the hooked method's `this` for a static hook: ldarg.0, or in an iterator's MoveNext the state machine's <>4__this
    static IEnumerable<CilInstruction> SelfOf(MethodDefinition method)
    {
        if (Lambdas.TryGetValue(method, out var la))
        {
            if (la.ownThis) return new[] { new CilInstruction(CilOpCodes.Ldarg_0) };
            if (la.self == null) throw new InvalidOperationException("the lambda reaches no `this` (static, or its display class keeps no <>4__this)");
            return new[] { new CilInstruction(CilOpCodes.Ldarg_0) }.Concat(la.self.Select(f => new CilInstruction(CilOpCodes.Ldfld, f))).ToArray();
        }
        if (!Iterators.TryGetValue(method, out var it)) return new[] { new CilInstruction(CilOpCodes.Ldarg_0) };
        if (it.self == null) throw new InvalidOperationException("the iterator's state machine keeps no <>4__this");
        return new[] { new CilInstruction(CilOpCodes.Ldarg_0), new CilInstruction(CilOpCodes.Ldfld, it.self) };
    }

    static List<CilInstruction> HookSequence(MethodDefinition method, MethodDefinition hook, bool skip, List<CilInstruction[]> locals = null)
    {
        var body = method.CilMethodBody!;
        var returnsValue = method.Signature!.ReturnsValue;
        var seq = LoadArguments(method, hook, skip && returnsValue ? 1 : 0, locals);
        CilLocalVariable result = null;
        if (skip && returnsValue)
        {
            result = new CilLocalVariable(method.Signature.ReturnType);
            body.LocalVariables.Add(result);
            seq.Add(new CilInstruction(CilOpCodes.Ldloca, result));
        }
        seq.Add(new CilInstruction(CilOpCodes.Call, HookCallee(method, hook)));
        if (skip)
        {
            if (hook.Signature!.ReturnType.ElementType != ElementType.Boolean) throw new InvalidOperationException("an entry_skip hook returns bool");
            var go = new CilInstruction(CilOpCodes.Nop);
            seq.Add(new CilInstruction(CilOpCodes.Brfalse, go.CreateLabel()));
            if (result != null) seq.Add(new CilInstruction(CilOpCodes.Ldloc, result));
            seq.Add(new CilInstruction(CilOpCodes.Ret));
            seq.Add(go);
        }
        else if (hook.Signature!.ReturnsValue) seq.Add(new CilInstruction(CilOpCodes.Pop));
        return seq;
    }

    // where the statement that makes call #callAt begins: walking back over the instructions that push the call's arguments
    // (one straight run, nothing branches into it). -1 if that is not clear. With needEmpty: also -1 unless the evaluation stack
    // is empty there (counted from the start of the basic block) - a hook that may return needs it.
    static int ArgStart(CilMethodBody body, int callAt, bool needEmpty, bool noCalls)
    {
        var ins = body.Instructions;
        var targets = new HashSet<CilInstruction>(ReferenceEqualityComparer.Instance);
        foreach (var i in ins)
        {
            if (i.Operand is CilInstructionLabel l && l.Instruction != null) targets.Add(l.Instruction);
            if (i.Operand is IList<ICilLabel> ls) foreach (var x in ls.OfType<CilInstructionLabel>()) if (x.Instruction != null) targets.Add(x.Instruction);
        }
        foreach (var h in body.ExceptionHandlers)
            foreach (var l in new[] { h.TryStart, h.TryEnd, h.HandlerStart, h.HandlerEnd, h.FilterStart }.OfType<CilInstructionLabel>())
                if (l.Instruction != null) targets.Add(l.Instruction);
        int deficit = ins[callAt].GetStackPopCount(body), k = callAt - 1, start = callAt;
        while (deficit > 0)
        {
            if (k < 0) return -1;
            var i = ins[k];
            if (i.OpCode.FlowControl is not (CilFlowControl.Next or CilFlowControl.Call)) return -1;
            if (noCalls && i.OpCode.FlowControl == CilFlowControl.Call) return -1;
            deficit -= i.GetStackPushCount();
            if (deficit < 0) return -1;
            deficit += i.GetStackPopCount(body);
            start = k; k--;
        }
        for (int j = start + 1; j <= callAt; j++) if (targets.Contains(ins[j])) return -1;
        if (needEmpty)
        {
            int b = start;
            while (b > 0 && !targets.Contains(ins[b]) && ins[b - 1].OpCode.FlowControl is CilFlowControl.Next or CilFlowControl.Call or CilFlowControl.Meta) b--;
            int depth = 0;
            for (int j = b; j < start; j++) depth += ins[j].GetStackPushCount() - ins[j].GetStackPopCount(body);
            if (depth != 0) return -1;
        }
        return start;
    }

    static void Exit(MethodDefinition method, MethodDefinition hook, string localAnchors = "")
    {
        LongBranches(method.CilMethodBody!);
        var body = method.CilMethodBody!;
        var returnsValue = method.Signature!.ReturnsValue;
        var rets = body.Instructions.Where(i => i.OpCode.Code == CilCode.Ret).ToList();
        if (rets.Count == 0) throw new InvalidOperationException("no return");
        bool passesValue = returnsValue && hook.Signature!.ParameterTypes.Count > 0
            && Lookup.Key(hook.Signature.ParameterTypes[^1]) == Lookup.Key(method.Signature.ReturnType);
        CilLocalVariable value = null;
        // the original's locals, checked against every return before anything is inserted
        var locals = OriginalLocals(method, hook, localAnchors, passesValue ? 1 : 0, rets);
        if (returnsValue) { value = new CilLocalVariable(method.Signature.ReturnType); body.LocalVariables.Add(value); }
        foreach (var ret in rets)
        {
            var seq = new List<CilInstruction>();
            if (returnsValue) seq.Add(new CilInstruction(CilOpCodes.Stloc, value));
            seq.AddRange(LoadArguments(method, hook, passesValue ? 1 : 0, locals));
            if (passesValue) seq.Add(new CilInstruction(CilOpCodes.Ldloc, value));
            seq.Add(new CilInstruction(CilOpCodes.Call, hook));
            if (returnsValue)
            {
                if (!passesValue || !hook.Signature!.ReturnsValue)
                {
                    if (hook.Signature!.ReturnsValue) seq.Add(new CilInstruction(CilOpCodes.Pop));
                    seq.Add(new CilInstruction(CilOpCodes.Ldloc, value));
                }
            }
            else if (hook.Signature!.ReturnsValue) seq.Add(new CilInstruction(CilOpCodes.Pop));
            seq.Add(new CilInstruction(CilOpCodes.Ret));
            ReplaceInPlace(body, ret, seq);
        }
    }

    // Name#n or Type::Name#n: the n-th call / callvirt / newobj (".ctor:Type") to it, in instruction order
    static void AtCall(MethodDefinition method, string anchor, MethodDefinition hook, string how, string localAnchors = "")
    {
        // `~in_condition` at the end: a before / before_skip anchor that is meant to sit after an earlier operand of its statement
        // (AnchorGuard); without it, such an anchor is refused
        bool inCondition = anchor.EndsWith(AnchorGuard.Marker);
        if (inCondition)
        {
            if (how is not ("before" or "before_skip")) throw new InvalidOperationException($"anchor {anchor}: {AnchorGuard.Marker} only marks before_call / before_call_skip");
            anchor = anchor[..^AnchorGuard.Marker.Length];
        }
        string Guard(int site, CilInstruction at) => inCondition ? null : AnchorGuard.ShortCircuit(method.CilMethodBody!, site, at) is { } why
            ? $"anchor {anchor}: {why}. Anchor the statement's first operand, or end the anchor with {AnchorGuard.Marker} if the source has our lines inside that condition"
            : null;
        LongBranches(method.CilMethodBody!);
        var body = method.CilMethodBody!;
        // A||B||...: a statement start by its first call, else by a call that encloses it (before / before_skip only): the first
        // alternative that places, an enclosing one only where its statement start is clear
        CilInstruction call = null; bool alternative = false;
        var alts = anchor.Split("||");
        if (alts.Length > 1 && how is not ("before" or "before_skip")) throw new InvalidOperationException("alternative anchors only start a statement");
        for (int a = 0; a < alts.Length && call == null; a++)
        {
            try
            {
                var c = FindCall(body, alts[a], method.Name!);
                if (a > 0 && ArgStart(body, At(body, c), needEmpty: how == "before_skip", noCalls: false) < 0) continue;
                call = c; alternative = a > 0; anchor = alts[a];
            }
            catch (InvalidOperationException) when (a < alts.Length - 1) { }
        }
        if (call == null) throw new InvalidOperationException($"anchor {alts[0]}: no alternative places the statement start");
        var callee = call.Operand as IMethodDescriptor;   // null: a field store (=Field anchor): after it, or where its statement begins
        if (callee == null && how == "wrap" && call.OpCode.Code is CilCode.Ldfld or CilCode.Ldsfld && call.Operand is IFieldDescriptor bf)
        {   // a getter IL2CPP inlined to its auto-property's backing field read (get_P -> ldfld <P>k__BackingField): the hook takes the
            // object (an instance field) and returns the value, as the getter call would
            int fa = call.OpCode.Code == CilCode.Ldfld ? 1 : 0, hpf = hook.Signature!.ParameterTypes.Count - (localAnchors.Length == 0 ? 0 : localAnchors.Split(';').Length);
            if (Lookup.Key(hook.Signature.ReturnType) != Lookup.Key(bf.Signature!.FieldType)) throw new InvalidOperationException($"anchor {anchor}: the hook returns {hook.Signature.ReturnType.FullName}, the field is {bf.Signature.FieldType.FullName}");
            var fl = OriginalLocals(method, hook, localAnchors, 0, new[] { call }, firstParam: hpf);
            var fseq = new List<CilInstruction>();
            if (hpf == fa + 1) fseq.AddRange(SelfOf(method));
            else if (hpf != fa) throw new InvalidOperationException($"wrap hook takes {hpf} parameters, the inlined getter passes {fa}");
            foreach (var v in fl) fseq.AddRange(CloneSeq(v));
            fseq.Add(new CilInstruction(CilOpCodes.Call, hook));
            ReplaceInPlace(body, call, fseq);
            return;
        }
        if (callee == null && how == "wrap") throw new InvalidOperationException($"anchor {anchor}: a field store cannot be wrapped");
        // before a store statement: where its value's evaluation begins - a straight run, else refused (right at the store would run
        // the hook after the value is computed)
        bool storeAnchor = callee == null || anchor.StartsWith("set_");
        if (storeAnchor && how == "before" && ArgStart(body, At(body, call), needEmpty: false, noCalls: true) < 0)
            throw new InvalidOperationException($"anchor {anchor}: no clear start of the store statement (its value is computed across branches or with calls)");
        int nLocals = localAnchors.Length == 0 ? 0 : localAnchors.Split(';').Length;
        if (how == "wrap")
        {
            // a newobj: the hook takes the constructor's arguments and returns the object (newobj pushes one value: the reference / struct)
            bool newobj = call.OpCode.Code == CilCode.Newobj;
            // a struct initialized in place (ldloca V; args; call T::.ctor): the hook makes the value from the arguments, stobj stores it
            bool inPlace = !newobj && callee.Name == ".ctor";
            if (inPlace && callee.DeclaringType is not ITypeDefOrRef) throw new InvalidOperationException($"anchor {anchor}: in-place constructor of an unnamed type");
            int stackArgs = callee.Signature!.ParameterTypes.Count + (callee.Signature.HasThis && !newobj && !inPlace ? 1 : 0);
            int hp = hook.Signature!.ParameterTypes.Count - nLocals;
            var locals = OriginalLocals(method, hook, localAnchors, 0, new[] { call }, firstParam: hp);
            var seq = new List<CilInstruction>();
            if (hp == stackArgs + 1) seq.AddRange(SelfOf(method));
            // + the caller's self and all its parameters (an instance method, not a lambda / iterator body): the source replaced an
            // expression around the call with one that also reads the caller's arguments
            else if (!method.IsStatic && method.Parameters.Count > 0 && hp == stackArgs + 1 + method.Parameters.Count
                && !Lambdas.ContainsKey(method) && !Iterators.ContainsKey(method))
            {
                seq.AddRange(SelfOf(method));
                foreach (var p in method.Parameters) seq.Add(new CilInstruction(CilOpCodes.Ldarg, p));
            }
            else if (hp != stackArgs) throw new InvalidOperationException($"wrap hook takes {hp} parameters, the call passes {stackArgs}");
            foreach (var v in locals) seq.AddRange(CloneSeq(v));
            var hookCall = new CilInstruction(CilOpCodes.Call, hook);
            seq.Add(hookCall);
            if (inPlace)
            {
                if (!hook.Signature!.ReturnsValue || hook.Signature.ReturnType.FullName != callee.DeclaringType!.FullName)
                    throw new InvalidOperationException($"anchor {anchor}: the hook must return the struct {callee.DeclaringType!.FullName}");
                seq.Add(new CilInstruction(CilOpCodes.Stobj, (ITypeDefOrRef)callee.DeclaringType!));
            }
            ReplaceInPlace(body, call, seq);
            // the hook still counts as the call it replaced for the method's later anchors (a second wrap of the same name)
            Wrapped[seq.Count == 1 ? call : hookCall] = callee!;
            return;
        }
        if (how == "before_skip")
        {   // the hook may return from the method: it goes where the statement begins (empty stack, nothing evaluated yet)
            int start = ArgStart(body, At(body, call), needEmpty: true, noCalls: !alternative);
            if (start < 0) throw new InvalidOperationException($"anchor {anchor}: no clear statement start before the call (arguments evaluated with calls or across branches)");
            if (Guard(start, call) is { } refusedSkip) throw new InvalidOperationException(refusedSkip);
            var locals = OriginalLocals(method, hook, localAnchors, method.Signature!.ReturnsValue ? 1 : 0, new[] { body.Instructions[start] });
            InsertBefore(body, start, HookSequence(method, hook, skip: true, locals));
            return;
        }
        int at0 = how == "before" ? ArgStart(body, At(body, call), needEmpty: false, noCalls: false) : -1;
        if (how == "before" && at0 < 0) at0 = At(body, call);
        if (how == "before" && Guard(at0, call) is { } refused) throw new InvalidOperationException(refused);
        // after: the hook runs right after the call, so what dominates the call dominates it
        var hookLocals = OriginalLocals(method, hook, localAnchors, 0, new[] { how == "before" ? body.Instructions[at0] : call });
        var hookSeq = LoadArguments(method, hook, 0, hookLocals);
        hookSeq.Add(new CilInstruction(CilOpCodes.Call, hook));
        if (hook.Signature!.ReturnsValue) hookSeq.Add(new CilInstruction(CilOpCodes.Pop));
        if (how == "before")
            // before the call's arguments are evaluated when that is clear (as the source has it), else right before the call
            InsertBefore(body, at0, hookSeq);
        else
            body.Instructions.InsertRange(At(body, call) + 1, hookSeq);
    }

    // insert_yield <key>@MoveNext <anchor> <hook> [locals]: a `yield return` / `while (c) yield return v;`
    // our source inserts into an iterator, cut into the generated MoveNext at the START of the anchored statement P (empty stack, no
    // call evaluated yet). `bool hook(self?, locals..., int k, out object value)` runs at P: false -> P runs (the generated body's
    // own behaviour exactly; only the site's private counter is reset); true -> <>2__current = value, the IL locals live at P are
    // spilled to added fields, <>1__state = a fresh state NEW, return true. A dispatch prepended at offset 0 resumes state NEW:
    // state = -1 (csc's resume pattern), the spilled locals restored, back to the hook (k counts the yields in a row: `k == 0` is
    // one yield, a test is a loop). Refused: not an iterator MoveNext, a generic state machine, P inside an exception region, a
    // byref / pinned local live at P, an unresolved branch (liveness not computable), a state number already in use.
    static void InsertYield(MethodDefinition method, string anchor, MethodDefinition hook, string localAnchors)
    {
        if (!Iterators.ContainsKey(method)) throw new InvalidOperationException("insert_yield: the target is not an iterator's MoveNext (<key>@MoveNext)");
        var smType = method.DeclaringType!;
        if (smType.GenericParameters.Count > 0 || smType.DeclaringType?.GenericParameters.Count > 0)
            throw new InvalidOperationException("insert_yield: a generic state machine (its fields need instantiated references)");
        var state = smType.Fields.FirstOrDefault(f => f.Name == "<>1__state") ?? throw new InvalidOperationException("insert_yield: no <>1__state");
        var current = smType.Fields.FirstOrDefault(f => f.Name == "<>2__current") ?? throw new InvalidOperationException("insert_yield: no <>2__current");
        if (method.Signature!.ReturnType.ElementType != ElementType.Boolean) throw new InvalidOperationException("insert_yield: MoveNext does not return bool");
        var hs = hook.Signature!;
        var pts = hs.ParameterTypes;
        if (hs.ReturnType.ElementType != ElementType.Boolean || pts.Count < 2 || pts[^2].ElementType != ElementType.I4
            || pts[^1] is not ByReferenceTypeSignature { BaseType.ElementType: ElementType.Object })
            throw new InvalidOperationException("insert_yield: the hook is bool hook(self?, locals..., int k, out object value)");
        LongBranches(method.CilMethodBody!);
        var body = method.CilMethodBody!;
        var ins = body.Instructions;
        var call = FindCall(body, anchor, method.Name!);
        int start = ArgStart(body, At(body, call), needEmpty: true, noCalls: true);
        if (start < 0) throw new InvalidOperationException($"insert_yield {anchor}: no clear statement start (empty stack, no call evaluated)");
        var index = new Dictionary<CilInstruction, int>(ReferenceEqualityComparer.Instance);
        for (int i = 0; i < ins.Count; i++) index[ins[i]] = i;
        int Idx(ICilLabel l, int ifNull) => l == null ? ifNull : l is CilInstructionLabel il && il.Instruction != null && index.TryGetValue(il.Instruction, out var t) ? t
            : throw new InvalidOperationException("insert_yield: an unresolved label (liveness not computable)");
        foreach (var h in body.ExceptionHandlers)
        {
            bool In(ICilLabel a, ICilLabel b) => a != null && start >= Idx(a, ins.Count) && start < Idx(b, ins.Count);
            if (In(h.TryStart, h.TryEnd) || In(h.HandlerStart, h.HandlerEnd) || h.FilterStart != null && In(h.FilterStart, h.HandlerStart))
                throw new InvalidOperationException($"insert_yield {anchor}: the statement is inside an exception region");
        }
        var locals = OriginalLocals(method, hook, localAnchors, 2, new[] { ins[start] });
        var live = LiveLocals(body, start);
        foreach (var v in locals.SelectMany(x => x)) if (v.IsLdloc() || v.OpCode.Code is CilCode.Ldloca or CilCode.Ldloca_S) live.Add(v.GetLocalVariable(body.LocalVariables));
        foreach (var v in live)
            if (v.VariableType is ByReferenceTypeSignature or PinnedTypeSignature)
                throw new InvalidOperationException($"insert_yield {anchor}: local V_{v.Index} ({v.VariableType.FullName}) is live across the yield and cannot live in a field");
        int site = smType.Fields.Count(f => f.Name!.ToString().StartsWith("<>graft_y") && f.Name.ToString().EndsWith("_k"));
        int NEW = 0x4E590000 + site;
        foreach (var m in smType.Methods)
            if (m.CilMethodBody != null && m.CilMethodBody.Instructions.Any(i => i.OpCode.Code is CilCode.Ldc_I4 or CilCode.Ldc_I4_S && Convert.ToInt32(i.Operand) == NEW))
                throw new InvalidOperationException($"insert_yield: state {NEW:X} is in use");
        // the hook's arguments checked too (an instance hook is refused here) before anything changes
        var seq = LoadArguments(method, hook, 2, locals);
        // (all checks done: from here the type and the body change)
        var f32 = method.DeclaringModule!.CorLibTypeFactory;
        var kField = new FieldDefinition($"<>graft_y{site}_k", FieldAttributes.Assembly, new FieldSignature(f32.Int32));
        smType.Fields.Add(kField);
        var spill = new List<(CilLocalVariable v, FieldDefinition f)>();
        foreach (var v in live.OrderBy(v => v.Index))
        {
            var f = new FieldDefinition($"<>graft_y{site}_V{v.Index}", FieldAttributes.Assembly, new FieldSignature(v.VariableType));
            smType.Fields.Add(f); spill.Add((v, f));
        }
        var tmp = new CilLocalVariable(f32.Object);
        body.LocalVariables.Add(tmp);
        var done = new CilInstruction(CilOpCodes.Ldarg_0);
        seq.Add(new CilInstruction(CilOpCodes.Ldarg_0)); seq.Add(new CilInstruction(CilOpCodes.Ldfld, kField));
        seq.Add(new CilInstruction(CilOpCodes.Ldloca, tmp));
        seq.Add(new CilInstruction(CilOpCodes.Call, HookCallee(method, hook)));
        seq.Add(new CilInstruction(CilOpCodes.Brfalse, done.CreateLabel()));
        seq.Add(new CilInstruction(CilOpCodes.Ldarg_0)); seq.Add(new CilInstruction(CilOpCodes.Ldloc, tmp)); seq.Add(new CilInstruction(CilOpCodes.Stfld, current));
        seq.Add(new CilInstruction(CilOpCodes.Ldarg_0)); seq.Add(new CilInstruction(CilOpCodes.Ldarg_0)); seq.Add(new CilInstruction(CilOpCodes.Ldfld, kField));
        seq.Add(new CilInstruction(CilOpCodes.Ldc_I4_1)); seq.Add(new CilInstruction(CilOpCodes.Add)); seq.Add(new CilInstruction(CilOpCodes.Stfld, kField));
        foreach (var (v, f) in spill) { seq.Add(new CilInstruction(CilOpCodes.Ldarg_0)); seq.Add(new CilInstruction(CilOpCodes.Ldloc, v)); seq.Add(new CilInstruction(CilOpCodes.Stfld, f)); }
        seq.Add(new CilInstruction(CilOpCodes.Ldarg_0)); seq.Add(new CilInstruction(CilOpCodes.Ldc_I4, NEW)); seq.Add(new CilInstruction(CilOpCodes.Stfld, state));
        seq.Add(new CilInstruction(CilOpCodes.Ldc_I4_1)); seq.Add(new CilInstruction(CilOpCodes.Ret));
        seq.Add(done); seq.Add(new CilInstruction(CilOpCodes.Ldc_I4_0)); seq.Add(new CilInstruction(CilOpCodes.Stfld, kField));
        InsertBefore(body, start, seq);
        var siteHead = ins[start];   // (InsertBefore reuses P's instruction object for the sequence's head: branches to P reach the hook)
        var first = ins[0];
        var pro = new List<CilInstruction>
        {
            new(CilOpCodes.Ldarg_0), new(CilOpCodes.Ldfld, state), new(CilOpCodes.Ldc_I4, NEW), new(CilOpCodes.Bne_Un, first.CreateLabel()),
            new(CilOpCodes.Ldarg_0), new(CilOpCodes.Ldc_I4_M1), new(CilOpCodes.Stfld, state),
        };
        foreach (var (v, f) in spill) { pro.Add(new(CilOpCodes.Ldarg_0)); pro.Add(new(CilOpCodes.Ldfld, f)); pro.Add(new(CilOpCodes.Stloc, v)); }
        pro.Add(new(CilOpCodes.Br, siteHead.CreateLabel()));
        ins.InsertRange(0, pro);
    }

    // the IL locals live at instruction `at`: read on some path from it before being written (ldloca counts as a read - its address
    // may be read through). Successors: fall-through, branch / switch targets, every handler (and filter) start from each
    // instruction of its try, endfinally / endfilter -> every leave target (a superset). Throws when a label does not resolve or the
    // body uses jmp - liveness is then unknown, never guessed.
    static HashSet<CilLocalVariable> LiveLocals(CilMethodBody body, int at)
    {
        var ins = body.Instructions; int n = ins.Count, L = body.LocalVariables.Count, W = (L + 63) / 64;
        var index = new Dictionary<CilInstruction, int>(ReferenceEqualityComparer.Instance);
        for (int i = 0; i < n; i++) index[ins[i]] = i;
        int T(ICilLabel l) => l is CilInstructionLabel il && il.Instruction != null && index.TryGetValue(il.Instruction, out var t) ? t
            : throw new InvalidOperationException("liveness: an unresolved branch target");
        var succ = new List<int>[n];
        var leaveTargets = new List<int>();
        for (int i = 0; i < n; i++)
        {
            var x = ins[i]; succ[i] = new List<int>();
            if (x.OpCode.Code == CilCode.Jmp) throw new InvalidOperationException("liveness: jmp");
            if (x.Operand is ICilLabel l) succ[i].Add(T(l));
            if (x.Operand is IList<ICilLabel> ls) foreach (var y in ls) succ[i].Add(T(y));
            if (x.OpCode.Code is CilCode.Leave or CilCode.Leave_S) leaveTargets.Add(T((ICilLabel)x.Operand!));
            if (x.OpCode.FlowControl is not (CilFlowControl.Branch or CilFlowControl.Return or CilFlowControl.Throw) && i + 1 < n) succ[i].Add(i + 1);
        }
        for (int i = 0; i < n; i++) if (ins[i].OpCode.Code is CilCode.Endfinally or CilCode.Endfilter) succ[i].AddRange(leaveTargets);
        foreach (var h in body.ExceptionHandlers)
        {
            int ts = T(h.TryStart!), te = h.TryEnd is CilInstructionLabel { Instruction: null } || h.TryEnd == null ? n : T(h.TryEnd);
            for (int i = ts; i < te; i++)
            {
                if (h.HandlerStart != null) succ[i].Add(T(h.HandlerStart));
                if (h.FilterStart != null) succ[i].Add(T(h.FilterStart));
            }
        }
        var use = new ulong[n * W]; var def = new ulong[n * W];
        for (int i = 0; i < n; i++)
        {
            var x = ins[i];
            if (x.IsLdloc() || x.OpCode.Code is CilCode.Ldloca or CilCode.Ldloca_S) { int v = x.GetLocalVariable(body.LocalVariables).Index; use[i * W + v / 64] |= 1UL << (v % 64); }
            else if (x.IsStloc()) { int v = x.GetLocalVariable(body.LocalVariables).Index; def[i * W + v / 64] |= 1UL << (v % 64); }
        }
        var liveIn = new ulong[n * W];
        var outv = new ulong[W];
        for (bool changed = true; changed;)
        {
            changed = false;
            for (int i = n - 1; i >= 0; i--)
            {
                Array.Clear(outv);
                foreach (var s in succ[i]) for (int w = 0; w < W; w++) outv[w] |= liveIn[s * W + w];
                for (int w = 0; w < W; w++)
                {
                    var nv = use[i * W + w] | (outv[w] & ~def[i * W + w]);
                    if (nv != liveIn[i * W + w]) { liveIn[i * W + w] = nv; changed = true; }
                }
            }
        }
        var result = new HashSet<CilLocalVariable>();
        for (int v = 0; v < L; v++) if ((liveIn[at * W + v / 64] >> (v % 64) & 1) != 0) result.Add(body.LocalVariables[v]);
        return result;
    }

    // the call an anchor names (see AtCall)
    static CilInstruction FindCall(CilMethodBody body, string anchor, string methodName)
    {
        // Explicit read/index anchors are for inlined expressions that have no surviving accessor call. Keep the ordinal
        // total mandatory: a new read must fail rather than silently move a conditional value hook to another expression.
        if (anchor.StartsWith("ldfld:") || anchor.StartsWith("ldsfld:") || anchor.StartsWith("ldelema:"))
        {
            int colon = anchor.IndexOf(':'), hash1 = anchor.LastIndexOf('#');
            if (hash1 < colon || !anchor[(hash1 + 1)..].Contains('/'))
                throw new InvalidOperationException("a read/index anchor requires #ordinal/total: " + anchor);
            string opname = anchor[..colon], member = anchor[(colon + 1)..hash1];
            var kn1 = anchor[(hash1 + 1)..].Split('/');
            int ord1 = int.Parse(kn1[0]), total1 = int.Parse(kn1[1]);
            bool Match(CilInstruction i)
            {
                if (opname == "ldelema") return i.OpCode.Code == CilCode.Ldelema && i.Operand is ITypeDefOrRef t
                    && (t.FullName == member || t.Name == member);
                int split = member.LastIndexOf("::", StringComparison.Ordinal);
                return split > 0 && i.OpCode.Code == (opname == "ldfld" ? CilCode.Ldfld : CilCode.Ldsfld)
                    && i.Operand is IFieldDescriptor f && f.Name == member[(split + 2)..]
                    && (f.DeclaringType?.FullName == member[..split] || f.DeclaringType?.Name == member[..split]);
            }
            var reads = Linear(body).Where(Match).ToList();
            if (ord1 < 0 || total1 != reads.Count || ord1 >= reads.Count)
                throw new InvalidOperationException($"anchor {anchor}: the generated body has {reads.Count} such reads");
            return reads[ord1];
        }
        // Name#n/total@k|a,b,Name,c...[|targets]: the original's calls in evaluation order (and their targets Type/argc), the
        // anchored one's index k among them; Name#n/total$Type/argc: the only call of that name, with its target
        int ctxIndex = -1; string[] ctxSeq = null, ctxKeys = null; string ownKey = null;
        var fullAnchor = anchor;
        string domTok = null;
        if (anchor.Contains("~dom=")) { domTok = anchor[(anchor.IndexOf("~dom=") + 5)..]; anchor = anchor[..anchor.IndexOf("~dom=")]; }
        if (anchor.Contains('@'))
        {
            var ctx = anchor[(anchor.IndexOf('@') + 1)..].Split('|');
            anchor = anchor[..anchor.IndexOf('@')];
            ctxIndex = int.Parse(ctx[0]); ctxSeq = ctx[1].Split(',');
            if (ctx.Length > 2) { ctxKeys = ctx[2].Split(','); ownKey = ctxKeys[ctxIndex]; }
        }
        else if (anchor.Contains('$')) { ownKey = anchor[(anchor.IndexOf('$') + 1)..]; anchor = anchor[..anchor.IndexOf('$')]; }
        var hash = anchor.LastIndexOf('#');
        var name = hash < 0 ? anchor : anchor[..hash];
        // Name#n/total: the n-th of `total` calls to Name the original makes (in evaluation order) - a different count in the
        // generated body (IL2CPP inlined one, the generator lost one) would silently shift the anchor, so it is refused
        int? total = null;
        var ord = hash < 0 ? "0" : anchor[(hash + 1)..];
        if (ord.Contains('/')) { total = int.Parse(ord[(ord.IndexOf('/') + 1)..]); ord = ord[..ord.IndexOf('/')]; }
        int n = int.Parse(ord);
        string typeName = null;
        if (name.Contains("::")) { typeName = name[..name.IndexOf("::")]; name = name[(name.IndexOf("::") + 2)..]; }
        bool ctor = name.StartsWith(".ctor:");
        // the generated body's blocks are not in source order (IL2CPP / Cpp2IL lay them out anew): calls are counted along the
        // control flow (depth first from the entry, fall-through first)
        var linear = Linear(body);
        // (=Field: the store to a field of that name - an anchor after an assignment statement)
        bool Named(CilInstruction i, string nm) => nm.StartsWith("=&") ? i.OpCode.Code is CilCode.Stfld && i.Operand is IFieldDescriptor fh
                && (fh.Name == nm[2..] || System.Text.RegularExpressions.Regex.IsMatch(fh.Name!, "^<" + System.Text.RegularExpressions.Regex.Escape(nm[2..]) + @">5__\d+$"))
            : nm.StartsWith('=') ? i.OpCode.Code is CilCode.Stfld or CilCode.Stsfld && i.Operand is IFieldDescriptor f && f.Name == nm[1..]
            : nm.StartsWith("op:") ? IntegerOp(body, i, nm[3..])
            : i.OpCode.Code is CilCode.Call or CilCode.Callvirt or CilCode.Newobj && Op(i) is IMethodDescriptor d
            && (nm.StartsWith(".ctor:") ? d.Name == ".ctor" && d.DeclaringType?.Name == nm[6..] : d.Name == nm);
        var calls = linear.Where(i => Named(i, name) && (typeName == null || name.StartsWith('=') || name.StartsWith("op:") || ((IMethodDescriptor)Op(i)!).DeclaringType?.Name == typeName
            || ((IMethodDescriptor)Op(i)!).DeclaringType?.FullName == typeName)).ToList();
        // get_P / set_P that IL2CPP inlined to its auto-property's backing field: every one of them (none left as calls)
        // (also a plain method IL2CPP inlined the same way - PokeParty.GetMemberCount() = a field read: when the anchor names its type
        // ($Type/argc) and that type's method of the name is such a trivial reader)
        bool accessorName = name.StartsWith("get_") || name.StartsWith("set_");
        string ownType = ownKey != null && ownKey != "?" && ownKey.Contains('/') ? ownKey[..ownKey.IndexOf('/')] : null;
        if (calls.Count == 0 && typeName == null && !name.StartsWith('=') && !name.StartsWith("op:") && !ctor && (accessorName || ownType != null))
        {
            var bfName = accessorName ? "<" + name[4..] + ">k__BackingField" : "\0";
            bool get = !name.StartsWith("set_");
            // the fields such an accessor reads / writes when its generated body is only that (ldsfld F; ret / ldarg.0; ldfld F; ret /
            // ldarg.0; ldarg.1; stfld F; ret ...): what IL2CPP inlined in its place
            var trivial = new HashSet<string>();
            foreach (var t in body.Owner.DeclaringModule!.GetAllTypes())
                foreach (var m in t.Methods.Where(m => m.Name == name && m.CilMethodBody != null && (accessorName || t.Name == ownType)))
                {
                    var ops = m.CilMethodBody!.Instructions.Where(x => x.OpCode.Code is not (CilCode.Nop or CilCode.Br or CilCode.Br_S)).ToList();
                    var fi = ops.Where(x => x.Operand is IFieldDescriptor).ToList();
                    bool plain = ops.Count <= 4 && fi.Count == 1 && ops[^1].OpCode.Code == CilCode.Ret
                        && ops.All(x => x.IsLdarg() || x.OpCode.Code is CilCode.Ret || ReferenceEquals(x, fi[0]))
                        && (get ? fi[0].OpCode.Code is CilCode.Ldfld or CilCode.Ldsfld : fi[0].OpCode.Code is CilCode.Stfld or CilCode.Stsfld);
                    if (plain) trivial.Add(((IFieldDescriptor)fi[0].Operand!).FullName);
                }
            var fields = linear.Where(i => (get ? i.OpCode.Code is CilCode.Ldfld or CilCode.Ldsfld : i.OpCode.Code is CilCode.Stfld or CilCode.Stsfld)
                && i.Operand is IFieldDescriptor f && (f.Name == bfName || trivial.Contains(f.FullName))).ToList();
            if (Environment.GetEnvironmentVariable("GRAFT_DEBUG_ANCHOR") == methodName) Console.Error.WriteLine($"accessor {name}: {fields.Count} field accesses ({bfName}; trivial {string.Join(",", trivial)}), linear {linear.Count}: " + string.Join(" ", linear.Where(i => i.Operand is IFieldDescriptor).Select(i => i.OpCode.Mnemonic + ":" + ((IFieldDescriptor)i.Operand!).Name)));
            if (fields.Count > 0 && (total == null || fields.Count == total) && n < fields.Count) return fields[n];
        }
        if (total != null && calls.Count != total || n >= calls.Count)
        {
            // IL2CPP inlined some of them (or the generator lost one): match by the call's target instead
            if (ownKey != null && ownKey != "?" && !name.StartsWith('=') && !name.StartsWith(".ctor:") && !name.StartsWith("op:"))
                return ByTarget(body, linear, name, ownKey, n, ctxIndex, ctxSeq, ctxKeys, fullAnchor, domTok);
            throw new InvalidOperationException($"anchor {anchor}: the generated body makes {calls.Count} such calls, the original {total}");
        }
        var call = calls[n];
        if (calls.Count > 1 && ctxSeq != null)
        {
            // several candidates: align the source's call sequence with the generated one (along the control flow, calls whose
            // names the source has; IL2CPP may have inlined some) and take the call aligned with the anchored one
            var names = ctxSeq.ToHashSet();
            var seq = linear.Where(i => i.OpCode.Code is CilCode.Call or CilCode.Callvirt or CilCode.Newobj && Op(i) is IMethodDescriptor d && names.Contains(d.Name!)).ToList();
            var aligned = Align(ctxSeq, seq.Select(i => ((IMethodDescriptor)Op(i)!).Name!.ToString()).ToArray());
            if (Environment.GetEnvironmentVariable("GRAFT_DEBUG_ANCHOR") is { } dbg && methodName == dbg)
                Console.Error.WriteLine("seq: " + string.Join(" ", seq.Select(i => At(body, i) + ":" + ((IMethodDescriptor)i.Operand!).Name)) + "\nsrc: " + string.Join(" ", ctxSeq) + $" k={ctxIndex}");
            if (!aligned.TryGetValue(ctxIndex, out var j) || !calls.Any(c => ReferenceEquals(c, seq[j])))
            {
                if (ownKey != null && ownKey != "?") return ByTarget(body, linear, name, ownKey, n, ctxIndex, ctxSeq, ctxKeys, fullAnchor, domTok);
                throw new InvalidOperationException($"anchor {anchor}: the source's call sequence does not align the anchored call with a generated one - ambiguous");
            }
            call = seq[j];
        }
        return call;
    }

    // a call's target as the porter writes it: the declaring type's name (generic arguments left out) and the parameter count
    static string TargetKey(IMethodDescriptor d)
    {
        ITypeDescriptor t = d.DeclaringType switch { TypeSpecification { Signature: GenericInstanceTypeSignature g } => g.GenericType, var x => x };
        return t?.Name + "/" + (d.Signature?.ParameterTypes.Count ?? -1);
    }

    // the anchored call when counting by name does not hold: (1) the calls of that name AND target - as many as the source makes
    // of that target -> the same ordinal; (2) else the source's calls (name:target) aligned with the generated ones along the flow;
    // the anchored call must land on a call of its target. Refused when neither places it.
    static CilInstruction ByTarget(CilMethodBody body, List<CilInstruction> linear, string name, string ownKey, int n, int ctxIndex, string[] ctxSeq, string[] ctxKeys,
        string anchor, string domTok)
    {
        bool IsCall(CilInstruction i) => i.OpCode.Code is CilCode.Call or CilCode.Callvirt && Op(i) is IMethodDescriptor;
        string Tok(CilInstruction i) { var d = (IMethodDescriptor)Op(i)!; return d.Name + ":" + TargetKey(d); }
        var own = name + ":" + ownKey;
        var gen = linear.Where(i => IsCall(i) && Tok(i) == own).ToList();
        // the source's calls of this target and the anchored one's ordinal among them
        int srcCount = 1, ord = 0;
        if (ctxSeq != null && ctxKeys != null)
        {
            var srcIdx = Enumerable.Range(0, ctxSeq.Length).Where(k => ctxSeq[k] + ":" + ctxKeys[k] == own).ToList();
            srcCount = srcIdx.Count; ord = srcIdx.IndexOf(ctxIndex);
        }
        // (1) the only call of that target on both sides
        if (gen.Count == 1 && srcCount == 1) return gen[0];
        // (2) the call the source always makes before it (~dom, unique there): of the candidates, the one it dominates here
        if (domTok != null)
        {
            var d = linear.Where(i => IsCall(i) && Tok(i) == domTok).ToList();
            if (d.Count == 1)
            {
                var under = gen.Where(g => Dominates(body, d[0], g)).ToList();
                if (under.Count == 1 && (srcCount == 1 || ord == srcCount - 1 || gen.Count(g => !under.Contains(g)) == srcCount - 1)) return under[0];
            }
        }
        if (ctxSeq != null && ctxKeys != null)
        {
            var src = Enumerable.Range(0, ctxSeq.Length).Select(k => ctxSeq[k] + ":" + ctxKeys[k]).ToArray();
            var toks = src.ToHashSet();
            var seq = linear.Where(i => IsCall(i) && toks.Contains(Tok(i))).ToList();
            var aligned = Align(src, seq.Select(Tok).ToArray());
            if (aligned.TryGetValue(ctxIndex, out var j) && Tok(seq[j]) == own)
            {
                // unambiguous: no other alignment of equal length could move it (the call is the only one of its target, or every
                // generated call of that target is matched)
                if (gen.Count == 1 || gen.All(g => aligned.Values.Any(v => ReferenceEquals(seq[v], g)))) return seq[j];
            }
        }
        throw new InvalidOperationException($"anchor {anchor.Split('@')[0]}: by target {own}: the generated body makes {gen.Count} such calls, the original {srcCount} - not placed");
    }

    // the generated locals holding the original's locals a hook reads (Descriptor.Locals): for each anchor, the local its call's
    // result is stored to right after the call. Refused unless that local is stored once, its address is taken only for a read
    // (ldfld / a getter call), the store dominates every site the hook runs at, and its type is the hook parameter's (the
    // parameters from `firstParam` on; by default after self and the method's parameters, before `reserved` trailing ones)
    static List<CilInstruction[]> OriginalLocals(MethodDefinition method, MethodDefinition hook, string anchors, int reserved,
        IEnumerable<CilInstruction> sites, int firstParam = -1)
    {
        var list = new List<CilInstruction[]>();
        if (string.IsNullOrEmpty(anchors)) return list;
        var body = method.CilMethodBody!;
        var ins = body.Instructions;
        var parts = anchors.Split(';');
        var pts = hook.Signature!.ParameterTypes;
        if (firstParam < 0) firstParam = pts.Count - reserved - parts.Length;
        if (firstParam < 0) throw new InvalidOperationException($"hook {hook.Name} takes {pts.Count} parameters, fewer than its {parts.Length} locals");
        for (int j = 0; j < parts.Length; j++)
        {
            // A//B: alternatives (an iterator's hoisted field, else the local's next use): the first that resolves
            if (parts[j].Contains("//"))
            {
                Exception last = null; CilInstruction[] got = null;
                foreach (var alt in parts[j].Split("//"))
                {
                    try { got = OriginalLocals(method, hook, alt, 0, sites, firstParam + j)[0]; break; }
                    catch (InvalidOperationException e) { last = e; }
                }
                if (got == null) throw last!;
                list.Add(got); continue;
            }
            if (parts[j].StartsWith("%>"))
            {   // the local a LATER use's call loads as its argument (by value): %><call anchor>%%<slot>; every hook site reaches that
                // load, and no store / address of the local lies on a path from the site to it
                var sep1 = parts[j].LastIndexOf("%%", StringComparison.Ordinal);
                var nc = FindCall(body, parts[j][2..sep1], method.Name!);
                int slot1 = int.Parse(parts[j][(sep1 + 2)..]);
                int nn = nc.OpCode.Code == CilCode.Ldelema ? 2 : CallInputCount(nc);
                if (slot1 < 0 || slot1 >= nn) throw new InvalidOperationException("a later-use slot is outside the operand list");
                int nprod = ArgProducer(body, At(body, nc), nn - 1 - slot1);
                if (nprod < 0 || !ins[nprod].IsLdloc()) throw new InvalidOperationException($"{parts[j].Split("%%")[0]}: the later use's argument is not loaded straight from a local");
                var nv = ins[nprod].GetLocalVariable(body.LocalVariables);
                // An array index can be an int32 alias assigned only after the hook (after its bounds test). Follow only
                // proven identity copies, never arithmetic/truncation, to the value already available at the hook site.
                if (nc.OpCode.Code == CilCode.Ldelema)
                {
                    var src = FutureIndexLocal(body, ins[nprod], pts[firstParam + j], sites);
                    nv = src.GetLocalVariable(body.LocalVariables); nprod = At(body, src);
                }
                if (Lookup.Key(nv.VariableType) != Lookup.Key(pts[firstParam + j]))
                    throw new InvalidOperationException($"local through a later use: the generated local is {nv.VariableType.FullName}, the hook takes {pts[firstParam + j].FullName}");
                foreach (var site in sites)
                {
                    if (!ReachesFrom(body, site, ins[nprod])) throw new InvalidOperationException("local through a later use: the hook does not reach the use");
                    foreach (var other in ins.Where(x => (x.IsStloc() || x.OpCode.Code is CilCode.Ldloca or CilCode.Ldloca_S) && x.GetLocalVariable(body.LocalVariables) == nv))
                        if (ReferenceEquals(other, site) || OnPath(body, site, other, ins[nprod])) throw new InvalidOperationException("local through a later use: the local is stored between the hook and the use");
                }
                list.Add(new[] { new CilInstruction(CilOpCodes.Ldloc, nv) });
                continue;
            }
            if (parts[j].StartsWith("%<"))
            {   // the local an EARLIER use's call loaded as its argument (by value): %<<call anchor>%%<slot>; that load dominates the
                // hook and no store of the local lies on a path from it to the hook
                var sep0 = parts[j].LastIndexOf("%%", StringComparison.Ordinal);
                var pc = FindCall(body, parts[j][2..sep0], method.Name!);
                int slot0 = int.Parse(parts[j][(sep0 + 2)..]);
                var pmd = (IMethodDescriptor)Op(pc)!;
                int pn = pmd.Signature!.ParameterTypes.Count + (pmd.Signature.HasThis && pc.OpCode.Code != CilCode.Newobj ? 1 : 0);
                int pprod = ArgProducer(body, At(body, pc), pn - 1 - slot0);
                if (pprod < 0 || !ins[pprod].IsLdloc()) throw new InvalidOperationException($"{parts[j].Split("%%")[0]}: the earlier use's argument is not loaded straight from a local");
                var pv = ins[pprod].GetLocalVariable(body.LocalVariables);
                if (Lookup.Key(pv.VariableType) != Lookup.Key(pts[firstParam + j]))
                    throw new InvalidOperationException($"local through an earlier use: the generated local is {pv.VariableType.FullName}, the hook takes {pts[firstParam + j].FullName}");
                foreach (var site in sites)
                {
                    if (!Dominates(body, ins[pprod], site)) throw new InvalidOperationException("local through an earlier use: the use does not dominate the hook");
                    foreach (var other in ins.Where(x => (x.IsStloc() || x.OpCode.Code is CilCode.Ldloca or CilCode.Ldloca_S) && x.GetLocalVariable(body.LocalVariables) == pv))
                        if (OnPath(body, ins[pprod], other, site)) throw new InvalidOperationException("local through an earlier use: the local is stored between the use and the hook");
                }
                list.Add(new[] { new CilInstruction(CilOpCodes.Ldloc, pv) });
                continue;
            }
            if (parts[j].StartsWith('%'))
            {   // the local the next use's call loads as its argument (by ref): %<call anchor>%%<stack slot>
                var sep = parts[j].LastIndexOf("%%", StringComparison.Ordinal);
                var useCall = FindCall(body, parts[j][1..sep], method.Name!);
                int slot = int.Parse(parts[j][(sep + 2)..]);
                var md = (IMethodDescriptor)Op(useCall)!;
                int nargs = md.Signature!.ParameterTypes.Count + (md.Signature.HasThis && useCall.OpCode.Code != CilCode.Newobj ? 1 : 0);
                int prod = ArgProducer(body, At(body, useCall), nargs - 1 - slot);
                if (prod < 0 || !ins[prod].IsLdloc()) throw new InvalidOperationException($"{parts[j].Split("%%")[0]}: the use's argument is not loaded straight from a local");
                var uv = ins[prod].GetLocalVariable(body.LocalVariables);
                if (pts[firstParam + j] is not ByReferenceTypeSignature ubr || Lookup.Key(ubr.BaseType) != Lookup.Key(uv.VariableType))
                    throw new InvalidOperationException($"local through its use: the generated local is {uv.VariableType.FullName}, the hook takes {pts[firstParam + j].FullName}");
                foreach (var site in sites)
                    if (!StraightTo(body, site, ins[prod], uv)) throw new InvalidOperationException("local through its use: the hook site does not run straight on to the use, or the local is stored on the way");
                list.Add(new[] { new CilInstruction(CilOpCodes.Ldloca, uv) });
                continue;
            }
            if (parts[j].StartsWith('^'))
            {   // a lambda's own parameter, by name, by value
                var pn = method.Parameters.FirstOrDefault(x => x.Name == parts[j][1..]) ?? throw new InvalidOperationException($"{parts[j]}: the lambda method has no such parameter");
                if (Lookup.Key(pn.ParameterType) != HookKey(method, hook, pts[firstParam + j])) throw new InvalidOperationException($"{parts[j]}: the parameter is {pn.ParameterType.FullName}, the hook takes {pts[firstParam + j].FullName}");
                list.Add(new[] { new CilInstruction(CilOpCodes.Ldarg, pn) });
                continue;
            }
            if (parts[j].StartsWith('$') && Lambdas.ContainsKey(method))
            {   list.Add(CachedDelegate(method, hook, parts[j], pts[firstParam + j])); continue; }
            if (parts[j].StartsWith('&') && Lambdas.ContainsKey(method))
            {   // a captured variable: the display class's field of that name (or an enclosing scope's, through CS$<>8__localsN), by ref
                var path = method.IsStatic || Lambdas[method].ownThis ? null : ClosurePath(method.DeclaringType!, parts[j][1..]);
                if (path == null) throw new InvalidOperationException($"{parts[j]}: the lambda's class keeps no such captured field (nor one enclosing scope)");
                var f = path[^1];
                if (pts[firstParam + j] is not ByReferenceTypeSignature br0 || HookKey(method, hook, br0.BaseType) != Lookup.Key(f.Signature!.FieldType))
                    throw new InvalidOperationException($"{parts[j]}: the field is {f.Signature!.FieldType.FullName}, the hook takes {pts[firstParam + j].FullName}");
                list.Add(new[] { new CilInstruction(CilOpCodes.Ldarg_0) }.Concat(path[..^1].Select(x => new CilInstruction(CilOpCodes.Ldfld, SelfField(x))))
                    .Append(new CilInstruction(CilOpCodes.Ldflda, SelfField(f))).ToArray());
                continue;
            }
            if (parts[j].StartsWith('&'))
            {   // an iterator's parameter / hoisted local: its state-machine field, by ref
                if (!Iterators.ContainsKey(method)) throw new InvalidOperationException($"{parts[j]}: a field local outside an iterator's MoveNext");
                var name = parts[j][1..];
                var fs = method.DeclaringType!.Fields.Where(f => f.Name == name || System.Text.RegularExpressions.Regex.IsMatch(f.Name!, "^<" + System.Text.RegularExpressions.Regex.Escape(name) + @">5__\d+$")).ToList();
                if (fs.Count != 1) throw new InvalidOperationException($"{parts[j]}: {fs.Count} state-machine fields hold it (not hoisted: not live across a yield)");
                if (pts[firstParam + j] is not ByReferenceTypeSignature br || Lookup.Key(br.BaseType) != Lookup.Key(fs[0].Signature!.FieldType))
                    throw new InvalidOperationException($"{parts[j]}: the field is {fs[0].Signature!.FieldType.FullName}, the hook takes {pts[firstParam + j].FullName}");
                list.Add(new[] { new CilInstruction(CilOpCodes.Ldarg_0), new CilInstruction(CilOpCodes.Ldflda, fs[0]) });
                continue;
            }
            // *<anchor>: the assignment that reaches the site (the local may be stored elsewhere too): no other store of it on a path
            // from this store to a site
            bool reaching = parts[j].StartsWith('*');
            var call = FindCall(body, reaching ? parts[j][1..] : parts[j], method.Name!);
            int at = At(body, call);
            var store = at + 1 < ins.Count ? ins[at + 1] : null;
            // a cast / conversion of the result (the source's `(T)F()` / `F() as T`, or an implicit widening to the local's type)
            if (store != null && (store.OpCode.Code is CilCode.Castclass or CilCode.Isinst or CilCode.Unbox_Any || store.OpCode.Mnemonic.StartsWith("conv."))
                && at + 2 < ins.Count) store = ins[at + 2];
            if (store == null || !store.IsStloc()) throw new InvalidOperationException($"local of {parts[j].Split('@')[0]}: the generated body does not store the call's result straight to a local");
            var v = store.GetLocalVariable(body.LocalVariables);
            for (int k = 0; k < ins.Count; k++)
            {
                var i = ins[k];
                if (ReferenceEquals(i, store)) continue;
                if (i.IsStloc() && i.GetLocalVariable(body.LocalVariables) == v)
                {
                    if (!reaching) throw new InvalidOperationException($"local of {parts[j].Split('@')[0]}: the generated local is stored more than once");
                    foreach (var site in sites)
                        if (OnPath(body, store, i, site)) throw new InvalidOperationException($"local of {parts[j].Split('@')[0]}: another store of the generated local lies between the assignment and the hook");
                }
                if (i.OpCode.Code is CilCode.Ldloca or CilCode.Ldloca_S && i.Operand == v)
                {
                    var next = k + 1 < ins.Count ? ins[k + 1] : null;
                    bool read = next != null && (next.OpCode.Code == CilCode.Ldfld
                        || next.OpCode.Code is CilCode.Call && next.Operand is IMethodDescriptor g && g.Name!.ToString().StartsWith("get_") && g.Signature!.ParameterTypes.Count == 0);
                    if (!read) throw new InvalidOperationException($"local of {parts[j].Split('@')[0]}: the generated local's address is taken for more than a read");
                }
            }
            if (Lookup.Key(v.VariableType) != Lookup.Key(pts[firstParam + j]))
                throw new InvalidOperationException($"local of {parts[j].Split('@')[0]}: the generated local is {v.VariableType.FullName}, the hook takes {pts[firstParam + j].FullName}");
            foreach (var site in sites)
                if (!Dominates(body, store, site))
                    throw new InvalidOperationException($"local of {parts[j].Split('@')[0]}: its store does not dominate the hook site");
            list.Add(new[] { new CilInstruction(CilOpCodes.Ldloc, v) });
        }
        return list;
    }

    // can control get from `from` (itself included) to `to`?
    static bool ReachesFrom(CilMethodBody body, CilInstruction from, CilInstruction to)
    {
        if (ReferenceEquals(from, to)) return true;
        var ins = body.Instructions;
        var index = new Dictionary<CilInstruction, int>(ReferenceEqualityComparer.Instance);
        for (int x = 0; x < ins.Count; x++) index[ins[x]] = x;
        int T(ICilLabel l) => l is CilInstructionLabel il && il.Instruction != null && index.TryGetValue(il.Instruction, out var t) ? t : -1;
        var seen = new bool[ins.Count]; var w = new Stack<int>(); w.Push(index[from]); int target = index[to];
        while (w.Count > 0)
        {
            int k = w.Pop();
            if (k < 0 || k >= ins.Count || seen[k]) continue;
            if (k == target) return true;
            seen[k] = true;
            switch (ins[k].Operand) { case ICilLabel l: w.Push(T(l)); break; case IList<ICilLabel> ls: foreach (var l in ls) w.Push(T(l)); break; }
            if (ins[k].OpCode.FlowControl is not (CilFlowControl.Branch or CilFlowControl.Return or CilFlowControl.Throw) && ins[k].OpCode.Code is not (CilCode.Endfinally or CilCode.Endfilter)) w.Push(k + 1);
        }
        return false;
    }

    // is there a path from `from` through `mid` to `to` (not passing `from` again before `to`)?
    static bool OnPath(CilMethodBody body, CilInstruction from, CilInstruction mid, CilInstruction to)
    {
        var ins = body.Instructions;
        var index = new Dictionary<CilInstruction, int>(ReferenceEqualityComparer.Instance);
        for (int x = 0; x < ins.Count; x++) index[ins[x]] = x;
        int T(ICilLabel l) => l is CilInstructionLabel il && il.Instruction != null && index.TryGetValue(il.Instruction, out var t) ? t : -1;
        bool Reach(int start, int target, int avoid)
        {
            var seen = new bool[ins.Count]; var w = new Stack<int>(); w.Push(start);
            while (w.Count > 0)
            {
                int k = w.Pop();
                if (k < 0 || k >= ins.Count || seen[k] || k == avoid) continue;
                if (k == target) return true;
                seen[k] = true;
                switch (ins[k].Operand) { case ICilLabel l: w.Push(T(l)); break; case IList<ICilLabel> ls: foreach (var l in ls) w.Push(T(l)); break; }
                if (ins[k].OpCode.FlowControl is not (CilFlowControl.Branch or CilFlowControl.Return or CilFlowControl.Throw) && ins[k].OpCode.Code is not (CilCode.Endfinally or CilCode.Endfilter)) w.Push(k + 1);
            }
            return false;
        }
        int f = index[from], m = index[mid], t = index[to];
        return Reach(f + 1, m, f) && (m == t || Reach(m + 1, t, f));
    }

    // the instruction pushing the value `depth` below the top of the stack at instruction #at (0 = the last argument), in one
    // straight run nothing branches into; -1 if that is not clear
    static int ArgProducer(CilMethodBody body, int at, int depth)
    {
        var ins = body.Instructions;
        var targets = new HashSet<CilInstruction>(ReferenceEqualityComparer.Instance);
        foreach (var i in ins)
        {
            if (i.Operand is CilInstructionLabel l && l.Instruction != null) targets.Add(l.Instruction);
            if (i.Operand is IList<ICilLabel> ls) foreach (var x in ls.OfType<CilInstructionLabel>()) if (x.Instruction != null) targets.Add(x.Instruction);
        }
        foreach (var h in body.ExceptionHandlers)
            foreach (var l in new[] { h.TryStart, h.TryEnd, h.HandlerStart, h.HandlerEnd, h.FilterStart }.OfType<CilInstructionLabel>()) if (l.Instruction != null) targets.Add(l.Instruction);
        int remaining = depth;
        for (int k = at - 1; k >= 0; k--)
        {
            var i = ins[k];
            // (the consumer itself included: a branch straight to it brings its operands from another path)
            if (targets.Contains(ins[k + 1]) && k + 1 <= at) return -1;
            if (i.OpCode.FlowControl is not (CilFlowControl.Next or CilFlowControl.Call)) return -1;
            int push = i.GetStackPushCount(), pop = i.GetStackPopCount(body);
            if (push == 1 && remaining == 0) return k;
            remaining += pop - push;
            if (remaining < 0) return -1;
        }
        return -1;
    }

    // from `site`, does control run straight on (fall-through and unconditional branches only) to `use`, storing / taking the
    // address of `v` nowhere on the way?
    static bool StraightTo(CilMethodBody body, CilInstruction site, CilInstruction use, CilLocalVariable v)
    {
        var ins = body.Instructions;
        int k = At(body, site), steps = 0;
        var index = new Dictionary<CilInstruction, int>(ReferenceEqualityComparer.Instance);
        for (int x = 0; x < ins.Count; x++) index[ins[x]] = x;
        while (k >= 0 && k < ins.Count && steps++ < 100000)
        {
            var i = ins[k];
            if (ReferenceEquals(i, use)) return true;
            if ((i.IsStloc() || i.OpCode.Code is CilCode.Ldloca or CilCode.Ldloca_S) && i.GetLocalVariable(body.LocalVariables) == v) return false;
            if (i.OpCode.Code is CilCode.Br or CilCode.Br_S && i.Operand is CilInstructionLabel l && l.Instruction != null) { k = index[l.Instruction]; continue; }
            if (i.OpCode.FlowControl is not (CilFlowControl.Next or CilFlowControl.Call or CilFlowControl.Meta)) return false;
            k++;
        }
        return false;
    }

    // every path from the method's entry (or a handler's start: conservatively, any exception may get there) to `site` passes
    // `store` before it
    static bool Dominates(CilMethodBody body, CilInstruction store, CilInstruction site)
    {
        if (ReferenceEquals(store, site)) return false;
        var ins = body.Instructions;
        var index = new Dictionary<CilInstruction, int>(ReferenceEqualityComparer.Instance);
        for (int k = 0; k < ins.Count; k++) index[ins[k]] = k;
        int T(ICilLabel l) => l is CilInstructionLabel il && il.Instruction != null && index.TryGetValue(il.Instruction, out var t) ? t : -1;
        var seen = new bool[ins.Count];
        var work = new Stack<int>();
        work.Push(0);
        foreach (var h in body.ExceptionHandlers) { if (h.HandlerStart != null) work.Push(T(h.HandlerStart)); if (h.FilterStart != null) work.Push(T(h.FilterStart)); }
        while (work.Count > 0)
        {
            int k = work.Pop();
            if (k < 0 || k >= ins.Count || seen[k]) continue;
            seen[k] = true;
            var i = ins[k];
            if (ReferenceEquals(i, site)) return false;
            if (ReferenceEquals(i, store)) continue;
            switch (i.Operand)
            {
                case ICilLabel l: work.Push(T(l)); break;
                case IList<ICilLabel> ls: foreach (var l in ls) work.Push(T(l)); break;
            }
            if (i.OpCode.FlowControl is not (CilFlowControl.Branch or CilFlowControl.Return or CilFlowControl.Throw)
                && i.OpCode.Code is not (CilCode.Endfinally or CilCode.Endfilter)) work.Push(k + 1);
        }
        return true;
    }

    // the conditional branch that decides whether the then-part (its first call: the anchor) runs, its tested value replaced by
    // hook(self?, args..., locals..., cond)
    static void Condition(MethodDefinition method, string anchor, MethodDefinition hook, string localAnchors)
    {
        LongBranches(method.CilMethodBody!);
        var body = method.CilMethodBody!;
        var ins = body.Instructions;
        // [k/N]anchor: the k-th test of an && chain of N (the chain's N branches in dominance order, the last the direct one)
        int leaf = -1, leaves = 0;
        if (anchor.StartsWith('['))
        {
            var close = anchor.IndexOf(']');
            var kn = anchor[1..close].Split('/'); leaf = int.Parse(kn[0]); leaves = int.Parse(kn[1]); anchor = anchor[(close + 1)..];
        }
        // *anchor: a pass-through hook (it returns the test as it was): when the native code copied the test
        // onto several paths (a tail duplicated into each case), every copy gets it - proven that each returning run passes exactly one
        bool each = anchor.StartsWith('*');
        if (each) anchor = anchor[1..];
        // !anchor: the call is on the condition's FALSE side (the else-part, or after an if whose then-part never falls through)
        bool falseSide = anchor.StartsWith('!');
        var then = FindCall(body, falseSide ? anchor[1..] : anchor, method.Name!);
        var index = new Dictionary<CilInstruction, int>(ReferenceEqualityComparer.Instance);
        for (int k = 0; k < ins.Count; k++) index[ins[k]] = k;
        int T(ICilLabel l) => l is CilInstructionLabel il && il.Instruction != null && index.TryGetValue(il.Instruction, out var t) ? t : -1;
        // from instruction `from`, is `then` reachable without passing `avoid`?
        bool Reaches(int from, int avoid)
        {
            var seen = new bool[ins.Count]; var work = new Stack<int>(); work.Push(from);
            while (work.Count > 0)
            {
                int k = work.Pop();
                if (k < 0 || k >= ins.Count || seen[k] || k == avoid) continue;
                seen[k] = true;
                if (ReferenceEquals(ins[k], then)) return true;
                switch (ins[k].Operand) { case ICilLabel l: work.Push(T(l)); break; case IList<ICilLabel> ls: foreach (var l in ls) work.Push(T(l)); break; }
                if (ins[k].OpCode.FlowControl is not (CilFlowControl.Branch or CilFlowControl.Return or CilFlowControl.Throw)
                    && ins[k].OpCode.Code is not (CilCode.Endfinally or CilCode.Endfilter)) work.Push(k + 1);
            }
            return false;
        }
        var deciders = new List<(int at, bool takenReaches)>();
        for (int k = 0; k < ins.Count; k++)
        {
            if (ins[k].OpCode.FlowControl != CilFlowControl.ConditionalBranch) continue;
            if (ins[k].OpCode.Code is not (CilCode.Brtrue or CilCode.Brfalse))
            {   // a compare-and-branch or switch that decides it: not handled
                bool a1 = Reaches(k + 1, k), b1 = ins[k].Operand is ICilLabel l1 && Reaches(T(l1), k);
                if (a1 != b1) throw new InvalidOperationException($"condition {anchor}: a {ins[k].OpCode.Mnemonic} decides the then-part");
                continue;
            }
            bool taken = Reaches(T((ICilLabel)ins[k].Operand!), k), fall = Reaches(k + 1, k);
            if (taken != fall) deciders.Add((k, taken));
        }
        if (leaf >= 0)
        {
            // the chain: deciders ordered by dominance; the last N must each dominate the next, each one's then-side reaching the next
            // without passing another decider or the anchor, the last being the direct one
            var ordered = deciders.OrderByDescending(x => deciders.Count(y => !ReferenceEquals(ins[x.at], ins[y.at]) && Dominates(body, ins[x.at], ins[y.at]))).ToList();
            if (ordered.Count < leaves) throw new InvalidOperationException($"condition {anchor}: {ordered.Count} deciding branches for a chain of {leaves}");
            var chainB = ordered.Skip(ordered.Count - leaves).ToList();
            var others = deciders.Select(x => x.at).ToHashSet();
            bool DirectTo(int from, int target)
            {
                var seen = new bool[ins.Count]; var w = new Stack<int>(); w.Push(from);
                while (w.Count > 0)
                {
                    int k = w.Pop();
                    if (k < 0 || k >= ins.Count || seen[k]) continue;
                    if (k == target) return true;
                    if (others.Contains(k) || ReferenceEquals(ins[k], then)) continue;
                    seen[k] = true;
                    switch (ins[k].Operand) { case ICilLabel l: w.Push(T(l)); break; case IList<ICilLabel> ls: foreach (var l in ls) w.Push(T(l)); break; }
                    if (ins[k].OpCode.FlowControl is not (CilFlowControl.Branch or CilFlowControl.Return or CilFlowControl.Throw)) w.Push(k + 1);
                }
                return false;
            }
            for (int c = 0; c + 1 < chainB.Count; c++)
            {
                var (a0, tr0) = chainB[c];
                if (!Dominates(body, ins[a0], ins[chainB[c + 1].at]) || !DirectTo(tr0 ? T((ICilLabel)ins[a0].Operand!) : a0 + 1, chainB[c + 1].at))
                    throw new InvalidOperationException($"condition {anchor}: the && chain's branches do not follow one another");
            }
            var last = chainB[^1];
            var directLast = deciders.Count(x => x.at != last.at && DirectTo(x.takenReaches ? T((ICilLabel)ins[x.at].Operand!) : x.at + 1, At(body, then))) == 0;
            if (!directLast) throw new InvalidOperationException($"condition {anchor}: the chain's last test is not the only branch straight before the then-part");
            deciders = new List<(int, bool)> { chainB[leaf] };
        }
        // the deciding branch closest to the then-part: its then-side reaches it without passing another decider (outer ifs, loop
        // guards and loop-bottom tests reach it only through it)
        if (deciders.Count > 1)
        {
            var others = deciders.Select(x => x.at).ToHashSet();
            bool Direct(int from, int self)
            {
                var seen = new bool[ins.Count]; var work = new Stack<int>(); work.Push(from);
                while (work.Count > 0)
                {
                    int k = work.Pop();
                    if (k < 0 || k >= ins.Count || seen[k] || k == self || others.Contains(k)) continue;
                    seen[k] = true;
                    if (ReferenceEquals(ins[k], then)) return true;
                    switch (ins[k].Operand) { case ICilLabel l: work.Push(T(l)); break; case IList<ICilLabel> ls: foreach (var l in ls) work.Push(T(l)); break; }
                    if (ins[k].OpCode.FlowControl is not (CilFlowControl.Branch or CilFlowControl.Return or CilFlowControl.Throw)
                        && ins[k].OpCode.Code is not (CilCode.Endfinally or CilCode.Endfilter)) work.Push(k + 1);
                }
                return false;
            }
            deciders = deciders.Where(x => Direct(x.takenReaches ? T((ICilLabel)ins[x.at].Operand!) : x.at + 1, x.at)).ToList();
        }
        if (each && deciders.Count > 1)
        {
            var dset = deciders.Select(x => x.at).ToHashSet();
            // reachable from `starts` without passing an instruction of `avoid`
            bool[] From(IEnumerable<int> starts, HashSet<int> avoid)
            {
                var seen = new bool[ins.Count]; var work = new Stack<int>(starts);
                while (work.Count > 0)
                {
                    int k = work.Pop();
                    if (k < 0 || k >= ins.Count || seen[k] || avoid.Contains(k)) continue;
                    seen[k] = true;
                    switch (ins[k].Operand) { case ICilLabel l: work.Push(T(l)); break; case IList<ICilLabel> ls: foreach (var l in ls) work.Push(T(l)); break; }
                    if (ins[k].OpCode.FlowControl is not (CilFlowControl.Branch or CilFlowControl.Return or CilFlowControl.Throw)
                        && ins[k].OpCode.Code is not (CilCode.Endfinally or CilCode.Endfilter)) work.Push(k + 1);
                }
                return seen;
            }
            // no copy reaches another (a run passes at most one) ...
            foreach (var d in deciders)
            {
                var r = From(new[] { d.at + 1, T((ICilLabel)ins[d.at].Operand!) }, new HashSet<int>());
                if (deciders.Any(o => o.at != d.at && r[o.at])) throw new InvalidOperationException($"condition *{anchor}: one copy of the test reaches another");
            }
            // ... and no return (nor the then-part) is reached from the entry without passing one (a returning run passes at least one)
            var starts = new List<int> { 0 };
            foreach (var hh in body.ExceptionHandlers) { if (hh.HandlerStart != null) starts.Add(T(hh.HandlerStart)); if (hh.FilterStart != null) starts.Add(T(hh.FilterStart)); }
            var free = From(starts, dset);
            if (Enumerable.Range(0, ins.Count).Any(k => free[k] && (ins[k].OpCode.Code == CilCode.Ret || ReferenceEquals(ins[k], then))))
                throw new InvalidOperationException($"condition *{anchor}: a return / the then-part is reached without passing a copy of the test");
            var marks = deciders.Select(x => (ins[x.at], x.takenReaches)).ToList();
            foreach (var (bi, tr) in marks) ConditionAt(method, body, At(body, bi), tr, falseSide, hook, localAnchors, anchor);
            return;
        }
        if (deciders.Count != 1) throw new InvalidOperationException($"condition {anchor}: {deciders.Count} conditional branches decide the then-part directly (one expected)");
        ConditionAt(method, body, deciders[0].at, deciders[0].takenReaches, falseSide, hook, localAnchors, anchor);
    }

    static void ConditionAt(MethodDefinition method, CilMethodBody body, int at, bool takenReaches, bool falseSide, MethodDefinition hook, string localAnchors, string anchor)
    {
        var ins = body.Instructions;
        var branch = ins[at];
        // the tested value's type: a reference (null test) or an integer / bool
        var prev = at > 0 ? ins[at - 1] : null;
        TypeSignature vt = prev == null ? null : prev.OpCode.Code switch
        {
            CilCode.Ceq or CilCode.Cgt or CilCode.Cgt_Un or CilCode.Clt or CilCode.Clt_Un or CilCode.Ldc_I4 or CilCode.Ldc_I4_S or CilCode.Ldc_I4_0 or CilCode.Ldc_I4_1
                or CilCode.And or CilCode.Or or CilCode.Xor => method.DeclaringModule!.CorLibTypeFactory.Int32,
            _ when prev.IsLdloc() => prev.GetLocalVariable(body.LocalVariables).VariableType,
            CilCode.Call or CilCode.Callvirt when prev.Operand is IMethodDescriptor md => md.Signature!.ReturnType,
            CilCode.Ldfld or CilCode.Ldsfld when prev.Operand is IFieldDescriptor fd => fd.Signature!.FieldType,
            _ => null,
        };
        if (vt == null || vt is GenericParameterSignature) throw new InvalidOperationException($"condition {anchor}: the tested value's type is unclear ({prev?.OpCode.Mnemonic})");
        bool isInt = vt.ElementType is ElementType.Boolean or ElementType.I4 or ElementType.U4 or ElementType.I1 or ElementType.U1 or ElementType.I2 or ElementType.U2 or ElementType.Char;
        bool isRef = !vt.IsValueType && !isInt;
        if (!isInt && !isRef) throw new InvalidOperationException($"condition {anchor}: the tested value is a {vt.FullName}");
        // the value is the source condition when a true value takes the then-side: brtrue whose target reaches it, brfalse whose
        // fall-through does; otherwise its negation
        bool inverted = ((branch.OpCode.Code == CilCode.Brtrue) != takenReaches) != falseSide;
        var tmp = new CilLocalVariable(method.DeclaringModule!.CorLibTypeFactory.Boolean);
        body.LocalVariables.Add(tmp);
        var locals = OriginalLocals(method, hook, localAnchors, 1, new[] { branch });
        var seq = new List<CilInstruction> { new(isRef ? CilOpCodes.Ldnull : CilOpCodes.Ldc_I4_0), new(CilOpCodes.Cgt_Un) };
        if (inverted) { seq.Add(new(CilOpCodes.Ldc_I4_0)); seq.Add(new(CilOpCodes.Ceq)); }
        seq.Add(new(CilOpCodes.Stloc, tmp));
        seq.AddRange(LoadArguments(method, hook, 1, locals));
        seq.Add(new(CilOpCodes.Ldloc, tmp));
        seq.Add(new(CilOpCodes.Call, hook));
        if (inverted) { seq.Add(new(CilOpCodes.Ldc_I4_0)); seq.Add(new(CilOpCodes.Ceq)); }
        if (hook.Signature!.ReturnType.ElementType != ElementType.Boolean) throw new InvalidOperationException("a condition hook returns bool");
        InsertBefore(body, at, seq);
    }

    // store_value: the value a store writes (=F#k/N: the k-th stfld / stsfld of field F of N along the flow; =&x: an iterator's
    // parameter / hoisted local x; set_P#k/N: a property setter's value argument) becomes T hook(self?, args..., locals..., T value).
    static int CallInputCount(CilInstruction call)
    {
        if (Op(call) is not IMethodDescriptor m || call.OpCode.Code is not (CilCode.Call or CilCode.Callvirt or CilCode.Newobj))
            throw new InvalidOperationException("the use anchor is not a call");
        return m.Signature!.ParameterTypes.Count + (m.Signature.HasThis && call.OpCode.Code != CilCode.Newobj ? 1 : 0);
    }

    static bool Int32Storage(CilMethodBody body, TypeSignature type)
    {
        if (type.ElementType is ElementType.I4 or ElementType.U4) return true;
        var en = body.Owner.DeclaringModule!.GetAllTypes().FirstOrDefault(t => t.FullName == type.FullName && t.IsEnum);
        return en?.GetEnumUnderlyingType()?.ElementType is ElementType.I4 or ElementType.U4;
    }

    static CilInstruction FutureIndexLocal(CilMethodBody body, CilInstruction use, TypeSignature expected,
        IEnumerable<CilInstruction> sites)
    {
        var ins = body.Instructions; var seen = new HashSet<CilLocalVariable>();
        while (use.IsLdloc())
        {
            var v = use.GetLocalVariable(body.LocalVariables);
            if (!seen.Add(v)) throw new InvalidOperationException("array index alias cycle");
            var writes = ins.Where(x => (x.IsStloc() || x.OpCode.Code is CilCode.Ldloca or CilCode.Ldloca_S)
                && x.GetLocalVariable(body.LocalVariables) == v).ToList();
            if (Lookup.Key(v.VariableType) == Lookup.Key(expected) && sites.All(site => ReachesFrom(body, site, use)
                && !writes.Any(w => ReferenceEquals(w, site) || OnPath(body, site, w, use)))) return use;
            var defs = writes.Where(x => x.IsStloc() && ReachesFrom(body, x, use)
                && !writes.Any(o => !ReferenceEquals(o, x) && OnPath(body, x, o, use))).ToList();
            if (defs.Count != 1 || !Dominates(body, defs[0], use))
                throw new InvalidOperationException($"array index local {v.Index} ({v.VariableType.FullName}, expected {expected.FullName}) has {defs.Count} reaching identity copies");
            int prod = ArgProducer(body, At(body, defs[0]), 0);
            if (prod < 0) throw new InvalidOperationException("array index copy is not a straight expression");
            var p = ins[prod];
            bool conversion = p.OpCode.Code is CilCode.Conv_I4 or CilCode.Conv_U4;
            if (conversion)
            {
                prod = ArgProducer(body, prod, 0);
                if (prod < 0) throw new InvalidOperationException("array index conversion has no plain producer");
                p = ins[prod];
            }
            if (!p.IsLdloc()) throw new InvalidOperationException("array index copy is not a local load");
            var source = p.GetLocalVariable(body.LocalVariables);
            if (conversion ? !Int32Storage(body, source.VariableType) || !Int32Storage(body, v.VariableType)
                : Lookup.Key(source.VariableType) != Lookup.Key(v.VariableType))
                throw new InvalidOperationException("array index alias changes its representation");
            use = p;
        }
        throw new InvalidOperationException("array index alias is not a local");
    }

    // Supply one inlined expression result without replacing its caller. The descriptor names semantic boundaries, not IL
    // offsets. A successful hook skips that expression; the fallback keeps all generated guards/throws. Refuse any live-out
    // local other than the named result so skipping cannot silently leave another generated value uninitialized or stale.
    static void ValueSkip(MethodDefinition method, string anchor, MethodDefinition hook, string localAnchors)
    {
        LongBranches(method.CilMethodBody!);
        var body = method.CilMethodBody!; var ins = body.Instructions;
        if (body.ExceptionHandlers.Count != 0) throw new InvalidOperationException("value_skip does not cross exception regions");
        var parts = anchor.Split("=>");
        if (parts.Length is < 2 or > 3) throw new InvalidOperationException("value_skip needs Start=>after:End or Start=>Join=>%Use%%slot");
        var first = FindCall(body, parts[0], method.Name!);
        int startAt = ArgStart(body, At(body, first), needEmpty: true, noCalls: false);
        if (startAt < 0) throw new InvalidOperationException("value_skip has no empty-stack expression start");
        var start = ins[startAt]; CilInstruction join; CilLocalVariable result;
        if (parts[1].StartsWith("after:") && parts.Length == 2)
        {
            var end = FindCall(body, parts[1][6..], method.Name!);
            int at = At(body, end);
            if (at + 2 >= ins.Count || !ins[at + 1].IsStloc())
                throw new InvalidOperationException("value_skip End must store its result straight to a local");
            if (ArgStart(body, at + 1, needEmpty: true, noCalls: false) < 0)
                throw new InvalidOperationException("value_skip End does not leave an empty evaluation stack");
            result = ins[at + 1].GetLocalVariable(body.LocalVariables); join = ins[at + 2];
        }
        else if (parts.Length == 3 && parts[2].StartsWith('%'))
        {
            var continuation = FindCall(body, parts[1], method.Name!);
            int at = ArgStart(body, At(body, continuation), needEmpty: true, noCalls: false);
            if (at < 0) throw new InvalidOperationException("value_skip has no empty-stack join");
            join = ins[at];
            int sep = parts[2].LastIndexOf("%%", StringComparison.Ordinal);
            if (sep <= 1) throw new InvalidOperationException("value_skip result local needs %Use%%slot");
            var use = FindCall(body, parts[2][1..sep], method.Name!);
            int nargs = CallInputCount(use), slot = int.Parse(parts[2][(sep + 2)..]);
            if (slot < 0 || slot >= nargs) throw new InvalidOperationException("value_skip result slot is outside the operand list");
            int prod = ArgProducer(body, At(body, use), nargs - 1 - slot);
            if (prod < 0 || !ins[prod].IsLdloc()) throw new InvalidOperationException("value_skip result use is not a plain local load");
            result = ins[prod].GetLocalVariable(body.LocalVariables);
        }
        else throw new InvalidOperationException("value_skip continuation/result syntax is invalid");
        if (ReferenceEquals(start, join) || !Dominates(body, start, join) || !ReachesFrom(body, start, join))
            throw new InvalidOperationException("value_skip start must dominate its continuation");
        var hp = hook.Signature!.ParameterTypes;
        if (hook.Signature.ReturnType.ElementType != ElementType.Boolean || hp.Count == 0 || hp[^1] is not ByReferenceTypeSignature br
            || Lookup.Key(br.BaseType) != Lookup.Key(result.VariableType))
            throw new InvalidOperationException("value_skip hook must return bool and end in out/ref " + result.VariableType.FullName);
        // Collect all fallback instructions until the continuation, following branches (including a throwing bounds path).
        var region = new HashSet<CilInstruction>(ReferenceEqualityComparer.Instance); var pending = new Stack<CilInstruction>(); pending.Push(start);
        while (pending.Count != 0)
        {
            var x = pending.Pop();
            if (ReferenceEquals(x, join) || !region.Add(x)) continue;
            if (x.OpCode.Code is CilCode.Jmp or CilCode.Leave or CilCode.Leave_S or CilCode.Endfinally or CilCode.Endfilter)
                throw new InvalidOperationException("value_skip has an unsupported control-flow exit");
            if (x.OpCode.OpCodeType == CilOpCodeType.Prefix || x.OpCode.Mnemonic.StartsWith("stind.")
                || x.OpCode.Mnemonic.StartsWith("stelem") || x.OpCode.Code is CilCode.Stfld or CilCode.Stsfld or CilCode.Stobj
                    or CilCode.Cpobj or CilCode.Cpblk or CilCode.Initblk or CilCode.Initobj or CilCode.Starg or CilCode.Starg_S
                    or CilCode.Ldarga or CilCode.Ldarga_S or CilCode.Ldflda or CilCode.Ldsflda or CilCode.Calli or CilCode.Localloc)
                throw new InvalidOperationException("value_skip cannot bypass prefixes or non-local writes");
            if (x.OpCode.FlowControl == CilFlowControl.Call && !ReferenceEquals(x, first))
            {
                // Only the BCL list's known scalar Count getter and a terminal standard bounds exception are supported
                // inside the expression. A helper/property can hide writes; adding its name to a descriptor is not proof.
                var called = Op(x) as IMethodDescriptor;
                bool count = called?.Name == "get_Count" && called.DeclaringType?.FullName.StartsWith("System.Collections.Generic.List`1<") == true
                    && called.Signature!.ParameterTypes.Count == 0 && called.Signature.ReturnType.ElementType == ElementType.I4;
                bool boundsThrow = x.OpCode.Code == CilCode.Newobj && called?.DeclaringType?.FullName is "System.IndexOutOfRangeException" or "System.ArgumentOutOfRangeException" or "System.NullReferenceException"
                    && !ReachesFrom(body, x, join);
                if (!count && !boundsThrow) throw new InvalidOperationException("value_skip cannot bypass an unreviewed call: " + called?.FullName);
            }
            if (x.Operand is CilInstructionLabel { Instruction: { } t }) pending.Push(t);
            if (x.Operand is IList<ICilLabel> labels)
                foreach (var label in labels.OfType<CilInstructionLabel>()) if (label.Instruction != null) pending.Push(label.Instruction);
            int at = At(body, x);
            if (x.OpCode.FlowControl is not (CilFlowControl.Branch or CilFlowControl.Return or CilFlowControl.Throw) && at + 1 < ins.Count) pending.Push(ins[at + 1]);
        }
        var assigned = region.Where(x => x.IsStloc() || x.OpCode.Code is CilCode.Ldloca or CilCode.Ldloca_S)
            .Select(x => x.GetLocalVariable(body.LocalVariables)).ToHashSet();
        var live = LiveLocals(body, At(body, join));
        var lost = assigned.Where(v => v != result && live.Contains(v)).ToList();
        if (lost.Count != 0) throw new InvalidOperationException("value_skip would bypass other live locals: " + string.Join(",", lost.Select(v => v.Index)));
        var locals = OriginalLocals(method, hook, localAnchors, 1, new[] { start });
        var temporary = new CilLocalVariable(result.VariableType); body.LocalVariables.Add(temporary);
        var fallback = new CilInstruction(CilOpCodes.Nop);
        var seq = LoadArguments(method, hook, 1, locals);
        seq.Add(new(CilOpCodes.Ldloca, temporary)); seq.Add(new(CilOpCodes.Call, hook));
        seq.Add(new(CilOpCodes.Brfalse, fallback.CreateLabel()));
        seq.Add(new(CilOpCodes.Ldloc, temporary)); seq.Add(new(CilOpCodes.Stloc, result));
        seq.Add(new(CilOpCodes.Br, join.CreateLabel())); seq.Add(fallback);
        InsertBefore(body, startAt, seq);
    }

    // The source changed `L op= E` / `L = E` / `L++` to another assignment of L (its right side made no call and no integer
    // division: re-computing it in the hook loses nothing): the hook returns the value ours stores. Refused unless the value is
    // used by the store alone (not dup'ed; a local it comes from is loaded nowhere the store reaches).
    static void StoreValue(MethodDefinition method, string anchor, MethodDefinition hook, string localAnchors)
    {
        LongBranches(method.CilMethodBody!);
        var body = method.CilMethodBody!;
        var ins = body.Instructions;
        var store = FindCall(body, anchor, method.Name!);
        int at = At(body, store);
        TypeSignature vt = store.Operand switch
        {
            IFieldDescriptor f when store.OpCode.Code is CilCode.Stfld or CilCode.Stsfld => f.Signature!.FieldType,
            IMethodDescriptor m when store.OpCode.Code is CilCode.Call or CilCode.Callvirt && m.Name!.ToString().StartsWith("set_") && m.Signature!.ParameterTypes.Count >= 1
                => m.Signature.ParameterTypes[^1],
            _ => throw new InvalidOperationException($"store {anchor}: not a field store or a setter call"),
        };
        if (vt is GenericParameterSignature || vt.ToString().Contains('!')) throw new InvalidOperationException($"store {anchor}: generic value type");
        int prod = ArgProducer(body, at, 0);
        if (prod < 0) throw new InvalidOperationException($"store {anchor}: the stored value's producer is not plain (branches into the run)");
        var p = ins[prod];
        // where the value is complete: right before the store - or, when the generated code keeps it for later too (the native code
        // reused the stored value: `if ((x += k) <= 60)`, a later read of the field), where it is made: before the dup, or
        // before the one store of the local it is loaded from (that store reaching the load with no other store of the local between).
        // Every use of the value then sees ours, as every read of the field after the store sees it in the source.
        var site = store;
        if (p.OpCode.Code == CilCode.Dup) site = p;
        else if (p.IsLdloc())
        {
            var v = p.GetLocalVariable(body.LocalVariables);
            bool reloaded = ins.Any(x => !ReferenceEquals(x, p) && (x.IsLdloc() || x.OpCode.Code is CilCode.Ldloca or CilCode.Ldloca_S) && x.GetLocalVariable(body.LocalVariables) == v && ReachesFrom(body, store, x));
            if (reloaded)
            {
                var defs = ins.Where(x => x.IsStloc() && x.GetLocalVariable(body.LocalVariables) == v).ToList();
                var reach = defs.Where(d => ReachesFrom(body, d, p) && !defs.Any(o => !ReferenceEquals(o, d) && OnPath(body, d, o, p))).ToList();
                if (reach.Count != 1 || !Dominates(body, reach[0], p) || ins.Any(x => x.OpCode.Code is CilCode.Ldloca or CilCode.Ldloca_S && x.GetLocalVariable(body.LocalVariables) == v))
                    throw new InvalidOperationException($"store {anchor}: the stored value comes from a local that is loaded again after the store, and no single store of it reaches the value");
                // the value stored to the local must be what the store writes: the local's type is the field's
                if (Lookup.Key(v.VariableType) != Lookup.Key(vt) && !(SmallInt(v.VariableType) && SmallInt(vt) && v.VariableType.ElementType is ElementType.I4 or ElementType.U4 && vt.ElementType is ElementType.I4 or ElementType.U4))
                    throw new InvalidOperationException($"store {anchor}: the local holding the value is {v.VariableType.FullName}, the store writes {vt.FullName}");
                site = reach[0];
            }
        }
        var hp = hook.Signature!.ParameterTypes;
        if (hp.Count == 0 || Lookup.Key(hp[^1]) != Lookup.Key(vt) || Lookup.Key(hook.Signature.ReturnType) != Lookup.Key(vt))
            throw new InvalidOperationException($"store {anchor}: the hook must take and return the stored {vt.FullName}");
        var tmp = new CilLocalVariable(vt);
        body.LocalVariables.Add(tmp);
        var locals = OriginalLocals(method, hook, localAnchors, 1, new[] { site });
        var seq = new List<CilInstruction> { new(CilOpCodes.Stloc, tmp) };
        seq.AddRange(LoadArguments(method, hook, 1, locals));
        seq.Add(new(CilOpCodes.Ldloc, tmp));
        seq.Add(new(CilOpCodes.Call, hook));
        InsertBefore(body, At(body, site), seq);
    }

    // drop_call: a call statement the source deleted (uDPR's Switch-only calls: Applet.Begin, SetCpuBoostMode ...): the call goes,
    // its evaluated receiver / arguments are popped (the porter refuses ones that make calls) and a value result becomes the default
    // the dropped statement then pops. Applied after the method's other hooks (their anchors still count the call).
    static void DropCall(MethodDefinition method, string anchor)
    {
        LongBranches(method.CilMethodBody!);
        var body = method.CilMethodBody!;
        var call = FindCall(body, anchor, method.Name!);
        if (call.Operand is not IMethodDescriptor callee || call.OpCode.Code is not (CilCode.Call or CilCode.Callvirt)) throw new InvalidOperationException($"drop {anchor}: not a call");
        if (body.Instructions.IndexOf(call) > 0 && body.Instructions[At(body, call) - 1].OpCode.Code == CilCode.Constrained) throw new InvalidOperationException($"drop {anchor}: a constrained. call");
        int n = callee.Signature!.ParameterTypes.Count + (callee.Signature.HasThis ? 1 : 0);
        var seq = new List<CilInstruction>();
        for (int k = 0; k < n; k++) seq.Add(new(CilOpCodes.Pop));
        if (callee.Signature.ReturnsValue)
        {
            var rt = callee.Signature.ReturnType;
            if (rt is GenericParameterSignature) throw new InvalidOperationException($"drop {anchor}: generic result");
            var v = new CilLocalVariable(rt); body.LocalVariables.Add(v);
            seq.Add(new(CilOpCodes.Ldloca, v)); seq.Add(new(CilOpCodes.Initobj, rt.ToTypeDefOrRef())); seq.Add(new(CilOpCodes.Ldloc, v));
        }
        if (seq.Count == 0) seq.Add(new(CilOpCodes.Nop));
        ReplaceInPlace(body, call, seq);
    }

    // check_divs: the source replaced `a / b` / `a % b` by PcIntDiv.Div / Rem - the shipped AArch64 results (x / 0 = 0, x % 0 = x,
    // MinValue / -1 wraps). The generated body comes from that native code: Cpp2IL guards each integer division for a zero divisor
    // (and -1, signed). Nothing to patch when every integer div / rem of the generated body is so guarded: its divisor is a local
    // tested against 0 (and -1) by branches the division can only be reached through. Refused otherwise.
    static void CheckDivs(MethodDefinition method)
    {
        var body = method.CilMethodBody ?? throw new InvalidOperationException("the generated method has no body");
        var ins = body.Instructions;
        var index = new Dictionary<CilInstruction, int>(ReferenceEqualityComparer.Instance);
        for (int k = 0; k < ins.Count; k++) index[ins[k]] = k;
        int T(ICilLabel l) => l is CilInstructionLabel il && il.Instruction != null && index.TryGetValue(il.Instruction, out var t) ? t : -1;
        bool ReachAvoiding(int from, int to, int avoid)
        {
            var seen = new bool[ins.Count]; var w = new Stack<int>(); w.Push(from);
            while (w.Count > 0)
            {
                int k = w.Pop();
                if (k < 0 || k >= ins.Count || seen[k] || k == avoid) continue;
                if (k == to) return true;
                seen[k] = true;
                switch (ins[k].Operand) { case ICilLabel l: w.Push(T(l)); break; case IList<ICilLabel> ls: foreach (var l in ls) w.Push(T(l)); break; }
                if (ins[k].OpCode.FlowControl is not (CilFlowControl.Branch or CilFlowControl.Return or CilFlowControl.Throw) && ins[k].OpCode.Code is not (CilCode.Endfinally or CilCode.Endfilter)) w.Push(k + 1);
            }
            return false;
        }
        // a conditional branch on V (== 0: brtrue / brfalse after ldloc V; == -1: ldloc V; ldc -1; beq / bne.un) whose `equal` side
        // cannot reach the division without passing it again
        // a local / argument load as a comparable key
        string Slot(CilInstruction x) => x.IsLdloc() ? "loc" + body.LocalVariables.IndexOf(x.GetLocalVariable(body.LocalVariables))
            : x.IsLdarg() ? "arg" + x.GetParameter(method.Parameters).MethodSignatureIndex : null;
        // V written (stored, or its address taken) on a path from the guard at #g to the division that does not pass the guard
        // again: the guard then tested another value than the one divided by
        bool WrittenAfter(int g, int div, string v)
        {
            for (int s = 0; s < ins.Count; s++)
            {
                var x = ins[s];
                string w = x.IsStloc() ? "loc" + body.LocalVariables.IndexOf(x.GetLocalVariable(body.LocalVariables))
                    : x.OpCode.Code is CilCode.Ldloca or CilCode.Ldloca_S && x.Operand is CilLocalVariable lv ? "loc" + body.LocalVariables.IndexOf(lv)
                    : x.OpCode.Code is CilCode.Starg or CilCode.Starg_S or CilCode.Ldarga or CilCode.Ldarga_S && x.Operand is AsmResolver.DotNet.Collections.Parameter p ? "arg" + p.MethodSignatureIndex
                    : null;
                if (w != v || s == g || x.OpCode.Code is CilCode.Ldloca or CilCode.Ldloca_S or CilCode.Ldarga or CilCode.Ldarga_S && PrimitiveReceiver(s)) continue;
                var gb = ins[g];
                bool fromGuard = ReachAvoiding(g + 1, s, g) || gb.Operand is ICilLabel gl && ReachAvoiding(T(gl), s, g);
                if (fromGuard && ReachAvoiding(s + 1, div, g)) return true;
            }
            return false;
        }
        // the address taken only as the receiver of the integer's own method (ldloca V; [args]; [constrained.] call Int32::ToString):
        // a primitive's methods never change it, so that is a read
        static bool Primitive(string t) => t is "System.Int32" or "System.UInt32" or "System.Int64" or "System.UInt64" or "System.Int16"
            or "System.UInt16" or "System.SByte" or "System.Byte" or "System.IntPtr" or "System.UIntPtr";
        bool PrimitiveReceiver(int at)
        {
            bool constrained = false;
            for (int s = at + 1; s < ins.Count; s++)
            {
                var y = ins[s];
                if (y.IsLdloc() || y.IsLdarg() || y.IsLdcI4() || y.OpCode.Code is CilCode.Ldc_I8 or CilCode.Ldc_R4 or CilCode.Ldc_R8 or CilCode.Ldstr or CilCode.Ldnull) continue;
                if (y.OpCode.Code == CilCode.Constrained) { constrained = y.Operand is ITypeDefOrRef ct && Primitive(ct.FullName); continue; }
                return y.OpCode.Code is CilCode.Call or CilCode.Callvirt && y.Operand is IMethodDescriptor m
                    && (Primitive(m.DeclaringType?.FullName) || constrained);
            }
            return false;
        }
        bool Guard(int div, string v, bool minusOne)
        {
            for (int k = 1; k < ins.Count; k++)
            {
                var b = ins[k];
                if (b.OpCode.FlowControl != CilFlowControl.ConditionalBranch || b.Operand is not ICilLabel bl) continue;
                int eqSide;
                if (!minusOne && b.OpCode.Code is CilCode.Brtrue or CilCode.Brfalse && Slot(ins[k - 1]) == v)
                    eqSide = b.OpCode.Code == CilCode.Brtrue ? k + 1 : T(bl);
                else if (minusOne && k > 1 && b.OpCode.Code is CilCode.Beq or CilCode.Bne_Un && Slot(ins[k - 2]) == v
                         && (ins[k - 1].OpCode.Code == CilCode.Ldc_I4_M1 || ins[k - 1].Operand is int m1 && m1 == -1 || ins[k - 1].Operand is long l1 && l1 == -1))
                    eqSide = b.OpCode.Code == CilCode.Beq ? T(bl) : k + 1;
                else continue;
                if (!ReachAvoiding(eqSide, div, k) && Dominates(body, b, ins[div]) && !WrittenAfter(k, div, v)) return true;
            }
            return false;
        }
        int n = 0;
        for (int k = 0; k < ins.Count; k++)
        {
            var i = ins[k];
            if (i.OpCode.Code is not (CilCode.Div or CilCode.Div_Un or CilCode.Rem or CilCode.Rem_Un)) continue;
            if (!IntegerOp(body, i, i.OpCode.Code is CilCode.Div or CilCode.Div_Un ? "div" : "rem"))
            {
                // a floating-point division (either side plainly R4 / R8) has no zero trap; one whose operands are not plain to
                // see (a branch joins at it) is refused rather than taken for one
                TypeSignature ta = StackType(body, k, 1), tb = StackType(body, k, 0);
                if (ta?.ElementType is ElementType.R4 or ElementType.R8 || tb?.ElementType is ElementType.R4 or ElementType.R8) continue;
                if (ta == null || tb == null)
                    throw new InvalidOperationException($"check_divs: the operands of the {i.OpCode.Mnemonic} (#{k}) are not plain to see");
                continue;
            }
            n++;
            int prod = ArgProducer(body, k, 0);
            // a constant divisor other than 0 and -1: no zero case and no MinValue / -1 overflow - the same on both machines
            if (prod >= 0 && ins[prod].IsLdcI4() && ins[prod].GetLdcI4Constant() is not (0 or -1)) continue;
            if (prod >= 0 && ins[prod].OpCode.Code == CilCode.Ldc_I8 && ins[prod].Operand is long c8 && c8 is not (0 or -1)) continue;
            var dv = prod < 0 ? null : Slot(ins[prod]);
            if (dv == null) throw new InvalidOperationException($"check_divs: the divisor of the {i.OpCode.Mnemonic} (#{k}) is not a local / argument");
            if (!Guard(k, dv, false)) throw new InvalidOperationException($"check_divs: the {i.OpCode.Mnemonic} (#{k}) is not guarded against a zero divisor");
            var dt = ins[prod].IsLdloc() ? ins[prod].GetLocalVariable(body.LocalVariables).VariableType : ins[prod].GetParameter(method.Parameters).ParameterType;
            if (i.OpCode.Code is CilCode.Div or CilCode.Rem && !Guard(k, dv, true) && dt.ElementType is not (ElementType.U4 or ElementType.U8 or ElementType.U2 or ElementType.U1))
                throw new InvalidOperationException($"check_divs: the {i.OpCode.Mnemonic} (#{k}) is not guarded against a -1 divisor");
        }
        if (n == 0) throw new InvalidOperationException("check_divs: the generated body makes no integer division");
    }

    static bool SmallInt(TypeSignature t) => t.ElementType is ElementType.I4 or ElementType.U4 or ElementType.I2 or ElementType.U2 or ElementType.I1 or ElementType.U1 or ElementType.Char or ElementType.Boolean;

    // the type an instruction leaves on the stack, where plain to see (integer operator anchors)
    static TypeSignature StackType(CilMethodBody body, int at, int depth)
    {
        int k = ArgProducer(body, at, depth);
        if (k < 0) return null;
        var i = body.Instructions[k];
        var f = body.Owner.DeclaringModule!.CorLibTypeFactory;
        return i.OpCode.Code switch
        {
            CilCode.Ldc_I4 or CilCode.Ldc_I4_S or CilCode.Ldc_I4_0 or CilCode.Ldc_I4_1 or CilCode.Ldc_I4_2 or CilCode.Ldc_I4_3 or CilCode.Ldc_I4_4 or CilCode.Ldc_I4_5
                or CilCode.Ldc_I4_6 or CilCode.Ldc_I4_7 or CilCode.Ldc_I4_8 or CilCode.Ldc_I4_M1 or CilCode.Conv_I4 or CilCode.Conv_U4 or CilCode.Conv_I2 or CilCode.Conv_U2
                or CilCode.Conv_I1 or CilCode.Conv_U1 or CilCode.Conv_Ovf_I4 => f.Int32,
            CilCode.Ldc_I8 or CilCode.Conv_I8 or CilCode.Conv_U8 => f.Int64,
            CilCode.Ldc_R4 or CilCode.Conv_R4 => f.Single,
            CilCode.Ldc_R8 or CilCode.Conv_R8 or CilCode.Conv_R_Un => f.Double,
            CilCode.Ldlen or CilCode.Conv_I or CilCode.Conv_U => f.IntPtr,
            CilCode.Ldfld or CilCode.Ldsfld when i.Operand is IFieldDescriptor fd => fd.Signature!.FieldType,
            CilCode.Call or CilCode.Callvirt when i.Operand is IMethodDescriptor md => md.Signature!.ReturnType,
            CilCode.Add or CilCode.Sub or CilCode.Mul or CilCode.Div or CilCode.Rem or CilCode.Div_Un or CilCode.Rem_Un or CilCode.And or CilCode.Or or CilCode.Xor
                or CilCode.Shl or CilCode.Shr or CilCode.Shr_Un or CilCode.Neg or CilCode.Not => StackType(body, k, i.OpCode.Code is CilCode.Neg or CilCode.Not ? 0 : 1),
            _ when i.IsLdloc() => i.GetLocalVariable(body.LocalVariables).VariableType,
            _ when i.IsLdarg() => i.GetParameter(body.Owner.Parameters).ParameterType,
            CilCode.Ldelem_I4 or CilCode.Ldelem_U4 or CilCode.Ldelem_I2 or CilCode.Ldelem_U2 or CilCode.Ldelem_I1 or CilCode.Ldelem_U1 => f.Int32,
            CilCode.Ldelem_R4 => f.Single, CilCode.Ldelem_R8 => f.Double,
            _ => null,
        };
    }

    // op:div / op:rem: an integer division / remainder (div, div.un / rem, rem.un whose operands are plainly integers)
    static bool IntegerOp(CilMethodBody body, CilInstruction i, string op)
    {
        if (!(op == "div" ? i.OpCode.Code is CilCode.Div or CilCode.Div_Un : op == "rem" && i.OpCode.Code is CilCode.Rem or CilCode.Rem_Un)) return false;
        int at = At(body, i);
        bool Int(TypeSignature t) => t != null && t.ElementType is ElementType.I4 or ElementType.U4 or ElementType.I8 or ElementType.U8 or ElementType.I2 or ElementType.U2
            or ElementType.I1 or ElementType.U1 or ElementType.Char or ElementType.Boolean or ElementType.I or ElementType.U;
        return Int(StackType(body, at, 0)) && Int(StackType(body, at, 1));
    }

    // wrap_op op:div#k/N | op:rem#k/N: the k-th integer division / remainder of N along the flow calls R hook(A a, B b) instead
    // (same stack shape): the source's `a / b` -> F(a, b)
    static void WrapOp(MethodDefinition method, string anchor, MethodDefinition hook)
    {
        LongBranches(method.CilMethodBody!);
        var body = method.CilMethodBody!;
        var op = FindCall(body, anchor, method.Name!);
        if (!hook.IsStatic || hook.Signature!.ParameterTypes.Count != 2 || !hook.Signature.ReturnsValue) throw new InvalidOperationException($"operator {anchor}: the hook is static R(A, B)");
        int at = At(body, op);
        var ta = StackType(body, at, 1); var tb = StackType(body, at, 0);
        // the hook's parameters must be what the stack holds (an int32 stack slot takes any small int / int32 parameter)
        static string Slot(TypeSignature t) => t.ElementType switch
        {
            ElementType.I4 or ElementType.U4 or ElementType.I2 or ElementType.U2 or ElementType.I1 or ElementType.U1 or ElementType.Char or ElementType.Boolean => "i4",
            ElementType.I8 or ElementType.U8 => "i8", ElementType.I or ElementType.U => "i", var e => e.ToString(),
        };
        var hp = hook.Signature.ParameterTypes;
        if (ta == null || tb == null || Slot(ta) != Slot(hp[0]) || Slot(tb) != Slot(hp[1]) || Slot(hook.Signature.ReturnType) != Slot(ta))
            throw new InvalidOperationException($"operator {anchor}: stack {ta?.FullName}, {tb?.FullName} vs hook ({hp[0].FullName}, {hp[1].FullName}) -> {hook.Signature.ReturnType.FullName}");
        ReplaceInPlace(body, op, new List<CilInstruction> { new(CilOpCodes.Call, hook) });
    }

    // wrap_method <method key> <PatchType::Name__orig> <PatchType::wrapper>: our wrapper becomes the method's body (as replace) and
    // the GENERATED body moves into the stub the patch declares with the method's own signature (`Name__orig`, moved into the type):
    // our code calls the original as a function - no copy of the game's statements in our source (the port moved them into an added
    // member: Save -> SaveCore)
    static void WrapMethod(MethodDefinition method, CilMethodBody original, MethodDefinition stub, MethodDefinition hook)
    {
        if (original == null) throw new InvalidOperationException("the generated method has no body");
        // a generator refusal (`throw new Exception("Cpp2IL recovery failure: ...")`) is no body to move: our copy would call a throw
        // where the port's copy ran (rebuild.sh pass 2 then carries the port's copy)
        if (original.Instructions.FirstOrDefault(i => i.OpCode.Code == CilCode.Ldstr && i.Operand is string s0 && s0.StartsWith("Cpp2IL recovery failure", StringComparison.Ordinal))?.Operand is string rf)
            throw new InvalidOperationException("wrap_method: the generated body is a recovery failure (" + rf[..Math.Min(rf.Length, 120)] + ")");
        if (stub.DeclaringType != method.DeclaringType || stub.IsStatic != method.IsStatic || stub.Parameters.Count != method.Parameters.Count
            || Lookup.Key(stub.Signature!.ReturnType) != Lookup.Key(method.Signature!.ReturnType)
            || Enumerable.Range(0, method.Parameters.Count).Any(i => Lookup.Key(stub.Parameters[i].ParameterType) != Lookup.Key(method.Parameters[i].ParameterType)))
            throw new InvalidOperationException($"wrap_method: the stub {stub.Name} does not have {method.Name}'s signature");
        // (original = the generated body, or a copy of it carrying the method's other hooks)
        var body = CopyBody(original, stub);
        foreach (var i in body.Instructions)
            if (i.Operand is AsmResolver.DotNet.Collections.Parameter p) i.Operand = stub.Parameters.GetBySignatureIndex(p.MethodSignatureIndex);
        if (ReferenceEquals(original, method.CilMethodBody)) MaxStack(body, original);
        else { body.ComputeMaxStackOnBuild = false; body.MaxStack = original.MaxStack; }
        stub.CilMethodBody = body;
        Replace(method, hook);
    }

    // a generic hook of a generic method (same method-type-parameter count) is called instantiated with the method's own type
    // parameters (hook<!!0..>): calling the open definition throws "not fully instantiated" at run time
    static bool OverTypeParams(MethodDefinition method, MethodDefinition hook) => hook.GenericParameters.Count > 0
        && method.GenericParameters.Count == 0 && method.DeclaringType!.GenericParameters.Count == hook.GenericParameters.Count && hook.DeclaringType != method.DeclaringType;
    // a hook parameter's type key as the method sees it (a hook generic over the method's class: its !!i are the class's !i)
    static string HookKey(MethodDefinition method, MethodDefinition hook, TypeSignature s) => OverTypeParams(method, hook) ? Lookup.Key(s).Replace("!!", "!") : Lookup.Key(s);
    static IMethodDescriptor HookCallee(MethodDefinition method, MethodDefinition hook)
    {
        int n = hook.GenericParameters.Count;
        // a hook moved into a generic type (port-clean: VectorHash<TKey,TElement>.AddVector): called through the type instantiated over
        // its own parameters (VectorHash`2<!0,!1>::hook) - a call straight to the definition's MethodDef is invalid IL (InvalidProgram)
        IMethodDefOrRef callee = hook;
        if (hook.DeclaringType is { GenericParameters.Count: > 0 } gt)
        {
            var targs = new TypeSignature[gt.GenericParameters.Count];
            for (int i = 0; i < targs.Length; i++) targs[i] = new GenericParameterSignature(method.DeclaringModule!, GenericParameterType.Type, i);
            callee = new MemberReference(gt.MakeGenericInstanceType(gt.IsValueType, targs).ToTypeDefOrRef(), hook.Name, hook.Signature);
        }
        if (n == 0) return callee;
        if (OverTypeParams(method, hook))
        {   // a hook for a member of a generic compiler-generated class (ListExtension.<>c__DisplayClass4_0`2::<FindMin>b__0): generic
            // over the class's parameters (!0, !1 of the caller)
            var targs = new TypeSignature[n];
            for (int i = 0; i < n; i++) targs[i] = new GenericParameterSignature(method.DeclaringModule!, GenericParameterType.Type, i);
            return callee.MakeGenericInstanceMethod(targs);
        }
        if (n != method.GenericParameters.Count) throw new InvalidOperationException($"generic hook {hook.Name} has {n} type parameters, the method {method.GenericParameters.Count}");
        var args = new TypeSignature[n];
        for (int i = 0; i < n; i++) args[i] = new GenericParameterSignature(method.DeclaringModule!, GenericParameterType.Method, i);
        return callee.MakeGenericInstanceMethod(args);
    }

    // replace_ctor <ctor key> <body hook | -> <init hook>: a clean-room instance constructor (editlayer port-clean, a constructor row): C#'s
    // order - the field initialisers (init hook), the base constructor, the constructor's body (body hook, if any). The base call is the
    // generated constructor's one parameterless call to its base type's .ctor (refused unless exactly one; none when the base is
    // System.Object - IL2CPP drops that empty call), so the result is the original's construction with the clean initialisers / body.
    static void ReplaceCtor(MethodDefinition method, CilMethodBody original, MethodDefinition init, MethodDefinition ctorBody)
    {
        if (method.IsStatic || method.Name != ".ctor") throw new InvalidOperationException("replace_ctor: not an instance constructor");
        // (a constructor with parameters: the init hook takes none, the body hook the constructor's parameters - LoadArguments passes them)
        if (init.Signature!.ParameterTypes.Count != 0) throw new InvalidOperationException("replace_ctor: the init hook takes parameters");
        if (ctorBody != null && ctorBody.Signature!.ParameterTypes.Count != method.Signature!.ParameterTypes.Count)
            throw new InvalidOperationException("replace_ctor: the body hook does not take the constructor's parameters");
        if (original == null) throw new InvalidOperationException("the generated method has no body");
        var baseType = method.DeclaringType!.BaseType ?? throw new InvalidOperationException("replace_ctor: no base type");
        var calls = original.Instructions.Where(i => i.OpCode.Code == CilCode.Call && i.Operand is IMethodDescriptor m && m.Name == ".ctor"
            && m.Signature is { HasThis: true } sig && sig.ParameterTypes.Count == 0 && m.DeclaringType?.FullName == baseType.FullName).ToList();
        bool objectBase = baseType.FullName == "System.Object";
        if (calls.Count != 1 && !(objectBase && calls.Count == 0))
            throw new InvalidOperationException($"replace_ctor: {calls.Count} parameterless calls to the base constructor {baseType.FullName} in the generated constructor (exactly one)");
        if (original.Instructions.Any(i => i.OpCode.Code == CilCode.Call && i.Operand is IMethodDescriptor m && m.Name == ".ctor"
            && m.DeclaringType?.FullName == method.DeclaringType.FullName))
            throw new InvalidOperationException("replace_ctor: the generated constructor chains to this(...)");
        var body = new CilMethodBody();
        void CallHook(MethodDefinition h)
        {
            foreach (var i in LoadArguments(method, h, 0)) body.Instructions.Add(i);
            body.Instructions.Add(new CilInstruction(CilOpCodes.Call, HookCallee(method, h)));
            if (h.Signature!.ReturnsValue) body.Instructions.Add(new CilInstruction(CilOpCodes.Pop));
        }
        CallHook(init);
        if (calls.Count == 1)
        {
            body.Instructions.Add(new CilInstruction(CilOpCodes.Ldarg_0));
            body.Instructions.Add(new CilInstruction(CilOpCodes.Call, calls[0].Operand));
        }
        if (ctorBody != null) CallHook(ctorBody);
        body.Instructions.Add(new CilInstruction(CilOpCodes.Ret));
        method.CilMethodBody = body;
    }

    // (locals: a display class's lambda only - its captured variables &name by ref, its own parameters ^name: editlayer port-clean's
    // display-class lambda form, batches 4-6)
    static void Replace(MethodDefinition method, MethodDefinition hook, string locals = "")
    {
        // a native (P/Invoke / internal call) of the game that the port gives a managed body: it stops being native
        if (method.IsPInvokeImpl || method.ImplementationMap != null || (method.ImplAttributes & MethodImplAttributes.CodeTypeMask) != MethodImplAttributes.IL
            || (method.ImplAttributes & MethodImplAttributes.InternalCall) != 0)
        {
            method.ImplementationMap = null;
            method.Attributes &= ~MethodAttributes.PInvokeImpl;
            method.ImplAttributes = MethodImplAttributes.IL | MethodImplAttributes.Managed;
        }
        if (method.IsAbstract) throw new InvalidOperationException("abstract method");
        var body = new CilMethodBody();
        var loc = string.IsNullOrEmpty(locals) ? null : OriginalLocals(method, hook, locals, 0, Array.Empty<CilInstruction>());
        foreach (var i in LoadArguments(method, hook, 0, loc)) body.Instructions.Add(i);
        body.Instructions.Add(new CilInstruction(CilOpCodes.Call, HookCallee(method, hook)));
        if (hook.Signature!.ReturnsValue && !method.Signature!.ReturnsValue) body.Instructions.Add(new CilInstruction(CilOpCodes.Pop));
        body.Instructions.Add(new CilInstruction(CilOpCodes.Ret));
        method.CilMethodBody = body;
    }

    // the init hook's value next to the generated constructors' store of the same field: the significant operands (constants,
    // strings, members, types) of the instructions computing the stored value, temporaries and loads of this left out. Redundant
    // when every generated constructor that does not chain to this(...) stores that field from the same operands; otherwise null
    // and InitWhy says why it is kept
    [ThreadStatic] static string InitWhy;
    static string InitRedundant(TypeDefinition type, bool isStatic, MethodDefinition hook)
    {
        InitWhy = "";
        var hb = hook.CilMethodBody?.Instructions;
        if (hb == null) { InitWhy = "hook has no body"; return null; }
        var hs = hb.Where(i => i.OpCode.Code is CilCode.Stfld or CilCode.Stsfld).ToList();
        if (hs.Count != 1 || hs[0].Operand is not IFieldDescriptor field) { InitWhy = "hook stores " + hs.Count + " fields"; return null; }
        var ft = field.Signature?.FieldType.ElementType ?? ElementType.None;
        var want = Narrow(Significant(hb.TakeWhile(i => !ReferenceEquals(i, hs[0]))), ft);
        var ctors = isStatic ? type.Methods.Where(m => m.IsConstructor && m.IsStatic).ToList()
            : type.Methods.Where(m => m.IsConstructor && !m.IsStatic && m.CilMethodBody != null && !m.CilMethodBody.Instructions.Any(i =>
                i.OpCode.Code == CilCode.Call && i.Operand is IMethodDescriptor c && c.Name == ".ctor" && c.DeclaringType?.FullName == type.FullName)).ToList();
        if (ctors.Count == 0) { InitWhy = "no generated constructor"; return null; }
        foreach (var c in ctors)
        {
            var ins = c.CilMethodBody?.Instructions;
            if (ins == null) { InitWhy = "a constructor without a body"; return null; }
            var stores = Enumerable.Range(0, ins.Count).Where(k => ins[k].OpCode.Code is CilCode.Stfld or CilCode.Stsfld && ins[k].Operand is IFieldDescriptor f && f.Name == field.Name).ToList();
            if (stores.Count != 1) { InitWhy = $"{Keys.Of(c)} stores it {stores.Count} times"; return null; }
            // the statement's window: back to the previous field store / call of a base or this constructor / the start
            int k0 = stores[0] - 1;
            while (k0 >= 0 && !(ins[k0].OpCode.Code is CilCode.Stfld or CilCode.Stsfld) && !(ins[k0].OpCode.Code == CilCode.Call && ins[k0].Operand is IMethodDescriptor bc && bc.Name == ".ctor" && bc.DeclaringType?.FullName != null && (bc.DeclaringType.FullName == type.BaseType?.FullName))) k0--;
            var got = Narrow(Significant(ins.Skip(k0 + 1).Take(stores[0] - k0 - 1)), ft);
            if (!got.SequenceEqual(want)) { InitWhy = $"{Keys.Of(c)} stores [{string.Join(" ", got)}], ours [{string.Join(" ", want)}]"; return null; }
        }
        return $"[{string.Join(" ", want)}] in {ctors.Count} constructor(s)";
    }

    // a lone constant stored to a small integer field: as the field holds it (-1 and 65535 into a ushort are one value)
    static List<string> Narrow(List<string> t, ElementType ft)
    {
        if (t.Count != 1 || !long.TryParse(t[0], out var v)) return t;
        long n = ft switch { ElementType.U1 => (byte)v, ElementType.I1 => (sbyte)v, ElementType.U2 or ElementType.Char => (ushort)v, ElementType.I2 => (short)v,
            ElementType.U4 => (uint)v, ElementType.I4 => (int)v, ElementType.Boolean => v != 0 ? 1 : 0, _ => v };
        return new List<string> { n.ToString() };
    }

    static List<string> Significant(IEnumerable<CilInstruction> ins) => ins.Select<CilInstruction, string>(i => i.OpCode.Code switch
    {
        CilCode.Ldc_I4 or CilCode.Ldc_I4_S or CilCode.Ldc_I8 or CilCode.Ldc_R4 or CilCode.Ldc_R8 => Convert.ToString(Convert.ToDouble(i.Operand), System.Globalization.CultureInfo.InvariantCulture),
        >= CilCode.Ldc_I4_M1 and <= CilCode.Ldc_I4_8 => ((int)i.OpCode.Code - (int)CilCode.Ldc_I4_0).ToString(),
        CilCode.Ldstr => "\"" + i.Operand + "\"",
        CilCode.Ldnull => "null",
        CilCode.Call or CilCode.Callvirt or CilCode.Newobj when i.Operand is IMethodDescriptor m => m.DeclaringType?.Name + "::" + m.Name,
        CilCode.Ldfld or CilCode.Ldsfld when i.Operand is IFieldDescriptor f => "f:" + f.Name,
        CilCode.Newarr when i.Operand is ITypeDefOrRef t => "newarr:" + t.Name,
        CilCode.Ldtoken => "ldtoken",
        CilCode.Conv_R4 or CilCode.Conv_R8 or CilCode.Conv_I4 or CilCode.Conv_I8 or CilCode.Conv_U1 or CilCode.Conv_I1 or CilCode.Conv_U2 or CilCode.Conv_I2 => null,
        // the operation counts as well as its operands (A + B is not A * B)
        CilCode.Add or CilCode.Add_Ovf or CilCode.Add_Ovf_Un or CilCode.Sub or CilCode.Sub_Ovf or CilCode.Sub_Ovf_Un or CilCode.Mul or CilCode.Mul_Ovf
            or CilCode.Mul_Ovf_Un or CilCode.Div or CilCode.Div_Un or CilCode.Rem or CilCode.Rem_Un or CilCode.And or CilCode.Or or CilCode.Xor
            or CilCode.Shl or CilCode.Shr or CilCode.Shr_Un or CilCode.Neg or CilCode.Not or CilCode.Ceq or CilCode.Cgt or CilCode.Cgt_Un
            or CilCode.Clt or CilCode.Clt_Un => "op:" + i.OpCode.Mnemonic,
        _ => null,
    }).Where(x => x != null).ToList()!;

    static void Init(ModuleDefinition module, TypeDefinition type, bool isStatic, MethodDefinition hook)
    {
        if (isStatic)
        {
            var cctor = type.GetStaticConstructor() ?? type.GetOrCreateStaticConstructor();
            Exit(cctor, hook);
            MaxStack(cctor.CilMethodBody!, null);
            return;
        }
        foreach (var ctor in type.Methods.Where(m => m.IsConstructor && !m.IsStatic && m.CilMethodBody != null))
        {
            var chains = ctor.CilMethodBody!.Instructions.Any(i => i.OpCode.Code == CilCode.Call && i.Operand is IMethodDescriptor c && c.Name == ".ctor"
                && c.DeclaringType?.FullName == type.FullName);
            if (!chains) { var before = ctor.CilMethodBody!.MaxStack; Exit(ctor, hook); MaxStack(ctor.CilMethodBody!, null); }
        }
    }

    // insert before instruction #at so that branches / handlers that pointed at it now reach the inserted code first: the
    // instruction object at `at` becomes the sequence's first instruction and the original moves after the sequence
    static void InsertBefore(CilMethodBody body, int at, List<CilInstruction> seq)
    {
        var ins = body.Instructions;
        if (at >= ins.Count) { ins.AddRange(seq); return; }
        var original = ins[at];
        var moved = new CilInstruction(original.OpCode, original.Operand);
        var first = seq[0];
        original.OpCode = first.OpCode; original.Operand = first.Operand;
        RetargetLabels(body, first, original);
        ins.InsertRange(at + 1, seq.Skip(1).Append(moved));
        // an exception handler that ends (exclusively) at the original instruction now ends at the inserted code: the hook runs
        // outside that range, the moved original after it - as source code placed there would. One that starts there starts at
        // the hook: it runs inside the try, again as source code would.
    }

    // the instruction `old` itself becomes seq[0]; the rest follows (the old one is gone: ret / a wrapped call)
    static void ReplaceInPlace(CilMethodBody body, CilInstruction old, List<CilInstruction> seq)
    {
        var at = At(body, old);
        var first = seq[0];
        old.OpCode = first.OpCode; old.Operand = first.Operand;
        RetargetLabels(body, first, old);
        body.Instructions.InsertRange(at + 1, seq.Skip(1));
    }

    // labels (in the method and in the inserted sequence) that point at the sequence's first instruction object, which was copied
    // into the reused instruction
    static void RetargetLabels(CilMethodBody body, CilInstruction from, CilInstruction to)
    {
        foreach (var i in body.Instructions)
        {
            if (i.Operand is CilInstructionLabel l && ReferenceEquals(l.Instruction, from)) l.Instruction = to;
            if (i.Operand is IList<ICilLabel> ls)
                foreach (var x in ls.OfType<CilInstructionLabel>().Where(x => ReferenceEquals(x.Instruction, from))) x.Instruction = to;
        }
    }

    // ---------------------------------------------------------------------------------------------------------------- relax
    static int Relax(ModuleDefinition module, IEnumerable<MethodDefinition> mergedCode)
    {
        int n = 0;
        var self = module;
        var ctx = module.RuntimeContext;
        void Type(TypeDefinition t)
        {
            for (; t != null; t = t.DeclaringType)
            {
                if (t.DeclaringModule != self) return;
                if (t.IsNestedPrivate || t.IsNestedFamilyAndAssembly) { t.Attributes = (t.Attributes & ~TypeAttributes.VisibilityMask) | TypeAttributes.NestedAssembly; n++; }
                else if (t.IsNestedFamily) { t.Attributes = (t.Attributes & ~TypeAttributes.VisibilityMask) | TypeAttributes.NestedFamilyOrAssembly; n++; }
            }
        }
        foreach (var m in mergedCode)
        {
            if (m.CilMethodBody == null) continue;
            foreach (var i in m.CilMethodBody.Instructions)
            {
                var operand = i.Operand switch
                {
                    MemberReference mr when mr.IsMethod && mr.TryResolve(ctx, out MethodDefinition r) && r.DeclaringModule == self => r,
                    MemberReference mr when mr.IsField && mr.TryResolve(ctx, out FieldDefinition r) && r.DeclaringModule == self => r,
                    MethodSpecification ms when ms.Method is MethodDefinition r && r.DeclaringModule == self => r,
                    MethodSpecification { Method: MemberReference mr } when mr.TryResolve(ctx, out MethodDefinition r) && r.DeclaringModule == self => r,
                    TypeSpecification ts when AsDef(ts) is { } r && r.DeclaringModule == self => r,
                    var o => o,
                };
                switch (operand)
                {
                    case MethodDefinition md when md.DeclaringModule == self:
                        Type(md.DeclaringType!);
                        // a virtual method keeps its access: overrides must match it (protected ones are called from patch classes,
                        // which derive from their targets)
                        if (md.IsVirtual) break;
                        var a = md.Attributes & MethodAttributes.MemberAccessMask;
                        if (a is MethodAttributes.Private or MethodAttributes.FamilyAndAssembly or MethodAttributes.CompilerControlled)
                        { md.Attributes = (md.Attributes & ~MethodAttributes.MemberAccessMask) | MethodAttributes.Assembly; n++; }
                        else if (a == MethodAttributes.Family) { md.Attributes = (md.Attributes & ~MethodAttributes.MemberAccessMask) | MethodAttributes.FamilyOrAssembly; n++; }
                        break;
                    case FieldDefinition fd when fd.DeclaringModule == self:
                        Type(fd.DeclaringType!);
                        var fa = fd.Attributes & FieldAttributes.FieldAccessMask;
                        if (fa is FieldAttributes.Private or FieldAttributes.FamilyAndAssembly or FieldAttributes.PrivateScope)
                        { fd.Attributes = (fd.Attributes & ~FieldAttributes.FieldAccessMask) | FieldAttributes.Assembly; n++; }
                        else if (fa == FieldAttributes.Family) { fd.Attributes = (fd.Attributes & ~FieldAttributes.FieldAccessMask) | FieldAttributes.FamilyOrAssembly; n++; }
                        break;
                    case TypeDefinition td when td.DeclaringModule == self: Type(td); break;
                }
            }
        }
        return n;
    }

    // ------------------------------------------------------------------------------------------------------------- importer

    // references the patch assembly makes to Assembly-CSharp (the publicized generated assembly) -> the generated definitions;
    // references to a patch class -> its target type
    // A member the generated type lacks may be one a patch class adds (the patch compiled against the AUGMENTED reference, which
    // declares the added members on the game types): it binds to that member's clone.
    sealed class EditImporter(MemberCloneContext context, ModuleDefinition target, Dictionary<TypeDefinition, TypeDefinition> typeMap,
        string selfName, Dictionary<string, TypeDefinition> targetTypes, Dictionary<TypeDefinition, List<TypeDefinition>> reverse)
        : CloneContextAwareReferenceImporter(context)
    {
        IMemberDefinition Added(TypeDefinition owner, Func<TypeDefinition, IMemberDefinition> pick)
        {
            if (owner == null || !reverse.TryGetValue(owner, out var patches)) return null;
            foreach (var p in patches)
                if (pick(p) is { } m && context.ClonedMembers.TryGetValue(m, out var clone)) return (IMemberDefinition)clone;
            return null;
        }

        public readonly List<string> Missing = new();

        bool IsSelf(IResolutionScope scope) => scope switch
        {
            AssemblyReference a => a.Name == selfName,
            TypeReference t => IsSelf(t.Scope),
            _ => false,
        };

        TypeDefinition Find(TypeReference type)
        {
            if (type.Scope is TypeReference outer)
            {
                var o = Find(outer);
                return o?.NestedTypes.FirstOrDefault(n => n.Name == type.Name)
                    ?? Added(o, p => p.NestedTypes.FirstOrDefault(n => n.Name == type.Name)) as TypeDefinition;
            }
            return target.TopLevelTypes.FirstOrDefault(t => t.Namespace == type.Namespace && t.Name == type.Name);
        }

        protected override ITypeDefOrRef ImportType(TypeDefinition type)
        {
            if (typeMap.TryGetValue(type, out var mapped)) return mapped;
            return base.ImportType(type);
        }

        protected override ITypeDefOrRef ImportType(TypeReference type)
        {
            if (type.Scope != null && IsSelf(type.Scope))
            {
                var def = Find(type);
                if (def != null) return def;
                Missing.Add("type " + type.FullName);
            }
            return base.ImportType(type);
        }

        public override IMethodDefOrRef ImportMethod(IMethodDefOrRef method)
        {
            if (method is MemberReference { Parent: ITypeDefOrRef parent } mr && Scope(parent) is { } s && IsSelf(s))
            {
                var owner = ImportType(parent);
                var sig = (MethodSignature)ImportMethodSignature((MethodSignature)mr.Signature!);
                if (AsDef(owner) is { } t && (t.DeclaringModule == target || t.DeclaringModule == null))
                {
                    var def = t.Methods.FirstOrDefault(m => m.Name == mr.Name && Lookup.Same(m.Signature!, sig));
                    if (def != null)
                    {
                        // a member of a generic instance stays a MemberReference on that instance
                        if (owner is TypeSpecification) return new MemberReference(owner, mr.Name, sig);
                        return def;
                    }
                    if (owner is TypeDefinition && Added(t, p => p.Methods.FirstOrDefault(m => m.Name == mr.Name
                        && Lookup.Same(m.Signature!, (MethodSignature)mr.Signature!))) is MethodDefinition added) return added;
                }
                Missing.Add("method " + mr.FullName);
            }
            return base.ImportMethod(method);
        }

        public override IFieldDescriptor ImportField(IFieldDescriptor field)
        {
            if (field is MemberReference { Parent: ITypeDefOrRef parent } mr && Scope(parent) is { } s && IsSelf(s))
            {
                var owner = ImportType(parent);
                if (AsDef(owner) is { } t && (t.DeclaringModule == target || t.DeclaringModule == null))
                {
                    var def = t.Fields.FirstOrDefault(f => f.Name == mr.Name);
                    if (def != null)
                    {
                        if (owner is TypeSpecification) return new MemberReference(owner, mr.Name, ImportFieldSignature((FieldSignature)mr.Signature!));
                        return def;
                    }
                    if (owner is TypeDefinition && Added(t, p => p.Fields.FirstOrDefault(f => f.Name == mr.Name)) is FieldDefinition added) return added;
                    // the reference's speakable name of a backing field (graft publicize): E__backing = a field-like event E's field,
                    // P__backing = a get-only auto-property's <P>k__BackingField - stored by a clean constructor body (a hook method,
                    // no longer the constructor itself), so its initonly goes
                    if (mr.Name!.ToString().EndsWith("__backing"))
                    {
                        var bn = mr.Name!.ToString()[..^"__backing".Length];
                        var bf = t.Events.Any(e => e.Name == bn) ? t.Fields.FirstOrDefault(f => f.Name == bn)
                            : t.Properties.Any(pp => pp.Name == bn && pp.SetMethod == null) ? t.Fields.FirstOrDefault(f => f.Name == "<" + bn + ">k__BackingField") : null;
                        if (bf != null)
                        {
                            bf.Attributes &= ~FieldAttributes.InitOnly;
                            if (owner is TypeSpecification) return new MemberReference(owner, bf.Name, ImportFieldSignature(bf.Signature!));
                            return bf;
                        }
                    }
                }
                Missing.Add("field " + mr.FullName);
            }
            return base.ImportField(field);
        }

        static IResolutionScope Scope(ITypeDefOrRef t) => t switch
        {
            TypeReference r => r.Scope,
            TypeSpecification { Signature: GenericInstanceTypeSignature g } => Scope(g.GenericType),
            TypeSpecification { Signature: TypeDefOrRefSignature d } => Scope(d.Type),
            _ => null,
        };
    }
}
