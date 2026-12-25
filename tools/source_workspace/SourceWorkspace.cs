// Owned developer tooling: editable local views of a user's generated assembly, with method-token edit tracking.
// Generated source and manifests stay under SetupWork; they are never committed or shipped.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ICSharpCode.Decompiler;
using ICSharpCode.Decompiler.CSharp;
using ICSharpCode.Decompiler.CSharp.OutputVisitor;
using ICSharpCode.Decompiler.CSharp.Syntax;
using ICSharpCode.Decompiler.Metadata;
using ICSharpCode.Decompiler.TypeSystem;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Lustre.DevTools
{
    public static class SourceWorkspace
    {
        const string ManifestName = ".lustre-source-workspace.json";
        static readonly JsonSerializerOptions Json = new JsonSerializerOptions { IncludeFields = true, WriteIndented = true };
        static readonly Regex Marker = new Regex(@"//\s*lustre-method:([0-9a-fA-F]{8})\b");

        public sealed class Workspace
        {
            public int Format = 1;
            public string AssemblyPath, AssemblySha256, DecompilerVersion;
            public int InputMethodBodies, MarkedMethods;
            public Dictionary<string, FileState> Files = new Dictionary<string, FileState>(StringComparer.Ordinal);
        }
        public sealed class FileState
        {
            public string Shape;
            public int SyntaxErrors;
            public Dictionary<string, MethodState> Methods = new Dictionary<string, MethodState>(StringComparer.Ordinal);
        }
        // Member: an accessor's property/indexer/event signature (absent in older manifests, then not compared)
        public sealed class MethodState { public string Header, Body, Member; public bool HasBody; }
        public sealed class Change { public string File, Token; }
        public sealed class Status
        {
            public List<Change> ChangedMethods = new List<Change>();
            public List<string> Unsupported = new List<string>();
        }

        public static int Main(string[] args)
        {
            try
            {
                string Get(string flag) { int at = Array.IndexOf(args, flag); return at >= 0 && at + 1 < args.Length ? args[at + 1] : null; }
                string project = Path.GetFullPath(Get("--project") ?? throw new ArgumentException("missing --project"));
                string output = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Get("--out") ?? throw new ArgumentException("missing --out")));
                RequirePrivateOutput(project, output);
                string action = Get("--source-action") ?? "export";
                if (action == "export")
                {
                    string input = Path.GetFullPath(Get("--source-dll") ?? throw new ArgumentException("missing --source-dll"));
                    var references = args.Select((a, i) => (a, i)).Where(p => p.a == "--reference-dir" && p.i + 1 < args.Length)
                        .Select(p => Path.GetFullPath(args[p.i + 1])).ToArray();
                    var workspace = Export(input, output, references);
                    Console.WriteLine($"source workspace: {workspace.Files.Count} type files, {workspace.MarkedMethods} marked methods of {workspace.InputMethodBodies} input bodies -> {output}");
                    int syntaxFiles = workspace.Files.Values.Count(f => f.SyntaxErrors > 0);
                    if (syntaxFiles > 0) Console.WriteLine($"source workspace: {syntaxFiles} files retain decompiler syntax errors; exporting a view does not establish a compilable source tree");
                    Console.WriteLine("Only marked method bodies are tracked; signatures, fields and other structural edits are unsupported. Source is local and private.");
                    return 0;
                }
                if (action == "status")
                {
                    var status = Check(output, Get("--source-dll"));
                    // written beside and renamed over the report: an existing link at the report's name is replaced, never followed
                    string temporary = Path.Combine(output, ".lustre-source-changes." + Guid.NewGuid().ToString("N") + ".tmp");
                    try
                    {
                        File.WriteAllText(temporary, JsonSerializer.Serialize(status, Json) + "\n");
                        File.Move(temporary, Path.Combine(output, ".lustre-source-changes.json"), true);
                    }
                    finally { if (File.Exists(temporary)) File.Delete(temporary); }
                    Console.WriteLine($"source workspace: {status.ChangedMethods.Count} changed method bodies, {status.Unsupported.Count} unsupported changes");
                    foreach (var message in status.Unsupported.Take(10)) Console.WriteLine("  " + message);
                    return status.Unsupported.Count == 0 ? 0 : 2;
                }
                throw new ArgumentException("--source-action must be export or status");
            }
            catch (Exception e) { Console.WriteLine("source workspace failed: " + e.GetType().Name + ": " + e.Message); return 1; }
        }

        internal static void RequirePrivateOutput(string project, string output)
        {
            string setupWork = Path.GetFullPath(Path.Combine(project, "SetupWork")), root = setupWork + Path.DirectorySeparatorChar;
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (!output.StartsWith(root, comparison)) throw new ArgumentException("--out must be a private folder inside this project's SetupWork");
            // The prefix test is lexical: a link below SetupWork could still lead outside it. Every existing component from SetupWork
            // down to the output must be a real directory (SetupWork itself may be a link, e.g. to another drive).
            string current = setupWork;
            foreach (string part in output.Substring(root.Length).Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
            {
                current = Path.Combine(current, part);
                FileSystemInfo entry = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
                if (entry.LinkTarget != null || entry.Exists && (entry.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new ArgumentException("--out must not pass through a link inside SetupWork: " + current);
                if (!entry.Exists) break;
            }
        }

        public static Workspace Export(string input, string output, IEnumerable<string> references)
        {
            if (Directory.Exists(output) || File.Exists(output)) throw new IOException("Refusing to overwrite an existing source workspace");
            // ONE snapshot of the input: the hash, the metadata and the decompiler all read these bytes, never the file again
            byte[] bytes = File.ReadAllBytes(input);
            var settings = new DecompilerSettings { ThrowOnAssemblyResolveErrors = false, RemoveDeadCode = false, ShowXmlDocumentation = false };
            using var module = new PEFile(input, new MemoryStream(bytes, false), PEStreamOptions.PrefetchEntireImage,
                settings.ApplyWindowsRuntimeProjections ? MetadataReaderOptions.ApplyWindowsRuntimeProjections : MetadataReaderOptions.None);
            var metadata = module.Metadata;
            var workspace = new Workspace { AssemblyPath = input, AssemblySha256 = Hash(bytes),
                DecompilerVersion = typeof(CSharpDecompiler).Assembly.GetName().Version.ToString(),
                InputMethodBodies = metadata.MethodDefinitions.Count(h => metadata.GetMethodDefinition(h).RelativeVirtualAddress != 0) };
            var resolver = new UniversalAssemblyResolver(input, false, null);
            resolver.AddSearchDirectory(Path.GetDirectoryName(input));
            resolver.AddSearchDirectory(Path.GetDirectoryName(typeof(object).Assembly.Location));
            resolver.AddSearchDirectory(Path.GetDirectoryName(typeof(Enumerable).Assembly.Location));
            foreach (string directory in references) resolver.AddSearchDirectory(directory);
            var decompiler = new CSharpDecompiler(module, resolver, settings);
            var valid = metadata.MethodDefinitions.Where(h => metadata.GetMethodDefinition(h).RelativeVirtualAddress != 0)
                .Select(h => MetadataTokens.GetToken(h)).ToHashSet();
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            string temporary = output + ".partial-" + Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(temporary);
            try
            {
                foreach (var handle in metadata.TypeDefinitions)
                {
                    var type = metadata.GetTypeDefinition(handle);
                    if (!type.GetDeclaringType().IsNil || metadata.GetString(type.Name) == "<Module>") continue;
                    string ns = metadata.GetString(type.Namespace), name = metadata.GetString(type.Name);
                    var tree = decompiler.DecompileTypes(new[] { handle });
                    using var source = new StringWriter();
                    tree.AcceptVisitor(new CSharpOutputVisitor(new MethodMarkers(source, valid), FormattingOptionsFactory.CreateAllman()));
                    string folder = string.IsNullOrEmpty(ns) ? "_global" : Path.Combine(ns.Split('.').Select(SafeName).ToArray());
                    string relative = Path.Combine(folder, SafeName(name) + "_" + MetadataTokens.GetToken(handle).ToString("x8") + ".cs");
                    string text = "// Local editable view of your generated assembly. Never commit or ship this file.\n" + source;
                    string destination = Path.Combine(temporary, relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(destination));
                    File.WriteAllText(destination, text, new UTF8Encoding(false));
                    var state = Inspect(text);
                    workspace.Files.Add(relative.Replace(Path.DirectorySeparatorChar, '/'), state);
                    workspace.MarkedMethods += state.Methods.Count;
                }
                File.WriteAllText(Path.Combine(temporary, ManifestName), JsonSerializer.Serialize(workspace, Json) + "\n");
                Directory.Move(temporary, output);
                return workspace;
            }
            catch { Directory.Delete(temporary, true); throw; }
        }

        sealed class MethodMarkers : TextWriterTokenWriter
        {
            readonly HashSet<int> valid;
            public MethodMarkers(TextWriter writer, HashSet<int> valid) : base(writer) { this.valid = valid; }
            public override void StartNode(AstNode node)
            {
                if (node is EntityDeclaration && node.GetSymbol() is IMethod method && !method.MetadataToken.IsNil)
                {
                    int token = MetadataTokens.GetToken(method.MetadataToken);
                    if (valid.Contains(token)) { NewLine(); WriteComment(CommentType.SingleLine, " lustre-method:" + token.ToString("x8")); NewLine(); }
                }
                base.StartNode(node);
            }
        }

        public static Status Check(string output, string input = null)
        {
            var workspace = JsonSerializer.Deserialize<Workspace>(File.ReadAllText(Path.Combine(output, ManifestName)), Json);
            if (workspace == null || workspace.Format != 1) throw new InvalidDataException("Unknown source workspace format");
            input = Path.GetFullPath(input ?? workspace.AssemblyPath);
            if (Hash(File.ReadAllBytes(input)) != workspace.AssemblySha256) throw new InvalidDataException("The input assembly changed; export a new workspace instead of mixing versions");
            var result = new Status();
            foreach (var item in workspace.Files)
            {
                string path = Path.GetFullPath(Path.Combine(output, item.Key));
                if (!path.StartsWith(Path.GetFullPath(output) + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                    throw new InvalidDataException("Invalid source file path in workspace manifest");
                if (!File.Exists(path)) { result.Unsupported.Add(item.Key + ": file removed"); continue; }
                var current = Inspect(File.ReadAllText(path));
                var before = item.Value;
                if (current.Shape != before.Shape || current.SyntaxErrors != before.SyntaxErrors)
                    result.Unsupported.Add(item.Key + ": declaration/signature/field or syntax change");
                if (!current.Methods.Keys.OrderBy(s => s).SequenceEqual(before.Methods.Keys.OrderBy(s => s)))
                    result.Unsupported.Add(item.Key + ": method markers changed");
                foreach (var method in current.Methods)
                    if (before.Methods.TryGetValue(method.Key, out var old))
                    {
                        if (method.Value.Header != old.Header || old.Member != null && method.Value.Member != old.Member
                            || !old.HasBody && method.Value.Body != old.Body)
                            result.Unsupported.Add(item.Key + ": unsupported method declaration " + method.Key);
                        else if (method.Value.Body != old.Body) result.ChangedMethods.Add(new Change { File = item.Key, Token = method.Key });
                    }
            }
            foreach (string file in Directory.GetFiles(output, "*.cs", SearchOption.AllDirectories))
                if (!workspace.Files.ContainsKey(Path.GetRelativePath(output, file).Replace(Path.DirectorySeparatorChar, '/')))
                    result.Unsupported.Add(Path.GetFileName(file) + ": new source file");
            return result;
        }

        static FileState Inspect(string text)
        {
            var tree = CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(Microsoft.CodeAnalysis.CSharp.LanguageVersion.Preview));
            var root = tree.GetRoot();
            var state = new FileState { Shape = Tokens(new ShapeOnly().Visit(root)),
                SyntaxErrors = tree.GetDiagnostics().Count(d => d.Severity == DiagnosticSeverity.Error) };
            foreach (var node in root.DescendantNodes().Where(n => n is BaseMethodDeclarationSyntax || n is AccessorDeclarationSyntax))
            {
                var match = Marker.Match(node.GetLeadingTrivia().ToFullString());
                if (!match.Success) continue;
                string token = match.Groups[1].Value.ToLowerInvariant();
                SyntaxNode body = node is BaseMethodDeclarationSyntax m ? (SyntaxNode)m.Body ?? m.ExpressionBody
                    : (SyntaxNode)((AccessorDeclarationSyntax)node).Body ?? ((AccessorDeclarationSyntax)node).ExpressionBody;
                string context = string.Join("/", node.Ancestors().Reverse().Where(n => n is BaseNamespaceDeclarationSyntax || n is TypeDeclarationSyntax)
                    .Select(n => n is BaseNamespaceDeclarationSyntax ns ? ns.Name.ToString() : ((TypeDeclarationSyntax)n).Identifier.ValueText + "`" + (((TypeDeclarationSyntax)n).TypeParameterList?.Parameters.Count ?? 0)));
                var method = new MethodState { Header = Hash(Encoding.UTF8.GetBytes(context + "|" + Tokens(new ShapeOnly(false).Visit(node)))),
                    Body = body == null ? "-" : Tokens(body), HasBody = body != null, Member = MemberSignature(node) };
                if (!state.Methods.TryAdd(token, method)) throw new InvalidDataException("Duplicate method marker " + token);
            }
            return state;
        }

        sealed class ShapeOnly : CSharpSyntaxRewriter
        {
            readonly bool markedOnly;
            public ShapeOnly(bool markedOnly = true) { this.markedOnly = markedOnly; }
            bool Erase(SyntaxNode node) => !markedOnly || Marker.IsMatch(node.GetLeadingTrivia().ToFullString());
            public override SyntaxNode VisitMethodDeclaration(MethodDeclarationSyntax n) => Erase(n) ? n.WithBody(SyntaxFactory.Block()).WithExpressionBody(null).WithSemicolonToken(default) : base.VisitMethodDeclaration(n);
            public override SyntaxNode VisitConstructorDeclaration(ConstructorDeclarationSyntax n) => Erase(n) ? n.WithBody(SyntaxFactory.Block()).WithExpressionBody(null).WithSemicolonToken(default) : base.VisitConstructorDeclaration(n);
            public override SyntaxNode VisitDestructorDeclaration(DestructorDeclarationSyntax n) => Erase(n) ? n.WithBody(SyntaxFactory.Block()).WithExpressionBody(null).WithSemicolonToken(default) : base.VisitDestructorDeclaration(n);
            public override SyntaxNode VisitOperatorDeclaration(OperatorDeclarationSyntax n) => Erase(n) ? n.WithBody(SyntaxFactory.Block()).WithExpressionBody(null).WithSemicolonToken(default) : base.VisitOperatorDeclaration(n);
            public override SyntaxNode VisitConversionOperatorDeclaration(ConversionOperatorDeclarationSyntax n) => Erase(n) ? n.WithBody(SyntaxFactory.Block()).WithExpressionBody(null).WithSemicolonToken(default) : base.VisitConversionOperatorDeclaration(n);
            public override SyntaxNode VisitAccessorDeclaration(AccessorDeclarationSyntax n) => Erase(n) ? n.WithBody(SyntaxFactory.Block()).WithExpressionBody(null).WithSemicolonToken(default) : base.VisitAccessorDeclaration(n);
        }
        // An accessor's enclosing property, indexer or event without its accessors, attributes or initializer: moving a marked
        // accessor to another member changes this even when the accessor itself looks the same. Null for other methods.
        static string MemberSignature(SyntaxNode node)
        {
            if (!(node is AccessorDeclarationSyntax) || !(node.Parent?.Parent is BasePropertyDeclarationSyntax member)) return null;
            var parts = member.ChildNodesAndTokens()
                .Where(c => !(c.AsNode() is AccessorListSyntax || c.AsNode() is AttributeListSyntax || c.AsNode() is EqualsValueClauseSyntax
                    || c.AsNode() is ArrowExpressionClauseSyntax) && !c.IsKind(SyntaxKind.SemicolonToken))
                .SelectMany(c => c.IsNode ? c.AsNode().DescendantTokens() : new[] { c.AsToken() }).Select(t => t.Text);
            return Hash(Encoding.UTF8.GetBytes(member.Kind() + "|" + string.Join(" ", parts)));
        }
        static string Tokens(SyntaxNode node) => Hash(Encoding.UTF8.GetBytes(string.Join(" ", node.DescendantTokens().Select(t => t.Text))));
        static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        static string SafeName(string value)
        {
            string name = new string(value.Select(c => char.IsControl(c) || "<>:\"/\\|?*`".Contains(c) ? '_' : c).ToArray()).TrimEnd('.', ' ');
            if (name.Length == 0 || name == "." || name == "..") name = "_";
            // Windows device names (CON, NUL, COM1, ... also with an extension) cannot be file or folder names there
            string stem = name.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
            if (stem is "CON" or "PRN" or "AUX" or "NUL" || stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) && stem[3] >= '1' && stem[3] <= '9')
                name = "_" + name;
            return name.Length > 100 ? name.Substring(0, 100) : name;
        }
    }
}
