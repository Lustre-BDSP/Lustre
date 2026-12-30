#if !SWITCH
// PC platform layer: "Prepare for a phone" (the start menu's Options). What is installed here is made for a phone too, one file for each thing (PcPhoneThings):
// the game with its small update file (PcConvert.PackUpdate), mods, the National Dex, music. This is --prepare --for ios / android --for-list in a process
// of its own (PcPhoneRun): preparing works on one game and one folder per process (PcTarget, PcData), and the one that is being played stays as it is. The two
// processes talk through a small file: Report writes it there, Look reads it here, and a file beside it asks for the end.
using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using PcConvert;
using UnityEngine;

namespace PcPlatform
{
    public sealed class PcForPhone
    {
        public const string Ios = "ios", Android = "android";
        public static string Called(string phone) => phone == Ios ? "iPhone" : "Android";

        // ---- what was chosen last (settings.ini)

        static string Key(string phone) => "phone_folder_" + phone;
        public static string Folder(string phone) => PcSettingsIni.Get(Key(phone)) is string s && s.Length > 0 ? s : Path.Combine(PcPaths.UserDir, "for " + Called(phone));
        public static void SetFolder(string phone, string folder) => PcSettingsIni.Set("# where the files for a phone go (the start menu's Options, Prepare for a phone)", Key(phone) + "=" + folder);

        const string DumpKey = "phone_dump_";
        static readonly Dictionary<string, (bool there, bool? pearl)> editions = new Dictionary<string, (bool, bool?)>();

        // whether a folder or .nup file is a copy of the game, and of which edition (null: not known before it is prepared)
        static (bool there, bool? pearl) Edition(string dump)
        {
            if (editions.TryGetValue(dump, out var known) && known.there) return known;
            bool there = PcPrepare.Accepts(dump, out _);
            bool? pearl = null;
            if (there && Directory.Exists(dump) && PcPrepare.FindData(dump, out _) is string data && PcPrepare.CheckVersion(data, out bool sp) == null) pearl = sp;
            return editions[dump] = (there, pearl);
        }

        /// <summary>The player's own copy of an edition: the one chosen on this page, else the one the game here was made from. Null: it has to be chosen.</summary>
        public static string DumpOf(bool pearl)
        {
            string own = PcSettingsIni.Get(DumpKey + (pearl ? "pearl" : "diamond"));
            if (!string.IsNullOrEmpty(own) && Edition(own).there) return own;
            string last = PcSettingsIni.Get(PcFirstRun.LastDump);
            return !string.IsNullOrEmpty(last) && Edition(last) is var e && e.there && (e.pearl ?? pearl) == pearl ? last : null;
        }

        /// <summary>Why this is not a copy of that edition, or null: then it is the one from now on.</summary>
        public static string SetDump(bool pearl, string dump)
        {
            if (!PcPrepare.Accepts(dump, out string problem)) return problem;
            if (Edition(dump).pearl is bool sp && sp != pearl) return PcSaid.Of("This is {0}. Choose your copy of {1}.", sp ? PcData.ShiningPearl : PcData.BrilliantDiamond, pearl ? PcData.ShiningPearl : PcData.BrilliantDiamond);
            PcSettingsIni.Set("# your own copies of the game, for the files for a phone", DumpKey + (pearl ? "pearl" : "diamond") + "=" + dump);
            return null;
        }

        /// <summary>Why these cannot be made in this folder, or null.</summary>
        public static string Problem(string phone, string folder, List<PcPhoneThing> things)
        {
            var wanted = things.FindAll(t => t.Wanted);
            if (wanted.Count == 0) return "Choose what your phone shall get.";
            string full;
            try { full = Path.GetFullPath(folder); }
            catch (Exception e) { return e.Message; }
            if (Within(full, PcPaths.UserDir + "/data") || Within(full, PcData.Folder)) return "That folder holds the game you play here. Choose another one.";
            string other = phone == Ios ? Android : Ios;
            if (InPlace.Same(full, Path.GetFullPath(Folder(other)))) return PcSaid.Of("The files for {0} go into that folder. Choose another one.", Called(other));
            foreach (var t in wanted)
                foreach (string source in t.Sources)
                    if (source.Length > 0 && Directory.Exists(source) && Within(full, source)) return "That folder is inside your copy of a game. Choose another one.";
            try { Directory.CreateDirectory(full); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return PcSaid.Of("This folder cannot be made: {0}", e.Message); }
            if (!PcPaths.Writable(full)) return PcSaid.Of("Lustre cannot write to {0}.", full);
            // (a file that is there already is replaced: the game's in its place, a mod's when the new one is whole)
            long needs = 300_000_000;
            foreach (var t in wanted)
                needs += t.What != PcPhoneThing.Sort.Game ? t.Size : Math.Max(0, DataDisk.GameAstc - (PcPhoneThings.There(t.Place) is string file ? new FileInfo(file).Length : 0));
            return DataDisk.Problem(full, needs, "Making these files");
        }

