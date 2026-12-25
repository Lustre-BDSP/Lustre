#if !SWITCH
// PC platform layer: files only their owner can read (the multiplayer identity key and known-players list).
//
// WriteOwnerOnly writes through a new file in the same folder that is made owner-only (chmod 600 on Linux, macOS and Android)
// before anything is written to it, then renamed over the target, so the text is never readable by others, even for a moment,
// and a crash mid-write leaves the old file whole. On Windows the user's profile folder is already private to the user.
using System;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;

namespace PcPlatform
{
    public static class PcFileMode
    {
        [DllImport("libc", EntryPoint = "chmod", SetLastError = true)]
        static extern int chmod_libc(string path, int mode);

        [DllImport("libc.so.6", EntryPoint = "chmod", SetLastError = true)]
        static extern int chmod_glibc(string path, int mode);

        static bool Unix => Application.platform != RuntimePlatform.WindowsPlayer && Application.platform != RuntimePlatform.WindowsEditor;

        /// <summary>Owner read / write only (0600). False where it could not be set (logged once).</summary>
        public static bool OwnerOnly(string path)
        {
            if (!Unix) return true;
            const int Mode = 0x180;                     // 0600
            try { return chmod_glibc(path, Mode) == 0; }
            catch (Exception e) when (e is DllNotFoundException || e is EntryPointNotFoundException) { }
            try { return chmod_libc(path, Mode) == 0; }
            catch (Exception e) when (e is DllNotFoundException || e is EntryPointNotFoundException)
            {
                if (!warned) { warned = true; UnityEngine.Debug.LogWarning("[PcFileMode] chmod not available: " + e.Message); }
                return false;
            }
        }
        static bool warned;

        /// <summary>The text as the file's whole content, the file owner-only (see above).</summary>
        public static void WriteOwnerOnly(string path, string text)
        {
            using var _ = PcClosing.Writing();
            string dir = Path.GetDirectoryName(path);
            Directory.CreateDirectory(dir);
            string tmp = Path.Combine(dir, "." + Path.GetFileName(path) + "." + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var f = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    if (!OwnerOnly(tmp) && Unix)
                        throw new IOException("could not make " + tmp + " owner-only");
                    var b = new System.Text.UTF8Encoding(false).GetBytes(text);
                    f.Write(b, 0, b.Length);
                    f.Flush(true);
                }
                if (File.Exists(path)) File.Replace(tmp, path, null);
                else File.Move(tmp, path);
                OwnerOnly(path);
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch (Exception) { }
            }
        }
    }
}
#endif
