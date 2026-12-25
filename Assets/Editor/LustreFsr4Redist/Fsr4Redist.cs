// FSR 4's runtime files into every desktop player Unity builds (AMD's FSR 4 SDK files are under the MIT
// licence and may be redistributed).
//
// native/lustre_fsr4/redist/ (see its README.md) -> fsr4/ beside the executable, where the FSR 4 plugin looks for them
// (PcFsr4.cs, native/lustre_fsr4/lustre_fsr4.cpp findDir):
//   Linux (Lustre.x86_64):  libffx_vk_linux.so (ffx-vk-linux, loads AMD's Windows DLLs) + amd_fidelityfx_loader_vk.dll +
//                        amd_fidelityfx_upscaler_vk.dll, for liblustre_fsr4.so
//   Windows (Lustre.exe):   the two AMD DLLs only (lustre_fsr4.dll loads them natively)
// plus LICENSE.txt (both MIT notices). Each file is checked against redist/SHA256SUMS first: a checkout that changed a byte (a
// line-ending filter, a Git LFS pointer) fails the build instead of shipping a player whose FSR 4 silently does not load.
// A post-build callback, so every player build (BdspWinBuild's release / development / subset / hybrid players, Unity's own
// Build menu) gets the files; other targets (Android) get nothing.
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace LustreFsr4Redist
{
    public sealed class Fsr4Redist : IPostprocessBuildWithReport
    {
        public int callbackOrder { get { return 0; } }

        static readonly string[] AmdFiles = { "amd_fidelityfx_loader_vk.dll", "amd_fidelityfx_upscaler_vk.dll" };
        const string LinuxBridge = "libffx_vk_linux.so";

        public static string RedistDir
        {
            get { return Path.Combine(Path.GetDirectoryName(Application.dataPath), "native", "lustre_fsr4", "redist"); }
        }

        public void OnPostprocessBuild(BuildReport report)
        {
            BuildTarget target = report.summary.platform;
            var files = new List<string>(AmdFiles);
            if (target == BuildTarget.StandaloneLinux64)
                files.Add(LinuxBridge);
            else if (target != BuildTarget.StandaloneWindows64)
                return;
            string playerDir = Path.GetDirectoryName(report.summary.outputPath);
            Copy(files, Path.Combine(playerDir, "fsr4"));
        }

        // also usable on its own, e.g. for a player folder built before this callback existed
        public static void Copy(List<string> files, string dest)
        {
            string src = RedistDir;
            var sums = ReadSums(Path.Combine(src, "SHA256SUMS"));
            Directory.CreateDirectory(dest);
            foreach (string f in files)
            {
                string from = Path.Combine(src, f);
                if (!File.Exists(from))
                    throw new BuildFailedException("FSR 4 redist: " + from + " is missing");
                string want;
                if (!sums.TryGetValue(f, out want))
                    throw new BuildFailedException("FSR 4 redist: " + f + " is not listed in SHA256SUMS");
                string got = Sha256(from);
                if (got != want)
                    throw new BuildFailedException("FSR 4 redist: " + from + " has SHA-256 " + got + ", SHA256SUMS says " + want);
                File.Copy(from, Path.Combine(dest, f), true);
            }
            File.Copy(Path.Combine(src, "LICENSE"), Path.Combine(dest, "LICENSE.txt"), true);
            Debug.Log("[Fsr4Redist] " + string.Join(", ", files) + " + LICENSE.txt -> " + dest);
        }

        static Dictionary<string, string> ReadSums(string path)
        {
            var d = new Dictionary<string, string>();
            foreach (string line in File.ReadAllLines(path))
            {
                string[] p = line.Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length == 2)
                    d[p[1].Trim().TrimStart('*')] = p[0].ToLowerInvariant();
            }
            return d;
        }

        static string Sha256(string path)
        {
            using (var sha = SHA256.Create())
            using (var s = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(s)).Replace("-", "").ToLowerInvariant();
        }
    }
}
