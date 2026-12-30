#if !SWITCH
// PC platform layer: --prepare --for ios / android --for-list <file>: makes everything a phone was promised on the start menu's page "Prepare for a phone"
// (PcPhoneThings.Line, a line for each thing), one file after the other into --data. A thing that fails does not stop the others, unless they need it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using PcConvert;
using UnityEngine;

namespace PcPlatform
{
    static class PcPhoneRun
    {
        static string Entries(string file) => Path.Combine(PcData.Folder, ".locks", Path.GetFileNameWithoutExtension(file) + ".entries");

        public static int Run(string list, Action<string> say)
        {
            if (!PcTarget.Other && PcEnvironment.Get("LIST_HERE") != "1") {            // (tests: files for a PC that behaves like a phone)
                say("--for-list needs --for"); return 2; }
            var things = PcPhoneThings.Parse(list);
            var failed = new HashSet<string>();
            long all = Math.Max(1, things.Sum(t => t.Size)), before = 0;
            foreach (var t in things)
            {
                PcForPhone.At(t, things.IndexOf(t), things.Count, (double)before / all, (double)t.Size / all);
                before += t.Size;
                string why = null;
                bool stopped = PcForPhone.Asked;
                if (!stopped)
                {
                    PackUpdate.Off = true;                          // (this folder's big files are the whole ones)
                    say(t.Title);
                    if (t.What != PcPhoneThing.Sort.Game && t.What != PcPhoneThing.Sort.Music && failed.Contains("game")) why = "The game itself could not be prepared.";
                    else if (t.Base.Length > 0 && failed.Contains("mod " + t.Base)) why = "The mod it belongs to could not be prepared.";
                    else
                        try { why = Make(t, say, out stopped); }
                        catch (Exception e) { UnityEngine.Debug.LogException(e); why = SourceFiles.Sentence(e); }
                }
                if (stopped) { PcForPhone.ReportEnd("Stopped. What is finished stays: the next time it goes on from there."); return 3; }
                if (why == null) PcPhoneThings.Note(PcData.Folder, t);
                else
                {
                    failed.Add(t.Key);
                    say(t.Title + ": " + why);
                    PcForPhone.ReportProblem(t, why);
                }
            }
            PcForPhone.ReportEnd(null);
            return failed.Count == 0 ? 0 : 1;
        }

        static string Make(PcPhoneThing t, Action<string> say, out bool stopped)
        {
            stopped = false;
            switch (t.What)
            {
                case PcPhoneThing.Sort.Game:
                case PcPhoneThing.Sort.Edition:
                {
                    int code = PcFirstRun.Prepare(t.Sources[0], t.Id, 0, 1, say);
                    stopped = code == 3;
                    if (code != 0) return PcForPhone.LastProblem ?? "The preparation ended before it was finished. The reason is in " + Path.Combine(PcPaths.Logs, "for-phone.log") + ".";
                    if (t.What == PcPhoneThing.Sort.Edition)
                    {
                        if (PcPhoneThings.There(t.Place) is not string movies) return "Its movies were not found in this copy of the game.";
                        PcPrepare.Target(out int platform, out bool astc, out _, out _, out bool bc);
                        PackFiles.Close(movies);
                        using (var file = PackFile.Write(movies)) { file.SetFact("source", DataSource.Of(PcData.Format, platform, astc, bc)); file.Commit(); }
                        PcForPhone.Made(movies);
                    }
                    return null;
                }
                case PcPhoneThing.Sort.Music:
                {
                    string file = PcMusicFile.Pack(t.Sources[0], t.Id, PcData.Folder, () => PcForPhone.Asked, (i, n) => PcForPhone.Report(PcPrepare.Phase.Copying, i, n, "", n > 0 ? (float)i / n : 0));
                    stopped = file == null;
                    if (file != null) PcForPhone.Made(file);
                    return null;
                }
                default: return Import(t, say, out stopped);
            }
        }

