// Lustre: a prepared game that is not whole ("Make it again"). Owned code. docs/DATA_FILES.md.
//
// Every entry is compared with its checksum: the one the game stumbled over is seldom alone. What fails is taken out, and the preparation makes
// it again from the player's copy, as it makes what a stopped run had not finished.
// Sounds and movies are the player's own files, unchanged: their bytes go back into the same place. A sound has to: Wwise reads only the first 4 GB of the
// file, and nothing new finds room there.
// A small file beside the game (PackUpdate) is part of it. The preparation goes by the big file alone, and that one is the newer of the two
// afterwards: so what the small one brought, and is whole, goes into the big one first.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PcConvert
{
    public sealed class PackMend
    {
        /// <summary>What is not as it was written, in either file.</summary>
        public readonly List<string> Damaged = new List<string>();
        /// <summary>How much was looked at.</summary>
        public int Count { get; private set; }
        public long Bytes { get; private set; }
        public long DamagedBytes { get; private set; }
        readonly HashSet<string> looked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>The game has this entry (whole or not).</summary>
        public bool Has(string path) => looked.Contains(path);
        string small;                                   // (the small file, when it belongs to the big one)

        /// <summary>So much is damaged that making the whole game again is the better way.</summary>
        public bool TooMuch => DamagedBytes * 3 > Bytes || Damaged.Count * 3L > Count;

        /// <summary>A damaged sound that the player's copy does not have as it was: only a new file has room for another one.</summary>
        public string SoundLost { get; private set; }

        /// <summary>Looks at every entry of the game's file and of the small one beside it; nothing is changed. null: stopped.</summary>
        /// <param name="original">The player's file an entry is a copy of; null: it is none, or the copy does not have it.</param>
        public static PackMend Look(string game, Func<string, byte[]> original, Action<double> share, Func<bool> stop)
        {
            var found = new PackMend();
            using var big = PackFile.Read(game);
            using var update = Small(big);
            found.small = update?.FilePath;
            var gone = update == null ? null : PackUpdate.Gone(update);
            var all = big.Entries.Where(e => update == null || !gone.Contains(e.Path) && !update.TryGet(e.Path, out _)).OrderBy(e => e.Offset).Select(e => (file: big, e: e)).ToList();
            if (update != null) all.AddRange(update.Entries.OrderBy(e => e.Offset).Select(e => (update, e)));
            found.Count = all.Count;
            found.Bytes = all.Sum(x => x.e.Length);
            long read = 0;
            foreach (var (file, e) in all)
            {
                if (stop()) return null;
                found.looked.Add(e.Path);
                bool whole = file.Whole(e, n =>
                {
                    read += n;
                    share?.Invoke(read / (double)Math.Max(1, found.Bytes));
                    return !stop();
                });
                if (stop()) return null;
                if (whole) continue;
                found.Damaged.Add(e.Path);
                found.DamagedBytes += e.Length;
                if (file == big && WwiseTable.IsSound(e.Path) && !(original(e.Path) is byte[] data && PackFile.Is(e, data))) found.SoundLost = e.Path;
            }
            return found;
        }

        static PackFile Small(PackFile big)
        {
            string file = PackUpdate.Of(big.FilePath);
            if (file == null) return null;
            PackFile update = null;
            try
            {
                update = PackFile.Read(file);
                if (PackUpdate.Matches(big, update) == PackUpdate.Match.Fits) return update;
            }
            catch (InvalidDataException) { }           // (the game did not run with it either: PackUpdate.Lay)
            update?.Dispose();
            return null;
        }

        /// <summary>Takes out of the game's file, opened for writing, what has to be made again: the damaged entries and those named besides. What the
        /// small file brought is put into it. The caller commits.</summary>
        public void Prepare(PackFile game, IEnumerable<string> named, Func<string, byte[]> original)
        {
            var again = new HashSet<string>(Damaged.Concat(named), StringComparer.OrdinalIgnoreCase);
            // (the game's code is made in one piece: a part of it is not made alone)
            if (again.Any(p => p.StartsWith(Code, StringComparison.OrdinalIgnoreCase))) { again.Add(Code + "graft.txt"); again.Add(Code + "Assembly-CSharp.dll"); }
            if (small != null)
            {
                using var update = PackFile.Read(small);
                foreach (string path in PackUpdate.Gone(update)) game.Remove(path);
                foreach (var e in update.Entries.OrderBy(e => e.Offset))           // (the same one in the big file was not looked at: Look)
                    if (!again.Contains(e.Path) && !(game.TryGet(e.Path, out var had) && had.Hash.AsSpan().SequenceEqual(e.Hash) && game.Whole(had))) game.Put(e.Path, update.Bytes(e));
                foreach (var f in update.Facts)
                    if (!PackUpdate.Own(f.Key)) game.SetFact(f.Key, f.Value);
            }
            foreach (string path in again)
                if (!(original(path) is byte[] data && game.Restore(path, data))) game.Remove(path);
        }

        const string Code = "code/";
    }
}
