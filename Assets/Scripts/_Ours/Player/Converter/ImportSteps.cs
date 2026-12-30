// Lustre: an import that can go on after it was stopped or ended, step by step, in the data file it writes. Owned code. docs/DATA_FILES.md
//
// A step is a part of the import whose files depend on nothing that a later part changes. When it is done, a mark goes into the file after them: which
// entries it wrote (with their checksums) and removed, what it told, and what the rest of the import has to know of it. An entry that is there in a file
// that was ended from outside is preceded by everything put before it (PackFile.Recover), so a mark that is there stands for whole files. The next run
// keeps what the marks name, removes everything else - the half-made step, and all that is made anew quickly - and passes over the finished steps.
// The marks go when the import is whole: the finished file is the same as one made in one go.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace PcConvert
{
    internal sealed class ImportSteps
    {
        /// <summary>The fact with what the import is made from (its games, options and the Lustre that makes it): only the same goes on.</summary>
        internal const string From = "import from";
        /// <summary>The fact of a file that is whole but not installed yet; what the import tells at its end (PcNatDexJob).</summary>
        internal const string Whole = PackFile.Settled;
        const string Marks = ".steps/";
        const long CommitEvery = 64L << 20;                // (what lies after the last Commit is read again when the file is opened)

        readonly PackFile pack;
        readonly Dictionary<string, Mark> finished = new Dictionary<string, Mark>(StringComparer.Ordinal);
        readonly List<string> files = new List<string>();   // the running step's: written, removed ("-" before it)
        List<string> told, lost;                            // the running step's: its lines, what it left out (SourceFiles); null: none runs
        int number;
        long since;

        sealed class Mark
        {
            public int Number;
            public string Name, State = "";
            public readonly List<(string path, string hash)> Files = new List<(string, string)>();     // hash null: removed
            public readonly List<string> Told = new List<string>(), Lost = new List<string>();
        }

        /// <summary>How many steps an earlier run had finished.</summary>
        internal int Kept { get; private set; }

        /// <summary>pack: open for writing; null (an import into a folder): every step is made. from: null takes nothing over.</summary>
        internal ImportSteps(PackFile pack, string from)
        {
            this.pack = pack;
            if (pack == null) return;
            if (from == null || pack.Fact(From) != from) foreach (var e in pack.Entries) pack.Remove(e.Path);
            else Take();
            pack.SetFact(From, from);
            pack.SetFact(Whole, null);
            pack.Commit();
            pack.Written = Wrote;
        }

        /// <summary>Whether a file holds anything to go on from.</summary>
        internal static bool Any(PackFile pack) => pack.Fact(Whole) != null || pack.Entries.Any(e => e.Path.StartsWith(Marks, StringComparison.Ordinal));

        void Take()
        {
            var marks = new List<Mark>();
            foreach (var e in pack.Entries)
                if (e.Path.StartsWith(Marks, StringComparison.Ordinal) && pack.Whole(e) && Read(Encoding.UTF8.GetString(pack.Bytes(e))) is Mark m) marks.Add(m);
            marks.Sort((a, b) => a.Number.CompareTo(b.Number));
            // (they are numbered from 1 on: where one cannot be read its step is made again, and so is what came after it)
            for (int i = 0; i < marks.Count; i++) if (marks[i].Number != i + 1) { marks.RemoveRange(i, marks.Count - i); break; }
            // what should be there after them all; from the first step on that has a file that is another one now everything is made again
            for (bool again = true; again;)
            {
                again = false;
                var want = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var m in marks) foreach (var (path, hash) in m.Files) want[path] = hash;
                var wrong = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var w in want) if (w.Value != null && (!pack.TryGet(w.Key, out var e) || Hex(e) != w.Value)) wrong.Add(w.Key);
                int first = wrong.Count == 0 ? -1 : marks.FindIndex(m => m.Files.Any(f => wrong.Contains(f.path)));
                if (first >= 0) { marks.RemoveRange(first, marks.Count - first); again = true; continue; }
                foreach (var m in marks) { finished[m.Name] = m; want[Marks + m.Name] = ""; }
                // (a removed file is there again when the run was ended before the next Commit)
                foreach (var e in pack.Entries) if (!want.TryGetValue(e.Path, out string hash) || hash == null) pack.Remove(e.Path);
            }
            Kept = finished.Count;
            number = marks.Count == 0 ? 0 : marks[marks.Count - 1].Number;
        }

        static string Hex(PackEntry e) => Convert.ToHexString(e.Hash);

        void Wrote(string path, long bytes)
        {
            lock (files) { if (told != null) files.Add(bytes < 0 ? "-" + path : path); since += Math.Max(0, bytes); }
        }

        /// <summary>What a running step tells (the import's report): told again when the step is passed over.</summary>
        internal void Told(string line) { lock (files) told?.Add(line); }
        void Lost(string line) { lock (files) lost?.Add(line); }

        /// <summary>Gets what a step told that is passed over.</summary>
        internal Action<string> Again;

        /// <summary>Told the name of every step that is finished, now or by an earlier run.</summary>
        internal Action<string> Passed;

        /// <summary>Makes a step, or passes over it when an earlier run finished it: then again gets what it told. make: returns what the import has to
        /// know of the step (a line, or null); that is returned either way. Steps do not lie in one another, and one that throws is not finished.</summary>
        internal string Do(string name, Func<string> make)
        {
            string state = Make(name, make);
            Passed?.Invoke(name);
            return state;
        }

        string Make(string name, Func<string> make)
        {
            if (pack == null) return make() ?? "";
            if (told != null) throw new InvalidOperationException("a step in a step: " + name);
            if (finished.TryGetValue(name, out var had))
            {
                foreach (string line in had.Lost) SourceFiles.Again(line);
                foreach (string line in had.Told) Again?.Invoke(line);
                return had.State;
            }
            lock (files) { files.Clear(); told = new List<string>(); lost = new List<string>(); }
            SourceFiles.Noted = Lost;
            string state, mark;
            try
            {
                state = make() ?? "";
                mark = Write(name, state);
            }
            finally { SourceFiles.Noted = null; lock (files) told = lost = null; }
            pack.Put(Marks + name, Encoding.UTF8.GetBytes(mark));
            if (since >= CommitEvery) { pack.Commit(); since = 0; }
            return state;
        }

        string Write(string name, string state)
        {
            var s = new StringBuilder();
            s.Append("n ").Append(++number).Append('\n').Append("a ").Append(Line(name)).Append('\n').Append("s ").Append(Line(state)).Append('\n');
            lock (files)
                foreach (string f in files.Select(f => f[0] == '-' ? f.Substring(1) : f).Distinct(StringComparer.OrdinalIgnoreCase))
                    s.Append(pack.TryGet(f, out var e) ? "w " + Hex(e) + " " + e.Path : "r " + f).Append('\n');
            foreach (string l in lost) s.Append("l ").Append(Line(l)).Append('\n');
            foreach (string t in told) s.Append("t ").Append(Line(t)).Append('\n');
            return s.Append("end\n").ToString();
        }

        static Mark Read(string text)
        {
            var m = new Mark();
            foreach (string l in text.Split('\n'))
            {
                if (l == "end") return m.Name == null ? null : m;
                if (l.Length < 2) return null;
                string v = l.Substring(2);
                switch (l[0])
                {
                    case 'n': if (!int.TryParse(v, out m.Number)) return null; break;
                    case 'a': m.Name = Back(v); break;
                    case 's': m.State = Back(v); break;
                    case 'w': if (v.Length < 34 || v[32] != ' ') return null; m.Files.Add((v.Substring(33), v.Substring(0, 32))); break;
                    case 'r': m.Files.Add((v, null)); break;
                    case 'l': m.Lost.Add(Back(v)); break;
                    case 't': m.Told.Add(Back(v)); break;
                    default: return null;
                }
            }
            return null;
        }

        static string Line(string s) => s.Replace("\\", "\\\\").Replace("\n", "\\n").Replace("\r", "\\r");
        static string Back(string s)
        {
            if (s.IndexOf('\\') < 0) return s;
            var b = new StringBuilder();
            for (int i = 0; i < s.Length; i++) b.Append(s[i] != '\\' || i + 1 == s.Length ? s[i] : s[++i] == 'n' ? '\n' : s[i] == 'r' ? '\r' : s[i]);
            return b.ToString();
        }

        /// <summary>The import is whole: the marks go. Settle makes that count.</summary>
        internal void Finish()
        {
            if (pack == null) return;
            pack.Written = null;
            foreach (var e in pack.Entries) if (e.Path.StartsWith(Marks, StringComparison.Ordinal)) pack.Remove(e.Path);
        }

        /// <summary>The whole import may be installed: from now on the file is taken as it is. summary: what the import tells then.</summary>
        internal static void Settle(PackFile pack, string summary)
        {
            pack.SetFact(Whole, summary ?? "");
            pack.Commit();
        }

        /// <summary>The import stops here. Nothing is committed: a step can be half made, and what it removed is still wanted (the finished steps are
        /// found by their marks).</summary>
        internal void Stop() { if (pack != null) pack.Written = null; }
    }
}