        static string Import(PcPhoneThing t, Action<string> say, out bool stopped)
        {
            stopped = false;
            PcMods.Rescan();
            bool dex = t.What == PcPhoneThing.Sort.Dex;
            if (t.Base.Length > 0 && t.Base != PcMods.Vanilla && t.Base != ModImport.CharacterPacks && !PcMods.Installed.Exists(m => m.Id == t.Base)) return "The mod it belongs to is not in this folder.";
            string problem;
            var imp = dex ? PcNatDexJob.NewImporter(out problem) : PcPrepare.ModImporter(t.Base.Length > 0 ? t.Base : null, out problem);
            if (imp == null) return problem;
            imp.AsFile = true;
            imp.Order = t.Order;
            string had = PcPhoneThings.There(t.Place);
            if (had != null) PackUpdate.Remember(had, Entries(t.Place));
            PcNatDexJob job = null;
            if (dex)
            {
                var from = t.Sources.Select(s => s.Length == 0 ? null : s).ToArray();
                Array.Resize(ref from, PcNatDexJob.Titles.Length);
                from[0] = PcNatDexJob.Luminescent();
                if (from[0] == null) return "Luminescent Platinum's original files are not known. Import Luminescent Platinum once more on this computer.";
                if (!PcNatDexSources.TrySpecies(PcArgs.Get("--natdex-species"), out var some)) return "Expected national numbers from 1 through 1025.";     // (tests)
                job = new PcNatDexJob(from, imp, some);
            }
            var work = new Thread(() => { if (dex) job.Run(); else imp.Run(t.Sources[0]); }) { IsBackground = true, Name = "Lustre mod import" };
            work.Start();
            bool asked = false;
            string other = null;                        // (the file that was chosen for it is another mod's)
            float share = 0;
            while (!(dex ? job.Finished : imp.Finished))
            {
                for (int i = 0; i < 300 && !(dex ? job.Finished : imp.Finished); i++) { PcMainThread.Pump(); Thread.Sleep(1); }
                float part = imp.Total > 0 && imp.Now is ModImport.Phase.Converting ? (float)imp.Done / imp.Total : imp.Now is ModImport.Phase.Copying or ModImport.Phase.Done ? 1 : 0;
                share = Math.Max(share, dex ? job.Installing ? 0.93f + part * 0.02f : job.Parts.All * 0.95f : part * 0.95f);
                bool building = dex && !job.Installing;
                PcForPhone.Report(PcPrepare.Phase.Converting, building ? 0 : imp.Done, building ? 0 : imp.Total, building ? job.Progress : imp.Status, share);
                if (!dex && other == null && imp.Id != null && imp.Now >= ModImport.Phase.Indexing && imp.Now <= ModImport.Phase.Copying && imp.Id != t.Id) { other = imp.Title; imp.Cancel(); }
                if (!asked && PcForPhone.Asked) { asked = true; if (dex) job.Cancel(); else imp.Cancel(); }
            }
            work.Join();
            if (!dex && other == null && imp.Now == ModImport.Phase.Done && imp.Id != t.Id) other = imp.Title;      // (it was through before the loop looked)
            foreach (string w in imp.Warnings) say("  warning: " + w);
            foreach (string e in imp.Errors) say("  " + e);
            if (other != null) return "The file chosen for it is another mod's: " + other + ".";
            bool ok = imp.Now == ModImport.Phase.Done && (!dex || job.Installed);
            if (!ok)
            {
                stopped = asked || imp.Now == ModImport.Phase.Cancelled;
                return stopped ? null : (dex ? job.Problem : null) ?? (imp.Errors.Count > 0 ? imp.Errors[0] : imp.Status);
            }
            PcForPhone.Report(PcPrepare.Phase.Copying, 0, 0, "", 0.97f);
            PcMods.Rescan();
            string file = PcPhoneThings.There(t.Place) ?? PcMods.Installed.Find(m => m.Id == imp.Id)?.Dir;
            if (file == null || !File.Exists(file)) return "Its file is not in " + PcData.Folder + ".";
            PackFiles.Close(file);
            StampSource(file);
            bool enough = PackUpdate.Make(file, Entries(t.Place));
            PcForPhone.Made(enough ? PackUpdate.Of(file) : file, enough ? file : null);
            say("Made: " + (enough ? PackUpdate.Of(file) : file));
            return null;
        }

        // the system a file is for, as the game's says it
        static void StampSource(string file)
        {
            PcPrepare.Target(out int platform, out bool astc, out _, out _, out bool bc);
            using var pack = PackFile.Write(file);
            pack.SetFact("source", DataSource.Of(PcData.Format, platform, astc, bc));
            pack.SetFact(PcData.ReleaseFact, PcFolder.Release.ToString(System.Globalization.CultureInfo.InvariantCulture));
            pack.Commit();
        }
    }
}
#endif
