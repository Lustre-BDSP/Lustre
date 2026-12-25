// PC platform layer: the last step of a write, a file put over another.
using System;
using System.IO;

namespace PcPlatform
{
    public static class PcMove
    {
        /// <summary>Tests: the rename.</summary>
        internal static Action<string, string> Rename = (from, to) => File.Move(from, to, true);

        /// <summary>Moves a file, over another if there is one. On Windows a virus scanner, the search index or a backup can have a small file open
        /// for a moment, and it can neither be moved nor replaced meanwhile: tried for up to a quarter of a second. Not for files that Lustre itself
        /// has open; those have an owner to wait for (PcSettingsIni, PcConvert.HeldFiles).</summary>
        public static void Over(string from, string to)
        {
            for (int left = 10; ; left--)
                try { Rename(from, to); return; }
                catch (Exception e) when (left > 0 && File.Exists(from) && (e is UnauthorizedAccessException || e is IOException)) { System.Threading.Thread.Sleep(25); }
        }
    }
}
