// Lustre: whether a copy of the game is whole, before anything is made from it. Owned code.
//
// A copy can lack files (copying broke off), and a program that shows another system's disk can leave files out of a folder's list although they
// open by name. The game's own data says what belongs to it:
//   bundles   the records of its catalog (StreamingAssets/AssetAssistant/Dpr.bin: BundleCatalog)
//   sounds    the banks in Wwise_IDs.h, and the streamed sounds (.wem) those banks name
//   the rest  no list of the game's names the movies and the few files next to the bundles: by pattern (Movies) and by name (Others)
// What the list of a folder lacks is asked for by its name: there after all, it is used like the others (Hidden); not there, it is Missing, and
// nothing is made from such a copy.
//
// Two lists name files that no copy has, because the game never loads them. Compared with whole copies of both games (v1.3.0, 2026-12-28):
//   bundles   9 of 13,660: the makers' tools, all under "debug/" or called "...viewer" (BundleCatalog.ForMakers)
//   banks     141 of 837: sounds of moves and battles this game does not have (NoBank)
// Of the 3,233 streamed sounds none is missing.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcConvert
{
    public sealed class GameFiles
    {
        /// <summary>The bundles the game uses, below AssetAssistant/, sorted; hidden ones too. Null when only the movies were looked at.</summary>
        public List<string> Bundles { get; private set; }
        /// <summary>There, but not in the list of their folder; not there. Below the Data folder, with '/'.</summary>
        public readonly List<string> Hidden = new List<string>(), Missing = new List<string>();
        /// <summary>How many files a whole copy has of what was looked for.</summary>
        public int Needed { get; private set; }

        public const string Bank = "StreamingAssets/Audio/GeneratedSoundBanks/Switch", Movie = "StreamingAssets/Movie", Assistant = "StreamingAssets/AssetAssistant";
        static readonly string[] Others = { "globalgamemanagers", "globalgamemanagers.assets", "resources.assets", "resources.assets.resS" };

        readonly string data;
        GameFiles(string data) { this.data = data; }

        /// <summary>Looks at a copy; data: its RomFS's Data folder.</summary>
        public static GameFiles Look(string data, bool pearl, bool onlyMovies = false)
        {
            var g = new GameFiles(data);
            if (!onlyMovies)
            {
                g.Bundles = BundleCatalog.GameBundles(g.At(Assistant), g.At(Assistant + "/Dpr.bin"), out int records, out var unlisted);
                g.Needed += records - unlisted.Count;
                foreach (string rel in unlisted) if (g.Ask(Assistant + "/" + rel)) g.Bundles.Add(rel);
                g.Bundles.Sort(StringComparer.Ordinal);
                g.Sounds();
                g.Want("", Others);
            }
            g.Want(Movie, Movies(pearl));
            return g;
        }

        /// <summary>The files below a folder of the copy, hidden ones too, in the order of their names.</summary>
        public IEnumerable<string> Below(string folder) =>
            Directory.GetFiles(At(folder), "*", SearchOption.AllDirectories).Concat(Hidden.Where(h => h.StartsWith(folder + "/", StringComparison.Ordinal)).Select(At))
                .OrderBy(f => f, StringComparer.Ordinal);

        public string At(string name) => name.Length == 0 ? data : Path.Combine(data, name.Replace('/', Path.DirectorySeparatorChar));

        // a file its folder's list lacks
        bool Ask(string name)
        {
            Needed++;
            bool there = File.Exists(At(name));
            (there ? Hidden : Missing).Add(name);
            return there;
        }

        void Want(string folder, IEnumerable<string> names)
        {
            var listed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (Directory.Exists(At(folder)))
                foreach (string f in Directory.GetFiles(At(folder), "*", folder.Length == 0 ? SearchOption.TopDirectoryOnly : SearchOption.AllDirectories))
                    listed.Add(f.Substring(At(folder).Length).TrimStart('/', '\\').Replace('\\', '/'));
            foreach (string name in names)
                if (listed.Contains(name)) Needed++;
                else Ask(folder.Length == 0 ? name : folder + "/" + name);
        }

        static IEnumerable<string> Movies(bool pearl)
        {
            string ed = pearl ? "pea" : "dia";
            foreach (string who in new[] { "female", "male" })
                for (int i = 0; i < 4; i++) yield return $"{ed}/Ending/movie_{ed}_ed_{who}_0{i}.webm";
            foreach (string of in new[] { "en", "fr", "ge", "it", "jp", "ko", "si", "sp", "tr" }) yield return $"{ed}/Opening/movie_{ed}_{of}_op.webm";
            yield return $"{ed}/Opening/movie_{ed}_op_loop.webm";
        }

        // ------------------------------------------------------------------ the sounds

        void Sounds()
        {
            Want(Bank, new[] { "Wwise_IDs.h" });
            string ids = At(Bank + "/Wwise_IDs.h");
            if (!File.Exists(ids)) return;
            var banks = Banks(File.ReadAllText(ids)).Select(b => b + ".bnk").ToList();
            if (banks.Count == 0) { Missing.Add(Bank + "/Wwise_IDs.h"); return; }           // (it is not whole: every copy names hundreds)
            Want(Bank, banks);
            var streamed = new SortedSet<uint>();
            foreach (string f in Below(Bank))
                if (f.EndsWith(".bnk", StringComparison.OrdinalIgnoreCase) && !Streamed(File.ReadAllBytes(f), streamed))
                    Missing.Add(Bank + "/" + f.Substring(At(Bank).Length + 1).Replace('\\', '/'));                  // (cut off: a copy that broke off)
            Want(Bank, streamed.Select(id => id + ".wem"));
        }

        /// <summary>The banks a Wwise_IDs.h names, without those no copy has.</summary>
        internal static IEnumerable<string> Banks(string header)
        {
            int from = header.IndexOf("namespace BANKS", StringComparison.Ordinal), to = from < 0 ? -1 : header.IndexOf('}', from);
            if (to < 0) yield break;
            foreach (Match m in Regex.Matches(header.Substring(from, to - from), @"AkUniqueID (\w+) = "))
            {
                string name = m.Groups[1].Value;
                if (!NoBank(name)) yield return name == "INIT" ? "Init" : name == "DELPHIS_MAIN" ? "Delphis_Main" : name;     // (their files' spelling)
            }
        }

        // The moves (EW and their number) that the game has no sounds for: Z-Moves, the partner Pokemon's moves and a few of the last ones.
        static readonly (int from, int to)[] NoMoves = { (569, 569), (592, 593), (600, 601), (613, 617), (621, 659), (665, 666), (686, 687), (690, 690), (695, 703),
            (705, 705), (708, 708), (719, 720), (723, 741) };

        /// <summary>A bank that is named but in no copy.</summary>
        internal static bool NoBank(string name)
        {
            if (name.StartsWith("EG", StringComparison.Ordinal) || name.StartsWith("ET0", StringComparison.Ordinal) || name == "EE326" ||
                name.EndsWith("_G", StringComparison.Ordinal) || name.EndsWith("_G_FC", StringComparison.Ordinal)) return true;
            return name.StartsWith("EW", StringComparison.Ordinal) && int.TryParse(name.Substring(2), out int n) && NoMoves.Any(r => n >= r.from && n <= r.to);
        }

        /// <summary>The sounds a bank plays from files of their own: the sources of its sounds (2) and music tracks (11) that are streamed. False: the
        /// bank ends in the middle of a part.</summary>
        internal static bool Streamed(byte[] b, ISet<uint> to)
        {
            if (b.Length < 8) return false;
            if (b[0] != 'B' || b[1] != 'K' || b[2] != 'H' || b[3] != 'D') return true;             // (a bank of another kind: it is copied as it is)
            uint U32(int at) => BitConverter.ToUInt32(b, at);
            try
            {
                for (int at = 0; at + 8 <= b.Length;)
                {
                    int size = checked((int)U32(at + 4)), p = at + 8, end = checked(p + size);
                    if (end > b.Length) return false;
                    if (b[at] == 'H' && b[at + 1] == 'I' && b[at + 2] == 'R' && b[at + 3] == 'C')
                    {
                        uint count = U32(p);
                        p += 4;
                        for (uint i = 0; i < count; i++)
                        {
                            int kind = b[p], o = p + 5;                         // (then: its id)
                            p = checked(o + (int)U32(p + 1));
                            if (p > end) return false;
                            if (kind == 2) { if (b[o + 8] != 0) to.Add(U32(o + 9)); }
                            else if (kind == 11)
                            {
                                uint sources = U32(o + 5);
                                o += 9;
                                for (uint s = 0; s < sources; s++)
                                {
                                    if (b[o + 4] != 0) to.Add(U32(o + 5));
                                    bool made = (U32(o) & 15) == 2;             // (a sound Wwise makes: its values follow)
                                    o += 14;
                                    if (made) o = checked(o + 4 + (int)U32(o));
                                }
                            }
                        }
                    }
                    at = checked(at + 8 + size);
                }
            }
            catch (Exception e) when (e is IndexOutOfRangeException || e is ArgumentException || e is OverflowException) { }     // (of another kind too)
            return true;
        }
    }
}
