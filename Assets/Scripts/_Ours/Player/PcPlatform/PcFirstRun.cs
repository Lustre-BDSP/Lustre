#if !SWITCH
// PC platform layer: a player's first start, when there is no game data yet (PcData).
//
// Interactive: the game's start-up (SmartPoint's Sequencer.Awake) is held while this screen asks for the player's own
// extracted Brilliant Diamond v1.3.0 ExeFS + RomFS, generates the game's code and converts the data into the data folder
// (PcPrepare), and then lets the start-up run - or, when the generated game assembly was just installed (desktops), starts the
// player again with the same arguments, so that it runs the generated code; later starts go straight into the game. Drawn with IMGUI: nothing of the game exists yet to draw with.
// Headless, for launchers: --prepare --dump <folder> [--mod <zip|folder> ...] [--mod-for <game>] [--data <folder>] converts
// the game (unless already done) and imports the mods without a window, then quits: exit code 0 done, 1 failed, 2 bad
// arguments (nothing to do, not the right game data, not a mod), 3 stopped, 4 the game folder cannot be written (PcPaths),
// 5 all done but the automatic National Dex update (RememberedUpdate).
// With --progress (RecompLauncher, docs/RECOMPLAUNCHER.md) it also prints "progress <0-1> <text>" lines, "wrong-input <id> <reason>" when another
// copy has to be picked, and ends with 0 instead of 5. --dump-diamond / --dump-pearl name each edition's copy by itself: one whose edition is there
// already is not looked at again.
// --prepare --mod <zip|folder> alone imports a mod into data converted earlier.
// A player whose own folder cannot be written does not start at all: this screen says so (Refusal) and offers only Quit.
// National Dex update (a Lustre extension; PcNatDexJob, PcNatDexSources): at a later start, an installed National Dex layer older
// than NatDexImport.OutputVersion is imported again here from the remembered dump folders when they all still match (progress
// on this screen, Stop / Continue, then the player starts again as after the code install); a missing or changed folder is
// left to the start menu to ask for (PcNatDexJob.StartPlan). A start without the start menu (start_menu=0, "Start automatically",
// --game) shows that ask / notice here instead, once per output version (Continue / Open the start menu). Headless, --prepare
// does the same after its other work, prints the ask / notice line instead of asking, and --natdex-forget removes the remembered
// folders.
// A missing save with its backup there (a departure; PcSaveFiles.OnlyBackup): before either of those, a later start whose
// SaveData.bin is missing or holds no game while Backup.bin holds one asks Restore the backup / Start a new game here, so the new
// game's first save does not replace the backup unasked.
// Which game to play and the mods are chosen in the start menu (PcStartMenu), before the title screen's logos.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using UnityEngine;

namespace PcPlatform
{
    public sealed class PcFirstRun : MonoBehaviour
    {
        // ------------------------------------------------------------------ headless

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Headless()
        {
            if (Application.isEditor || !PcArgs.Has("--prepare") || PcArgs.Has("--help"))
                return;
#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
            PcMacLog.Begin();
#endif
            int code = 1;                                                       // (without an exit code the player would go on as if nobody waited for it)
            try { code = RunHeadless(); }
            catch (Exception e) { UnityEngine.Debug.LogException(e); PcArgs.ToTerminal("The preparation stopped: " + e.Message + "\n"); PcForPhone.ReportFailed("The preparation stopped: " + e.Message); }
            PcArgs.Exit(code);
        }

        static int RunHeadless()
        {
            void Say(string s) { PcArgs.ToTerminal(s + "\n"); UnityEngine.Debug.Log("[PcFirstRun] " + s); }
            string stop = Refusal(true);
            if (stop != null) { Say(stop); PcForPhone.ReportFailed(stop); return 4; }
            stop = PcTarget.Problem();
            if (stop != null) { Say(stop); PcForPhone.ReportFailed(stop); return 2; }
            var mods = PcArgs.All("--mod");
            string list = PcArgs.Get("--for-list");
            string ready = PcArgs.Get("--ready-file");
            // the converted Resources first: this runs in SubsystemRegistration like PcResources.Install, in no set order, and
            // without them NeedsInstall holds, so converted data with --mod and no --dump never reached ImportMods
            PcResources.Install();
            PcMods.PlugIn();                                                    // (the same: where a mod came from was not kept)
            if (!string.IsNullOrEmpty(list)) return PcPhoneRun.Run(list, Say);
            bool there = PcData.ReadyNow(), code = PcGameAssembly.NeedsInstall;
            // (a new download of this version, or the program's files put back: the code in the data file only has to be put in place, as at a start)
            if (there && code && !PcTarget.Other && PcResources.Installed && PcGenerate.Fits(PcGameAssembly.CodeDir) && PutCodeInPlace(out _)) code = false;
            bool current = there && !code && !PcTarget.Other;
            var copies = new List<(string path, string id)>();
            bool Has(string id) => id == "pearl" ? PcEdition.HasPearl : PcEdition.HasDiamondMovies;
            // (an edition that is there and lacks nothing but this version's code: what was kept does, and its copy may be gone by now)
            var kept = there && !current && !PcTarget.Other ? new PcPrepare(PcData.Root) : null;
            if (kept != null && !kept.CanRenew) kept = null;
            bool renew = false;
            foreach (string id in new[] { "diamond", "pearl" })
            {
                if (!(PcArgs.Get("--dump-" + id) is string own) || own.Length == 0 || current && Has(id)) continue;
                if (kept != null && Has(id) && (kept.Improves == null || !PcPrepare.Accepts(own, out _))) { renew = true; continue; }
                copies.Add((own, id));
            }
            if (renew) copies.Insert(0, (null, null));
            if (PcArgs.Get("--dump") is string dump && dump.Length > 0) copies.Add((dump, null));
            if (current && copies.Count == 0)
            {
                if (mods.Count == 0) Say("The game data in " + PcData.Root + " is already converted.");
                return Finish(ImportMods(mods, Say), "Already built");
            }
            if (there && copies.Count == 0 && new PcPrepare(PcData.Root).CanRenew) copies.Add((null, null));     // (only its code is of another version)
            // (converted already and a RomFS given: PcPrepare adds its edition - Shining Pearl's or Brilliant Diamond's movies)
            if (copies.Count == 0)
            {
                Say("--prepare needs --dump <folder>: your extracted " + PcGenerate.Editions + " v1.3.0 ExeFS + RomFS (the folder holding exefs/ and romfs/)" +
                    (mods.Count > 0 ? " - mods are added to the converted game." : "."));
                return 2;
            }
            if (PcData.OldLayout != null) Say(PcData.OldLayout);
            if (!current) Forget(ready);
            for (int i = 0; i < copies.Count; i++)
            {
                if (i > 0 && copies[i].id != null && Has(copies[i].id)) continue;     // (both were there: the first copy brought the shared part up to date)
                int problem = Prepare(copies[i].path, copies[i].id, i, copies.Count, Say);
                if (problem != 0) return problem;
            }
            return Finish(ImportMods(mods, Say), "Ready");

            // the end of the run, as a launcher reads it. (5: the game is ready; its next start tries the National Dex again)
            int Finish(int code, string how)
            {
                if (code != 0 && code != 5) return code;
                if (!string.IsNullOrEmpty(ready)) File.WriteAllText(ready, "The game is prepared. (Lustre writes this file for the launcher that asked for it.)\n");
                Report(1, how);
                return PcArgs.Has("--progress") ? 0 : code;
            }
        }

        static void Forget(string ready) { if (!string.IsNullOrEmpty(ready)) File.Delete(ready); }

        // a line for the launcher that started this run (--progress)
        static void Report(double share, string text)
        {
            if (PcArgs.Has("--progress"))
                PcArgs.ToTerminal("progress " + share.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + " " + text.Replace('\n', ' ') + "\n");
        }

        // one copy of the game (its input's name in the launcher: "diamond", "pearl" or none): 0, or the exit code
        internal static int Prepare(string dump, string id, int number, int count, Action<string> Say)
        {
            Say(dump == null ? "Bringing " + PcData.Root + " up to date" : "Preparing " + dump + " as " + PcData.Root);
            // for another device: what its big file holds is written down before this run changes the one here (PackUpdate)
            string Had() => Path.Combine(PcData.Folder, ".locks", Path.GetFileNameWithoutExtension(PcData.Root) + ".entries");
            if (PcTarget.Other)
                foreach (string name in new[] { PcData.BrilliantDiamond, PcData.ShiningPearl })
                    PcConvert.PackUpdate.Remember(PcConvert.DataPlaces.DataFile(name), Path.Combine(PcData.Folder, ".locks", name + ".entries"));
            var p = new PcPrepare(PcData.Root) { WantPearl = id == null ? null : id == "pearl" };
            p.Start(dump);
            string last = null, told = null;
            var sinceTold = System.Diagnostics.Stopwatch.StartNew();
            int lastPct = -1;
            while (!p.Finished)
            {
                for (int i = 0; i < 500 && !p.Finished; i++) { PcMainThread.Pump(); Thread.Sleep(1); }   // (the clip upgrade's Unity work)
                PcForPhone.Report(p);
                if (PcForPhone.Asked) p.Cancel();
                int pct = Math.Max(0, p.Percent);
                string phase = p.Now.ToString();
                if (phase != last || pct / 5 != lastPct / 5)
                {
                    Say($"{phase} {pct}%");
                    last = phase; lastPct = pct;
                }
                string line = (int)(p.Share * 100) + p.Status;
                if (line != told || sinceTold.Elapsed.TotalSeconds > 20)
                {
                    Report((number + p.Share * 0.99) / count, p.Status);
                    told = line; sinceTold.Restart();
                }
            }
            p.Wait();
            if (p.Now == PcPrepare.Phase.Done)
            {
                if (p.Notice != null) Say(p.Notice);
                Say("Done: " + PcData.Root + (p.RestartNeeded ? " (the game's generated code runs from the next start)" : ""));
                PcData.Invalidate();
                if (PcTarget.Other && PcData.Ready)
                {
                    string small = PcConvert.PackUpdate.Place(PcData.Root), big = Path.GetFileName(PcData.Root);
                    PcConvert.PackFiles.Close(PcData.Root);
                    bool enough = PcConvert.PackUpdate.Make(PcData.Root, Had());
                    PcForPhone.ReportMade(enough, PcData.Root, small);
                    Say("Made: " + small);
                    Say(enough ? "A device that has " + big + " from here already needs only " + Path.GetFileName(small) + "." : "Copy both files to the device: " + big + " and " + Path.GetFileName(small) + ".");
                }
                return 0;
            }
            lock (p.Errors)
            {
                foreach (var e in p.Errors) Say("  " + e);
                if (p.Now != PcPrepare.Phase.Cancelled && p.Errors.Count > 0) PcForPhone.ReportFailed(p.Errors[0]);
            }
            if (p.WrongCopy && id != null && PcArgs.Has("--progress"))
                lock (p.Errors) PcArgs.ToTerminal("wrong-input " + id + " " + p.Errors[p.Errors.Count - 1].Replace('\n', ' ') + "\n");
            if (p.Now == PcPrepare.Phase.Cancelled) return 3;
            return p.FailedIn == PcPrepare.Phase.Checking ? 2 : 1;      // not the right game data = a bad argument
        }

