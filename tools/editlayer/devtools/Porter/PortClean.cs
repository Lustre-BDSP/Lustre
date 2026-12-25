// Lustre.Porter: part of the edit layer's porter, a library of the player's developer command --build-editlayer
// (tools/editlayer/devtools).
// editlayer port-clean: the VERIFIED clean-room methods -> whole-body `replace` hooks of the patch assembly.
//
//   classify port-clean <clean dir> <shipped.tsv> <player defines> <hooks dir>
//
// <shipped.tsv>: key <TAB> clean file (relative to <clean dir>) <TAB> assembly <TAB> verified (# comments, a `key` header line).
// Only rows of a generated game assembly (Assembly-CSharp / AssetAssistant / nn) are ported here; AkWwise rows (the Wwise user hooks)
// compile into the AkWwise assembly instead (rebuild.sh step 0).
// Each listed member of the clean file - a method, constructor (no `: base(...)` / `: this(...)`), or property accessor - becomes
// a hook of the target's patch class, its body exactly as the clean side wrote it:
//   instance target   `internal partial class patch_T : T { public R Name__clean_N(params) <body> }` (graft moves it into T, so the
//                     body's implicit `this` members and `base.` calls mean what they meant in T)
//   static class      `internal static partial class patch_T` + `using static T`, the hook static
//   accessor          get_P__clean_N() / set_P__clean_N(T value); constructor: void _ctor__clean_N(params)
//   nested type       patch_Outer_Inner at namespace level + `using static` of each enclosing type (port2's form)
//   added member      a key the generated assemblies lack (method / field) is copied as declared - graft's `type` descriptor adds it
// + descriptors `type T - patch_T` and `replace <key> - patch_T::<hook>`. The file's usings are copied. Rows are appended to the
// porter's ported.tsv (form `replace(clean)`) so coverage.py counts them; listed keys without a member and members that cannot be
// carried this way are printed and written to <hooks>/clean_rejected.tsv, and the command then exits 1. Nothing in the clean
// files is rewritten.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Lustre.Porter;

static class PortClean
{
    sealed class Rejected(string why) : Exception(why);

    public static int Run(string[] args)
    {
        var (cleanDir, shippedPath, definesPath, outDir) = (args[1], args[2], args[3], args[4]);
        // the generated assemblies' keys (graft patch keys, comma-separated files): a clean member whose key the generated code does
        // not have is ADDED to its type (a clean-room type's new members: OnEnable / OnBeginCameraRendering ...), not a replacement
        var missing = args.Length > 5 ? args[5].Split(',').FirstOrDefault(k => !File.Exists(k)) : null;
        if (missing != null) { Console.WriteLine("port-clean: no generated keys file " + missing); return 2; }
        var genKeys = args.Length > 5 ? args[5].Split(',').SelectMany(File.ReadLines).Select(l => l.Split('\t')[0]).ToHashSet() : null;
        // the generated assemblies next to their keys files (<a>.keys.tsv -> <a>.dll): a struct target's static / instance member names
        GenKeys = genKeys;
        GenDlls = args.Length > 5 ? args[5].Split(',').Select(k => k.Replace(".keys.tsv", ".dll")).Where(File.Exists).ToList() : new List<string>();
        genComp = null;     // one porting round: the build regenerates the DLLs at the same paths and runs this again in-process
        var opts = new CSharpParseOptions(LanguageVersion.Latest, preprocessorSymbols: File.ReadAllLines(definesPath).Select(l => l.Trim()).Where(l => l.Length > 0));
        var rows = File.ReadAllLines(shippedPath).Where(l => l.Trim().Length > 0 && !l.StartsWith("#") && !l.StartsWith("key\t"))
            .Select(l => l.Split('\t')).Where(p => p.Length >= 3 && p[2] != "AkWwise").ToList();
        Directory.CreateDirectory(Path.Combine(outDir, "src"));
        Directory.CreateDirectory(Path.Combine(outDir, "descriptors"));
        using var ported = new StreamWriter(Path.Combine(outDir, "ported.tsv"), append: true);
        using var rejected = new StreamWriter(Path.Combine(outDir, "clean_rejected.tsv"));
        int n = 0, made = 0;
        // clean file "(removed)": the generated member goes (a Unity message the clean type no longer has) - descriptor remove_member
        foreach (var p in rows.Where(p => p[1] == "(removed)"))
        {
            n++;
            var stem = $"c{n:D3}_removed_{Safe(p[0])}";
            File.WriteAllText(Path.Combine(outDir, "descriptors", stem + ".tsv"), $"remove_member\t{p[0]}\t-\t-\n");
            ported.WriteLine($"{p[0]}\tcleanroom\tours\tremove(clean)\t{stem}");
            made++;
        }
        foreach (var byFile in rows.Where(p => p[1] != "(removed)").GroupBy(p => p[1]))
        {
            var path = Path.Combine(cleanDir, byFile.Key);
            if (!File.Exists(path)) { foreach (var p in byFile) Reject(rejected, p[0], "clean file not found: " + byFile.Key); continue; }
            var side = new Side(File.ReadAllText(path), opts);
            foreach (var p in byFile)
            {
                var key = p[0]; n++;
                try
                {
                    // a constructor row (batch 2: CameraFilePlayable..ctor, ParticleToCanvas..cctor): the clean type's field initialisers
                    // (+ its constructor's body) ARE the constructor - CtorDecl finds the type, Hook builds the initialiser hooks
                    bool ctorKey = key.Contains("::.ctor(") || key.Contains("::.cctor(");
                    // a lambda of a generated display class (batches 4-6): LambdaRow
                    if (!ctorKey && System.Text.RegularExpressions.Regex.Match(key, @"^(.+)\.<>c__(DisplayClass\d+_\d+)(`\d+)?::<(\w+)>b__(\w+)\(") is { Success: true } dm)
                    {
                        foreach (var (lkey, lsrc, ldesc, ladded) in LambdaRow(side, key, dm, n, byFile.Key, p.Length > 3 ? p[3] : ""))
                        {
                            var lstem = $"c{n:D3}_{(ladded ? "added_" : "lambda_")}{Safe(lkey[(lkey.IndexOf("::") + 2)..])}";
                            File.WriteAllText(Path.Combine(outDir, "src", lstem + ".cs"), lsrc);
                            File.WriteAllText(Path.Combine(outDir, "descriptors", lstem + ".tsv"), ldesc);
                            ported.WriteLine($"{lkey}\tcleanroom\tours\t{(ladded ? "added(clean)" : "replace(clean)")}\t{lstem}");
                        }
                        made++;
                        continue;
                    }
                    var units = ctorKey ? null : side.Units.Values.Where(u => u.GraftKey == key && u.Decl != null).ToList();
                    // a lambda the compiler put on the type itself (batch 6: EvDataManager::<EvCmdAzukariyaStoreUI>b__1477_1, no captures):
                    // the clean side names it P_b__N (C# cannot declare <P>b__N); it replaces the generated lambda like any method
                    if (!ctorKey && units.Count == 0 && System.Text.RegularExpressions.Regex.Match(key, @"::<(\w+)>b__(\w+)\(") is { Success: true } lm
                        && !key[..key.IndexOf("::")].Contains("<>"))
                    {
                        var alt = key.Replace($"::<{lm.Groups[1].Value}>b__{lm.Groups[2].Value}(", $"::{lm.Groups[1].Value}_b__{lm.Groups[2].Value}(");
                        units = side.Units.Values.Where(u => u.GraftKey == alt && u.Decl != null).ToList();
                    }
                    // a local function the compiler put on the type (batch 8: UgFieldManager::<CreateOtherTonariHori>g__CreateDigPoint|209_0
                    // (Int32,DigPos,<>c__DisplayClass209_0&)): the clean side names it P_g__Name and takes the parameters before the
                    // closure; matched by name (graft passes the first parameters the hook declares)
                    if (!ctorKey && units.Count == 0 && System.Text.RegularExpressions.Regex.Match(key, @"::<(\w+)>g__(\w+)\|\d+_\d+\(") is { Success: true } gm
                        && !key[..key.IndexOf("::")].Contains("<>"))
                    {
                        var pre = key[..key.IndexOf("::")] + "::" + gm.Groups[1].Value + "_g__" + gm.Groups[2].Value + "(";
                        units = side.Units.Values.Where(u => u.GraftKey.StartsWith(pre) && u.Decl != null).ToList();
                    }
                    if (!ctorKey && units.Count == 0) throw new Rejected("no member with this key in " + byFile.Key);
                    if (!ctorKey && units.Count > 1) throw new Rejected("more than one member with this key in " + byFile.Key);
                    bool added = genKeys != null && !genKeys.Contains(key);
                    if (ctorKey && added) throw new Rejected("constructor the generated type lacks");
                    var (src, desc, typeName) = Hook(BackingRewrite(ctorKey ? CtorDecl(side, key) : units[0].Decl), key, n, byFile.Key, p.Length > 3 ? p[3] : "", added);
                    var stem = $"c{n:D3}_{Safe(typeName)}_{Safe(key[(key.IndexOf("::") + 2)..])}";
                    File.WriteAllText(Path.Combine(outDir, "src", stem + ".cs"), src);
                    File.WriteAllText(Path.Combine(outDir, "descriptors", stem + ".tsv"), desc);
                    ported.WriteLine($"{key}\tcleanroom\tours\t{(added ? "added(clean)" : "replace(clean)")}\t{stem}");
                    made++;
                }
                catch (Rejected e) { Reject(rejected, key, e.Message); }
            }
        }
        Console.WriteLine($"port-clean: {rows.Count} shipped clean-room methods, {made} ported as replace hooks, {rows.Count - made} rejected");
        // a shipped row without its hook leaves the method unedited, and no descriptor is left for the build's validation to miss
        return rows.Count - made > 0 ? 1 : 0;
    }