        static bool Within(string folder, string outer)
        {
            string End(string p) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(p)) + Path.DirectorySeparatorChar;
            return End(folder).StartsWith(End(outer), Application.platform == RuntimePlatform.LinuxPlayer ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
        }

        // ---- the running one

        public string Phone { get; private set; }
        public string Target { get; private set; }
        /// <summary>What is made, in this order, and which one just now.</summary>
        public List<PcPhoneThing> Things { get; private set; }
        public int AtThing { get; private set; }
        public PcPrepare.Phase Now { get; private set; }
        public int Done { get; private set; }
        public int Total { get; private set; }
        /// <summary>The game's shaders, which are converted beside its files and take longer (0: none now).</summary>
        public int Shaders { get; private set; }
        public int ShadersDone { get; private set; }
        /// <summary>How far the whole run is, 0 to 1.</summary>
        public float Share { get; private set; }
        public string Status { get; private set; } = "";
        public bool Finished { get; private set; }
        public bool Stopping { get; private set; }
        /// <summary>Why it did not come to its end, or null.</summary>
        public string Failure { get; private set; }
        /// <summary>The files to copy, each with its size. Whole: the big file it brings up to date, which a phone without that one needs instead.</summary>
        public readonly List<(string file, long size, string whole)> Files = new List<(string, long, string)>();
        /// <summary>What could not be made, and why.</summary>
        public readonly List<(string title, string why)> Problems = new List<(string, string)>();

        Process process;
        string progress, list;
        float looked, asked;

        // The files the two talk through have this window's number: another window can be making files too.
        const string Talk = "for-phone.";