        static int ImportMods(IList<string> mods, Action<string> say)
        {
            int status = ImportLayers(mods, PcArgs.Get("--mod-for"), say);
            if (status != 0) return status;
            // Older launchers use --mega-* for these same source selections.
            // Reject conflicting paths before doing any expensive conversion.
            string Source(string name, string alias)
            {
                string a = PcArgs.Get("--natdex-" + name), b = PcArgs.Get("--mega-" + alias);
                if (a != null && b != null && Path.GetFullPath(a) != Path.GetFullPath(b))
                    throw new ArgumentException("Choose one source for " + name);
                return a ?? b;
            }
            string lumi, legends, kanto, usum;
            try
            {
                lumi = Source("lumi","lumi");
                legends = Source("za","za");
                kanto = Source("letsgo","letsgo");
                usum = Source("usum","ultrasun");
            }
            catch (ArgumentException e) { say(e.Message); return 2; }
            string sv=PcArgs.Get("--natdex-sv"), swsh=PcArgs.Get("--natdex-swsh"), la=PcArgs.Get("--natdex-la");
            string sm=PcArgs.Get("--natdex-sm"), xy=PcArgs.Get("--natdex-xy"), oras=PcArgs.Get("--natdex-oras");
            bool empty = new[]{sv,legends,swsh,la,kanto,sm,usum,xy,oras}.All(string.IsNullOrEmpty);
            bool kept = PcArgs.Has("--natdex-forget") && !PcNatDexJob.Forget();
            if (kept) say("The saved National Dex dump folders could not be removed: settings.ini cannot be written.");
            // (the caller is not told that they are gone; and folders that were to be forgotten start no update)
            if (lumi == null && empty) return kept ? 6 : RememberedUpdate(say);
            if (empty)
            {
                say("Select at least one source game for National Dex and Mega.");
                return 2;
            }
            // (asked before the long conversion: the layer can only be installed for it)
            PcMods.Rescan();
            if (!PcMods.Installed.Exists(m => m.Code != null && m.Id == "luminescent"))
            {
                say("Install Luminescent before importing this layer.");
                return 2;
            }
            if (string.IsNullOrEmpty(lumi)) lumi = PcNatDexJob.Luminescent();
            if (lumi == null)
            {
                say("The installed Luminescent lacks the original files the National Dex needs. Import Luminescent once more, or name its folder with --natdex-lumi.");
                return 2;
            }
            string work = null;
            bool done = false;
            try
            {
                using var registry = PcConvert.GpuProgramIds.Hold();
                var decoder = new PcConvert.Kraken();
                if (new[]{sv,legends,la}.Any(d => !string.IsNullOrEmpty(d))) decoder.Require();   // (stops, naming the file)
                if (!PcNatDexSources.TrySpecies(PcArgs.Get("--natdex-species"), out var selected))
                {
                    say("Expected national numbers from 1 through 1025.");
                    return 2;
                }
                // (one that was ended before it was done goes on: PcNatDexKept)
                var games = new[]{lumi,sv,swsh,la,legends,kanto,usum,sm,xy,oras};
                string from = PcNatDexKept.Of(games, selected), output;
                work = PcNatDexKept.Take(from);
                Directory.CreateDirectory(work);
                output = Path.Combine(work,PcNatDexKept.Output);
                // (what a few species need is not known beforehand)
                string space = selected == null ? PcConvert.DataDisk.Problem(work, PcConvert.DataDisk.NationalDex(games) - (File.Exists(output) ? new FileInfo(output).Length : 0), "The National Dex") : null;
                if (space != null) { say(space); return 1; }
                PcNatDexKept.Note(work, games, from);
                bool whole = PcNatDexKept.Whole(output) != null;       // (it was ended while it was installed)
                if (!whole && PcConvert.NatDexImport.Build(lumi,sv,legends,output,decoder,say,selected,swsh,la,kanto,PcArgs.Get("--dump"),sm,usum,xy,oras,
                    homeBlueprints:PcArgs.Get("--natdex-home-blueprints"),vanilla:PcData.Root,from:from)==0)
                {
                    done = true;
                    say("No usable National Dex models. No layer installed.");
                    return 2;
                }
                if (!whole)
                {
                    PcConvert.NatDexImport.ValidateReplacement(PcNatDexJob.LayerDir(), output);
                    PcConvert.ImportSteps.Settle(PcConvert.PackFiles.Mount(output), "");
                }
                int installed = ImportLayers(new[]{output},"luminescent",say,requireBase:true,ours:true);
                // (the slots in PcNatDexSources order: the folders of a finished import are remembered, unless that is off)
                if (installed == 0) { done = true; PcNatDexJob.Remember(games); }
                return installed == 0 && kept ? 6 : installed;
            }
            catch (Exception e)
            {
                say("National Dex import failed. " + PcConvert.SourceFiles.Sentence(e));
                return 1;
            }
            finally
            {
                if (work != null && done) PcNatDexKept.Throw(work);
                else if (work != null && PcNatDexKept.Keep(work)) say("What is finished of the National Dex is kept: the same import goes on from there.");
            }
        }

        /// <summary>--prepare without National Dex sources: a stale National Dex layer is imported again from the remembered dump
        /// folders (PcNatDexJob.Plan), or the ask / notice line is printed. 0 also when nothing was to be done; 5 the update failed: the
        /// game and the older import are as they were, and the next start tries again; 3 stopped.</summary>
        static int RememberedUpdate(Action<string> say)
        {
            var plan = PcNatDexJob.Plan(automatic: true, log: false);
            if (plan.What != PcNatDexSources.Action.Nothing)
                say("National Dex layer output version " + plan.Installed + ", this player writes " + PcConvert.NatDexImport.OutputVersion);
            foreach (var line in plan.Log) say("  " + line);
            if (plan.What == PcNatDexSources.Action.Nothing) return 0;
            if (plan.What != PcNatDexSources.Action.Rebuild) { say(plan.Message); return 0; }
            var importer = PcNatDexJob.NewImporter(out string problem);
            if (importer == null) { say("National Dex update: " + problem); return Later(); }
            if (!PcNatDexSources.TrySpecies(PcArgs.Get("--natdex-species"), out var selected))
            {
                say("Expected national numbers from 1 through 1025.");
                return 2;
            }
            say(plan.Message);
            var job = new PcNatDexJob(plan.Paths, importer, selected, automatic: true, adding: plan.Adds);
            var t = new Thread(job.Run) { IsBackground = true, Name = "National Dex update" };
            t.Start();
            string last = null;
            while (!job.Finished)
            {
                for (int i = 0; i < 300 && !job.Finished; i++) { PcMainThread.Pump(); Thread.Sleep(1); }
                string now = job.Installing ? "Installing: " + importer.Now : job.Progress;
                if (now != last) { last = now; say(now); }
            }
            t.Join();
            if (job.Installed)
            {
                if (job.Problem != null) { say(job.Problem); return 5; }
                say("National Dex updated to output version " + PcConvert.NatDexImport.OutputVersion + ".");
                return 0;
            }
            lock (importer.Errors) foreach (var e in importer.Errors) say("  " + e);
            say("National Dex update failed: " + (job.Problem ?? importer.Status));
            if (importer.Now == PcConvert.ModImport.Phase.Cancelled || job.Problem == "Import cancelled.") return 3;
            return Later();

            int Later()
            {
                say("Everything else is done and the game can be played; the National Dex import stays as it was (exit code 5).");
                return 5;
            }
        }

        static int ImportLayers(IList<string> mods, string forBase, Action<string> say, bool requireBase = false, bool ours = false)
        {
            foreach (var mod in mods)
            {
                PcMods.Rescan();
                var imp = PcPrepare.ModImporter(forBase, out string problem);
                if (imp == null) { say(problem); return 1; }
                if (requireBase && imp.ForBase != forBase)
                {
                    say("Install Luminescent before importing this layer.");
                    return 2;
                }
                if (!string.IsNullOrEmpty(forBase) && imp.ForBase != forBase.Trim().ToLowerInvariant())
                    say("--mod-for " + forBase + ": no such game mod is installed - the mod is for Brilliant Diamond");
                say("Importing " + mod);
                var t = new Thread(() => imp.Run(mod, ours)) { IsBackground = true, Name = "Lustre mod import" };
                t.Start();
                string last = null;
                while (!imp.Finished)
                {
                    for (int i = 0; i < 300 && !imp.Finished; i++) { PcMainThread.Pump(); Thread.Sleep(1); }
                    if (imp.Now.ToString() != last) { last = imp.Now.ToString(); say(last + (imp.Title != null ? " " + imp.Title : "")); }
                }
                t.Join();
                lock (imp.Errors)
                {
                    foreach (var w in imp.Warnings) say("  warning: " + w);
                    foreach (var e in imp.Errors) say("  " + e);
                }
                if (imp.Now == PcConvert.ModImport.Phase.Cancelled) return 3;
                if (imp.Now != PcConvert.ModImport.Phase.Done) return imp.FailedIn == PcConvert.ModImport.Phase.Checking ? 2 : 1;
                say("Imported " + imp.Title + (string.IsNullOrEmpty(imp.Version) ? "" : " " + imp.Version) + " (" + imp.Id + "): " +
                    (imp.Code != null ? "a game - chosen at start, or --game " + imp.Id
                     : imp.Base == PcConvert.ModImport.CharacterPacks ? "a character pack - its characters on the start menu's Characters page"
                     : "used with " + imp.Base));
            }
            return 0;
        }

        /// <summary>Why this player cannot run from where it is (PcPaths.Problem, or no writable place for the converted
        /// data it has to make); null when it can. Everything Lustre keeps is beside the game: there is no other place to fall
        /// back to.</summary>
        static string Refusal(bool writes)
        {
            if (Application.isEditor || Application.isMobilePlatform) return null;
            if (PcPaths.Problem != null) return PcPaths.Problem;
            bool ready = PcData.Ready;                                       // (looks for the data: from here on it is known whether it can be used)
            if (PcPaths.Changing != null) return PcPaths.Changing;
            if (PcData.NewerGame is string newer) return newer;
            if ((writes || !ready && PcData.NeedsFirstRun) && !PcPaths.Writable(PcData.Folder))
                return "Lustre cannot write the prepared game to " + PcData.Folder + ". Move the Lustre folder somewhere you can " +
                       "write to" + (PcArgs.Has("--data") ? ", or give --data a folder you can write to." : ".");
            if (PcData.NeedsFirstRun) return PcConvert.DataDisk.Problem(PcData.Folder, 0);
            // (RecompLauncher has a tile for each game; without this the one that is there would start under the other's name)
            if (!writes && ready && PcPaths.FromLauncher && !PcArgs.Has("--start-menu") && PcMods.NotThere(PcMods.Asked.id) is string game)
                return "Pokemon " + game + " has not been set up yet. Choose your copy of it in RecompLauncher's Easy Setup; the game you have set up stays as it is.";
            return null;
        }

        // ------------------------------------------------------------------ interactive

        /// <summary>Called by the game's start-up: true when there is no game data, and the start-up waits for this screen.</summary>
        public static bool Hold(Action resume)
        {
            if (Application.isEditor)
                return false;
            // Two ask when the player holds a game assembly that has to be made again (a new version over an old one): PcGameAssembly and the
            // game's own start-up. One screen: a second one would start a second preparation beside the first.
            if (shown != null)
            {
                shown.resume ??= resume;
                return true;
            }
            string stop = Refusal(false);
            if (stop != null)
            {
                UnityEngine.Debug.LogError("[PcFirstRun] " + stop);
                var stopped = new GameObject("Lustre cannot start here");
                DontDestroyOnLoad(stopped);
                stopped.AddComponent<PcFirstRun>().refusal = stop;          // (the start-up is never resumed)
                return true;
            }
            if (!PcData.NeedsFirstRun && !PcGameAssembly.NeedsInstall)
            {
                if (HoldForFiles(resume)) return true;
                if (PcMods.Games.Count > 0)
                    PcMods.Choose(PcMods.Game, false);      // (logs the game this run loads; the start menu may start another)
                return HoldForMods(resume);
            }
            // the data is there with the game's code, made by this version's edit layer (a data file from another computer, a new download of
            // the same version): it only has to be put in place. (Is it there already and the start still not complete, a restart would not help)
            if (!PcData.NeedsFirstRun && PcGenerate.Fits(PcGameAssembly.CodeDir) && !PcGenerate.Installed(PcGameAssembly.CodeDir, PcGameAssembly.ManagedDir(), out _) &&
                PutCodeInPlace(out string installProblem))
            {
                Restart();
                return true;
            }
            var go = new GameObject("Lustre first start");
            DontDestroyOnLoad(go);
            go.AddComponent<PcFirstRun>().resume = resume;
            UnityEngine.Debug.Log("[PcFirstRun] preparing game data and code in " + PcData.Root + ": first start, or a new version's");
            return true;
        }