    static void Reject(StreamWriter w, string key, string why) { w.WriteLine($"{key}\t{why}"); Console.WriteLine($"  rejected {key}: {why}"); }

    static string Safe(string s) { var b = new StringBuilder(); foreach (var ch in s) b.Append(char.IsLetterOrDigit(ch) ? ch : '_'); var t = b.ToString(); return t.Length > 60 ? t[..60] : t; }

    static bool Has(SyntaxTokenList mods, SyntaxKind k) => mods.Any(m => m.IsKind(k));

    // the hook source, its descriptors and the target type's simple name
    // added: the member is new to the generated type - written as declared (its own name, modifiers and body), descriptor `type` only
    // decl = the member; a TypeDeclarationSyntax = a constructor row (CtorDecl): the hooks are built from the type's field initialisers
    static (string src, string desc, string typeName) Hook(SyntaxNode decl, string key, int n, string file, string verified, bool added = false)
    {
        bool ctorRow = decl is TypeDeclarationSyntax;
        var type = decl as TypeDeclarationSyntax ?? decl.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault() ?? throw new Rejected("no enclosing type");
        // a nested target (SequenceCameraObject.PostEffects): the patch class sits at namespace level as patch_Outer_Inner (port2's
        // form), `using static` of each enclosing type gives the body the enclosing types' nested types and statics
        var outers = type.Ancestors().OfType<TypeDeclarationSyntax>().Reverse().ToList();
        if (outers.Any(t => t is not ClassDeclarationSyntax || t.TypeParameterList != null)) throw new Rejected("nested in a generic type or a non-class (not supported)");
        // a struct target (batch 2: AffixSealData.GetPosition, AudienceObj.OnUpdate): port2's form - a static hook with `ref T self`
        // (graft passes the struct method's `this` byref, the IL of `self.X` is the instance method's own), the body's implicit
        // instance members and `this` written through self (SelfRewrite: names from the generated type's metadata; the compile of the
        // patch assembly refuses any it got wrong - an instance member left bare or a static one through self does not compile)
        bool isStruct = type is StructDeclarationSyntax;
        if (type is not ClassDeclarationSyntax && !isStruct) throw new Rejected("target is not a class or struct (" + type.Keyword.Text + ")");
        if (isStruct && added) throw new Rejected("struct target: only replaced methods / accessors / constructors (not supported)");
        // (batch 10: PiaPluginSession.SessionSearchCriteriaNative(SessionSearchCriteria)) a struct's constructor row: a struct constructor
        // is an instance method with a byref `this` and no base call, so it takes the struct method form - the constructor as
        // `void _ctor(params)`, a whole-body `replace` of the .ctor key by the static hook `_ctor__clean_N(ref T self, params)`
        string structCtorKey = null;
        if (isStruct && ctorRow)
        {
            if (key.Contains("::.cctor(")) throw new Rejected("struct target: static constructor (not supported)");
            if (type.Members.OfType<FieldDeclarationSyntax>().Any(f => !Has(f.Modifiers, SyntaxKind.StaticKeyword) && !Has(f.Modifiers, SyntaxKind.ConstKeyword) && f.Declaration.Variables.Any(v => v.Initializer != null)))
                throw new Rejected("struct target: instance field initialisers (not supported)");
            var kp = key[(key.IndexOf('(') + 1)..^1];
            int kpc = kp.Length == 0 ? 0 : kp.Split(',').Length;
            var sc = type.Members.OfType<ConstructorDeclarationSyntax>().Where(c => !Has(c.Modifiers, SyntaxKind.StaticKeyword) && c.ParameterList.Parameters.Count == kpc).ToList();
            if (sc.Count != 1) throw new Rejected($"struct target: {sc.Count} constructors with {kpc} parameters in the clean type (exactly one)");
            if (sc[0].Initializer != null) throw new Rejected("struct target: constructor with a `: this(...)` initializer");
            decl = SyntaxFactory.MethodDeclaration(SyntaxFactory.PredefinedType(SyntaxFactory.Token(SyntaxKind.VoidKeyword)), "_ctor")
                .WithModifiers(sc[0].Modifiers).WithParameterList(sc[0].ParameterList).WithBody(sc[0].Body).WithExpressionBody(sc[0].ExpressionBody)
                .WithSemicolonToken(sc[0].ExpressionBody != null ? SyntaxFactory.Token(SyntaxKind.SemicolonToken) : default);
            structCtorKey = key; ctorRow = false;
        }
        bool staticType = Has(type.Modifiers, SyntaxKind.StaticKeyword);
        // a generic target (batch 2: VectorHash<TKey,TElement>.AddVector): the patch class takes the same type parameters (graft moves
        // its members into the generic type definition: !0 / !1 stay the same positions)
        var tps = type.TypeParameterList;
        // (batch 10: ANetData<T>..ctor) a constructor row of a top-level generic class: patch_T<T> : T<T> repeats the constraints, its
        // _ctorinit / _ctor hooks move into the generic type definition like replaced methods do
        if (tps != null && (isStruct || outers.Count > 0 || staticType || added)) throw new Rejected("generic target type: only a top-level class's replaced members and constructor rows (not supported)");
        if (added && decl is FieldDeclarationSyntax { Declaration.Variables.Count: > 1 }) throw new Rejected("added field declared with others in one declaration");
        var namespaces = type.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse().ToList();
        var ns = string.Join(".", namespaces.Select(x => x.Name.ToString()));
        var chain = outers.Select(t => t.Identifier.ValueText).Append(type.Identifier.ValueText).ToList();
        var typeFull = (ns.Length > 0 ? ns + "." : "") + string.Join(".", chain);
        var arity = tps != null ? "`" + tps.Parameters.Count : "";
        var typeKey = typeFull + arity;                      // graft's name of the type (VectorHash`2)
        var typeRef = typeFull + (tps?.ToString() ?? "");    // C#'s (VectorHash<TKey, TElement>)
        var patch = "patch_" + string.Join("_", chain);
        var suffix = "__clean_" + n;
        if (!ctorRow && !added && !isStruct && !staticType) decl = ProtectedQualifierRewrite(decl, typeKey, typeFull, patch + (tps?.ToString() ?? ""));

        string member = null;
        string hookName = null;
        string initDesc = "";
        string replaceDesc = null;
        if (ctorRow)
            (member, replaceDesc) = CtorMember(type, key, suffix);
        else if (added && decl is FieldDeclarationSyntax { Declaration.Variables: [{ Initializer: { } fi } fv] } ifd && !Has(ifd.Modifiers, SyntaxKind.ConstKeyword))
        {
            // an added field with an initializer (pilot 7's _reportedMissingBundles): the initializer would land in patch_T's
            // constructor, which graft drops - declared without it (and without readonly: the hook assigns it) + an init hook
            // (descriptor `init`, the generated .cctor / .ctor runs it), the form port-added gives master's added fields
            bool stat = Has(ifd.Modifiers, SyntaxKind.StaticKeyword);
            var bare = ifd.WithDeclaration(ifd.Declaration.WithVariables(SyntaxFactory.SingletonSeparatedList(fv.WithInitializer(null))))
                .WithModifiers(SyntaxFactory.TokenList(ifd.Modifiers.Where(x => !x.IsKind(SyntaxKind.ReadOnlyKeyword))));
            var init = (stat ? "__sinit_" : "__init_") + fv.Identifier.ValueText + suffix;
            member = bare.ToString().TrimEnd() + $"\n\t{(stat ? "static " : "")}void {init}() {{ {fv.Identifier.ValueText} = {fi.Value}; }}";
            initDesc = $"init\t{{0}}\t{(stat ? ".cctor" : ".ctor")}\t{{1}}::{init}\n";
        }
        else if (added)
        {
            member = (decl is AccessorDeclarationSyntax ? decl.Parent!.Parent! : decl).ToString();
        }
        else switch (decl)
        {
            case MethodDeclarationSyntax md:
            {
                if (md.ExplicitInterfaceSpecifier != null) throw new Rejected("explicit interface implementation");
                if (md.Body == null && md.ExpressionBody == null) throw new Rejected("no body");
                if (Has(md.Modifiers, SyntaxKind.PartialKeyword)) throw new Rejected("partial method");
                hookName = md.Identifier.ValueText + suffix;
                if (staticType) md = QualifyOwnStatics(md, typeKey, typeFull);
                if (isStruct && !Has(md.Modifiers, SyntaxKind.StaticKeyword))
                {
                    var pl = Params(md.ParameterList);
                    var (body, arrow) = SelfRewrite(md, typeKey);
                    member = Mods(md.Modifiers) + "static " + md.ReturnType.ToString() + " " + hookName + (md.TypeParameterList?.ToString() ?? "")
                        + $"(ref global::{typeFull} self" + (pl == "()" ? ")" : ", " + pl[1..]) + string.Concat(md.ConstraintClauses.Select(c => " " + c))
                        + BodyText(body, arrow);
                    break;
                }
                member = Mods(md.Modifiers) + md.ReturnType.ToString() + " " + hookName + (md.TypeParameterList?.ToString() ?? "")
                    + Params(md.ParameterList) + string.Concat(md.ConstraintClauses.Select(c => " " + c)) + BodyText(md.Body, md.ExpressionBody);
                break;
            }
            case ConstructorDeclarationSyntax cd:
            {
                if (Has(cd.Modifiers, SyntaxKind.StaticKeyword)) throw new Rejected("static constructor");
                if (cd.Initializer != null) throw new Rejected("constructor with a `: " + cd.Initializer.ThisOrBaseKeyword.Text + "(...)` initializer");
                if (cd.Body == null && cd.ExpressionBody == null) throw new Rejected("no body");
                hookName = "_ctor" + suffix;
                member = "public void " + hookName + Params(cd.ParameterList) + BodyText(cd.Body, cd.ExpressionBody);
                break;
            }
            case AccessorDeclarationSyntax ad when ad.Parent?.Parent is PropertyDeclarationSyntax pd:
            {
                if (isStruct) throw new Rejected("struct target: accessor (not supported)");
                if (pd.ExplicitInterfaceSpecifier != null) throw new Rejected("explicit interface implementation");
                if (ad.Body == null && ad.ExpressionBody == null) throw new Rejected("auto accessor");
                var mods = Mods(pd.Modifiers);
                if (ad.Keyword.IsKind(SyntaxKind.GetKeyword))
                {
                    hookName = "get_" + pd.Identifier.ValueText + suffix;
                    member = mods + pd.Type + " " + hookName + "()" + BodyText(ad.Body, ad.ExpressionBody);
                }
                else if (ad.Keyword.IsKind(SyntaxKind.SetKeyword))
                {
                    hookName = "set_" + pd.Identifier.ValueText + suffix;
                    member = mods + "void " + hookName + "(" + pd.Type + " value)" + BodyText(ad.Body, ad.ExpressionBody);
                }
                else throw new Rejected("accessor " + ad.Keyword.Text);
                break;
            }
            case AccessorDeclarationSyntax ad when ad.Parent?.Parent is IndexerDeclarationSyntax ix:
            {
                // (r169, batch 9: UVConnection's indexer set) one accessor of an indexer: get_Item / set_Item with the indexer's
                // parameters (+ value); the other accessor stays generated - the clean part's indexer declaration is not added
                if (isStruct) throw new Rejected("struct target: accessor (not supported)");
                if (ix.ExplicitInterfaceSpecifier != null) throw new Rejected("explicit interface implementation");
                if (ad.Body == null && ad.ExpressionBody == null) throw new Rejected("auto accessor");
                var mods = Mods(ix.Modifiers);
                var ipl = string.Join(", ", ix.ParameterList.Parameters.Select(x => x.WithAttributeLists(default).ToString().Trim()));
                if (ad.Keyword.IsKind(SyntaxKind.GetKeyword))
                {
                    hookName = "get_Item" + suffix;
                    member = mods + ix.Type + " " + hookName + "(" + ipl + ")" + BodyText(ad.Body, ad.ExpressionBody);
                }
                else if (ad.Keyword.IsKind(SyntaxKind.SetKeyword))
                {
                    hookName = "set_Item" + suffix;
                    member = mods + "void " + hookName + "(" + ipl + ", " + ix.Type + " value)" + BodyText(ad.Body, ad.ExpressionBody);
                }
                else throw new Rejected("accessor " + ad.Keyword.Text);
                break;
            }
            case PropertyDeclarationSyntax { ExpressionBody: { } eb } pd:
                if (isStruct) throw new Rejected("struct target: property (not supported)");
                hookName = "get_" + pd.Identifier.ValueText + suffix;
                member = Mods(pd.Modifiers) + pd.Type + " " + hookName + "()" + BodyText(null, eb);
                break;
            default:
                throw new Rejected("member kind " + decl.Kind() + " (not supported)");
        }

        var sb = new StringBuilder();
        sb.Append($"// {key} (clean room: {file}{(verified.Length > 0 ? ", " + verified : "")}): {(added ? "added member" : "replace(all)")}. Generated by editlayer port-clean - the clean body as written.\n");
        var cu = type.SyntaxTree.GetCompilationUnitRoot();
        foreach (var x in cu.Externs) sb.Append(x.ToString().Trim()).Append('\n');
        foreach (var x in cu.Usings) sb.Append(x.ToString().Trim()).Append('\n');
        for (int i = 1; i < chain.Count; i++) sb.Append($"using static global::{(ns.Length > 0 ? ns + "." : "")}{string.Join(".", chain.Take(i))};\n");
        if (staticType || isStruct) sb.Append($"using static global::{typeFull};\n");
        if (ns.Length > 0) sb.Append($"namespace {ns} {{\n");
        foreach (var x in namespaces.SelectMany(x => x.Usings)) sb.Append(x.ToString().Trim()).Append('\n');
        sb.Append(staticType || isStruct ? $"internal static partial class {patch}\n"
            : $"internal {(GenType(typeKey)?.IsAbstract == true || Has(type.Modifiers, SyntaxKind.AbstractKeyword) ? "abstract " : "")}partial class {patch}{tps} : global::{typeRef}{(tps != null && type.ConstraintClauses.Count == 0 ? GenConstraints(typeKey) : string.Concat(type.ConstraintClauses.Select(c => " " + c)))}\n");
        sb.Append("{\n\t").Append(member.TrimEnd()).Append("\n}\n");
        if (ns.Length > 0) sb.Append("}\n");
        var patchFull = (ns.Length > 0 ? ns + "." : "") + patch + arity;
        var desc = $"type\t{typeKey}\t-\t{patchFull}\n" + (ctorRow ? string.Format(replaceDesc, key, patchFull)
            : added ? string.Format(initDesc, typeFull, patchFull) : $"replace\t{key}\t-\t{patchFull}::{hookName}\n");
        return (sb.ToString(), desc, type.Identifier.ValueText);
    }

