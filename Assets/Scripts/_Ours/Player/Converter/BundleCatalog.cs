// BundleCatalog (Lustre, 2026-12-11): the bundles the game itself uses, from its own catalog (StreamingAssets/AssetAssistant/Dpr.bin).
//
// The dump's AssetAssistant folder holds more than the game loads: each top folder's AssetBundleManifest and bundles no
// catalog record names (a few hundred of the dump's files). Only the
// ones the catalog names are converted: the rest the game never opens, and some of them need shaders no build of ours has.
// Dpr.bin is a .NET binary-formatter stream; a record's bundle name is a string record (0x06, object id, 7-bit-length string)
// holding the bundle's path below its top folder. A dump file is the
// game's when that path is among the catalog's strings; the catalog's other strings (asset paths, which start with "assets/",
// folder names, hashes) name no bundle file. The records themselves (their top folder and path) say which files a whole copy has (GameFiles).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcConvert
{
    public static class BundleCatalog
    {
        /// <summary>Every string record of a binary-formatter stream (printable ASCII ones), lower-cased.</summary>
        public static HashSet<string> Strings(byte[] b)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i + 6 <= b.Length; i++)
            {
                if (b[i] != 0x06) continue;
                int j = i + 5, n = 0, shift = 0;
                while (j < b.Length && shift < 35)
                {
                    int c = b[j++];
                    n |= (c & 0x7F) << shift;
                    if ((c & 0x80) == 0) break;
                    shift += 7;
                }
                if (n < 1 || n >= 300 || j + n > b.Length) continue;
                bool printable = true;
                for (int k = j; k < j + n && printable; k++) printable = b[k] >= 0x20 && b[k] < 0x7F;
                if (!printable) continue;
                set.Add(Encoding.ASCII.GetString(b, j, n).ToLowerInvariant());
                i = j + n - 1;
            }
            return set;
        }

        /// <summary>The bundles of <paramref name="aaDir"/> (relative paths, '/') the catalog <paramref name="dprBin"/> names, sorted. records: how many
        /// files its records name (one more is taken as it always was: it has the name of a record of another folder); unlisted: those of them that
        /// the folder's list does not have (GameFiles asks for them by name).</summary>
        public static List<string> GameBundles(string aaDir, string dprBin, out int records, out List<string> unlisted)
        {
            byte[] catalog = File.ReadAllBytes(dprBin);
            var names = Strings(catalog);
            var list = new List<string>();
            var listed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in Directory.GetFiles(aaDir, "*", SearchOption.AllDirectories))
            {
                string rel = f.Substring(aaDir.Length).TrimStart('/', '\\').Replace('\\', '/');
                int slash = rel.IndexOf('/');
                if (slash <= 0) continue;                                         // (Dpr.bin itself, top-level files)
                listed.Add(rel);
                string top = rel.Substring(0, slash), below = rel.Substring(slash + 1);
                if (string.Equals(top, below, StringComparison.OrdinalIgnoreCase)) continue;   // the folder's AssetBundleManifest
                if (names.Contains(below.ToLowerInvariant())) list.Add(rel);
            }
            list.Sort(StringComparer.Ordinal);
            var whole = Records(catalog);
            if (whole.Count == 0) throw new InvalidDataException("the game's catalog cannot be read (it names no bundles)");
            records = whole.Count;
            unlisted = whole.Where(r => !listed.Contains(r)).ToList();
            return list;
        }

        /// <summary>A bundle of the makers' own tools: the catalog names it, and no copy of the game has it.</summary>
        static bool ForMakers(string name) => name.StartsWith("debug/", StringComparison.Ordinal) || name.EndsWith("viewer", StringComparison.Ordinal);

        /// <summary>The files a catalog's records name ("Dpr/masterdatas/..."), without the makers' tools.</summary>
        public static List<string> Records(byte[] catalog)
        {
            var list = new List<string>();
            foreach (var (project, bundle) in new Formatted(catalog).Records())
                if (!string.IsNullOrEmpty(project) && !string.IsNullOrEmpty(bundle) && !ForMakers(bundle)) list.Add(project + "/" + bundle);
            return list;
        }

        // A reader of .NET's binary formatter ([MS-NRBF]) for this one thing: two texts of every AssetBundleRecord.
        sealed class Formatted
        {
            sealed class Kind { public string Name; public string[] Members; public (int type, int prim)[] Types; }

            readonly byte[] b;
            int at;
            readonly Dictionary<int, Kind> kinds = new Dictionary<int, Kind>();
            readonly Dictionary<int, string> texts = new Dictionary<int, string>();
            readonly List<(object project, object bundle)> found = new List<(object, object)>();      // (a text, or the number of one)

            public Formatted(byte[] b) { this.b = b; }

            public IEnumerable<(string, string)> Records()
            {
                while (b[at] != 11) Record(out _);                              // (11: the end)
                string Text(object o) => o is int id ? texts.TryGetValue(id, out var t) ? t : null : o as string;
                return found.Select(f => (Text(f.project), Text(f.bundle)));
            }

            int I32() { at += 4; return BitConverter.ToInt32(b, at - 4); }

            string Str()
            {
                int n = 0;
                for (int shift = 0; ; shift += 7) { int c = b[at++]; n |= (c & 127) << shift; if (c < 128) break; }
                at += n;
                return Encoding.UTF8.GetString(b, at - n, n);
            }

            void Prim(int type)
            {
                if (type == 5 || type == 18) Str();
                else at += type switch { 1 => 1, 2 => 1, 10 => 1, 7 => 2, 14 => 2, 8 => 4, 11 => 4, 15 => 4, 6 => 8, 9 => 8, 12 => 8, 13 => 8, 16 => 8, _ => throw Unknown() };
            }

            InvalidDataException Unknown() => new InvalidDataException("the game's catalog cannot be read (at " + at + ")");

            (int, int)[] Types(int n)
            {
                var types = new (int type, int prim)[n];
                for (int i = 0; i < n; i++) types[i].type = b[at++];
                for (int i = 0; i < n; i++)
                    switch (types[i].type)
                    {
                        case 0: case 7: types[i].prim = b[at++]; break;
                        case 3: Str(); break;
                        case 4: Str(); at += 4; break;
                    }
                return types;
            }

            void Members(Kind kind)
            {
                object project = null, bundle = null;
                bool record = kind.Name.EndsWith("AssetBundleRecord", StringComparison.Ordinal);
                for (int i = 0; i < kind.Members.Length; i++)
                {
                    if (kind.Types[i].type == 0) { Prim(kind.Types[i].prim); continue; }
                    Record(out object value);
                    if (kind.Members[i] == "projectName") project = value;
                    else if (kind.Members[i] == "assetBundleName") bundle = value;
                }
                if (record) found.Add((project, bundle));
            }

            void Items(int n) { while (n > 0) n -= Record(out _); }

            // (every record that lies in another one comes through here; the game's catalog goes 3 deep, and without an end a damaged one would
            // take the whole program down)
            const int Deepest = 200;
            int depth;

            // one record; the number of places it fills in an array
            int Record(out object value)
            {
                if (++depth > Deepest) throw Unknown();
                int places = Read(out value);
                depth--;
                return places;
            }

            int Read(out object value)
            {
                value = null;
                int type = b[at++];
                if (type == 0) { at += 16; return 0; }
                if (type == 12) { at += 4; Str(); return Record(out value); }                    // (a library's name, before what uses it)
                switch (type)
                {
                    case 1: { at += 4; Members(kinds[I32()]); return 1; }
                    case 4: case 5:
                    {
                        int id = I32();
                        string name = Str();
                        int members = I32();
                        if (members < 0 || members > b.Length - at) throw Unknown();                // (each takes a byte at least)
                        var kind = kinds[id] = new Kind { Name = name, Members = new string[members] };
                        for (int i = 0; i < kind.Members.Length; i++) kind.Members[i] = Str();
                        kind.Types = Types(kind.Members.Length);
                        if (type == 5) at += 4;
                        Members(kind);
                        return 1;
                    }
                    case 6: { int id = I32(); value = texts[id] = Str(); return 1; }
                    case 7:
                    {
                        at += 4;
                        int shape = b[at++], rank = I32(), n = 1;
                        for (int i = 0; i < rank; i++) n = checked(n * I32());
                        if (shape >= 3) at += 4 * rank;
                        var of = Types(1)[0];
                        if (of.Item1 == 0) for (int i = 0; i < n; i++) Prim(of.Item2); else Items(n);
                        return 1;
                    }
                    case 8: Prim(b[at++]); return 1;
                    case 9: value = I32(); return 1;
                    case 10: return 1;
                    case 13: return b[at++];
                    case 14: return I32();
                    case 15: { at += 4; int n = I32(), of = b[at++]; for (int i = 0; i < n; i++) Prim(of); return 1; }
                    case 16: case 17: { at += 4; Items(I32()); return 1; }
                    default: throw Unknown();
                }
            }
        }
    }
}