        // ---- a question or a word before the game starts

        sealed class Question
        {
            public string Title, Text, Small;
            public bool Translated;                                // (no English words around it)
            public (string label, Action act)[] Answers;          // at most three: A, Y and B press them
            public bool LastIsBack;                                // (the last one goes back: on B, not on Y)
        }

        Question question;

        static bool Say(Action resume, Question q)
        {
            var go = new GameObject("Lustre question");
            DontDestroyOnLoad(go);
            var screen = go.AddComponent<PcFirstRun>();
            screen.resume = resume;
            screen.question = q;
            UnityEngine.Debug.Log("[PcFirstRun] " + q.Title + ": " + q.Text.Replace('\n', ' '));
            return true;
        }

        /// <summary>The running game cannot go on: a file of the prepared game is missing or damaged (PcBrokenGame).</summary>
        internal static void GameIsBroken(string name)
        {
            int language = PcCopyWords.Index(Application.systemLanguage.ToString());
            string W(string english) => PcCopyWords.In(language, english);
            var answers = new List<(string, Action)>
            {
                (W(PcCopyWords.MakeAgain), () =>
                {
                    bool noted = true;
                    try { PcBrokenGame.Write(); }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { noted = false; UnityEngine.Debug.LogException(e); }
                    Restart(noted);
                }),
            };
            if (Application.platform != RuntimePlatform.IPhonePlayer) answers.Add((W(PcCopyWords.Quit), Application.Quit));      // (an iPhone app does not end itself)
            Say(null, new Question { Title = W(PcCopyWords.Damaged), Text = W(PcCopyWords.Cannot) + "\n" + name, Small = W(PcCopyWords.Again), Translated = true, Answers = answers.ToArray() });
        }

        static readonly int[] AnswerBits = { ConfirmBit, MenuBit, BackBit };
        static readonly string[] AnswerKeys = { "A", "Y", "B" };

        // (the second of two is on Y, but one that goes back is on B, as on every page)
        int KeyOf(int answer) => question.LastIsBack && answer == question.Answers.Length - 1 ? 2 : answer;

        void Answered(int answer)
        {
            var act = question.Answers[answer].act;
            UnityEngine.Debug.Log("[PcFirstRun] " + question.Title + ": " + question.Answers[answer].label);
            question = null;
            act();
        }

        void AskQuestion()
        {
            GUILayout.Label(question.Title, title);
            BeginTexts();
            GUILayout.Label(question.Text, text);
            GUILayout.Space(12);
            if (question.Small != null) GUILayout.Label(question.Small, small);
            EndTexts();
            string keys = "";
            for (int i = 0; i < question.Answers.Length; i++) keys += (i > 0 ? ", " : "") + AnswerKeys[KeyOf(i)] + ": " + question.Answers[i].label;
            GUILayout.Label(question.Translated ? keys : "On a pad or the keyboard  " + keys + ".", small);
            GUILayout.Space(10);
            int pressed = -1;
            for (int i = 0; i < question.Answers.Length; i++)
            {
                if (ScreenButton(question.Answers[i].label, 760, AnswerBits[KeyOf(i)])) pressed = i;
                GUILayout.Space(6);
            }
            if (pressed >= 0) Answered(pressed);
        }

        // on to the next check, or into the game
        static void GoOn(PcFirstRun screen, Func<Action, bool> next)
        {
            var r = screen.resume;
            screen.resume = null;
            Destroy(screen.gameObject);
            if (next(r)) return;
            Resumed = true;
            r?.Invoke();
        }

        /// <summary>A phone: files from a computer that were put into the app's folder since the last start (mods, music, a new game file) go to their
        /// place before anything looks for mods.</summary>
        static bool HoldForFiles(Action resume)
        {
            if (!Phone) return false;
            PcPhoneTaking.Clean();
            if (PcPreparedFile.InFolder(PcPreparedFile.PhoneFolder, PcPreparedFile.WasRefused) == null) return false;
            var go = new GameObject("Lustre files from a computer");
            DontDestroyOnLoad(go);
            var screen = go.AddComponent<PcFirstRun>();
            screen.resume = resume;
            screen.taking = true;
            UnityEngine.Debug.Log("[PcFirstRun] there are new files in " + PcPreparedFile.PhoneFolder);
            return true;
        }

        void FilesTaken()
        {
            PcMods.Rescan();
            if (PcMods.Games.Count > 0) PcMods.Choose(PcMods.Wanted, false);
            GoOn(this, HoldForMods);
        }

        /// <summary>Mods that are installed and cannot be used (PcMods.Unused): without a word their game would be missing from the menu, and its
        /// save would look lost. Told at every start while a save hangs on one, of any other once.</summary>
        static bool HoldForMods(Action resume)
        {
            const string Told = "mods_unused";
            _ = PcMods.Installed;
            var all = PcMods.Unused;
            string names = string.Join(", ", all.Select(m => m.Name));
            if (all.Count == 0 || PcArgs.Has("--relaunched") || !all.Exists(m => m.Saves) && PcSettingsIni.Get(Told) == names) return HoldForFolder(resume);
            PcSettingsIni.Set("# mods that could not be used at the last start", Told + "=" + names);
            string text = string.Join("\n", all.Take(5).Select(m => m.Name + ": " + m.Why)) + (all.Count > 5 ? "\nand " + (all.Count - 5) + " more (logs/Lustre.log)." : "");
            return Say(resume, new Question
            {
                Title = all.Count == 1 ? "A mod cannot be used" : "Some mods cannot be used",
                Text = text,
                Small = "Nothing was changed, and your saves are in " + PcPaths.Saves + ". You can play without them meanwhile" +
                        (all.Exists(m => m.Name == PcConvert.DataPlaces.National) ? ", but better not Luminescent Platinum while its National Dex is missing." : "."),
                Answers = new (string, Action)[] { ("Go on without " + (all.Count == 1 ? "it" : "them"), () => GoOn(shown, HoldForFolder)), ("Quit", Application.Quit) },
            });
        }

        /// <summary>More than one save folder can be this game's (PcFolder): the player says which. Nothing is moved or deleted, and the game
        /// starts again with the answer.</summary>
        static bool HoldForFolder(Action resume)
        {
            _ = PcMods.SaveRoot;
            string id = PcMods.Game, name = PcMods.SaveTitle(id);
            var folders = PcFolder.Unclear(id);
            if (folders == null) return HoldForSave(resume);
            void Choose(string folder)
            {
                try { PcFolder.Belongs(PcPaths.Saves, id, name, folder); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { UnityEngine.Debug.LogError("[PcFirstRun] " + e.Message); }
                Restart();
            }
            var two = folders.Take(2).ToList();
            var answers = two.Select(f => (f + "  (saved " + PcFolder.SavedAt(PcPaths.Saves, f).ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture) + ")",
                                           (Action)(() => Choose(f)))).ToList();
            if (!folders.Contains(PcFolder.OwnName(PcPaths.Saves, id, name))) answers.Add((two.Count == 1 ? "It is another game's" : "None of these", () => Choose(null)));
            return Say(resume, new Question
            {
                Title = "Which save is " + name + "'s?",
                Text = two.Count == 1 ? "There is a save in a folder that belongs to no game Lustre knows. Is it " + name + "'s?" : "Lustre found more than one save folder that can be " + name + "'s.",
                Small = (two.Count == 1 ? "It stays where it is, in " : "All of them stay where they are, in ") + PcPaths.Saves + (folders.Count > 2 ? ". The others: " + string.Join(", ", folders.Skip(2)) : "") + ". Lustre starts again with your answer.",
                Answers = answers.ToArray(),
            });
        }

        /// <summary>The game side: why the loaded game's save cannot be used by this version (a newer Lustre wrote it), or null.</summary>
        public static Func<string> NewerSave;
        /// <summary>The game side: the loaded game's save is another game's, which this game would write over, or null.</summary>
        public static Func<string> OtherGamesSave;

        /// <summary>The loaded game's SaveData.bin is missing or holds no game while its Backup.bin holds one (OnlyBackup): this
        /// screen asks before the game would start a new game over it (a departure: the game starts a new game, and its first save
        /// replaces the backup; its own backup command is a hidden title-screen button combination). Then the National Dex check.</summary>
        static bool HoldForSave(Action resume)
        {
            string backup = null;
            try { backup = OnlyBackup?.Invoke(); }
            catch (Exception e) { UnityEngine.Debug.LogException(e); }
            string newer = NewerSave?.Invoke();                    // (after OnlyBackup, which ends a write that was cut off)
            if (newer != null) return Say(null, new Question { Title = "Please update Lustre", Text = newer, Answers = new (string, Action)[] { ("Quit", Application.Quit) } });
            string other = OtherGamesSave?.Invoke();
            if (other != null) return Say(null, new Question { Title = "This save is another game's", Text = other, Answers = new (string, Action)[] { ("Quit", Application.Quit) } });
            if (backup == null) return HoldForNatDex(resume);
            var go = new GameObject("Lustre save backup");
            DontDestroyOnLoad(go);
            var screen = go.AddComponent<PcFirstRun>();
            screen.resume = resume;
            screen.backupInfo = backup;
            UnityEngine.Debug.Log("[PcFirstRun] the save is missing or holds no game; its backup is there: " + backup);
            return true;
        }

        /// <summary>A National Dex layer older than this player's import output, and every remembered dump folder still matches:
        /// this screen imports it again before the game starts (a Lustre extension; PcNatDexJob.Plan). Otherwise the plan's
        /// message waits for the start menu.</summary>
        static bool HoldForNatDex(Action resume)
        {
            PcNatDexSources.Plan plan;
            try { plan = PcNatDexJob.Plan(automatic: !Application.isMobilePlatform); }
            catch (Exception e) { UnityEngine.Debug.LogException(e); return false; }
            if (plan.What != PcNatDexSources.Action.Rebuild) return HoldForNotice(plan, resume);
            var importer = PcNatDexJob.NewImporter(out string problem);
            if (importer == null)
            {
                UnityEngine.Debug.Log("[PcFirstRun] National Dex update not started: " + problem);
                return false;
            }
            var go = new GameObject("Lustre National Dex update");
            DontDestroyOnLoad(go);
            var screen = go.AddComponent<PcFirstRun>();
            screen.resume = resume;
            screen.dexJob = new PcNatDexJob(plan.Paths, importer, automatic: true, adding: plan.Adds);
            screen.dexMessage = plan.Message;
            screen.dexThread = new Thread(screen.dexJob.Run) { IsBackground = true, Name = "National Dex update" };
            screen.dexThread.Start();
            UnityEngine.Debug.Log("[PcFirstRun] " + plan.Message);
            return true;
        }

        /// <summary>A start that shows no start menu and a layer the start menu would ask about: its message here, once per output
        /// version (PcNatDexSources.NoticeBeforeGame), with Continue and Open the start menu.</summary>
        static bool HoldForNotice(PcNatDexSources.Plan plan, Action resume)
        {
            bool menu;
            try { menu = StartMenuShows?.Invoke() ?? false; }
            catch (Exception e) { UnityEngine.Debug.LogException(e); return false; }
            if (!PcNatDexSources.NoticeBeforeGame(plan, PcConvert.NatDexImport.OutputVersion, menu, PcArgs.Has("--relaunched"),
                    PcSettingsIni.Get(PcNatDexSources.NoticeKey)))
                return false;
            if (Array.IndexOf(PcArgs.AllArgs, "-pcinput") >= 0)                    // (a test script goes on by itself and would wait here for good)
            {
                UnityEngine.Debug.Log("[PcFirstRun] a test script runs, the notice is not shown: " + plan.Message);
                return false;
            }
            var go = new GameObject("Lustre National Dex notice");
            DontDestroyOnLoad(go);
            var screen = go.AddComponent<PcFirstRun>();
            screen.resume = resume;
            screen.dexNotice = plan;
            UnityEngine.Debug.Log("[PcFirstRun] no start menu this start: " + plan.Message);
            return true;
        }