    static List<string> GenDlls = new();
    // a generic target whose clean part states no constraints (C# allows that on one part of a partial type - batch 4:
    // NetUseManager<T>): patch_T<T> : T<T> must repeat the generated type's constraints (CS0314), read from the generated DLLs
    // the generated type (Roslyn's view of the generated DLLs): its constraints, and whether it is abstract (batch 4: NetUseManager<T>
    // is abstract - a clean part need not say so, but patch_T must, or CS0534 for the abstract members it does not implement)
    static CSharpCompilation genComp;
    static INamedTypeSymbol GenType(string typeKey)
    {
        if (GenDlls.Count == 0) return null;
        genComp ??= CSharpCompilation.Create("gen", references: GenDlls.Select(d => MetadataReference.CreateFromFile(d)),
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary).WithMetadataImportOptions(MetadataImportOptions.All));   // private members too (closures, private setters)
        foreach (var r in genComp.References)
            if (genComp.GetAssemblyOrModuleSymbol(r) is IAssemblySymbol asm && asm.GetTypeByMetadataName(typeKey) is { } t) return t;
        return null;
    }
    static string GenConstraints(string typeKey)
    {
        if (GenDlls.Count == 0) return "";
        if (GenType(typeKey) is { } t)
        {
            var sb = new StringBuilder();
            foreach (var tp in t.TypeParameters)
            {
                var l = new List<string>();
                if (tp.HasReferenceTypeConstraint) l.Add("class");
                if (tp.HasUnmanagedTypeConstraint) l.Add("unmanaged"); else if (tp.HasValueTypeConstraint) l.Add("struct");
                l.AddRange(tp.ConstraintTypes.Select(c => c.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)));
                if (tp.HasConstructorConstraint && !tp.HasValueTypeConstraint) l.Add("new()");
                if (l.Count > 0) sb.Append($" where {tp.Name} : {string.Join(", ", l)}");
            }
            return sb.ToString();
        }
        throw new Rejected("generic target type " + typeKey + " not found in the generated assemblies (its constraints)");
    }
    static HashSet<string> GenKeys;

    // a constructor row's type: the one declaration in the clean file whose graft name is the key's type
    static TypeDeclarationSyntax CtorDecl(Side side, string key)
    {
        var tn = key[..key.IndexOf("::")];
        var hits = side.Root.DescendantNodes().OfType<TypeDeclarationSyntax>().Where(t =>
            string.Join(".", t.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse().Select(x => x.Name.ToString())
                .Concat(t.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().Reverse().Select(x => x.Identifier.ValueText + (x.TypeParameterList != null ? "`" + x.TypeParameterList.Parameters.Count : "")))) == tn).ToList();
        if (hits.Count != 1) throw new Rejected($"{hits.Count} declarations of {tn} in the clean file (constructor row: exactly one)");
        return hits[0];
    }

    // a constructor row: C# runs the field initialisers (textual order), then the base constructor, then the body. The clean type's
    // initialisers of the generated type's own fields (+ an explicit parameterless constructor's body) become
    //   .cctor: one static hook `_cctor__clean_N` (initialisers, then the body) - descriptor replace (no base call in a static ctor)
    //   .ctor:  `_ctorinit__clean_N` (the initialisers) + `_ctor__clean_N` (the body, if any) - descriptor replace_ctor: graft keeps the
    //           generated constructor's parameterless base-constructor call between the two (graft Patch.ReplaceCtor)
    //           A constructor with parameters (batch 3/4: UgNPCTalkModel(SheetSheet1), WalkingCharacterModel(WalkData), PofinCookModel(..)):
    //           the clean constructor with the key's parameter count (exactly one) - its body hook takes the same parameters (graft
    //           passes the generated constructor's arguments through)
    // ({0} = the key, {1} = the patch type in the returned descriptor format)
    static (string member, string desc) CtorMember(TypeDeclarationSyntax type, string key, string suffix)
    {
        bool stat = key.Contains("::.cctor(");
        var keyParams = key[(key.IndexOf('(') + 1)..^1];
        int pc = keyParams.Length == 0 ? 0 : keyParams.Split(',').Length;   // (graft keys name no generic arguments with commas in ctor rows so far)
        if (stat && pc != 0) throw new Rejected("static constructor with parameters");
        var tn = key[..key.IndexOf("::")];
        var inits = new List<string>();
        foreach (var fd in type.Members.OfType<FieldDeclarationSyntax>())
        {
            if (Has(fd.Modifiers, SyntaxKind.ConstKeyword) || Has(fd.Modifiers, SyntaxKind.StaticKeyword) != stat) continue;
            foreach (var v in fd.Declaration.Variables)
            {
                if (v.Initializer == null) continue;
                if (GenKeys != null && !GenKeys.Contains(tn + "::" + v.Identifier.ValueText)) throw new Rejected("initialiser of a field the generated type lacks: " + v.Identifier.ValueText);
                inits.Add($"{v.Identifier.ValueText} = {v.Initializer.Value.ToString().Trim()};");
            }
        }
        if (type.Members.OfType<PropertyDeclarationSyntax>().Any(p => p.Initializer != null && Has(p.Modifiers, SyntaxKind.StaticKeyword) == stat))
            throw new Rejected("property initialiser in a constructor row (not supported)");
        var ctors = type.Members.OfType<ConstructorDeclarationSyntax>().Where(c => Has(c.Modifiers, SyntaxKind.StaticKeyword) == stat && c.ParameterList.Parameters.Count == pc).ToList();
        string body = "";
        if (ctors.Count > 1) throw new Rejected($"more than one constructor with {pc} parameters");
        if (pc > 0 && ctors.Count == 0) throw new Rejected($"no constructor with {pc} parameters in the clean type");
        if (ctors.Count == 1)
        {
            var c = ctors[0];
            if (c.Initializer != null && (c.Initializer.IsKind(SyntaxKind.ThisConstructorInitializer) || c.Initializer.ArgumentList.Arguments.Count > 0))
                throw new Rejected("constructor with a `: " + c.Initializer.ThisOrBaseKeyword.Text + "(...)` initializer");
            body = c.Body != null ? string.Join("\n", c.Body.Statements.Select(s => "\t\t" + s.ToFullString().Trim())) : c.ExpressionBody != null ? "\t\t" + c.ExpressionBody.Expression + ";" : "";
        }
        string Block(IEnumerable<string> l) => "\n\t{\n" + string.Join("\n", l.Where(x => x.Trim().Length > 0)) + "\n\t}";
        if (stat)
            return ($"public static void _cctor{suffix}()" + Block(inits.Select(i => "\t\t" + i).Append(body)), "replace\t{0}\t-\t{1}::_cctor" + suffix + "\n");
        var member = $"public void _ctorinit{suffix}()" + Block(inits.Select(i => "\t\t" + i));
        if (body.Trim().Length > 0) member += $"\n\tpublic void _ctor{suffix}" + (pc > 0 ? Params(ctors[0].ParameterList) : "()") + Block(new[] { body });
        return (member, "replace_ctor\t{0}\t" + (body.Trim().Length > 0 ? "{1}::_ctor" + suffix : "-") + "\t{1}::_ctorinit" + suffix + "\n");
    }

    // a static class's hook sees the type's members through `using static T` - but C# does not bring EXTENSION methods in by simple
    // name that way (batch 4: EvolveTableExtensions.GetEvolutionCondition calls GetEvolutionRouteNum(self) -> CS0103). An unqualified
    // call of a method the generated type has (GenKeys) and the body does not declare locally becomes global::T.Name(...).
    static MethodDeclarationSyntax QualifyOwnStatics(MethodDeclarationSyntax md, string typeKey, string typeFull)
    {
        if (GenKeys == null) return md;
        var locals = md.DescendantNodes().OfType<LocalFunctionStatementSyntax>().Select(f => f.Identifier.ValueText).ToHashSet();
        var calls = md.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(i => i.Expression is SimpleNameSyntax sn
            && !locals.Contains(sn.Identifier.ValueText)
            && GenKeys.Any(k => k.StartsWith(typeKey + "::" + sn.Identifier.ValueText + "(") || k.StartsWith(typeKey + "::" + sn.Identifier.ValueText + "`"))).ToList();
        return md.ReplaceNodes(calls.Select(c => c.Expression), (o, n) => SyntaxFactory.ParseExpression("global::" + typeFull + "." + n.ToString().Trim()).WithTriviaFrom(n));
    }

    // a struct method's body for a static hook with `ref T self`: `this` -> self, a bare instance member of T -> self.<member>.
    // Instance / static names come from the generated type's metadata (GenDlls); a local or parameter named like an instance member,
    // or a used name that is both, is refused. What this misses the patch compile refuses (CS0120 / CS0176), it cannot pass silently.
    static (BlockSyntax, ArrowExpressionClauseSyntax) SelfRewrite(MethodDeclarationSyntax md, string typeKey)
    {
        var (inst, stat) = MetaMembers(typeKey);
        var locals = md.ParameterList.Parameters.Select(p => p.Identifier.ValueText).ToHashSet();
        SyntaxNode bodyNode = (SyntaxNode)md.Body ?? md.ExpressionBody;
        foreach (var v in bodyNode.DescendantNodes())
            switch (v)
            {
                case VariableDeclaratorSyntax d: locals.Add(d.Identifier.ValueText); break;
                case SingleVariableDesignationSyntax s: locals.Add(s.Identifier.ValueText); break;
                case ForEachStatementSyntax f: locals.Add(f.Identifier.ValueText); break;
                case ParameterSyntax p: locals.Add(p.Identifier.ValueText); break;
                case CatchDeclarationSyntax c: locals.Add(c.Identifier.ValueText); break;
                case LocalFunctionStatementSyntax l: locals.Add(l.Identifier.ValueText); break;
            }
        if (locals.FirstOrDefault(inst.Contains) is { } clash) throw new Rejected("struct target: local / parameter named like an instance member: " + clash);
        var rw = new SelfRewriter(inst, stat);
        var outNode = rw.Visit(bodyNode);
        if (rw.Ambiguous != null) throw new Rejected("struct target: name both static and instance: " + rw.Ambiguous);
        return (outNode as BlockSyntax, outNode as ArrowExpressionClauseSyntax);
    }

    sealed class SelfRewriter(HashSet<string> inst, HashSet<string> stat) : CSharpSyntaxRewriter
    {
        public string Ambiguous;
        public override SyntaxNode VisitThisExpression(ThisExpressionSyntax node) => SyntaxFactory.IdentifierName("self").WithTriviaFrom(node);
        public override SyntaxNode VisitIdentifierName(IdentifierNameSyntax node) => Self(node) ?? base.VisitIdentifierName(node);
        public override SyntaxNode VisitGenericName(GenericNameSyntax node) => Self(node) ?? base.VisitGenericName(node);
        SyntaxNode Self(SimpleNameSyntax node)
        {
            var name = node.Identifier.ValueText;
            if (!inst.Contains(name)) return null;
            switch (node.Parent)
            {
                case MemberAccessExpressionSyntax ma when ma.Name == node: return null;
                case QualifiedNameSyntax q when q.Right == node: return null;
                case MemberBindingExpressionSyntax: return null;
                case NameColonSyntax or NameEqualsSyntax: return null;
                case AliasQualifiedNameSyntax: return null;
            }
            if (stat.Contains(name)) { Ambiguous ??= name; return null; }
            var inner = (SimpleNameSyntax)(node is GenericNameSyntax g ? base.VisitGenericName(g) : node);
            return SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, SyntaxFactory.IdentifierName("self"), inner.WithoutTrivia()).WithTriviaFrom(node);
        }
    }

    // instance / static member names (fields, methods, properties through their accessors) of a generated type, by graft name
    static (HashSet<string> inst, HashSet<string> stat) MetaMembers(string typeKey)
    {
        var inst = new HashSet<string> { "ToString", "GetHashCode", "Equals", "GetType" };
        var stat = new HashSet<string>();
        bool found = false;
        foreach (var dll in GenDlls)
        {
            using var pe = new System.Reflection.PortableExecutable.PEReader(File.OpenRead(dll));
            var r = System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader(pe);
            string Full(System.Reflection.Metadata.TypeDefinition td) => td.GetDeclaringType().IsNil
                ? (td.Namespace.IsNil || r.GetString(td.Namespace).Length == 0 ? "" : r.GetString(td.Namespace) + ".") + r.GetString(td.Name)
                : Full(r.GetTypeDefinition(td.GetDeclaringType())) + "." + r.GetString(td.Name);
            foreach (var h in r.TypeDefinitions)
            {
                var td = r.GetTypeDefinition(h);
                if (Full(td) != typeKey) continue;
                found = true;
                foreach (var fh in td.GetFields())
                {
                    var f = r.GetFieldDefinition(fh);
                    ((f.Attributes & System.Reflection.FieldAttributes.Static) != 0 ? stat : inst).Add(r.GetString(f.Name));
                }
                foreach (var mh in td.GetMethods())
                {
                    var m = r.GetMethodDefinition(mh);
                    var nm = r.GetString(m.Name);
                    if (nm.StartsWith(".")) continue;
                    var set = (m.Attributes & System.Reflection.MethodAttributes.Static) != 0 ? stat : inst;
                    set.Add(nm);
                    if (nm.StartsWith("get_") || nm.StartsWith("set_")) set.Add(nm[4..]);
                }
            }
        }
        if (!found) throw new Rejected("struct target: type not in the generated assemblies: " + typeKey);
        return (inst, stat);
    }

    // the hook's modifiers: public, plus the member's own static / unsafe / async; access, override, virtual, new, sealed, extern dropped
    static string Mods(SyntaxTokenList mods)
    {
        var s = "public ";
        foreach (var k in new[] { SyntaxKind.StaticKeyword, SyntaxKind.UnsafeKeyword, SyntaxKind.AsyncKeyword })
            if (Has(mods, k)) s += SyntaxFacts.GetText(k) + " ";
        return s;
    }

    // the parameter list as written, without attributes and without an extension method's `this`
    static string Params(ParameterListSyntax pl) => "(" + string.Join(", ", pl.Parameters.Select(p =>
        p.WithAttributeLists(default).WithModifiers(SyntaxFactory.TokenList(p.Modifiers.Where(m => !m.IsKind(SyntaxKind.ThisKeyword)))).ToString().Trim())) + ")";

    static string BodyText(BlockSyntax body, ArrowExpressionClauseSyntax arrow) =>
        body != null ? "\n\t" + body.ToFullString().Trim() : " " + arrow.ToString().Trim() + ";";

    // A display-class lambda row (batches 4-6: CardModelViewController.<>c__DisplayClass47_0::<LoadModels>b__0, UgMainProc
    // .<>c__DisplayClass8_1::<EncountMonsLot>b__6, ListExtension.<>c__DisplayClass4_0`2::<FindMin>b__0 / 5_0`2 FindMax,
    // SanpoUroUro.<>c__DisplayClass1_0::<DoAction>b__1). The generated host keeps creating its closure and passing the generated
    // lambda; only the lambda's body is replaced. The clean side names the lambda P_b__N (C# cannot declare <P>b__N), either
    //   (i)  as a method of a nested class DisplayClassN_M standing for the closure (its fields / the host's captured variables), or
    //   (ii) as a method of the outer type taking the captured variables as parameters (by name) before the lambda's own ones
    //        (an instance helper is called on the closure's <>4__this).
    // Both become a STATIC hook on the outer type's patch class: each captured variable as `ref` to the closure's field (descriptor
    // locals &name - graft follows the CS$<>8__locals chain to an enclosing scope's closure), then the lambda's own parameters by
    // value (^name, the generated parameter names, by position). (i) the hook's body is the clean method's body - its captured
    // variables read and written through the refs, i.e. the closure's fields, as the generated lambda does; (ii) the hook calls the
    // clean helper, which is added to the outer type as written. The generated closure's field names map to C# names by <,> -> _
    // (<>4__this -> __4__this). Refused: a body using `this`, a captured name the body also declares, parameter counts that differ.
    static List<(string key, string src, string desc, bool added)> LambdaRow(Side side, string key, System.Text.RegularExpressions.Match dm, int n, string file, string verified)
    {
        string outerKey = dm.Groups[1].Value, dc = dm.Groups[2].Value, arity = dm.Groups[3].Value, named = dm.Groups[4].Value + "_b__" + dm.Groups[5].Value;
        string FullName(TypeDeclarationSyntax t)
        {
            var ns = string.Join(".", t.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse().Select(x => x.Name.ToString()));
            var chain = t.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().Reverse().Select(x => x.Identifier.ValueText);
            return (ns.Length > 0 ? ns + "." : "") + string.Join(".", chain);
        }
        string MetaName(TypeDeclarationSyntax t)
        {
            var ns = string.Join(".", t.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse().Select(x => x.Name.ToString()));
            var chain = t.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().Reverse().Select(x => x.Identifier.ValueText + (x.TypeParameterList != null ? "`" + x.TypeParameterList.Parameters.Count : ""));
            return (ns.Length > 0 ? ns + "." : "") + string.Join("+", chain);
        }
        var cands = side.Root.DescendantNodes().OfType<MethodDeclarationSyntax>().Where(m => m.Identifier.ValueText == named && m.Parent is TypeDeclarationSyntax).ToList();
        var nestedForm = cands.Where(m => m.Parent is ClassDeclarationSyntax c && c.Identifier.ValueText == dc && c.Parent is TypeDeclarationSyntax o && FullName(o) == outerKey).ToList();
        var helperForm = cands.Where(m => FullName((TypeDeclarationSyntax)m.Parent!) == outerKey).ToList();
        if (nestedForm.Count + helperForm.Count != 1) throw new Rejected($"display-class lambda: {nestedForm.Count} nested-class and {helperForm.Count} outer-type methods named {named}");
        var md = nestedForm.Count == 1 ? nestedForm[0] : helperForm[0];
        var outer = (TypeDeclarationSyntax)(nestedForm.Count == 1 ? md.Parent!.Parent! : md.Parent!);
        var gdc = GenType(MetaName(outer) + "+<>c__" + dc + arity) ?? throw new Rejected("display-class lambda: the generated closure <>c__" + dc + arity + " not found");
        var gls = gdc.GetMembers("<" + dm.Groups[4].Value + ">b__" + dm.Groups[5].Value).OfType<IMethodSymbol>().ToList();
        if (gls.Count != 1) throw new Rejected($"display-class lambda: {gls.Count} generated methods <{dm.Groups[4].Value}>b__{dm.Groups[5].Value}");
        var gl = gls[0];
        // the captured variables: the closure's fields and its enclosing scopes' (CS$<>8__localsN), C# name -> generated name + type
        var cap = new Dictionary<string, (string gen, ITypeSymbol type)>();
        void Walk(INamedTypeSymbol t, int depth)
        {
            foreach (var f in t.GetMembers().OfType<IFieldSymbol>().Where(f => !f.IsStatic))
                if (f.Name.StartsWith("CS$<>8__locals")) { if (depth < 8 && f.Type is INamedTypeSymbol nt) Walk(nt, depth + 1); }
                else if (!f.Name.StartsWith("<>9__")) cap.TryAdd(f.Name.Replace('<', '_').Replace('>', '_'), (f.Name, f.Type));
        }
        Walk(gdc, 0);
        var lamParams = md.ParameterList.Parameters.ToList();
        var hookParams = new List<string>(); var locals = new List<string>(); var args = new List<string>();
        var suffixName = named + "_lambda";
        string synth;
        if (nestedForm.Count == 1)
        {
            if (md.DescendantNodes().OfType<ThisExpressionSyntax>().Any() || md.DescendantNodes().OfType<BaseExpressionSyntax>().Any()) throw new Rejected("display-class lambda: the clean body uses this / base");
            if (gdc.IsGenericType) throw new Rejected("display-class lambda: a generic closure with a nested clean class (not supported)");
            if (lamParams.Count != gl.Parameters.Length) throw new Rejected($"display-class lambda: the clean method takes {lamParams.Count} parameters, the generated lambda {gl.Parameters.Length}");
            var declared = md.DescendantNodes().Select(x => x switch { VariableDeclaratorSyntax v => v.Identifier.ValueText, SingleVariableDesignationSyntax d => d.Identifier.ValueText,
                ForEachStatementSyntax fe => fe.Identifier.ValueText, ParameterSyntax ps => ps.Identifier.ValueText, _ => null }).Where(x => x != null)
                .Concat(lamParams.Select(x => x.Identifier.ValueText)).ToHashSet();
            var cleanFields = ((ClassDeclarationSyntax)md.Parent!).Members.OfType<FieldDeclarationSyntax>()
                .SelectMany(f => f.Declaration.Variables.Select(v => (v.Identifier.ValueText, f.Declaration.Type.ToString()))).ToDictionary(x => x.Item1, x => x.Item2);
            var used = new List<string>();
            foreach (var id in md.DescendantNodes().OfType<IdentifierNameSyntax>())
            {
                var nm = id.Identifier.ValueText;
                if (id.Parent is MemberAccessExpressionSyntax ma && ma.Name == id) continue;
                if (id.Parent is NameColonSyntax || id.Parent is QualifiedNameSyntax) continue;
                if (!cap.ContainsKey(nm) || used.Contains(nm)) continue;
                if (declared.Contains(nm)) throw new Rejected($"display-class lambda: the clean body declares {nm}, a captured variable's name");
                used.Add(nm);
            }
            foreach (var u in used)
            {
                hookParams.Add("ref " + (cleanFields.TryGetValue(u, out var ft) ? ft : cap[u].type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)) + " " + u);
                locals.Add("&" + cap[u].gen);
            }
            for (int i = 0; i < lamParams.Count; i++) { hookParams.Add(lamParams[i].WithAttributeLists(default).ToString().Trim()); locals.Add("^" + gl.Parameters[i].Name); }
            synth = $"internal static {md.ReturnType} {suffixName}{md.TypeParameterList}({string.Join(", ", hookParams)}){string.Concat(md.ConstraintClauses.Select(c => " " + c))}"
                + BodyText(md.Body, md.ExpressionBody);
        }
        else
        {
            int own = 0;
            static string Norm(string t) => System.Text.RegularExpressions.Regex.Replace(t.Replace("global::", "").Replace(" ", ""), @"(\w+\.)+", "");
            var byName = lamParams.Where(x => cap.ContainsKey(x.Identifier.ValueText)).Select(x => x.Identifier.ValueText).ToHashSet();
            int unmatched = lamParams.Count - byName.Count;
            var byType = new Dictionary<string, string>();   // helper parameter -> C# name of the closure field (by unique type)
            if (unmatched > gl.Parameters.Length)
                foreach (var x in lamParams.Where(x => !byName.Contains(x.Identifier.ValueText)))
                {
                    var fs = cap.Where(c => !byName.Contains(c.Key) && !byType.ContainsValue(c.Key)
                        && Norm(c.Value.type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)) == Norm(x.Type!.ToString())).ToList();
                    if (fs.Count == 1 && unmatched - byType.Count > gl.Parameters.Length) byType[x.Identifier.ValueText] = fs[0].Key;
                }
            // (r168) a helper parameter that takes the host's cached delegate (batch 8: UIPofinCase 35_0 b__1's onSelected = the closure's
            // <>9__4 over b__4): the compiler cache <>9__N of the same delegate type - the closure chain's instance caches, then the
            // outer type's <>c statics - unique by type, matched only for parameters left over after the captured variables; graft's
            // `$<>9__N` loads the cache, creating the delegate over its lambda when null (as the host would). Refused when a generated
            // lambda parameter has that type too (which one is own would be a guess).
            var byCache = new Dictionary<string, string>();
            if (unmatched - byType.Count > gl.Parameters.Length)
            {
                var caches = new List<(string gen, ITypeSymbol type)>();
                void WalkC(INamedTypeSymbol t, int depth)
                {
                    foreach (var f in t.GetMembers().OfType<IFieldSymbol>().Where(f => !f.IsStatic))
                        if (f.Name.StartsWith("CS$<>8__locals")) { if (depth < 8 && f.Type is INamedTypeSymbol nt) WalkC(nt, depth + 1); }
                        else if (f.Name.StartsWith("<>9__")) caches.Add((f.Name, f.Type));
                }
                WalkC(gdc, 0);
                if (GenType(MetaName(outer) + "+<>c") is { } gc)
                    caches.AddRange(gc.GetMembers().OfType<IFieldSymbol>().Where(f => f.IsStatic && f.Name.StartsWith("<>9__")).Select(f => (f.Name, f.Type)));
                foreach (var x in lamParams.Where(x => !byName.Contains(x.Identifier.ValueText) && !byType.ContainsKey(x.Identifier.ValueText)))
                {
                    if (x.Modifiers.Any(m => m.IsKind(SyntaxKind.RefKeyword))) continue;
                    var cs = caches.Where(c => !byCache.ContainsValue(c.gen) && Norm(c.type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)) == Norm(x.Type!.ToString())).ToList();
                    if (cs.Count == 0) continue;
                    if (cs.Count > 1) throw new Rejected($"display-class lambda: helper parameter {x.Identifier.ValueText} matches {cs.Count} delegate caches ({string.Join(", ", cs.Select(c => c.gen))})");
                    if (gl.Parameters.Any(gp => Norm(gp.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)) == Norm(x.Type!.ToString())))
                        throw new Rejected($"display-class lambda: helper parameter {x.Identifier.ValueText} has a delegate cache's type and so has a generated lambda parameter");
                    if (unmatched - byType.Count - byCache.Count > gl.Parameters.Length) byCache[x.Identifier.ValueText] = cs[0].gen;
                }
            }
            foreach (var p in lamParams)
            {
                var nm = p.Identifier.ValueText;
                var type = p.Type!.ToString();
                if (p.Modifiers.Any(m => m.IsKind(SyntaxKind.OutKeyword) || m.IsKind(SyntaxKind.InKeyword) || m.IsKind(SyntaxKind.ParamsKeyword))) throw new Rejected("display-class lambda: helper parameter " + nm + " is out / in / params");
                bool isRef = p.Modifiers.Any(m => m.IsKind(SyntaxKind.RefKeyword));
                if (byCache.TryGetValue(nm, out var cacheName)) { hookParams.Add(type + " " + nm); locals.Add("$" + cacheName); args.Add(nm); }
                else if (byType.TryGetValue(nm, out var fieldName)) { hookParams.Add("ref " + type + " " + nm); locals.Add("&" + cap[fieldName].gen); args.Add((isRef ? "ref " : "") + nm); }
                else if (cap.TryGetValue(nm, out var c))
                {
                    hookParams.Add("ref " + type + " " + nm); locals.Add("&" + c.gen); args.Add((isRef ? "ref " : "") + nm);
                }
                else
                {
                    if (isRef) throw new Rejected("display-class lambda: helper parameter " + nm + " is ref but no captured variable");
                    if (own >= gl.Parameters.Length) throw new Rejected("display-class lambda: the helper takes more own parameters than the generated lambda");
                    hookParams.Add(type + " " + nm); locals.Add("^" + gl.Parameters[own++].Name); args.Add(nm);
                }
            }
            if (own != gl.Parameters.Length) throw new Rejected($"display-class lambda: the helper takes {own} own parameters, the generated lambda {gl.Parameters.Length}");
            var targs = md.TypeParameterList != null ? "<" + string.Join(", ", md.TypeParameterList.Parameters.Select(x => x.Identifier.ValueText)) + ">" : "";
            // an instance helper (batch 7: PokemonStatusPanelTrainerMemo.SetupEncounterText_b__0): called on the closure's <>4__this
            string recv = "";
            if (!md.Modifiers.Any(m => m.IsKind(SyntaxKind.StaticKeyword)))
            {
                if (!cap.TryGetValue("__4__this", out var th)) throw new Rejected("display-class lambda: instance helper, but the closure keeps no <>4__this");
                if (lamParams.Any(x => x.Identifier.ValueText == "__4__this")) throw new Rejected("display-class lambda: helper parameter named __4__this");
                // typed as the patch class: the helper is its member (added to the outer type by the merge, which maps patch_T to T)
                if (outer.TypeParameterList != null) throw new Rejected("display-class lambda: instance helper of a generic type (not supported)");
                hookParams.Insert(0, "ref patch_" + string.Join("_", outer.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().Reverse().Select(x => x.Identifier.ValueText)) + " __4__this"); locals.Insert(0, "&" + th.gen); recv = "__4__this.";
            }
            var call = $"{recv}{named}{targs}({string.Join(", ", args)})";
            synth = $"internal static {md.ReturnType} {suffixName}{md.TypeParameterList}({string.Join(", ", hookParams)}){string.Concat(md.ConstraintClauses.Select(c => " " + c))}\n\t{{ "
                + (md.ReturnType is PredefinedTypeSyntax { Keyword.RawKind: (int)SyntaxKind.VoidKeyword } ? call + ";" : "return " + call + ";") + " }";
        }
        var synthDecl = (MethodDeclarationSyntax)SyntaxFactory.ParseMemberDeclaration(synth)!;
        var hookAnn = new SyntaxAnnotation(); var helperAnn = new SyntaxAnnotation();
        SyntaxNode root = md.SyntaxTree.GetRoot();
        if (nestedForm.Count == 1) root = root.ReplaceNode(md.Parent!, synthDecl.WithAdditionalAnnotations(hookAnn));
        else root = root.ReplaceNode(md, new SyntaxNode[] { md.WithAdditionalAnnotations(helperAnn), synthDecl.WithAdditionalAnnotations(hookAnn) });
        root = CSharpSyntaxTree.Create((CSharpSyntaxNode)root, (CSharpParseOptions)md.SyntaxTree.Options).GetRoot();
        var res = new List<(string, string, string, bool)>();
        var (src, desc, _) = Hook(root.GetAnnotatedNodes(hookAnn).Single(), key, n, file, verified);
        // the replace line gets the locals column
        var lines = desc.TrimEnd('\n').Split('\n');
        for (int i = 0; i < lines.Length; i++) if (lines[i].StartsWith("replace\t")) lines[i] += "\t" + string.Join(";", locals);
        res.Add((key, src, string.Join("\n", lines) + "\n", false));
        if (helperForm.Count == 1)
        {
            var hkey = outerKey + "::" + named + "(" + string.Join(",", md.ParameterList.Parameters.Select(x => x.Type!.ToString())) + ")";
            var (hsrc, hdesc, _) = Hook(root.GetAnnotatedNodes(helperAnn).Single(), hkey, n, file, verified, added: true);
            res.Add((hkey, hsrc, hdesc, true));
        }
        return res;
    }

    // (r169, batch 9: PlayerPrefsProvider<T>.Clear - `(_instance as PlayerPrefsProvider<T>).Initialization()`, a protected virtual) a
    // protected instance member reached through a qualifier cast to the target type itself: legal in the target type, CS1540 in the
    // patch class deriving from it (graft publicize keeps protected virtuals protected - overrides must match). The cast / `as` names
    // the patch class instead (C# then allows the access); graft's merge maps patch_T back to T, so the IL is the original's
    // castclass / isinst T. Only `as` / cast qualifiers naming the target type are rewritten.
    static SyntaxNode ProtectedQualifierRewrite(SyntaxNode decl, string typeKey, string typeFull, string patchRef)
    {
        if (GenType(typeKey) is not { } gt) return decl;
        var prot = new HashSet<string>();
        for (var t = gt; t != null; t = t.BaseType)
            foreach (var m in t.GetMembers())
                if (!m.IsStatic && m.DeclaredAccessibility is Accessibility.Protected or Accessibility.ProtectedOrInternal or Accessibility.ProtectedAndInternal) prot.Add(m.Name);
        static string Bare(string x) => System.Text.RegularExpressions.Regex.Replace(x.Replace("global::", ""), @"\s|<.*>", "");
        var simple = typeFull.Split('.').Last();
        var types = decl.DescendantNodes().OfType<MemberAccessExpressionSyntax>().Where(ma => prot.Contains(ma.Name.Identifier.ValueText)).Select(ma =>
        {
            var e = ma.Expression;
            while (e is ParenthesizedExpressionSyntax pe) e = pe.Expression;
            return e switch { BinaryExpressionSyntax be when be.IsKind(SyntaxKind.AsExpression) => be.Right as TypeSyntax, CastExpressionSyntax ce => ce.Type, _ => null };
        }).Where(ts => ts != null && (Bare(ts.ToString()) == typeFull || Bare(ts.ToString()) == simple)).ToList();
        if (types.Count == 0) return decl;
        Console.WriteLine($"  port-clean: protected access through a {simple} qualifier -> {patchRef} ({types.Count}) in {typeKey}");
        var ann = new SyntaxAnnotation();
        var root = decl.SyntaxTree.GetRoot().ReplaceNode(decl, decl.WithAdditionalAnnotations(ann));
        var nd = root.GetAnnotatedNodes(ann).Single();
        var nts = nd.DescendantNodes().OfType<TypeSyntax>().Where(x => types.Any(o => o.Span == x.Span && o.ToString() == x.ToString())).ToList();
        root = root.ReplaceNodes(nts, (o, r) => SyntaxFactory.ParseTypeName(patchRef).WithTriviaFrom(o));
        root = CSharpSyntaxTree.Create((CSharpSyntaxNode)root, (CSharpParseOptions)decl.SyntaxTree.Options).GetRoot();
        return root.GetAnnotatedNodes(ann).Single();
    }

    // A clean body that stores a get-only auto-property (batch 4: DigBoard() - `BuildupMap = ...`, CS0200 outside the type's own
    // constructor) or raises / reads a field-like event (batch 6: FureaiPokeController.PlayerNear - `OnPlayerNear(model)`, CS0079
    // outside the declaring type): the hook reads / writes the backing field under the reference's speakable name X__backing (graft
    // publicize renames it there; graft's merge maps X__backing back to <P>k__BackingField / the event's field E). Only names the
    // generated type itself declares as such (Roslyn's view of the generated DLL); `+=` / `-=` on an event stay the event.
    static SyntaxNode BackingRewrite(SyntaxNode decl)
    {
        var type = decl as TypeDeclarationSyntax ?? decl.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
        if (type == null) return decl;
        var ns = string.Join(".", type.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse().Select(x => x.Name.ToString()));
        var meta = (ns.Length > 0 ? ns + "." : "") + string.Join("+", type.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().Reverse()
            .Select(x => x.Identifier.ValueText + (x.TypeParameterList != null ? "`" + x.TypeParameterList.Parameters.Count : "")));
        if (GenType(meta) is not { } gt) return decl;
        var events = gt.GetMembers().OfType<IEventSymbol>().Select(e => e.Name).ToHashSet();
        var getOnly = gt.GetMembers().OfType<IPropertySymbol>().Where(pp => pp.SetMethod == null && !pp.IsAbstract && !pp.IsIndexer).Select(pp => pp.Name).ToHashSet();
        // a parameter or local of the member (a lambda's too) named like the event / property: its unqualified uses INSIDE ITS
        // SCOPE bind to it, not to the member, and stay as written (only `this.X` is then the member). Outside that scope (e.g. after
        // a lambda whose parameter has the name) the name is the member again and is rewritten as usual.
        // (per member: a constructor row's decl is the whole type)
        var declsOf = new Dictionary<SyntaxNode, List<(string Name, SyntaxNode Scope)>>();
        bool Shadowed(IdentifierNameSyntax id)
        {
            var member = id.Ancestors().FirstOrDefault(a => a == decl || a is MemberDeclarationSyntax && a.Parent is TypeDeclarationSyntax) ?? decl;
            if (!declsOf.TryGetValue(member, out var list)) declsOf[member] = list = Declared(member);
            var nm = id.Identifier.ValueText;
            return list.Any(d => d.Name == nm && d.Scope.Span.Contains(id.Span) && id.Ancestors().Contains(d.Scope));
        }
        // a declaration's scope: a parameter's function, a local's block (or its for / using / fixed statement), a foreach's
        // statement, a catch's clause; a pattern or out variable is given its whole enclosing block (the wider reading: a use it
        // might cover stays as written, as before)
        static SyntaxNode Function(SyntaxNode n) => n.Ancestors().FirstOrDefault(a => a is AnonymousFunctionExpressionSyntax ||
            a is BaseMethodDeclarationSyntax || a is LocalFunctionStatementSyntax || a is AccessorDeclarationSyntax ||
            a is MemberDeclarationSyntax && a.Parent is TypeDeclarationSyntax);
        static SyntaxNode Block(SyntaxNode n) => n.Ancestors().FirstOrDefault(a => a is BlockSyntax || a is SwitchSectionSyntax ||
            a is AnonymousFunctionExpressionSyntax || a is MemberDeclarationSyntax && a.Parent is TypeDeclarationSyntax);
        static List<(string, SyntaxNode)> Declared(SyntaxNode member) => member.DescendantNodes().Select(x => x switch
        {
            ParameterSyntax ps => (ps.Identifier.ValueText, Function(ps)),
            VariableDeclaratorSyntax vd when vd.Parent?.Parent is LocalDeclarationStatementSyntax ld => (vd.Identifier.ValueText, Block(ld)),
            VariableDeclaratorSyntax vd when vd.Parent?.Parent is StatementSyntax st => (vd.Identifier.ValueText, (SyntaxNode)st),
            ForEachStatementSyntax fe => (fe.Identifier.ValueText, fe),
            SingleVariableDesignationSyntax sv => (sv.Identifier.ValueText, Block(sv)),
            CatchDeclarationSyntax cd => (cd.Identifier.ValueText, cd.Parent),
            LocalFunctionStatementSyntax lf => (lf.Identifier.ValueText, Block(lf)),
            _ => ((string)null, (SyntaxNode)null),
        }).Where(x => !string.IsNullOrEmpty(x.Item1) && x.Item2 != null).ToList();
        var ids = decl.DescendantNodes().OfType<IdentifierNameSyntax>().Where(id =>
        {
            var nm = id.Identifier.ValueText;
            SyntaxNode e = id.Parent is MemberAccessExpressionSyntax ma && ma.Name == id ? (ma.Expression is ThisExpressionSyntax ? ma : null) : id;
            if (e == null) return false;
            if (e == id && Shadowed(id)) return false;
            if (events.Contains(nm))
                return !(e.Parent is AssignmentExpressionSyntax asg && asg.Left == e && (asg.IsKind(SyntaxKind.AddAssignmentExpression) || asg.IsKind(SyntaxKind.SubtractAssignmentExpression)));
            if (getOnly.Contains(nm))
                return e.Parent is AssignmentExpressionSyntax asg2 && asg2.Left == e;
            return false;
        }).ToList();
        if (ids.Count == 0) return decl;
        Console.WriteLine($"  port-clean: {string.Join(", ", ids.Select(i => i.Identifier.ValueText).Distinct())} -> X__backing in {meta}");
        var ann = new SyntaxAnnotation();
        var root = decl.SyntaxTree.GetRoot().ReplaceNode(decl, decl.WithAdditionalAnnotations(ann));
        var nd = root.GetAnnotatedNodes(ann).Single();
        var nids = nd.DescendantNodes().OfType<IdentifierNameSyntax>().Where(x => ids.Any(o => o.Span == x.Span && o.Identifier.ValueText == x.Identifier.ValueText)).ToList();
        root = root.ReplaceNodes(nids, (o, r) => SyntaxFactory.IdentifierName(o.Identifier.ValueText + "__backing").WithTriviaFrom(o));
        root = CSharpSyntaxTree.Create((CSharpSyntaxNode)root, (CSharpParseOptions)decl.SyntaxTree.Options).GetRoot();
        return root.GetAnnotatedNodes(ann).Single();
    }
}
