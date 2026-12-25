// Lustre.Porter: part of the edit layer's porter, a library of the player's developer command --build-editlayer
// (tools/editlayer/devtools).
// editlayer decl <rsp> <out dll>: the patch assembly's first compile - declarations only, PRIVATE AND INTERNAL MEMBERS INCLUDED
// (csc -refonly leaves them out, and an added `internal` member used from _Ours or a private one used on another instance must be
// declared on its game type in the augmented reference). Method bodies are not bound, so their errors do not count.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;

namespace Lustre.Porter;

static class Decl
{
    public static int Run(string[] args)
    {
        var lines = File.ReadAllLines(args[1]).Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        string Unq(string s) => s.Trim('"');
        var defines = lines.Where(l => l.StartsWith("-define:")).Select(l => l[8..]).ToList();
        var refs = lines.Where(l => l.StartsWith("-r:")).Select(l => MetadataReference.CreateFromFile(Unq(l[3..]))).ToList();
        var sources = lines.Where(l => !l.StartsWith("-") && l.EndsWith(".cs\"")).Select(Unq).ToList();
        var opts = new CSharpParseOptions(LanguageVersion.Latest, preprocessorSymbols: defines);
        var trees = sources.Select(p => CSharpSyntaxTree.ParseText(File.ReadAllText(p), opts, p)).ToList();
        var name = Path.GetFileNameWithoutExtension(args[2]);
        var comp = CSharpCompilation.Create(name, trees, refs, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));
        using var fs = File.Create(args[2]);
        var r = comp.Emit(fs, options: new EmitOptions(metadataOnly: true, includePrivateMembers: true));
        foreach (var d in r.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(30)) Console.WriteLine(d);
        return r.Success ? 0 : 1;
    }
}