        PcNatDexJob dexJob;
        Thread dexThread;
        string dexMessage;
        bool dexStopped;
        int dexButtons;
        PcNatDexSources.Plan dexNotice;
        string backupInfo, backupProblem;
        bool pointerDown;

        // Bits of ScreenButtons and of the screen's own buttons
        const int ConfirmBit = 1, BackBit = 2, MenuBit = 4, FileBit = 8;       // (FileBit: on the screen only)

        /// <summary>The game side's buttons for the National Dex screens, read once a frame (PcHid: keyboard, pads, the touch
        /// controls' buttons and a test script's steps - not the mouse): bit 0 A (Continue), bit 1 B (Stop), bit 2 Y (Open the start
        /// menu). These screens are drawn before the game runs, so without it only the mouse could press their buttons.</summary>
        public static Func<int> ScreenButtons;

        /// <summary>The game side's pointer while it is pressed (PcMouseUi: the mouse, a touch, a test script's mouse), in Unity
        /// screen pixels from the bottom left; null when it is up. With it the screens' buttons are pressed here - once for mouse,
        /// touch and test scripts alike - and not by IMGUI.</summary>
        public static Func<Vector2?> ScreenPointer;

        /// <summary>The game side's answer to "will the start menu show this start" (PcStartMenu: not with start_menu=0 or --game).
        /// Null without a start menu.</summary>
        public static Func<bool> StartMenuShows;

        /// <summary>The game side (PcSaveFiles): the loaded game's save is missing or holds no game while its backup holds one - a
        /// line about the backup (its date), else null.</summary>
        public static Func<string> OnlyBackup;
        /// <summary>The game side: makes the backup the save (its side files too). Null, or what went wrong.</summary>
        public static Func<string> RestoreBackup;
        /// <summary>The game side: copies the backup (and its side files) to "earlier saves" before a new game can replace it.</summary>
        public static Func<string> KeepBackup;

        /// <summary>Set when the National Dex notice's "Open the start menu" was chosen: the start menu shows this run only and opens
        /// on the National Dex page (Ask) or Luminescent's page (Notice). Nothing otherwise.</summary>
        public static PcNatDexSources.Action StartMenuPage { get; private set; }

        // the screen's buttons as drawn last (IMGUI pixels from the top left), by their bit
        readonly Dictionary<int, Rect> hitRects = new Dictionary<int, Rect>();
        Vector2 areaOrigin;
        float guiScale = 1f;

        /// <summary>This frame's newly pressed buttons: ScreenButtons' edges, plus a press of the pointer on a drawn button (a hook
        /// that throws is dropped).</summary>
        int PressedButtons()
        {
            int now = 0;
            Vector2? p = null;
            try { now = ScreenButtons?.Invoke() ?? 0; p = ScreenPointer?.Invoke(); }
            catch (Exception e) { UnityEngine.Debug.LogException(e); ScreenButtons = null; ScreenPointer = null; }
            int pressed = now & ~dexButtons;
            dexButtons = now;
            if (Phone && question == null && dexJob == null && Input.GetKeyDown(KeyCode.Escape)) pressed |= BackBit;     // (Android's Back)
            if (p.HasValue && !pointerDown)
            {
                var at = new Vector2(p.Value.x, Screen.height - p.Value.y);
                foreach (var kv in hitRects)
                    if (kv.Value.Contains(at)) pressed |= kv.Key;
            }
            pointerDown = p.HasValue;
            return pressed;
        }

        /// <summary>A button of the National Dex screens: drawn by IMGUI, pressed through PressedButtons when the game side's
        /// pointer is there (true from IMGUI only without it).</summary>
        bool ScreenButton(string label, float width, int bit)
        {
            bool clicked = GUILayout.Button(label, button, GUILayout.Width(width));
            if (Event.current.type == EventType.Repaint)
            {
                var r = GUILayoutUtility.GetLastRect();
                hitRects[bit] = new Rect((areaOrigin.x + r.x) * guiScale, (areaOrigin.y + r.y) * guiScale, r.width * guiScale, r.height * guiScale);
            }
            return clicked && ScreenPointer == null;
        }

        /// <summary>The notice's choice: remembered for this output version; the game's start-up goes on (with the start menu when
        /// asked for).</summary>
        void BackupChosen(bool restore)
        {
            string problem = null, kept = null;
            try
            {
                if (restore) problem = RestoreBackup != null ? RestoreBackup() : "The backup cannot be restored here.";
                else
                {
                    kept = KeepBackup?.Invoke();
                    if (string.IsNullOrEmpty(kept)) problem = "Could not keep a copy of Backup.bin.";
                }
            }
            catch (Exception e) { problem = e.Message; UnityEngine.Debug.LogException(e); }
            if (problem != null)
            {
                backupProblem = problem;                // (stays: the player can try again or start a new game)
                UnityEngine.Debug.LogWarning("[PcFirstRun] save recovery failed: " + problem);
                return;
            }
            UnityEngine.Debug.Log("[PcFirstRun] save backup: " + (restore ? "restored" : "new game, the backup kept in " + kept));
            backupInfo = null;
            var r = resume;
            resume = null;
            Destroy(gameObject);
            if (!HoldForNatDex(r))
            {
                Resumed = true;
                r?.Invoke();
            }
        }

