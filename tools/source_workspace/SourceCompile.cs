// Owned developer tooling: compile selected private source edits and map their bodies onto the exact input assembly.
// No generated source, declarations, stub bodies or marker attributes are installed in the result.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AsmResolver.DotNet;
using AsmResolver.DotNet.Code.Cil;
using Lustre.Graft;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Lustre.DevTools
{
    public static class SourceCompile
    {
        const string AttributeName = "Lustre.SourceEditIdentityAttribute";
        static readonly Regex Marker = new Regex(@"//\s*lustre-method:([0-9a-fA-F]{8})\b");
        static readonly JsonSerializerOptions Json = new JsonSerializerOptions { IncludeFields = true, WriteIndented = true };

        public static string Build(string workspace, string output, string refpack, IEnumerable<string> referenceDirectories, string inputOverride = null)
        {
            var status = SourceWorkspace.Check(workspace, inputOverride);
            if (status.Unsupported.Count != 0) throw new InvalidDataException("Unsupported source changes: " + string.Join("; ", status.Unsupported.Take(5)));
            if (status.ChangedMethods.Count == 0) throw new InvalidDataException("No edited method bodies to compile");
            if (Directory.Exists(output) || File.Exists(output)) throw new IOException("Refusing an existing source build output");
            var baseline = JsonSerializer.Deserialize<SourceWorkspace.Workspace>(File.ReadAllText(Path.Combine(workspace, ".lustre-source-workspace.json")), Json);
            string input = Path.GetFullPath(inputOverride ?? baseline.AssemblyPath);
            if (Path.GetFullPath(input) == Path.GetFullPath(output)) throw new IOException("Build output cannot replace its input");
            var selected = status.ChangedMethods.Select(c => c.Token).ToHashSet(StringComparer.OrdinalIgnoreCase);
            // Each changed file is read ONCE: these bytes are what is compiled and what source-build.json records
            var sourceBytes = status.ChangedMethods.Select(c => c.File).Distinct().ToDictionary(f => f, f => File.ReadAllBytes(Path.Combine(workspace, f)));
            var trees = new List<SyntaxTree>();
            foreach (string file in status.ChangedMethods.Select(c => c.File).Distinct())
            {
                string text;
                using (var reader = new StreamReader(new MemoryStream(sourceBytes[file], false), Encoding.UTF8, true)) text = reader.ReadToEnd();
                var root = CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(LanguageVersion.Preview)).GetRoot();
                var rewritten = new Skeleton(selected).Visit(root);
                trees.Add(CSharpSyntaxTree.Create((CSharpSyntaxNode)rewritten, new CSharpParseOptions(LanguageVersion.Preview), file, Encoding.UTF8));
            }
            trees.Add(CSharpSyntaxTree.ParseText("namespace Lustre { [System.AttributeUsage(System.AttributeTargets.Method | System.AttributeTargets.Constructor)] internal sealed class SourceEditIdentityAttribute : System.Attribute { public SourceEditIdentityAttribute(string token) {} } }", new CSharpParseOptions(LanguageVersion.Preview)));
            using var referenceWork = new PrivateReference(output);
            string publicReference = Path.Combine(referenceWork.Path, Path.GetFileName(input));
            Patch.Publicize(input, publicReference, Array.Empty<string>());
            string inputName = System.Reflection.AssemblyName.GetAssemblyName(input).Name;
            string patchName = inputName == "Assembly-CSharp" ? inputName : "Lustre.SourceEdits";
            var references = new List<MetadataReference>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Add(string path) { if (seen.Add(Path.GetFileNameWithoutExtension(path))) references.Add(MetadataReference.CreateFromFile(path)); }
            Add(publicReference);
            foreach (string path in Directory.GetFiles(refpack, "*.dll")) Add(path);
            foreach (string dir in referenceDirectories)
                foreach (string path in Directory.GetFiles(dir, "*.dll"))
                    // Reference-pack facades and runtime implementation assemblies are different compilation surfaces.
                    // In particular a second core library makes Roslyn lose its predefined type bindings (CS0518).
                    if (!Path.GetFileName(path).StartsWith("System.Private.", StringComparison.OrdinalIgnoreCase)) Add(path);
            var compilation = CSharpCompilation.Create(patchName, trees, references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true, optimizationLevel: OptimizationLevel.Release,
                    assemblyIdentityComparer: DesktopAssemblyIdentityComparer.Default));
            using var compiled = new MemoryStream();
            var emit = compilation.Emit(compiled);
            if (!emit.Success) throw new InvalidDataException("Selected methods did not compile: " + string.Join("\n", emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(20)));

            // Use the existing signature/operand mapper directly. Its command wrapper also relaxes declarations;
            // source edits must preserve all target declarations and unedited bodies, so we deliberately don't call that wrapper.
            string parent = Path.GetDirectoryName(Path.GetFullPath(output));
            Directory.CreateDirectory(parent);
            string temporary = Path.Combine(parent, ".source-build-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temporary);
            try
            {
                // compiler scratch lives in its own folder: no input DLL name can collide with it, and removing it keeps the product
                string scratch = Path.Combine(temporary, ".compile");
                Directory.CreateDirectory(scratch);
                string patchPath = Path.Combine(scratch, "selected-methods.dll");
                File.WriteAllBytes(patchPath, compiled.ToArray());
                var patch = ModuleDefinition.FromFile(patchPath);
                var helperTypes = patch.GetAllTypes().Where(t => t.Name != "<Module>" && (t.Name.ToString().StartsWith("<", StringComparison.Ordinal)
                    || t.CustomAttributes.Any(a => a.Constructor?.DeclaringType?.FullName == "System.Runtime.CompilerServices.CompilerGeneratedAttribute"))).Select(t => t.FullName).ToArray();
                bool UsesHelper(object operand)
                {
                    if (operand is IMethodDescriptor call && call.Name?.ToString().StartsWith("<", StringComparison.Ordinal) == true) return true;
                    string owner = operand switch { IMethodDescriptor m => m.DeclaringType?.FullName, IFieldDescriptor f => f.DeclaringType?.FullName, ITypeDescriptor t => t.FullName, _ => null };
                    return owner != null && helperTypes.Any(t => owner.Contains(t, StringComparison.Ordinal));
                }
                // The existing mapper indexes concrete types, including BCL types the edit may introduce.
                // Its single-directory input is a private dependency view, never a replacement for player files.
                string dependencyView = Path.Combine(scratch, "mapping-references");
                Directory.CreateDirectory(dependencyView);
                foreach (string directory in new[] { Path.GetDirectoryName(typeof(object).Assembly.Location), Path.GetDirectoryName(input) }.Concat(referenceDirectories))
                    foreach (string path in Directory.GetFiles(directory, "*.dll"))
                    {
                        string link = Path.Combine(dependencyView, Path.GetFileName(path));
                        if (File.Exists(link)) continue;
                        if (OperatingSystem.IsWindows()) File.Copy(path, link);
                        else File.CreateSymbolicLink(link, Path.GetFullPath(path));
                    }
                var universe = new Universe(input, dependencyView);
                universe.MapGenerated(patch);
                var target = universe.Target;
                var originalTypes = target.GetAllTypes().ToArray();
                var originalMembers = originalTypes.ToDictionary(t => t, t => (Fields: t.Fields.ToArray(), Methods: t.Methods.ToArray()));
                var done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var method in patch.GetAllTypes().SelectMany(t => t.Methods))
                {
                    var identity = method.CustomAttributes.SingleOrDefault(a => a.Constructor?.DeclaringType?.FullName == AttributeName);
                    if (identity == null) continue;
                    string token = identity.Signature.FixedArguments[0].Element?.ToString();
                    // Metadata tokens identify the original overload; the independent signature lookup must agree too.
                    var destination = target.GetAllTypes().SelectMany(t => t.Methods).SingleOrDefault(m => m.MetadataToken.ToUInt32().ToString("x8") == token);
                    if (destination == null || universe.FindTargetMethod(method) != destination || !selected.Contains(token) || !done.Add(token))
                        throw new InvalidDataException("Edited method identity/signature mismatch: " + token);
                    if (method.CilMethodBody == null) throw new InvalidDataException("Edited method has no compiled body: " + token);
                    if (method.CilMethodBody.Instructions.Any(i => UsesHelper(i.Operand)))
                        throw new InvalidDataException("This edit references compiler helpers (including delegate caches); helper-aware installation is not available yet: " + token);
                    var body = new Mapper(universe, method, destination).Body();
                    destination.CilMethodBody = body;
                    body.MaxStack = checked((ushort)body.ComputeMaxStack());
                }
                if (!done.SetEquals(selected)) throw new InvalidDataException("Not every selected method was compiled and mapped");
                if (!target.GetAllTypes().SequenceEqual(originalTypes) || originalMembers.Any(p => !p.Key.Fields.SequenceEqual(p.Value.Fields) || !p.Key.Methods.SequenceEqual(p.Value.Methods)))
                    throw new InvalidDataException("This edit needs additional generated members; selected-body compilation cannot install those helpers yet");
                foreach (var method in target.GetAllTypes().SelectMany(t => t.Methods))
                    if (method.CilMethodBody is { } body) body.ComputeMaxStackOnBuild = false;
                string product = Path.Combine(temporary, Path.GetFileName(input));
                target.Write(product);
                var written = ModuleDefinition.FromFile(product);
                if (written.AssemblyReferences.Any(a => a.Name == "Lustre.SourceEdits" || a.Name == inputName + Patch.RefSuffix) || written.GetAllTypes().Any(t => t.FullName == AttributeName))
                    throw new InvalidDataException("The compiled edit retained a dependency on its private skeleton assembly");
                Directory.Delete(scratch, true);
                File.WriteAllText(Path.Combine(temporary, "source-build.json"), JsonSerializer.Serialize(new {
                    InputSha256 = baseline.AssemblySha256, Methods = done.OrderBy(t => t).ToArray(), Output = Path.GetFileName(input),
                    OutputSha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(product))).ToLowerInvariant(),
                    SourceFiles = sourceBytes.ToDictionary(p => p.Key, p => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(p.Value)).ToLowerInvariant())
                }, Json) + "\n");
                // A concurrent input edit invalidates this build too; nothing is published until this second check succeeds.
                var final = SourceWorkspace.Check(workspace, input);
                if (final.Unsupported.Count != 0 || !final.ChangedMethods.Select(c => c.Token).ToHashSet().SetEquals(selected)
                    || sourceBytes.Any(p => !File.ReadAllBytes(Path.Combine(workspace, p.Key)).SequenceEqual(p.Value)))
                    throw new InvalidDataException("Workspace changed during compilation; retry from a stable edit");
                referenceWork.Dispose();             // cleanup that can fail happens before anything is published
                Directory.Move(temporary, output);
                return Path.Combine(output, Path.GetFileName(input));
            }
            catch { Directory.Delete(temporary, true); throw; }
        }

        sealed class PrivateReference : IDisposable
        {
            public string Path { get; }
            public PrivateReference(string output)
            {
                Path = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(output)), ".source-reference-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(Path);
            }
            bool disposed;
            // once only: the build disposes it before publishing, and a failure there must not be replaced by a second attempt's
            public void Dispose() { if (disposed) return; disposed = true; if (Directory.Exists(Path)) Directory.Delete(Path, true); }
        }

        sealed class Skeleton : CSharpSyntaxRewriter
        {
            readonly HashSet<string> selected;
            static BlockSyntax Stub() => SyntaxFactory.Block(SyntaxFactory.ThrowStatement(SyntaxFactory.LiteralExpression(SyntaxKind.NullLiteralExpression)));
            public Skeleton(HashSet<string> selected) { this.selected = selected; }
            string Token(SyntaxNode node) { var match = Marker.Match(node.GetLeadingTrivia().ToFullString()); return match.Success ? match.Groups[1].Value.ToLowerInvariant() : null; }
            SyntaxList<AttributeListSyntax> Identity(string token) => SyntaxFactory.SingletonList(SyntaxFactory.AttributeList(
                SyntaxFactory.SingletonSeparatedList(SyntaxFactory.Attribute(SyntaxFactory.ParseName("global::" + AttributeName),
                    SyntaxFactory.AttributeArgumentList(SyntaxFactory.SingletonSeparatedList(SyntaxFactory.AttributeArgument(
                        SyntaxFactory.LiteralExpression(SyntaxKind.StringLiteralExpression, SyntaxFactory.Literal(token)))))))));
            bool Keep(SyntaxNode node)
            {
                string token = Token(node);
                if (token == null || !selected.Contains(token)) return false;
                if (node is DestructorDeclarationSyntax)
                    throw new InvalidDataException("Destructor edits need finalizer-aware compilation: " + token);
                if (node.DescendantNodes().Any(n => n is AnonymousFunctionExpressionSyntax || n is LocalFunctionStatementSyntax || n is YieldStatementSyntax || n is AwaitExpressionSyntax))
                    throw new InvalidDataException("This edit creates compiler helpers; selected-body compilation cannot install those helpers yet: " + token);
                return true;
            }
            // Temporary declarations lose their attributes, except the ones that change how a CALL from a selected body compiles:
            // caller information, optional/default parameter values, interpolated-string handler arguments and [Conditional].
            static readonly HashSet<string> CallSemantics = new HashSet<string>(StringComparer.Ordinal) {
                "CallerMemberName", "CallerFilePath", "CallerLineNumber", "CallerArgumentExpression", "Optional", "DefaultParameterValue",
                "InterpolatedStringHandlerArgument", "Conditional" };
            static string ShortName(AttributeSyntax attribute)
            {
                string name = attribute.Name.ToString();
                name = name.Substring(name.LastIndexOfAny(new[] { '.', ':' }) + 1).Trim();
                return name.EndsWith("Attribute", StringComparison.Ordinal) ? name.Substring(0, name.Length - "Attribute".Length) : name;
            }
            public override SyntaxNode VisitAttributeList(AttributeListSyntax node)
            {
                bool parameter = node.Parent is ParameterSyntax, method = node.Parent is MethodDeclarationSyntax && node.Target == null;
                var kept = node.Attributes.Where(a => CallSemantics.Contains(ShortName(a))
                    && (parameter ? ShortName(a) != "Conditional" : method && ShortName(a) == "Conditional")).ToList();
                return kept.Count == 0 ? null : node.WithAttributes(SyntaxFactory.SeparatedList(kept));
            }
            bool RetainInitializers(SyntaxNode node, bool isStatic) => node.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault()?.Members
                .OfType<ConstructorDeclarationSyntax>().Any(c => selected.Contains(Token(c) ?? "") && c.Modifiers.Any(SyntaxKind.StaticKeyword) == isStatic) == true;
            public override SyntaxNode VisitVariableDeclarator(VariableDeclaratorSyntax node) =>
                node.Ancestors().OfType<FieldDeclarationSyntax>().FirstOrDefault() is { } field && !field.Modifiers.Any(SyntaxKind.ConstKeyword)
                    && !RetainInitializers(field, field.Modifiers.Any(SyntaxKind.StaticKeyword))
                    ? node.WithInitializer(null) : base.VisitVariableDeclarator(node);
            public override SyntaxNode VisitPropertyDeclaration(PropertyDeclarationSyntax node)
            {
                var property = RetainInitializers(node, node.Modifiers.Any(SyntaxKind.StaticKeyword)) ? node : node.WithInitializer(null).WithSemicolonToken(default);
                if (property.ExpressionBody != null) property = property.WithExpressionBody(SyntaxFactory.ArrowExpressionClause(SyntaxFactory.ThrowExpression(SyntaxFactory.LiteralExpression(SyntaxKind.NullLiteralExpression)))).WithSemicolonToken(SyntaxFactory.Token(SyntaxKind.SemicolonToken));
                return base.VisitPropertyDeclaration(property);
            }
            public override SyntaxNode VisitMethodDeclaration(MethodDeclarationSyntax node)
            {
                if (Keep(node)) return node.WithAttributeLists(Identity(Token(node)));
                bool bodyless = node.Body == null && node.ExpressionBody == null;
                var stub = ((MethodDeclarationSyntax)base.VisitMethodDeclaration(node)).WithBody(bodyless ? null : Stub()).WithExpressionBody(null)
                    .WithSemicolonToken(bodyless ? node.SemicolonToken : default);
                // a stub body is not async: an async iterator without a yield does not compile; the return type stays as declared
                return bodyless ? stub : stub.WithModifiers(SyntaxFactory.TokenList(stub.Modifiers.Where(m => !m.IsKind(SyntaxKind.AsyncKeyword))));
            }
            public override SyntaxNode VisitConstructorDeclaration(ConstructorDeclarationSyntax node) => Keep(node) ? node.WithAttributeLists(Identity(Token(node)))
                : node.WithBody(Stub()).WithExpressionBody(null).WithSemicolonToken(default).WithAttributeLists(default);
            public override SyntaxNode VisitDestructorDeclaration(DestructorDeclarationSyntax node) { Keep(node); return node.WithBody(Stub()).WithExpressionBody(null).WithSemicolonToken(default).WithAttributeLists(default); }
            public override SyntaxNode VisitAccessorDeclaration(AccessorDeclarationSyntax node) => Keep(node)
                ? node.WithAttributeLists(Identity(Token(node)))
                : node.WithBody(node.Body == null && node.ExpressionBody == null ? null : Stub()).WithExpressionBody(null).WithAttributeLists(default)
                    .WithSemicolonToken(node.Body == null && node.ExpressionBody == null ? node.SemicolonToken : default);
            public override SyntaxNode VisitOperatorDeclaration(OperatorDeclarationSyntax node) => Keep(node) ? node.WithAttributeLists(Identity(Token(node)))
                : node.WithBody(Stub()).WithExpressionBody(null).WithSemicolonToken(default).WithAttributeLists(default);
            public override SyntaxNode VisitConversionOperatorDeclaration(ConversionOperatorDeclarationSyntax node) => Keep(node) ? node.WithAttributeLists(Identity(Token(node)))
                : node.WithBody(Stub()).WithExpressionBody(null).WithSemicolonToken(default).WithAttributeLists(default);
        }
    }
}
