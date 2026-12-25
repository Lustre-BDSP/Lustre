// PC platform layer: custom-writer output isolation until versioned shader caches are implemented.
using System;
using System.IO;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcConvert
{
    public static class ShaderRewriteOutputGuard
    {
        /// <summary>Null keeps all established cache/resume behavior, and so does the registered default (ShaderRewriters.Create:
        /// its output carries its identity, and data of another writer is converted again). Any other explicitly supplied writer
        /// must start in an empty output; it must never reuse or replace a legacy/other writer's data.</summary>
        public static void RequireFresh(string output, IShaderRewriter writer)
        {
            if (writer == null || ShaderRewriters.IsDefault(writer)) return;
            if (File.Exists(output)) throw new InvalidOperationException("The selected shader writer requires a fresh output directory; existing data was preserved");
            if (Directory.Exists(output) && (Directory.GetFiles(output).Length > 0 || Directory.GetDirectories(output).Length > 0))
                throw new InvalidOperationException("The selected shader writer requires a fresh output directory; existing data/cache was preserved");
        }
    }
}