        void NoticeChosen(bool openMenu)
        {
            PcSettingsIni.Set(null, PcNatDexSources.NoticeKey + "=" +
                PcConvert.NatDexImport.OutputVersion.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (openMenu) StartMenuPage = dexNotice.What;
            UnityEngine.Debug.Log("[PcFirstRun] National Dex notice: " + (openMenu ? "open the start menu (" + dexNotice.What + ")" : "continue"));
            dexNotice = null;
            var r = resume;
            resume = null;
            Destroy(gameObject);
            Resumed = true;
            r?.Invoke();
        }

        void StopUpdate() { dexStopped = true; dexJob.Cancel(); UnityEngine.Debug.Log("[PcFirstRun] National Dex update stopped"); }

        /// <summary>True once the game's start-up runs after this screen (not at the boot scene's load, as usual).</summary>
        public static bool Resumed { get; private set; }

        Action resume;
        static PcFirstRun shown;

        void Awake() { shown = this; }

        PcPrepare prepare;
        string dumpPath = "", problem, refusal;
        bool browsing;
        string browseDir;
        Vector2 browseScroll;
        Texture2D bg, panel, barBack, barFill;
        GUIStyle title, text, rich, small, warn, keep, field, button;
        internal const string LastDump = "last_dump";          // settings.ini

        void Start()
        {
            bg = Solid(new Color(0.06f, 0.08f, 0.12f));
            panel = Solid(new Color(0.11f, 0.14f, 0.2f));
            barBack = Solid(new Color(0.2f, 0.24f, 0.32f));
            barFill = Solid(new Color(0.35f, 0.62f, 0.95f));
            if (refusal != null || question != null || taking || dexJob != null || dexNotice != null || backupInfo != null) return;
            dumpPath = PcSettingsIni.Get(LastDump) ?? "";
            damaged = PcData.DamagedGame;
            PcPreparedFile.Brought = Phone || Mac || PreparedOnly == "1";
            anew = File.Exists(PcData.Root) && PcConvert.DataPlaces.Fact(PcData.Root, PcConvert.DataPlaces.Ready) != null;
            unfinished = damaged == null && !anew && new[] { PcData.GameFile(false), PcData.GameFile(true) }.Any(f => File.Exists(f) && PcConvert.DataPlaces.Fact(f, PcPrepare.Mending) != null);
            wouldKeep = !Phone && anew && damaged == null && PcPrepare.WouldKeep(PcData.Root);
            // tests: LUSTRE_FIRSTRUN_DUMP=<folder> fills the field and presses "Convert and play" (the first start end to end, headless)
            string auto = PcEnvironment.Get("FIRSTRUN_DUMP");
            if (string.IsNullOrEmpty(auto)) auto = PcArgs.Get("--firstrun-dump");
            problem = PcData.OldLayout;
            if (PcData.Away != null) problem = "Your prepared game is in " + PcData.Away + ", which is not there now. Connect its disk and start Lustre again.";
            if (anew && damaged == null && problem == null && (CanPrepare || PcPhoneWays.CanConvert && PcPhoneWays.TooLittleMemory() == null) && string.IsNullOrEmpty(auto)) Renew();
            // (only then: a Mac's prepared game that holds what the update needs wants no file from another computer)
            if (PcPreparedFile.Brought && damaged == null && !renewing && renewal == null && !PcPreparedFile.Complete) wanted = PcPreparedFile.Wanted();
            if (wanted != null) UnityEngine.Debug.Log("[PcFirstRun] " + wanted);
            string file = PcEnvironment.Get("FIRSTRUN_FILE");                 // (the same for a prepared file: chosen and moved into Lustre)
            if (!Phone && !string.IsNullOrEmpty(file) && (problem = PcPreparedFile.Check(file, out _)) == null) moving = PcPreparedFile.Move(file);
            if (problem != null) UnityEngine.Debug.Log("[PcFirstRun] " + problem);
            if (!string.IsNullOrEmpty(auto))
            {
                dumpPath = auto;
                UnityEngine.Debug.Log("[PcFirstRun] LUSTRE_FIRSTRUN_DUMP: converting " + auto);
                prepare = new PcPrepare(PcData.Root);
                prepare.Start(dumpPath);
            }
        }

        // A new version over an old one: when the prepared game holds all that is needed, it is brought up to date without a question (PcPrepare.CanRenew).
        // When the player's copy would make more of it better, the page asks, and the player can go on without.
        bool renewing;
        PcPrepare renewal;

        void Renew(bool without = false)
        {
            renewal ??= new PcPrepare(PcData.Root);
            if (!renewal.CanRenew) { renewal = null; return; }
            if (renewal.Improves != null && !without) return;
            UnityEngine.Debug.Log("[PcFirstRun] the prepared game is brought up to date from the files kept in it");
            renewing = true;
            problem = null;
            prepare = renewal;
            renewal = null;
            prepare.Start(null);
        }

        /// <summary>Why the files a player picks should not be deleted afterwards.</summary>
        const string KeepFiles = "<b>Please keep your original game files.</b> A later version of Lustre can need them again to fix or improve something in your prepared game. " +
                                 "The same goes for the games you import the National Dex or music from.";

        static Texture2D Solid(Color c)
        {
            var t = new Texture2D(1, 1);
            t.SetPixel(0, 0, c);
            t.Apply();
            return t;
        }

        void Styles()
        {
            if (title != null) return;
            title = new GUIStyle(GUI.skin.label) { fontSize = 30, fontStyle = FontStyle.Bold, wordWrap = true };
            title.normal.textColor = Color.white;
            text = new GUIStyle(GUI.skin.label) { fontSize = 17, wordWrap = true };
            text.normal.textColor = new Color(0.86f, 0.89f, 0.94f);
            rich = new GUIStyle(text) { richText = true };
            small = new GUIStyle(text) { fontSize = 14 };
            small.normal.textColor = new Color(0.65f, 0.7f, 0.78f);
            warn = new GUIStyle(text);
            warn.normal.textColor = new Color(1f, 0.62f, 0.45f);
            keep = new GUIStyle(text) { fontSize = 16, richText = true };
            keep.normal.textColor = new Color(1f, 0.85f, 0.5f);
            field = new GUIStyle(GUI.skin.textField) { fontSize = 17 };
            button = new GUIStyle(GUI.skin.button) { fontSize = 18, fixedHeight = 38 };
        }

        void Update()
        {
            PcMainThread.Pump();                    // (the conversion's clip upgrade loads bundles on the main thread)
            if (question != null)
            {
                int pressed = PressedButtons();
                for (int i = 0; i < question.Answers.Length; i++)
                    if ((pressed & AnswerBits[KeyOf(i)]) != 0) { Answered(i); return; }
                return;
            }
            if (backupInfo != null)
            {
                int pressed = PressedButtons();
                if ((pressed & ConfirmBit) != 0) BackupChosen(true);
                else if ((pressed & MenuBit) != 0) BackupChosen(false);
                return;
            }
            if (dexNotice != null)
            {
                int pressed = PressedButtons();
                if ((pressed & ConfirmBit) != 0) NoticeChosen(false);
                else if ((pressed & MenuBit) != 0 && StartMenuShows != null) NoticeChosen(true);
                return;
            }
            if (dexJob != null)
            {
                int pressed = PressedButtons();
                if (!dexJob.Finished && !dexStopped && (pressed & BackBit) != 0) StopUpdate();
                else if (dexJob.Finished && !dexJob.Installed && (pressed & ConfirmBit) != 0)
                {
                    ContinueWithoutUpdate();
                    return;
                }
                if (dexJob.Finished && dexJob.Installed && (dexJob.Problem == null || (pressed & ConfirmBit) != 0))
                {
                    dexThread?.Join();
                    UnityEngine.Debug.Log("[PcFirstRun] National Dex updated to output version " + PcConvert.NatDexImport.OutputVersion);
                    Restart();                      // (the game's files are layered at start: the next start loads the new layer)
                }
                return;
            }
            if (Phone && refusal == null)
            {
                UpdatePhone();
                if (this == null || shown != this || resume == null && taking) return;
            }
            UpdatePrepared();
            if (prepare == null || !prepare.Finished) return;
            if (renewing && prepare.Now != PcPrepare.Phase.Done)             // (stopped or failed: it can go on without the player's copy)
            {
                renewing = false;
                var again = new PcPrepare(PcData.Root);
                if (again.CanRenew) renewal = again;
            }
            if (Telling)                        // (read first, then the game)
            {
                if ((PressedButtons() & ConfirmBit) != 0) prepare.Notice = null;
                return;
            }
            if (prepare.Now == PcPrepare.Phase.Done && (prepare.RestartNeeded || PcGameAssembly.NeedsInstall || PcResources.HeldBack))
            {
                Restart();
                return;
            }
            if (prepare.Now == PcPrepare.Phase.Done)
            {
                PcData.Invalidate();                // the data is there now: StreamingAssets and Wwise's banks point at it
                PcMods.Rescan();
                // (this run took Brilliant Diamond for want of the data: now the game that was asked for, with its own save)
                string wanted = PcMods.Wanted;
                if (wanted != PcMods.Game && !Application.isMobilePlatform)
                {
                    UnityEngine.Debug.Log("[PcFirstRun] the data is ready: starting again with " + wanted);
                    Restart();
                    return;
                }
                if (PcMods.Games.Count > 0) PcMods.Choose(wanted, false);
                var r = resume;
                resume = null;
                Destroy(gameObject);
                // (as Hold does with the data there: a lone save backup and an old National Dex layer are asked about first)
                if (HoldForMods(r)) return;
                Resumed = true;                     // (SceneBrowser: the boot scene loaded long ago - see there)
                r?.Invoke();                        // the game's own start-up, as if the data had been there
            }
        }

        void OnApplicationQuit() { prepare?.Cancel(); dexJob?.Cancel(); }

        void OnDestroy() => copy?.Dispose();

        /// <summary>The update is over without an installed layer (failed or stopped): the game starts with the layer it has.</summary>
        void ContinueWithoutUpdate()
        {
            dexThread?.Join();
            PcNatDexJob.StartPlan = PcNatDexJob.Plan(automatic: false);
            PcMods.Rescan();
            var r = resume;
            resume = null;
            Destroy(gameObject);
            Resumed = true;
            r?.Invoke();
        }

        void BackupAsk()
        {
            GUILayout.Label("Your save", title);
            BeginTexts();
            GUILayout.Label("The save file (SaveData.bin) is missing or holds no game, but its backup (Backup.bin) holds one: " + backupInfo + ".", text);
            GUILayout.Space(12);
            GUILayout.Label("Restore the backup makes it your save and continues it. Start a new game keeps a copy of the backup in " +
                            "\"earlier saves\" first: the new game's first save replaces Backup.bin.", small);
            if (backupProblem != null)
            {
                GUILayout.Space(8);
                GUILayout.Label("Could not continue: " + backupProblem, text);
            }
            EndTexts();
            GUILayout.Label("A on a pad or the keyboard presses Restore the backup, Y Start a new game.", small);
            GUILayout.Space(10);
            GUILayout.BeginHorizontal();
            bool restore = ScreenButton("Restore the backup", 240, ConfirmBit);
            GUILayout.Space(16);
            bool fresh = ScreenButton("Start a new game", 220, MenuBit);
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            if (restore) BackupChosen(true);
            else if (fresh) BackupChosen(false);
        }

        void NatDexNotice()
        {
            GUILayout.Label("National Dex", title);
            BeginTexts();
            GUILayout.Label(dexNotice.Message ?? "", text);
            GUILayout.Space(12);
            GUILayout.Label("You can go on playing without this: everything works as before, only without these improvements.", text);
            GUILayout.Space(12);
            GUILayout.Label("The start menu is off for this start, so this shows here once for this version of Lustre. Open the start " +
                            "menu to " + (dexNotice.What == PcNatDexSources.Action.Ask ? "select the dumps on the National Dex page" :
                            "see Luminescent's page and import the National Dex again") + "; it stays off for later starts.", small);
            EndTexts();
            GUILayout.Label("A on a pad or the keyboard presses Continue, Y Open the start menu.", small);
            GUILayout.Space(10);
            GUILayout.BeginHorizontal();
            bool proceed = ScreenButton("Continue", 160, ConfirmBit), open = false;
            if (StartMenuShows != null)
            {
                GUILayout.Space(16);
                open = ScreenButton("Open the start menu", 260, MenuBit);
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            if (proceed) NoticeChosen(false);
            else if (open) NoticeChosen(true);
        }

        void NatDexProgress()
        {
            GUILayout.Label("Updating the National Dex", title);
            BeginTexts();
            var imp = dexJob.Importer;
            if (dexJob.Finished && !dexJob.Installed)                             // (what the update would have brought does not matter now)
                GUILayout.Label((dexStopped ? "Stopped. " : "The update did not finish: ") + (dexJob.Problem ?? imp?.Status ?? ""), warn);
            else if (dexJob.Finished && dexJob.Problem != null)
                GUILayout.Label(dexJob.Problem, warn);
            else
            {
                GUILayout.Label(dexMessage ?? "", text);
                GUILayout.Space(12);
                bool installing = dexJob.Installing && imp != null;
                GUILayout.Label(installing ? "Installing the National Dex" : dexJob.Progress ?? "", text);
                GUILayout.Space(10);
                float f = installing && imp.Total > 0 ? Mathf.Clamp01((float)imp.Done / imp.Total) : 0f;
                var bar = GUILayoutUtility.GetRect(10, 26, GUILayout.ExpandWidth(true));
                GUI.DrawTexture(bar, barBack);
                if (installing) GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * f, bar.height), barFill);
            }
            EndTexts();
            GUILayout.Label((dexJob.Adding ? "Lustre adds what is new to the National Dex, from the dump folder you used last time (remembered on this " : "Lustre imports the National Dex again from the dump folders you used last time (remembered on this ") +
                            "computer only; Mods, National Dex: Forget saved folders). Your dumps are only read. A / B on a pad or the " +
                            "keyboard press Continue / Stop.", small);
            GUILayout.Space(10);
            GUILayout.BeginHorizontal();
            if (dexJob.Finished && !dexJob.Installed)
            {
                if (ScreenButton("Continue", 160, ConfirmBit)) ContinueWithoutUpdate();
            }
            else if (dexJob.Finished && dexJob.Installed && dexJob.Problem != null)
            {
                if (ScreenButton("Restart", 160, ConfirmBit)) { dexThread?.Join(); Restart(); }
            }
            else if (!dexJob.Finished && !dexStopped && ScreenButton("Stop", 120, BackBit)) StopUpdate();
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
        }

        // the game's code from the data file into the player (a Mac: into the app's copy, PcMacApp)
        static bool PutCodeInPlace(out string problem)
        {
            try
            {
#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
                string managed = PcMacApp.Managed();
#else
                string managed = PcGameAssembly.ManagedDir();
#endif
                PcGenerate.Install(PcGameAssembly.CodeDir, managed, m => UnityEngine.Debug.Log("[PcFirstRun] " + m), out problem);
            }
            catch (Exception e) { UnityEngine.Debug.LogException(e); problem = e.Message; }
            if (problem != null) UnityEngine.Debug.LogError("[PcFirstRun] " + problem);
            return problem == null;
        }

        // ------------------------------------------------------------------ a game file prepared elsewhere

        // A Mac prepares the game itself when its app holds what that needs and its shader libraries work (PcPrepare.CannotHere); it takes a
        // file from another computer in any case. (tests on a computer: LUSTRE_PREPARED_ONLY=1, a player that cannot; 2, one that can do both)
        static string PreparedOnly => PcEnvironment.Get("PREPARED_ONLY");
        static bool Mac => Application.platform == RuntimePlatform.OSXPlayer || PreparedOnly == "2";
        bool CanPrepare => (!Phone || here) && PreparedOnly != "1" && !(Mac && PcPrepare.CannotHere != null);

        // a phone: no restart of our own. The files are put into the app's folder, Lustre finds them there.
        static bool Phone => PcTarget.Phone;
        // It takes files from a computer, or converts by itself where it can (PcPhoneWays): the first page has a button for each.
        bool openAgain;                         // everything is in place; the code is read when the app starts
        bool mends;                             // (or nothing is: the next start mends a damaged game)
        bool taking;                            // the game is there: only what lies in the folder is taken
        bool here, fromComputer;                // the way that was chosen
        string little;                          // too little memory for it: told before it begins
        List<string> inside = new List<string>(), missing = new List<string>();        // what is in Lustre, and what that still needs
        bool counted;
        PcPhoneTaking files;                    // a phone: what comes into the app's folder

        PcFilePicker.Request picking;
        string prepared;                        // a file that fits, waiting for where it shall stay
        PcPreparedFile moving;

        void UpdatePrepared()
        {
            if (Phone)
            {
                if (refusal == null && question == null && !(prepare != null && !prepare.Finished)) UpdateFiles();
                return;
            }
            if (picking != null && picking.Done)
            {
                problem = picking.Problem;
                if (picking.Path != null)
                {
                    problem = PcPreparedFile.Check(picking.Path, out _);
                    if (problem == null && PcPreparedFile.Small(picking.Path)) moving = PcPreparedFile.Move(picking.Path);
                    else prepared = problem == null ? picking.Path : null;
                }
                picking = null;
            }
            if (moving != null && moving.Done)
            {
                problem = moving.Problem;
                moving = null;
                prepared = null;
                if (problem == null) PreparedReady();
            }
        }

        void UpdateFiles()
        {
            if (!counted) Count();
            files ??= new PcPhoneTaking(!taking);
            var done = files.Look();
            if (done != null)
            {
                counted = false;
                problem = null;
                if (done.Problem == null && done.IsGame) PreparedReady();      // (whatever is wrong with another one that was chosen with it)
            }
            else if (taking && !openAgain && !files.Busy && files.Idle && files.Problem == null && missing.Count == 0) FilesTaken();
        }

        void Count()
        {
            counted = true;
            inside = PcPreparedFile.Here();
            missing = PcPreparedFile.Missing();
            foreach (string line in missing) UnityEngine.Debug.Log("[PcFirstRun] " + line);
        }

