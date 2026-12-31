#if !SWITCH
// PC platform layer: the developers' commands of a desktop (CoreCLR) player - never part of a normal start.
//
//   Lustre.x86_64 -batchmode -nographics --build-editlayer --project <checkout> --refpack <.NET reference pack> ...   (EditLayerBuild.cs)
//
// The command's code (tools/editlayer/devtools: the edit layer's build and its porter) needs Roslyn, and Unity takes no assembly
// named Microsoft.CodeAnalysis* into a build. So the player compiles that folder here, at the command's start, with the developer's
// own Roslyn - the .NET SDK the reference pack belongs to (<dotnet>/sdk/<v>/Roslyn/bincore: csc.dll, run in this process) - into
// <work>/devtools/Lustre.DevTools.dll, loads it and runs Lustre.DevTools.EditLayerBuild.Main. One executable; players carry
// neither the command's code nor a compiler. The assembly is named Lustre.DevTools: Lustre.Player's internals are visible to it.
// Runs before any scene (SubsystemRegistration) and ends the process: it needs no game code in the player.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace PcPlatform
{
    public static class PcDevCommands
    {
        static void Say(string s) { UnityEngine.Debug.Log("[PcDevCommands] " + s); PcArgs.ToTerminal("[PcDevCommands] " + s + "\n"); }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Hook()
        {
            bool source = PcArgs.Has("--source-workspace");
            if (Application.isEditor || PcArgs.Has("--help") || (!PcArgs.Has("--build-editlayer") && !source)) return;
#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
            PcMacLog.Begin();
#endif
            int code;
            try { code = source ? RunSourceWorkspace() : RunTool(Path.Combine("tools", "editlayer", "devtools"), "Lustre.DevTools.EditLayerBuild"); }
            catch (Exception e) { Say("FAILED: " + e); code = 1; }
            PcArgs.Exit(code);
        }

        static int RunSourceWorkspace()
        {
            string decompiler = PcArgs.Get("--decompiler") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".nuget", "packages", "icsharpcode.decompiler", "9.1.0.7988", "lib", "netstandard2.0", "ICSharpCode.Decompiler.dll");
            if (!File.Exists(decompiler))
            {
                Say("source workspace needs an already installed ICSharpCode.Decompiler.dll; pass --decompiler <file>. Nothing is downloaded.");
                return 2;
            }
            return RunTool(Path.Combine("tools", "source_workspace"), "Lustre.DevTools.SourceCommands", Path.GetFullPath(decompiler));
        }

        static int RunTool(string relativeSources, string entryType, string extraReference = null)
        {
            string project = PcArgs.Get("--project"), refpack = PcArgs.Get("--refpack"), work = PcArgs.Get("--work");
            if (string.IsNullOrEmpty(project) || string.IsNullOrEmpty(refpack) || string.IsNullOrEmpty(work))
            {
                Say(relativeSources == Path.Combine("tools", "source_workspace")
                    ? "usage: --source-workspace --project <checkout> --out <SetupWork workspace> --work <folder> --refpack <.NET reference pack> [...]"
                    : "usage: --build-editlayer --project <checkout> --dump <dump> --work <folder> --refpack <.NET reference pack> [...]");
                return 2;
            }
            project = Path.GetFullPath(project); refpack = Path.GetFullPath(refpack); work = Path.GetFullPath(work);
            var root = Path.GetFullPath(Path.Combine(refpack, "..", "..", "..", "..", ".."));     // <dotnet>/packs/<pack>/<v>/ref/<tfm>
            // the SDK of the pack's major version (the newest such), or the one --sdk names: never another major's compiler
            string packVersion = Path.GetFileName(Path.GetFullPath(Path.Combine(refpack, "..", "..")));
            string major = packVersion.Split('.')[0] + ".";
            static Version Numeric(string name) => Version.TryParse(name.Split('-')[0], out var v) ? v : new Version(0, 0);
            string sdkDir = PcArgs.Get("--sdk");
            var bincore = sdkDir != null
                ? new[] { Path.Combine(Path.GetFullPath(sdkDir), "Roslyn", "bincore") }.FirstOrDefault(d => File.Exists(Path.Combine(d, "csc.dll")))
                : Directory.Exists(Path.Combine(root, "sdk"))
                ? Directory.GetDirectories(Path.Combine(root, "sdk")).Where(d => Path.GetFileName(d).StartsWith(major, StringComparison.Ordinal))
                    .OrderBy(d => Numeric(Path.GetFileName(d))).ThenBy(d => d, StringComparer.Ordinal)
                    .Select(d => Path.Combine(d, "Roslyn", "bincore")).Where(d => File.Exists(Path.Combine(d, "csc.dll"))).LastOrDefault() : null;
            if (bincore == null)
            {
                Say(sdkDir != null ? "no Roslyn (Roslyn/bincore/csc.dll) in --sdk " + sdkDir
                    : "no .NET " + packVersion.Split('.')[0] + " SDK with Roslyn (sdk/" + major + "*/Roslyn/bincore/csc.dll) beside " + refpack + "; pass --sdk <dotnet>/sdk/<v>");
                return 1;
            }
            AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
            {
                var file = Path.Combine(bincore, new AssemblyName(e.Name).Name + ".dll");
                if (!File.Exists(file) && extraReference != null) file = Path.Combine(Path.GetDirectoryName(extraReference), new AssemblyName(e.Name).Name + ".dll");
                return File.Exists(file) ? Assembly.LoadFrom(file) : null;
            };

            // the command's sources -> <work>/devtools/Lustre.DevTools.dll, compiled by the SDK's csc in this process
            var src = Path.Combine(project, relativeSources);
            var managed = PcGameAssembly.ManagedDir() ?? Path.Combine(Application.dataPath, "Managed");
            var outDir = Path.Combine(work, "devtools");
            Directory.CreateDirectory(outDir);
            var dll = Path.Combine(outDir, "Lustre.DevTools.dll");
            var args = new List<string> { "-noconfig", "-nologo", "-target:library", "-nostdlib", "-unsafe", "-langversion:latest", "-deterministic",
                "-optimize+", "-nowarn:CS0618,CS0649,CS0414,CS0169,CS0219,CS0162,CS0168,CS1998,CS0067,CS0108,CS0114,CS8632,CS1701,CS1702" };
            args.AddRange(Directory.GetFiles(refpack, "*.dll").OrderBy(f => f, StringComparer.Ordinal).Select(f => "-r:" + f));
            foreach (var m in new[] { "Lustre.Player.dll", "UnityEngine.CoreModule.dll", "AsmResolver.dll", "AsmResolver.DotNet.dll", "AsmResolver.PE.dll", "AsmResolver.PE.File.dll" })
                args.Add("-r:" + Path.Combine(managed, m));
            args.Add("-r:" + Path.Combine(bincore, "Microsoft.CodeAnalysis.dll"));
            args.Add("-r:" + Path.Combine(bincore, "Microsoft.CodeAnalysis.CSharp.dll"));
            if (extraReference != null) args.Add("-r:" + extraReference);
            args.AddRange(Directory.GetFiles(src, "*.cs", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal));
            args.Add("-out:" + dll);
            var rsp = Path.Combine(outDir, "devtools.rsp");
            static string Quote(string a) => a.StartsWith("-r:") ? "-r:\"" + a.Substring(3) + "\"" : a.StartsWith("-out:") ? "-out:\"" + a.Substring(5) + "\""
                : a.StartsWith("-") ? a : "\"" + a + "\"";
            File.WriteAllLines(rsp, args.Select(Quote));
            Say("compiling the command (" + relativeSources + ") with " + bincore);
            var csc = Assembly.LoadFrom(Path.Combine(bincore, "csc.dll"));
            var output = new StringWriter();
            var stdout = Console.Out;
            Console.SetOut(output);
            int cscCode;
            try { cscCode = (int)csc.EntryPoint.Invoke(null, new object[] { new[] { "@" + rsp } }); }
            finally { Console.SetOut(stdout); }
            File.WriteAllText(Path.Combine(outDir, "csc.log"), output.ToString());
            if (cscCode != 0)
            {
                Say("the command's sources do not compile:\n" + string.Join("\n", output.ToString().Split('\n').Where(l => l.Contains("error")).Take(20)));
                return 1;
            }
            // the command's own references (AsmResolver, Lustre.Player) are this process's: load it beside them
            var tool = System.Runtime.Loader.AssemblyLoadContext.GetLoadContext(typeof(PcDevCommands).Assembly).LoadFromAssemblyPath(dll);
            var main = tool.GetType(entryType, true).GetMethod("Main", BindingFlags.Public | BindingFlags.Static);
            return (int)main.Invoke(null, new object[] { Environment.GetCommandLineArgs() });
        }
    }
}
#endif
