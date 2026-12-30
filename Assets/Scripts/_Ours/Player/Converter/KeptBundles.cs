// The converted bundles that still wait for their animation clips, kept among the working files. Unity's main thread hands those over one batch after another
// (PcPrepare), so on a slow device hundreds can wait. The next start after a stop takes them as they are instead of converting them again.
//
// Beside each lies a note: a checksum, the bundle's name and what the clip pass needs to know. The checksum is over the bundle, the note and the identity
// (player build, shader converter, system, copy of the game), so a file cut off by a power cut or of another run's making is not taken.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace PcConvert
{
    public sealed class KeptBundles
    {
        /// <summary>The folder among the working files.</summary>
        public const string Folder = "bundles waiting";
        const string Note = ".note";

        public sealed class Bundle
        {
            public string Rel, At;
            public int Clips;
            /// <summary>It is one of the data file's "shader bundles".</summary>
            public bool Shaders;
        }

        readonly string dir;
        readonly string identity;

        /// <summary>identity: everything that decides what a bundle is converted to; null: nothing is kept (a player without a build of its own).</summary>
        public KeptBundles(string identity) { this.identity = identity; dir = DataPlaces.Work(Folder); }

        /// <summary>Puts a bundle there. sourceLength: of the game's own file.</summary>
        public string Put(string rel, long sourceLength, int clips, bool shaders, byte[] data)
        {
            string at = Path.Combine(dir, Name(rel));
            File.WriteAllBytes(at, data);
            if (identity == null) return at;
            string what = rel + "\n" + sourceLength.ToString(CultureInfo.InvariantCulture) + "\n" + clips.ToString(CultureInfo.InvariantCulture) + "\n" + (shaders ? "1" : "0");
            // (it only saves time after a stop: without room for it the conversion goes on)
            try { File.WriteAllText(at + Note, Sum(what, data) + "\n" + what); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
            return at;
        }

        /// <summary>After it went into the data file.</summary>
        public static void Remove(string at) { File.Delete(at + Note); File.Delete(at); }

        /// <summary>What an earlier run left, by name only; everything that is not a bundle with its note is deleted. Take checks each.</summary>
        public Dictionary<string, Bundle> Left()
        {
            var found = new Dictionary<string, Bundle>();
            foreach (string f in Directory.GetFiles(dir))
            {
                if (f.EndsWith(Note, StringComparison.Ordinal)) { if (!File.Exists(f.Substring(0, f.Length - Note.Length))) File.Delete(f); continue; }
                string[] n = identity != null && File.Exists(f + Note) ? File.ReadAllText(f + Note).Split('\n') : Array.Empty<string>();
                if (n.Length == 5 && int.TryParse(n[3], NumberStyles.None, CultureInfo.InvariantCulture, out int clips) && Path.GetFileName(f) == Name(n[1]))
                    found[n[1]] = new Bundle { Rel = n[1], At = f, Clips = clips, Shaders = n[4] == "1" };
                else Remove(f);
            }
            return found;
        }

        /// <summary>The bundle's bytes when it is whole and what this run would make; else it is deleted.</summary>
        public bool Take(Bundle b, long sourceLength, out byte[] data)
        {
            data = null;
            try
            {
                string note = File.ReadAllText(b.At + Note);
                byte[] all = File.ReadAllBytes(b.At);
                int line = note.IndexOf('\n');
                if (line > 0 && note.Split('\n')[2] == sourceLength.ToString(CultureInfo.InvariantCulture) && note.Substring(0, line) == Sum(note.Substring(line + 1), all)) data = all;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
            if (data == null) Remove(b.At);
            return data != null;
        }

        string Sum(string what, byte[] data)
        {
            byte[] head = Encoding.UTF8.GetBytes(identity + "\n" + what + "\n");
            using var sha = SHA256.Create();
            sha.TransformBlock(head, 0, head.Length, null, 0);
            sha.TransformFinalBlock(data, 0, data.Length);
            return Hex(sha.Hash, 32);
        }

        static string Name(string rel)
        {
            using var sha = SHA256.Create();
            return Hex(sha.ComputeHash(Encoding.UTF8.GetBytes(rel)), 12);
        }

        static string Hex(byte[] b, int n) => BitConverter.ToString(b, 0, n).Replace("-", "").ToLowerInvariant();
    }
}
