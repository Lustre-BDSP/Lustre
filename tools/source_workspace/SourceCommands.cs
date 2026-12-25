// Owned developer command dispatch. Generated source and build products are always private SetupWork outputs.
using System;
using System.IO;
using System.Linq;

namespace Lustre.DevTools
{
    public static class SourceCommands
    {
        public static int Main(string[] args)
        {
            string Get(string flag) { int at = Array.IndexOf(args, flag); return at >= 0 && at + 1 < args.Length ? args[at + 1] : null; }
            if (Get("--source-action") != "build") return SourceWorkspace.Main(args);
            try
            {
                string project = Path.GetFullPath(Get("--project") ?? throw new ArgumentException("missing --project"));
                // no trailing separator: "SetupWork/x/" would otherwise pass as SetupWork/x yet stage inside the output folder itself
                string workspace = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Get("--out") ?? throw new ArgumentException("missing --out")));
                string build = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Get("--build-out") ?? throw new ArgumentException("missing --build-out")));
                SourceWorkspace.RequirePrivateOutput(project, workspace);
                SourceWorkspace.RequirePrivateOutput(project, build);
                var references = args.Select((a, i) => (a, i)).Where(p => p.a == "--reference-dir" && p.i + 1 < args.Length)
                    .Select(p => Path.GetFullPath(args[p.i + 1])).ToArray();
                string result = SourceCompile.Build(workspace, build, Get("--refpack") ?? throw new ArgumentException("missing --refpack"), references, Get("--source-dll"));
                Console.WriteLine("source workspace: edited method bodies compiled and grafted -> " + result);
                Console.WriteLine("Private development output only; no running player or editor files were replaced.");
                return 0;
            }
            catch (Exception e) { Console.WriteLine("source build failed: " + e.GetType().Name + ": " + e.Message); return 1; }
        }
    }
}