        void PreparedReady()
        {
            PcData.Invalidate();
            if (!PcPreparedFile.Complete)
            {
                wanted = PcPreparedFile.Wanted();                       // (the other one of the two files)
                taking = false;                                         // (the game itself is not whole now)
                if (wanted == null) problem = "The file is in place, but Lustre does not find it in " + PcData.Folder + ".";
                else UnityEngine.Debug.Log("[PcFirstRun] " + wanted);
                return;
            }
            if (Phone)                                                  // (the code stays in the data file: PcGameAssembly)
            {
                PcPreparedFile.InPlaceOnPhone(PcData.Root);
                if (PcConvert.PackUpdate.Of(PcData.Root) is string small) PcPreparedFile.InPlaceOnPhone(small);
                openAgain = true;
                return;
            }
            if (PutCodeInPlace(out problem)) Restart();
        }

        // what is coming, or what is wrong with it
        void Arriving()
        {
            string why = files?.Problem ?? problem;
            if (why != null) GUILayout.Label(why, warn);
            if (files?.Picking is PcFilePicker.Request pick)
                GUILayout.Label(pick.Copied == 0 ? "Choose the file..." : "Copying the file into Lustre: " + (pick.Copied >> 20) + (pick.Size > 0 ? " of " + (pick.Size >> 20) : "") + " MB", text);
            else if (files?.Coming != null)
                GUILayout.Label(files.Coming + " is coming in: " + (files.Size >> 20) + " MB so far" +
                                (files.Waits ? ". It has not grown for a while. If it is still being copied, just leave Lustre open; else please copy it again." : ""), text);
            else if (why == null && !openAgain && !taking && !ChoosingWay) GUILayout.Label("Waiting for the files...", text);
        }

        void WhatIsHere()
        {
            if (inside.Count > 0) GUILayout.Label("In Lustre: " + string.Join(", ", inside) + ".", text);
            foreach (string line in missing) GUILayout.Label(line, warn);
            if (files != null && files.Copied) GUILayout.Label("Lustre has its own copy of what you chose. You can delete the chosen files on this phone now.", text);
        }

        void PreparedOnPhone()
        {
            if (openAgain && mends)
            {
                int language = PcCopyWords.Index(Application.systemLanguage.ToString());
                GUILayout.Label(PcCopyWords.In(language, PcCopyWords.OpenAgain), title);
                BeginTexts();
                GUILayout.Label(PcCopyWords.In(language, PcCopyWords.ThenMade), text);
                EndTexts();
#if UNITY_ANDROID && !UNITY_EDITOR
                if (ScreenButton(PcCopyWords.In(language, PcCopyWords.OpenAgain), 380, ConfirmBit)) PcAndroid.StartAnew();
#endif
                return;
            }
            GUILayout.Label(openAgain ? "Your game is ready" : taking ? "Files from your computer" : "Welcome to Lustre", title);
            GUILayout.Space(8);
            if (openAgain)
            {
                BeginTexts();
                GUILayout.Label("Now close Lustre once and open it again: swipe it away in the app switcher, then tap its icon.", text);
                GUILayout.Space(8);
                WhatIsHere();
                Arriving();
                EndTexts();
#if UNITY_ANDROID && !UNITY_EDITOR
                if (ScreenButton("Start the game", 300, ConfirmBit)) PcAndroid.StartAnew();
#endif
                return;
            }
            if (taking)
            {
                BeginTexts();
                WhatIsHere();
                GUILayout.Space(8);
                Arriving();
                EndTexts();
                if (!(files != null && files.Busy) && ScreenButton("Go on", 300, ConfirmBit)) { files?.Leave(); goOn = true; }
                return;
            }
            BeginTexts();
            if (wanted != null)
            {
                GUILayout.Label(wanted, text);
                GUILayout.Space(6);
                GUILayout.Label("Put it into Lustre's folder:", text);
            }
            else if (damaged != null || anew)
            {
                GUILayout.Label(damaged != null ? "Your game file " + Path.GetFileName(damaged) + " cannot be read. Please copy it to the phone again. Your saves and settings stay as they are."
                    : "This version of Lustre needs a new game file, prepared with the same version. Your saves and settings stay as they are.", text);
                GUILayout.Space(6);
            }
            if (wanted == null)
                GUILayout.Label("Put the files that Lustre made for this phone on your computer into Lustre's folder, all of them and in any order: your game (" + PcData.BrilliantDiamond + " or " + PcData.ShiningPearl +
                                ", and the small file with \"update\" in its name), and your mods, the National Dex and music if you made them.", text);
            GUILayout.Space(8);
            GUILayout.Label(PcPreparedFile.PhoneFolderWords, text);
            GUILayout.Space(8);
            WhatIsHere();
            GUILayout.Space(6);
            Arriving();
            EndTexts();
            GUILayout.Label("You make these files from your own games, with Lustre on a computer: Options, Prepare for a phone. " +
#if UNITY_ANDROID && !UNITY_EDITOR
                            "Lustre copies a file you choose; the chosen one can be deleted afterwards. A file in Lustre's folder is moved into its place.", small);
#else
                            "Lustre moves them into their place, they are not kept twice.", small);
#endif
            GUILayout.Space(8);
            GUILayout.BeginHorizontal();
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!(files != null && files.Busy) && ScreenButton("Choose a file...", 300, ConfirmBit)) files?.Pick();
            GUILayout.Space(16);
#endif
            if (PcPhoneWays.CanConvert && !(files != null && files.Busy) && ScreenButton("Back", 160, BackBit)) fromComputer = false;
            GUILayout.EndHorizontal();
        }

        // the first page of a phone that can convert by itself: the two ways, side by side
        void Ways()
        {
            GUILayout.Label(little != null ? "Not enough memory" : Repairs ? "Lustre - repair" : anew ? "Lustre - update" : "Welcome to Lustre", title);
            BeginTexts();
            if (little != null) GUILayout.Label(little, text);
            else
            {
                if (PcPhoneCopy.StoppedWords(PcStageLog.Stopped) is string stopped)
                {
                    GUILayout.Label(stopped, warn);
                    GUILayout.Space(8);
                }
                GUILayout.Label((damaged != null ? "Your prepared game cannot be read and has to be made again. Your saves and settings stay as they are. "
                                    : unfinished ? Unfinished
                                    : "Lustre plays your own copy of Pokemon " + (editions ??= PcGenerate.Editions) + ". The game's files have to be converted once. ") + "There are two ways, and both give the same game:", text);
                GUILayout.Space(10);
                GUILayout.Label(PcPhoneWays.Here + ": this phone converts your copy of the game. That takes a while, and the phone should be on its charger.", text);
                GUILayout.Space(6);
                GUILayout.Label(PcPhoneWays.FromComputer + ": Lustre on a computer makes the files, and you copy them to this phone.", text);
                GUILayout.Space(8);
                WhatIsHere();
                Arriving();
            }
            EndTexts();
            GUILayout.BeginHorizontal();
            bool a = ScreenButton(little != null ? PcPhoneWays.Anyway : PcPhoneWays.Here, 380, little != null ? MenuBit : ConfirmBit);
            GUILayout.FlexibleSpace();
            bool b = ScreenButton(PcPhoneWays.FromComputer, 380, little != null ? ConfirmBit : MenuBit);
            GUILayout.EndHorizontal();
            if (a) Way(true);
            else if (b) Way(false);
        }

        void Way(bool convert)
        {
            little = convert && little == null ? PcPhoneWays.TooLittleMemory() : null;          // (the second time it is "Try anyway")
            here = convert;
            fromComputer = !convert;
            UnityEngine.Debug.Log("[PcFirstRun] " + (convert ? "convert here" + (little == null ? "" : ": too little memory") : "files from a computer"));
        }

        // (OnGUI draws the page anew for every press, layout and paint alike: which one it is, is decided before)
        bool ChoosingWay => PcPhoneWays.CanConvert && !openAgain && !taking && !fromComputer && !(here && little == null);
        bool goOn;

        PcPhoneCopy copy;                        // the player's copy of the game in the app's folder
        PcChosenCopy chosen;                     // the one chosen with the phone's chooser; it comes first
        string room;                             // (asked every two seconds: a disk is slow to tell)
        bool roomShort;
        float roomAt = float.NegativeInfinity;
        string CopyHere => chosen?.Busy == true ? null : chosen?.Path ?? (copy != null && copy.Whole ? copy.Path : null);

        // a phone converts by itself: what it needs, and whether that is there
        void ConvertHere()
        {
            bool whole = CopyHere != null, choose = PcChosenCopy.Possible;
            GUILayout.Label(Repairs ? "Lustre - repair" : anew ? "Lustre - update" : PcPhoneWays.Here, title);
            BeginTexts();
            if (prepare == null && PcPhoneCopy.StoppedWords(PcStageLog.Stopped) is string stopped)
            {
                GUILayout.Label(stopped, warn);
                GUILayout.Space(8);
            }
            if (prepare != null && prepare.Now == PcPrepare.Phase.Failed)
                lock (prepare.Errors)
                    for (int i = 0; i < Math.Min(4, prepare.Errors.Count); i++) GUILayout.Label(prepare.Errors[i], warn);
            else if (prepare != null && prepare.Now == PcPrepare.Phase.Cancelled) GUILayout.Label(prepare.Status, warn);
            else if ((problem ?? chosen?.Problem) is string wrong) GUILayout.Label(wrong, warn);
            GUILayout.Label((renewal != null ? (renewal.Improves == null ? "Your prepared game is not up to date yet. Lustre has everything it needs for that: press Go on updating. "
                                                                         : "This version of Lustre improves " + renewal.Improves + ". For that it needs your own copy of the game once more. You can also continue without it. ")
                             : damaged != null ? "Your prepared game cannot be read. Lustre makes it again from your own copy of the game. " : unfinished ? Unfinished : "") +
                            (choose ? "Choose your own copy of Pokemon " + (editions ??= PcGenerate.Editions) + " on this phone: the folder that holds exefs and romfs"
                                    : "Put your own copy of Pokemon " + (editions ??= PcGenerate.Editions) + " into Lustre's folder: the folder that holds exefs and romfs") +
                            ", decrypted and with the v1.3.0 update applied, or a .nup file with both. It is only read, where it lies" + (choose ? "." : ":") +
                            (choose && Application.platform == RuntimePlatform.Android ? " Android does not let apps read Download itself: a folder in it works." : ""), text);
            GUILayout.Space(6);
            if (!choose) GUILayout.Label(PcPhoneWays.CopyWords, text);
            GUILayout.Space(8);
            GUILayout.Label(chosen?.Busy == true ? "Looking at your copy of the game..."
                : chosen?.Path != null ? chosen.Name + " is chosen" + (chosen.Bytes > 0 ? ": " + (chosen.Bytes >> 20) + " MB." : ".")
                : copy?.Path == null ? "Waiting for your copy of the game..."
                : Path.GetFileName(copy.Path == PcPreparedFile.PhoneFolder ? "exefs and romfs" : copy.Path) + (whole ? " is there: " : " is coming in: ") + (copy.Bytes >> 20) + " MB" + (whole ? "." : " so far."), whole ? rich : text);
            GUILayout.Space(8);
            if (room != null) GUILayout.Label(room, roomShort ? warn : small);
            if (choose) GUILayout.Label("You can also put your copy into Lustre's folder:\n" + PcPhoneWays.CopyWords, small);
            GUILayout.Label("Converting takes a while. Put the phone on its charger, close other apps and leave Lustre open and in front until it is done. If it is ended before, it goes on from there. " +
                            "Afterwards you can delete your copy from the phone. Please keep the original on your computer.", small);
            EndTexts();
            if (choose)
            {
                GUILayout.BeginHorizontal();
                GUI.enabled = chosen?.Busy != true;
                bool folder = ScreenButton("Choose the folder...", 280, MenuBit);
                GUILayout.Space(12);
                bool file = ScreenButton("Choose a .nup file...", 280, FileBit);
                GUI.enabled = true;
                GUILayout.EndHorizontal();
                GUILayout.Space(8);
                if (folder || file) Choose(file);
            }
            bool without = false;
            GUILayout.BeginHorizontal();
            GUI.enabled = whole;
            bool go = ScreenButton(Repairs ? "Make it again" : anew ? "Update and play" : "Convert and play", 240, ConfirmBit);
            GUI.enabled = true;
            GUILayout.Space(12);
            if (renewal != null) without = GUILayout.Button(renewal.Improves == null ? "Go on updating" : "Continue without it", button, GUILayout.Width(220));
            else if (GUILayout.Button(PcPhoneWays.FromComputer, button, GUILayout.Width(300))) Way(false);
            GUILayout.FlexibleSpace();
            bool back = ScreenButton("Back", 110, BackBit);
            GUILayout.EndHorizontal();
            if (go && whole) ConvertCopy();
            else if (without) Renew(true);
            else if (back) LeaveHere();
        }

        void LeaveHere() => here = false;

        // it is looked for while its page is shown
        void LookForCopy()
        {
            if (here && little == null && (prepare == null || prepare.Finished && prepare.Now != PcPrepare.Phase.Done))
            {
                copy ??= new PcPhoneCopy(PcPreparedFile.PhoneFolder);
                if (chosen == null && PcChosenCopy.Possible) (chosen = new PcChosenCopy()).Again();
                chosen?.Update();
                if (Time.realtimeSinceStartup - roomAt >= 2) { roomAt = Time.realtimeSinceStartup; room = PcPhoneWays.Room(out roomShort); }
            }
            else if (copy != null) { copy.Dispose(); copy = null; }
        }

        void Choose(bool file)
        {
            problem = null;
            chosen?.Choose(file);
        }

        void ConvertCopy()
        {
            string from = CopyHere;
            // (a chosen one was looked at when it was chosen, and the run does it again: here it could keep the page waiting)
            if (chosen?.Path != from && !PcPrepare.Accepts(from, out problem)) return;
            problem = null;
            renewing = false;
            UnityEngine.Debug.Log("[PcFirstRun] converting " + from);
            try
            {
                prepare = new PcPrepare(PcData.Root);
                prepare.Start(from);
            }
            catch (Exception x)
            {
                // (nothing runs then: the page and the log a player sends say it)
                prepare = null;
                problem = "Converting could not begin: " + x.GetType().Name + ": " + x.Message;
                PcStageLog.NotBegun("Converting the game", x);
            }
        }

        // this phone cannot convert by itself: that, and the other way
        void AskForComputer()
        {
            int language = PcCopyWords.Index(Application.systemLanguage.ToString());
            string W(string english) => PcCopyWords.In(language, english);
            prepare = null;
            question = new Question
            {
                Title = W(PcCopyWords.NoThread), Text = W(PcCopyWords.UseComputer), Translated = true,
                Answers = new (string, Action)[] { (W(PcCopyWords.FromComputer), () => Way(false)), (W(PcCopyWords.GoBack), LeaveHere) }, LastIsBack = true,
            };
        }

        // the pages of a phone, by the buttons of a pad and the touch pointer
        void UpdatePhone()
        {
            if (goOn) { goOn = false; FilesTaken(); return; }
            if (prepare != null && prepare.Finished && prepare.NeedsComputer) { AskForComputer(); return; }
            LookForCopy();
            if (Telling) return;                // (its button is read in Update: a press is told once, and none of the buttons below is on that page)
            int pressed = PressedButtons();
            if (pressed == 0 || files != null && files.Busy || prepare != null && !prepare.Finished) return;
            if (ChoosingWay)
            {
                if ((pressed & (little != null ? MenuBit : ConfirmBit)) != 0) Way(true);
                else if ((pressed & (little != null ? ConfirmBit : MenuBit)) != 0) Way(false);
                else if (little != null && (pressed & BackBit) != 0) { here = false; little = null; }
            }
            else if (openAgain)
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                if ((pressed & ConfirmBit) != 0) PcAndroid.StartAnew();
#endif
            }
            else if (taking) { if ((pressed & ConfirmBit) != 0) { files?.Leave(); FilesTaken(); } }
            else if (here && copy != null)
            {
                if ((pressed & ConfirmBit) != 0 && CopyHere != null) ConvertCopy();
                else if ((pressed & (MenuBit | FileBit)) != 0) Choose((pressed & FileBit) != 0);
                else if ((pressed & BackBit) != 0) LeaveHere();
            }
            else if (fromComputer && PcPhoneWays.CanConvert && (pressed & BackBit) != 0) fromComputer = false;