        // (left by a window that was ended: the lists name folders)
        static void Tidy()
        {
            foreach (string f in Directory.GetFiles(PcPaths.Logs, Talk + "*"))
                if (!f.EndsWith(".log", StringComparison.Ordinal) && File.GetLastWriteTimeUtc(f) < DateTime.UtcNow.AddDays(-1))
                    try { File.Delete(f); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        }

        public static PcForPhone Start(string phone, string folder, List<PcPhoneThing> things)
        {
            var job = new PcForPhone { Phone = phone, Target = Path.GetFullPath(folder), Things = things.FindAll(t => t.Wanted), progress = Path.Combine(PcPaths.Logs, Talk + Environment.ProcessId + ".progress"), list = Path.Combine(PcPaths.Logs, Talk + Environment.ProcessId + ".list") };
            try
            {
                Directory.CreateDirectory(PcPaths.Logs);
                Tidy();
                File.Delete(job.progress);
                File.Delete(job.progress + ".stop");
                File.WriteAllLines(job.list, job.Things.Select(PcPhoneThings.Line));
                var start = new ProcessStartInfo(Environment.ProcessPath) { UseShellExecute = false, CreateNoWindow = true };
                foreach (string a in new[] { "-batchmode", "-nographics", "-logFile", Path.Combine(PcPaths.Logs, "for-phone.log"), "--user-dir", PcPaths.UserDir,
                                             "--prepare", "--for", phone, "--data", job.Target, "--for-list", job.list, "--progress-file", job.progress })
                    start.ArgumentList.Add(a);
                job.process = Process.Start(start);
                Application.quitting += job.End;
                UnityEngine.Debug.Log("[PcForPhone] " + string.Join(", ", job.Things.Select(t => t.Title)) + " for " + phone + ", in " + job.Target + ", process " + job.process.Id);
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogException(e);
                job.Failure = "The preparation could not be started: " + e.Message;
                job.Finished = true;
            }
            return job;
        }

        /// <summary>Asks for the end; what is finished stays, and the next run goes on from there.</summary>
        public void Stop()
        {
            if (Finished || Stopping) return;
            Stopping = true;
            asked = Time.realtimeSinceStartup;
            try { File.WriteAllText(progress + ".stop", ""); }
            catch (Exception) { End(); }
        }

        void End()
        {
            try { if (process != null && !process.HasExited) process.Kill(); }
            catch (Exception e) { UnityEngine.Debug.LogException(e); }
        }

        /// <summary>Once a frame while it runs: what it says now.</summary>
        public void Look()
        {
            float now = Time.realtimeSinceStartup;
            if (Finished || now - looked < 0.3f) return;
            looked = now;
            bool ended = process.HasExited;                          // (asked before the file is read: its last word is in there then)
            Read();
            if (!ended)
            {
                if (Stopping && now - asked > 30) End();            // (in the middle of something long: a data file takes that, PackFile.Recover)
                return;
            }
            Application.quitting -= End;
            int code = process.ExitCode;
            process.Dispose();
            if (!reached && Failure == null)
                Failure = Stopping || code == 3 ? "Stopped. What is finished stays: the next time it goes on from there."
                        : "The preparation ended before it was finished (" + code + "). The reason is in " + Path.Combine(PcPaths.Logs, "for-phone.log") + ".";
            try { File.Delete(progress); File.Delete(progress + ".stop"); File.Delete(list); } catch (Exception) { }
            Finished = true;
            UnityEngine.Debug.Log("[PcForPhone] " + (Failure ?? "finished") + (Files.Count > 0 ? ": " + string.Join(", ", Files.Select(f => f.file)) : ""));
            foreach (var (title, why) in Problems) UnityEngine.Debug.LogWarning("[PcForPhone] " + title + ": " + why);
        }

        void Read()
        {
            string[] l;
            try { l = File.ReadAllLines(progress); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return; }     // (not there yet, or just being replaced)
            if (l.Length < 2) return;
            if (l[0] == "end")
            {
                reached = true;
                if (l[1].Length > 0) Failure = l[1];
                Files.Clear();
                Problems.Clear();
                foreach (string line in l.Skip(2))
                {
                    var c = line.Split('\t');
                    if (c.Length == 3 && c[0] == "file" && File.Exists(c[1])) Files.Add((c[1], new FileInfo(c[1]).Length, c[2].Length > 0 ? c[2] : null));
                    else if (c.Length == 3 && c[0] == "problem") Problems.Add((c[1], c[2]));
                }
                return;
            }
            if (l[0] == "failed") { if (!Stopping) Failure = l[1]; return; }
            if (l.Length < 7) return;
            AtThing = int.TryParse(l[1], out int at) ? Mathf.Clamp(at, 0, Things.Count - 1) : 0;
            if (Enum.TryParse(l[2], out PcPrepare.Phase phase)) Now = phase;
            Done = int.TryParse(l[3], out int d) ? d : 0;
            Total = int.TryParse(l[4], out int t) ? t : 0;
            Status = l[5];
            ShadersDone = l.Length > 8 && int.TryParse(l[7], out int sd) ? sd : 0;
            Shaders = l.Length > 8 && int.TryParse(l[8], out int st) ? st : 0;
            if (float.TryParse(l[6], NumberStyles.Float, CultureInfo.InvariantCulture, out float share)) Share = Math.Max(Share, share);
        }

        bool reached;

        // ---- the other side: the process that prepares (PcFirstRun.RunHeadless)

        static string Told => PcArgs.Get("--progress-file");

        /// <summary>The one that started this run wants it to end.</summary>
        public static bool Asked => Told != null && File.Exists(Told + ".stop");

        static int thing;
        static bool running;
        static double from, part = 1;
        static readonly List<string> told = new List<string>();
        /// <summary>Why the last preparation of a game did not come to its end.</summary>
        public static string LastProblem { get; private set; }

        /// <summary>The next thing of the list (PcPhoneRun): which one, and the part of the whole run it is.</summary>
        internal static void At(PcPhoneThing t, int number, int count, double start, double share) { running = true; thing = number; from = start; part = share; LastProblem = null; Report(PcPrepare.Phase.Checking, 0, 0, "", 0); }

        public static void Report(PcPrepare p) => Report(p.Now, p.Done, p.Total, p.Status ?? "", (float)p.Share, p.ShadersDone, p.ShadersTotal);

        internal static void Report(PcPrepare.Phase phase, int done, int total, string status, float share, int shadersDone = 0, int shaders = 0)
        {
            string N(int n) => n.ToString(CultureInfo.InvariantCulture);
            Tell("work", N(thing), phase.ToString(), N(done), N(total), status ?? "", (from + part * Mathf.Clamp01(share)).ToString("0.####", CultureInfo.InvariantCulture), N(shadersDone), N(shaders));
        }

        public static void ReportMade(bool smallOnly, string big, string small)
        {
            if (!smallOnly) Made(big);
            Made(small, smallOnly ? big : null);
        }

        /// <summary>A file to copy; whole: what it brings up to date.</summary>
        internal static void Made(string file, string whole = null)
        {
            if (told.Exists(l => l.StartsWith("file\t" + file + "\t", StringComparison.Ordinal))) return;
            told.Add("file\t" + file + "\t" + whole);
        }

        internal static void ReportProblem(PcPhoneThing t, string why) => told.Add("problem\t" + t.Title + "\t" + why.Replace('\t', ' '));
        public static void ReportFailed(string why) { LastProblem = why; if (!running) Tell("failed", why); }
        internal static void ReportEnd(string why)
        {
            // (the last word: nothing after it would make up for one that did not get through)
            for (int i = 0; i < 50 && !Tell(new[] { "end", why ?? "" }.Concat(told).ToArray()); i++) System.Threading.Thread.Sleep(100);
        }

        static bool Tell(params string[] lines)
        {
            if (Told == null) return true;
            for (int i = 0; i < lines.Length; i++) lines[i] = lines[i].Replace('\n', ' ').Replace('\r', ' ');
            try
            {
                File.WriteAllLines(Told + ".new", lines);
                File.Move(Told + ".new", Told, true);
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return false; }   // (read just now: the next one)
        }
    }
}
#endif