#if UNITY_ANDROID && !UNITY_EDITOR
            else if (!here && (pressed & ConfirmBit) != 0) files?.Pick();
#endif
        }

        void Prepared()
        {
            if (Phone && files?.Moving == null) { PreparedOnPhone(); return; }
            var moving = this.moving ?? files?.Moving;
            if (moving != null)
            {
                GUILayout.Label("Moving " + moving.Title + " into Lustre", title);
                GUILayout.Space(12);
                var bar = GUILayoutUtility.GetRect(10, 26, GUILayout.ExpandWidth(true));
                GUI.DrawTexture(bar, barBack);
                GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01(moving.Progress), bar.height), barFill);
                GUILayout.Space(10);
                GUILayout.Label(Phone ? "This can take a few minutes." : "From another disk this takes a few minutes. The game starts by itself.", small);
                return;
            }
            if (prepared != null)
            {
                GUILayout.Label(Path.GetFileNameWithoutExtension(prepared) + " fits", title);
                BeginTexts();
                GUILayout.Label("Where shall the file stay?", text);
                GUILayout.Space(14);
                if (GUILayout.Button("Move it into Lustre (recommended)", button, GUILayout.Width(420))) moving = PcPreparedFile.Move(prepared);
                GUILayout.Label("It goes to " + Path.Combine(PcPaths.UserDir, "data") + ".", small);
                GUILayout.Space(10);
                if (GUILayout.Button("Leave it where it is", button, GUILayout.Width(420)))
                {
                    try { PcPreparedFile.Stay(prepared); PreparedReady(); }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { problem = "The small file could not be put beside it: " + e.Message; }
                    prepared = null;
                }
                GUILayout.Label("Lustre remembers its folder. The disk has to be there whenever you play.", small);
                EndTexts();
                if (GUILayout.Button("Back", button, GUILayout.Width(120))) prepared = null;
                return;
            }
            // (a player that cannot make a game file again: what Ask says elsewhere, and that a new one has to be brought along)
            GUILayout.Label(CanPrepare || damaged == null && !anew ? "Welcome to Lustre" : damaged != null ? "Lustre - repair" : "Lustre - update", title);
            BeginTexts();
            if (!CanPrepare && damaged != null)
                GUILayout.Label("Your game file " + Path.GetFileName(damaged) + " cannot be read, perhaps because copying it broke off. Please copy it to this Mac again. " +
                                "Your saves and settings stay as they are.", text);
            else if (!CanPrepare && wanted != null) GUILayout.Label(wanted, text);
            else if (!CanPrepare && anew)
                GUILayout.Label("This version of Lustre needs a new game file, prepared with the same version. Your saves and settings stay as they are.", text);
            if (CanPrepare || wanted == null)
                GUILayout.Label("Choose your prepared Lustre file: " + PcData.BrilliantDiamond + PcConvert.PackFile.Extension + " or " + PcData.ShiningPearl + PcConvert.PackFile.Extension +
                                (CanPrepare ? "." : ". If a small file with \"update\" in its name came with it, choose both, one after the other."), text);
            GUILayout.Space(14);
            if (GUILayout.Button(picking != null ? "Choosing..." : "Choose the file...", button, GUILayout.Width(300)) && picking == null)
                picking = PcFilePicker.PickData("Choose your prepared Lustre file");
            GUILayout.Space(10);
            if (problem != null) GUILayout.Label(problem, warn);
            EndTexts();
            GUILayout.Label("You make this file from your own copy of the game, with Lustre on another computer. Lustre keeps your saves and settings in " +
                            PcPaths.UserDir + ".", small);
            GUILayout.Space(10);
            if (GUILayout.Button("Quit", button, GUILayout.Width(120))) Application.Quit();
        }

        // The game assembly with the generated code is in Managed/ now; this process still runs the shipped one, which Unity loaded
        // at start: the same executable again with the same arguments (Application.Quit would run the shipped game's shutdown
        // first). Linux / macOS: in this process (PcProgram.Relaunch's execv), so Lustre.sh's watcher keeps waiting for the game and
        // the engine prefs stay in place for it. Windows: a new process, then this one ends; our Lustre.exe in the new one waits
        // for this one's clean-up before it starts the player.
        static void Restart(bool mends = false)
        {
            if (Phone)                                          // (an app does not start itself again; Android's can, from a button)
            {
                if (shown == null) { var go = new GameObject("Lustre again"); DontDestroyOnLoad(go); go.AddComponent<PcFirstRun>(); }
                shown.question = null; shown.backupInfo = null; shown.dexNotice = null; shown.dexJob = null; shown.prepare = null;
                shown.openAgain = true;
                shown.mends = mends;
                UnityEngine.Debug.Log("[PcFirstRun] ready: Lustre has to be closed and opened again now");
                return;
            }
            UnityEngine.Debug.Log("[PcFirstRun] restarting into the generated game code");
            // the same arguments, the log renamed (<log>.relaunch.log) so that this first start's log stays; with no -logFile
            // (Windows: the launcher's own is not in the managed command line) logs/Lustre.relaunch.log, which the launcher keeps
            var args = PcProgram.ArgsFor(new string[0], new string[0]);
            if (!args.Exists(a => a.TrimStart('-').Equals("logFile", StringComparison.OrdinalIgnoreCase)))
                args.InsertRange(0, new[] { "-logFile", Path.Combine(PcPaths.Logs, "Lustre.relaunch.log") });
#if (UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX) && !UNITY_EDITOR
#if UNITY_STANDALONE_OSX
            PcMacApp.Start();
#endif
            PcProgram.Relaunch(args);               // (returns only when that failed: then as on Windows)
#endif
            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath) { UseShellExecute = false };
                foreach (var a in args) psi.ArgumentList.Add(a);
                System.Diagnostics.Process.Start(psi);
            }
            catch (Exception e) { UnityEngine.Debug.LogException(e); }
            PcArgs.Exit(0);
        }

        Vector2 texts;

        /// <summary>A page's texts, between its title and its last lines: they get the room that is left and scroll when that is too little, so
        /// that a long reason or path never pushes the buttons out of the page.</summary>
        void BeginTexts()
        {
            GUILayout.Space(8);
            texts = GUILayout.BeginScrollView(texts, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.ExpandHeight(true));
        }

        static void EndTexts()
        {
            GUILayout.EndScrollView();
            GUILayout.Space(8);
        }

        void OnGUI()
        {
            Styles();
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), bg);
            float s = Mathf.Max(0.75f, Screen.height / 720f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1));
            float w = Screen.width / s, h = Screen.height / s;
            float pw = Mathf.Min(860, w - 40), ph = Mathf.Min(560, h - 40);
            var rect = new Rect((w - pw) / 2, (h - ph) / 2, pw, ph);
            GUI.DrawTexture(rect, panel);
            if (Event.current.type == EventType.Repaint) hitRects.Clear();     // (ScreenButton fills them again)
            areaOrigin = new Vector2(rect.x + 32, rect.y + 28);
            guiScale = s;
            GUILayout.BeginArea(new Rect(rect.x + 32, rect.y + 28, rect.width - 64, rect.height - 56));
            if (refusal != null) Refused();
            else if (question != null) AskQuestion();
            else if (backupInfo != null) BackupAsk();
            else if (dexNotice != null) NatDexNotice();
            else if (dexJob != null) NatDexProgress();
            else if (openAgain) Prepared();
            else if (Phone && prepare != null && !prepare.Finished) Progress();
            else if (Phone && files?.Moving != null) Prepared();
            else if (ChoosingWay) Ways();
            else if (!CanPrepare || picking != null || prepared != null || moving != null) Prepared();
            else if (browsing) Browser();
            else if (Phone && prepare?.Now != PcPrepare.Phase.Done) ConvertHere();
            else if (prepare != null && !prepare.Finished) Progress();
            else if (Telling) Incomplete();
            else Ask();
            GUILayout.EndArea();
        }

        /// <summary>The game is made, and there is something to read about it before it starts (Incomplete).</summary>
        bool Telling => prepare != null && prepare.Now == PcPrepare.Phase.Done && prepare.Notice != null;

        void Incomplete()
        {
            GUILayout.Label(prepare.Fine ? "Your game is ready" : "Your game is ready, but not complete", title);
            BeginTexts();
            GUILayout.Label(prepare.Notice, text);
            EndTexts();
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (ScreenButton("Start the game", 240, ConfirmBit)) prepare.Notice = null;
            GUILayout.EndHorizontal();
        }

        void Refused()
        {
            GUILayout.Label("Lustre cannot start here", title);
            BeginTexts();
            GUILayout.Label(refusal, text);
            GUILayout.Space(10);
            GUILayout.Label("Lustre keeps your saves, settings, logs and the converted game in its own folder, and nowhere else.", small);
            EndTexts();
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Quit", button, GUILayout.Width(120))) Application.Quit();
            GUILayout.EndHorizontal();
        }

        string editions;
        bool wouldKeep;                  // (... and most of it stays as it is)
        const string Unfinished = "Your prepared game was damaged, and making it again is not finished yet. Your saves and settings stay as they are. ";
        bool anew;                       // (a game that an earlier version prepared is there: this is no first start)
        string damaged;                  // (its file, when it is damaged)
        bool unfinished;                 // (it was damaged, and making it again failed or was ended)
        bool Repairs => damaged != null || unfinished;
        string wanted;                   // (which of a game's two files is missing or does not fit: PcPreparedFile.Wanted)
        void Ask()
        {
            editions ??= PcGenerate.Editions;                                  // (OnGUI: read the profiles once)
            bool update = anew && damaged == null && renewal == null;           // (the player's copy is all that is missing)
            GUILayout.Label(Repairs ? "Lustre - repair" : anew ? "Lustre - update" : "Lustre - first start", title);
            BeginTexts();
            GUILayout.Label(damaged != null ? "Your prepared game is damaged: " + Path.GetFileName(damaged) + " cannot be read, perhaps because copying it broke off. Lustre " +
                                              "makes it again from your own copy of the game. Your saves and settings stay as they are."
                                 : unfinished ? Unfinished + "Lustre goes on with it from your own copy of the game."
                                 : anew && renewal != null && renewal.Improves == null ? "Your prepared game is not up to date yet. Lustre has everything it needs for that: press Go on updating. " +
                                   "Or choose your own copy of the game here. Your saves and settings stay as they are."
                                 : anew && renewal != null ? "This version of Lustre improves " + renewal.Improves + ". For that it needs your own copy of the game once more. You can also " +
                                   "continue without it: the game then plays as before, only without this improvement. Your saves and settings stay as they are."
                                 : update ? "To bring your prepared game up to date, this version of Lustre needs your own copy of the game once more. " +
                                   (wouldKeep ? "<b>Your game is not converted from the beginning: only what changed is made again.</b> " : "") +
                                   "From then on Lustre keeps what most updates need. Your saves and settings stay as they are."
                                 : "Lustre plays your own copy of Pokemon " + editions + ". It converts your game data once, on this computer, and then starts the game; later starts go straight in.", rich);
            if (wanted != null && !update)                                    // (a Mac: a file from another computer does it too)
            {
                GUILayout.Space(8);
                GUILayout.Label("Or take a file that was made on another computer, with \"I have a prepared file...\": " + wanted, text);
            }
            GUILayout.Space(14);
            GUILayout.Label(update ? "Pick the folder that holds exefs and romfs, or a .nup file with both:" :
                            "Your game as two decrypted folders, ExeFS (its code) and RomFS (its data) - " + editions +
                            " with the v1.3.0 update applied. Lustre decrypts nothing and needs no keys. " +
                            "Pick the folder that holds exefs and romfs, or a .nup file with both:", text);
            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            dumpPath = GUILayout.TextField(dumpPath, field, GUILayout.Height(34), GUILayout.MinWidth(0), GUILayout.ExpandWidth(true));     // (a long path must not push Browse out)
            if (GUILayout.Button("Browse...", button, GUILayout.Width(130)))
            {
                browseDir = Directory.Exists(dumpPath) ? dumpPath : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                browsing = true;
            }
            GUILayout.EndHorizontal();
            GUILayout.Space(6);
            if (prepare != null && prepare.Now == PcPrepare.Phase.Failed)
            {
                lock (prepare.Errors)
                    for (int i = 0; i < Math.Min(4, prepare.Errors.Count); i++) GUILayout.Label(prepare.Errors[i], warn);
            }
            else if (prepare != null && prepare.Now == PcPrepare.Phase.Cancelled) GUILayout.Label(prepare.Status, warn);
            else if (problem != null) GUILayout.Label(problem, warn);
            if (update)
            {
                GUILayout.Space(8);
                GUILayout.Label("You no longer have the files? Until you have them again, you can play on with the version of Lustre you had before.", small);
                if (wanted != null) GUILayout.Label("If you prepared the game on another computer: " + wanted, small);
            }
            EndTexts();
            GUILayout.Label(KeepFiles, keep);
            GUILayout.Space(4);
            if (!update || !wouldKeep) GUILayout.Label("Your game becomes one file in " + PcData.Folder + " (about " + (PcPrepare.Needs + 500_000_000) / 1_000_000_000 + " GB). The files you pick are only read.", small);
            GUILayout.Space(10);
            bool without = false;
            if (renewal != null)
            {
                without = GUILayout.Button(renewal.Improves == null ? "Go on updating" : "Continue without it", button, GUILayout.Width(240));
                GUILayout.Space(8);
            }
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(update ? "Update and play" : "Convert and play", button, GUILayout.Width(240)))
            {
                if (PcPrepare.Accepts(dumpPath, out problem))
                {
                    PcSettingsIni.Set("# the folder the game was prepared from last", LastDump + "=" + dumpPath);
                    problem = null;
                    renewing = false;
                    prepare = new PcPrepare(PcData.Root);
                    prepare.Start(dumpPath);
                }
            }
            GUILayout.Space(16);
            if (GUILayout.Button("I have a prepared file...", button, GUILayout.Width(260))) picking = PcFilePicker.PickData("Choose your prepared Lustre file");
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Quit", button, GUILayout.Width(120))) Application.Quit();
            GUILayout.EndHorizontal();
            if (without) Renew(true);
        }

        /// <summary>What a preparation does now, in words.</summary>
        public static string PhaseWords(PcPrepare.Phase phase)
        {
            switch (phase)
            {
                case PcPrepare.Phase.Checking: return "Checking the game data";
                case PcPrepare.Phase.Generating: return "Generating the game's code";
                case PcPrepare.Phase.Indexing: return "Reading the game data";
                case PcPrepare.Phase.Converting: return "Converting the game's files";
                case PcPrepare.Phase.Copying: return "Copying the sound and the movies";
                default: return "";
            }
        }

        bool updating;                   // (the player's copy brings a game that is there up to date)

        void Progress()
        {
            // (the other thread changes these: the page is laid out and drawn with the same answer)
            if (Event.current.type == EventType.Layout) updating = !renewing && anew && damaged == null && (prepare.Now == PcPrepare.Phase.Checking || prepare.Keeps);
            GUILayout.Label(renewing || updating ? "Updating your game" : "Converting your game data", title);
            BeginTexts();
            if (renewing)
            {
                GUILayout.Label("This version of Lustre changes how the game works, so your prepared game is brought up to date once. Everything needed is there: you have nothing to do. " +
                                "Your saves and settings stay as they are.", text);
                GUILayout.Space(12);
            }
            else if (updating)
            {
                GUILayout.Label("Your prepared game stays: only what this version of Lustre changes is made again, not the whole game. Your saves and settings stay as they are.", text);
                GUILayout.Space(12);
            }
            GUILayout.Label(PhaseWords(prepare.Now), text);
            GUILayout.Space(10);
            int percent = prepare.Percent;
            float f = Mathf.Clamp01(percent / 100f);
            var bar = GUILayoutUtility.GetRect(10, 26, GUILayout.ExpandWidth(true));
            GUI.DrawTexture(bar, barBack);
            GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * f, bar.height), barFill);
            GUILayout.Space(6);
            GUILayout.Label((percent >= 0 ? percent + " %" : "") + (prepare.Total > 0 ? $"  -  {prepare.Done} of {prepare.Total} files" : "") + (prepare.ShadersTotal > 0 ? $"  -  {prepare.ShadersDone} of {prepare.ShadersTotal} shaders" : ""), small);
            GUILayout.Label(prepare.StoppingAtEnd ? "Stopping once this step is done. To quit at once, close Lustre: this step then starts over next time."
                            : prepare.Stopping ? "Stopping once the files being converted are done. This can take a minute."
                            : prepare.LastAreShaders ? "Converting the game's shaders. The last ones take the longest." : prepare.Status ?? "", small);
            if (!renewing)
            {
                GUILayout.Space(22);
                GUILayout.Label(KeepFiles, keep);
            }
            EndTexts();
            GUILayout.Label((PcTarget.Phone ? PcPhoneWays.KeepOpen + " " : "") + "You can stop and quit at any time: the next start continues where it stopped.", small);
            GUILayout.Space(10);
            GUI.enabled = !prepare.Stopping;
            if (GUILayout.Button(prepare.Stopping ? "Stopping..." : "Stop", button, GUILayout.Width(150))) prepare.Cancel();
            GUI.enabled = true;
        }

        void Browser()
        {
            GUILayout.Label("Pick the folder that holds romfs, or a .nup file", title);
            GUILayout.Space(6);
            GUILayout.Label(browseDir, small);
            GUILayout.BeginHorizontal();
            var parent = Directory.GetParent(browseDir);
            if (parent != null && GUILayout.Button("Up", button, GUILayout.Width(90))) browseDir = parent.FullName;
            if (GUILayout.Button("Home", button, GUILayout.Width(110))) browseDir = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            foreach (var d in PcPaths.Drives().Take(6))
                if (GUILayout.Button(d, button, GUILayout.ExpandWidth(false))) browseDir = d;
            GUILayout.EndHorizontal();
            browseScroll = GUILayout.BeginScrollView(browseScroll, GUILayout.ExpandHeight(true));
            string[] dirs, packages;
            try { dirs = Directory.GetDirectories(browseDir); Array.Sort(dirs, StringComparer.OrdinalIgnoreCase); }
            catch (Exception) { dirs = new string[0]; }
            try { packages = Directory.GetFiles(browseDir).Where(PcConvert.NupFile.Is).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToArray(); }
            catch (Exception) { packages = new string[0]; }
            foreach (var d in dirs)
            {
                string n = Path.GetFileName(d);
                if (n.StartsWith(".")) continue;
                if (GUILayout.Button(n, text)) { browseDir = d; browseScroll = Vector2.zero; }
            }
            foreach (var f in packages)
                if (GUILayout.Button(Path.GetFileName(f), text)) { dumpPath = f; browsing = false; problem = null; }
            GUILayout.EndScrollView();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Use this folder", button, GUILayout.Width(220))) { dumpPath = browseDir; browsing = false; problem = null; }
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Cancel", button, GUILayout.Width(120))) browsing = false;
            GUILayout.EndHorizontal();
        }
    }
}
#endif
