#if !SWITCH
// PC platform layer: the start menu's National Dex page (Mods tab): the source games, the folders of this computer, the import. NOT shipped code.
// It starts with the remembered dump folders that still match; "Remember folders" is a switch (a Lustre extension, PcNatDexJob), "Forget saved folders" removes them. When this start found the installed
// layer out of date (PcNatDexJob.StartPlan) and a remembered folder missing or changed, the Updates tab says what is out of date and leads here.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using UnityEngine;
using static PcPlatform.PcMenuKit;
using static PcPlatform.PcStartMenuWords;

namespace PcPlatform
{
    public sealed partial class PcStartScreen
    {
        enum DexView { Sources, Files, Review, Help, Kept }

        DexView dexView;
        readonly string[] dexPaths = new string[PcNatDexJob.Titles.Length];
        readonly Folders dexFiles = new Folders();
        PcNatDexJob dexJob;
        string dexProblem;
        bool dexFilled, dexKept;                            // (kept: "Forget" could not change the settings file, the page says so)
        int dexFirst;                                       // the first slot with a row: 1 when the import takes Luminescent from the installed mod, else 0
        int dexSlot;
        bool dexGiven;                                      // the kept import was looked at: the page is on its games
        bool dexHere;                                       // a phone: it converts by itself (the first page asks: PcMenuTake)

        PcNatDexKept dexLeft;                               // an import that was stopped or ended and can go on
        bool dexLooked;
        string dexAnew;                                     // why the one that was stopped cannot go on

        void LookKept()
        {
            if (dexLooked) return;
            dexLooked = true;
            dexLeft = PcNatDexKept.Here();
            dexAnew = PcNatDexKept.Dropped;
        }

        void OpenDex()
        {
            if (!dexFilled)          // (the remembered folders that still match; once: "Clear source" is the player's word)
            {
                dexFilled = true;
                var saved = PcNatDexJob.SavedMatching();
                for (int i = 0; i < dexPaths.Length; i++) dexPaths[i] = saved[i];
            }
            string lumi = PcNatDexJob.Luminescent();
            if (PcTarget.Phone)                             // (what Android's chooser copied is there still, after a restart too)
                for (int i = 1; i < dexPaths.Length; i++) dexPaths[i] ??= PcNatDexSources.Usable(i, PcPickedCopy.GameHere(PcNatDexSources.Keys[i]));
            if (lumi != null) dexPaths[0] = lumi;
            else if (dexFirst > 0) dexPaths[0] = null;      // (the installed mod changed meanwhile)
            dexFirst = lumi != null ? 1 : 0;
            LookKept();
            dexView = dexLeft != null && !dexGiven ? DexView.Kept : DexView.Sources;
            lostOf = null;                                  // (looked at anew the next time: the save can be another one)
            lostTask = null;
            dexKept = false;
        }

        /// <summary>Opens the menu on the National Dex, with what the start's check of its folders found.</summary>
        internal void ShowDex(string[] paths)
        {
            if (paths != null)
            {
                for (int i = 0; i < dexPaths.Length; i++) dexPaths[i] = paths[i];
                dexFilled = true;
            }
            Open(Part.Mods);
            int at = modRows.FindIndex(x => x.kind == RowDex);
            if (at < 0) return;
            modRow = at;
            OpenDex();
            Go("x 0");
        }

        bool DexBack()
        {
            if (dexView == DexView.Sources)
            {
                if (!dexHere || Here?.Group != 1 && Here?.Group != 2) return false;
                dexHere = false;
                Go("take");
                return true;
            }
            if (dexView == DexView.Kept) return false;
            if (dexPick != null) { dexPick.Cancel(); return true; }
            if (dexView == DexView.Files && Here?.Group == 1 && dexFiles.Dir != null) { Go("f " + dexFiles.Up()); return true; }
            bool files = dexView == DexView.Files;
            OpenDex();
            Go(files ? "x " + (dexSlot - dexFirst) : "l " + modRow);
            return true;
        }

        void DexPage()
        {
            if (PcTarget.Phone && !dexHere) { DexWays(); return; }
            if (!PcMods.Games.Exists(g => g.Id == "luminescent"))
            {
                Heading("dna", "National Dex", "", 0f);
                Paragraph(W("Enable Luminescent Platinum in Mods first."));
                Strip("National Dex", 24f);
                return;
            }
            switch (dexView)
            {
                case DexView.Files: DexFiles(); break;
                case DexView.Review: DexReview(); break;
                case DexView.Help: DexHelp(); break;
                case DexView.Kept: DexKept(); break;
                default: DexSources(); break;
            }
        }

        static bool DexInstalled => PcMods.Installed.Exists(m => m.Id == PcConvert.DataPlaces.NationalId);

        void DexWays()
        {
            Heading("dna", "National Dex", DexInstalled ? W("installed") : "", 0f);
            Paragraph(W("Pokémon, forms and animations of the newer games, out of your own copies of them.") + "\n\n" +
                (PcPhoneWays.CanConvert ? W("There are two ways, and both give the same.") + "\n\n" + W("Convert here: this phone reads your copies of the games. That takes long and needs much room.") + "\n\n" : "") +
                W("Take files from a computer: Lustre there makes one file of it, and you copy that to this phone."));
            Strip("National Dex", 24f);
            // (it goes on Luminescent Platinum: its file can come before that one's, converting it here cannot)
            bool lumi = PcMods.Games.Exists(g => g.Id == "luminescent");
            Ways(lumi ? "" : W("Enable Luminescent Platinum in Mods first."), PcPhoneWays.CanConvert && lumi ? () => { dexHere = true; OpenDex(); Go("x 0"); } : (Action)null, true);       // (its own need of memory: DexReview)
        }

        // an import that was stopped, or that a phone ended: on with it, or away with it
        void DexKept()
        {
            Heading("dna", "National Dex", "", 0f);
            var ended = PcTarget.Phone && PcStageLog.Stopped?.What == PcNatDexJob.StageName ? PcStageLog.Stopped : null;
            string games = "";
            foreach (int slot in dexLeft.Slots) games += (games == "" ? "" : ", ") + PcNatDexJob.Titles[slot] + (dexLeft.Paths[slot] == null ? "  " + W("(choose it again)") : "");
            Paragraph(W("An import of the National Dex was stopped before it was done. What is finished of it is kept: {0} GB.",
                (dexLeft.Bytes / 1e9).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)) + (DexInstalled ? "\n" + W("The National Dex you have is as it was.") : "") + (ended != null ? "\n\n" + W(PcPhoneWays.EndedWhy(ended)) : "") + "\n\n" + games);
            Strip("National Dex", 24f);
            BoxWords(asked == "away" ? W("Press again to throw it away.") : dexLeft.Ready ? W("Go on makes the rest from the same games.") : W("Choose the same games again, and the import goes on from there."));
            BoxButtons((W(dexLeft.Ready ? "Go on" : "Choose the games"), "on", MenuLayer.Tone.Blue, () =>
                {
                    for (int i = 1; i < dexPaths.Length; i++) dexPaths[i] = dexLeft.Paths[i];
                    dexGiven = true;
                    OpenDex();
                    if (!dexLeft.Ready || dexPaths[0] == null) { Go("x 0"); return; }
                    dexView = DexView.Review;
                    Go("go");
                }),
                (W(asked == "away" ? "Sure?" : "Throw away"), "away", MenuLayer.Tone.Red, () =>
                {
                    if (!Sure("away")) return;
                    PcNatDexKept.Forget();
                    PcPickedCopy.ForgetGames();
                    Array.Clear(dexPaths, 0, dexPaths.Length);
                    dexLeft = null;
                    OpenDex();
                    Go("x 0");
                }));
        }

        void DexSources()
        {
            int selected = 0;
            for (int i = 1; i < dexPaths.Length; i++) if (dexPaths[i] != null) selected++;
            Heading("dna", "National Dex", selected + " / " + (dexPaths.Length - 1), 0f);
            int rows = dexPaths.Length - dexFirst;
            float high = Mathf.Min(42f, 380f / rows);
            for (int i = 0; i < rows; i++)
            {
                int slot = i + dexFirst;
                bool has = dexPaths[slot] != null;
                var r = new Rect(Bar.x, 124f + i * high, Bar.width, high - 2f);
                d.Pic(new Rect(r.x, r.yMax, r.width, 1.5f), null, LineGrey);
                d.Say(new Rect(r.x + 12f, r.y, 400f, r.height), PcNatDexJob.Titles[slot] + (slot == 0 ? "  " + W("(or import the mod once more)") : ""), 18.5f, Ink);
                d.Say(new Rect(r.x + 420f, r.y, r.width - 470f, r.height), has ? Path.GetFileName(dexPaths[slot].TrimEnd('/', '\\')) : W("Browse"), 15.5f, Soft, TMPro.TextAlignmentOptions.MidlineRight);
                d.Tick(r.xMax - 36f, r.center.y - 12f, 24f, has);
                Add(new Spot { Key = "x " + i, At = r, Group = 1, A = () => DexBrowse(slot) });
            }
            Strip("National Dex", 24f);
            BoxWords(dexKept ? W("The saved dump folders could not be removed: Lustre cannot write its settings file (settings.ini). They are still saved on this computer.")
                : Told(dexAnew) ?? W("Pokémon, forms and animations of the newer games, out of your own copies of them. Choose at least one."));
            bool any = PcNatDexJob.AnySaved();
            BoxButtons((W("Import"), "review", MenuLayer.Tone.Blue, selected > 0 && dexPaths[0] != null ? () => { dexView = DexView.Review; Go("go"); } : (Action)null),
                (W("Remember folders") + ": " + W(PcNatDexJob.RememberOn ? "On" : "Off"), "remember", MenuLayer.Tone.Light, () =>
                {
                    bool on = !PcNatDexJob.RememberOn;
                    dexKept = !PcNatDexJob.SetRemember(on) && !on && any;
                }),
                (W("Forget saved folders"), "forget", MenuLayer.Tone.Light, any ? () => dexKept = !PcNatDexJob.Forget() : (Action)null),
                (W("Help"), "help", MenuLayer.Tone.Light, () => { dexView = DexView.Help; Go("back"); }));
        }

        void DexBrowse(int slot)
        {
            dexSlot = slot;
            string path = dexPaths[slot];
            dexFiles.Accepts = p => PcNatDexJob.Image(slot) && PcNatDexJob.Accepts(p);
            dexFiles.Open(path == null ? dexFiles.Read ? dexFiles.Dir : Folders.Home : File.Exists(path) ? Path.GetDirectoryName(path) : path);
            dexView = DexView.Files;
            dexNote = null;
            Go(dexFiles.Entries.Count == 0 && PcTarget.Phone && PcFilePicker.ForGames ? "choose" : "f 0");
        }

        // ---- a phone's own chooser: one game after the other

        PcFilePicker.Request dexPick;
        string dexNote;

        void DexPick()
        {
            dexNote = null;
            string into = PcPickedCopy.Game(PcNatDexSources.Keys[dexSlot]);
            // (what the import needs of these games and this one has to stay free beside the copy)
            var with = (string[])dexPaths.Clone();
            with[dexSlot] ??= "-";
            dexPick = PcNatDexJob.Image(dexSlot) ? PcFilePicker.PickGame(PcNatDexJob.Titles[dexSlot], into)
                : PcFilePicker.PickGameFolder(PcNatDexSources.Parts(dexSlot), PcConvert.DataDisk.NationalDex(with) - (dexLeft?.Bytes ?? 0), into);
            Go("stop");
        }

        // every frame while it is open
        bool DexPicking()
        {
            if (!dexPick.Done) { if (Time.unscaledTime - drawnAt > 0.25f) Draw(); return false; }
            var done = dexPick;
            dexPick = null;
            dexNote = done.Problem;
            string usable = done.Path == null ? null : PcNatDexSources.Usable(dexSlot, done.Path);
            if (usable != null) DexChoose(usable);
            else
            {
                if (done.Path != null)
                {
                    dexNote = "This is not the folder of a game Lustre can read.";
                    if (PcPickedCopy.IsCopy(done.Path)) PcPickedCopy.ForgetGame(PcNatDexSources.Keys[dexSlot]);
                }
                Go("choose");
            }
            Draw();
            return true;
        }

        void DexChoose(string path)
        {
            if (path == null && PcTarget.Phone) PcPickedCopy.ForgetGame(PcNatDexSources.Keys[dexSlot]);
            dexPaths[dexSlot] = path;
            OpenDex();
            Go("x " + (dexSlot - dexFirst));
        }

        void DexFiles()
        {
            string valid = dexFiles.Dir == null ? null : PcNatDexJob.Folder(dexSlot, dexFiles.Dir);
            Heading("folder", dexFiles.Name, PcNatDexJob.Titles[dexSlot], 0f);
            if (dexFiles.Entries.Count == 0) Paragraph(dexFiles.Problem ?? (valid != null ? W("Choose Use folder.") : W("No matching files or folders.")));
            DrawFolders(dexFiles, item =>
            {
                if (!Directory.Exists(item)) { DexChoose(item); return; }
                dexFiles.Open(item);
                Go(PcNatDexJob.Folder(dexSlot, item) != null ? "use" : dexFiles.Entries.Count > 0 ? "f 0" : "up");
            });
            Strip(PcNatDexJob.Titles[dexSlot], 24f);
            if (dexPick != null)
            {
                drawnAt = Time.unscaledTime;
                BoxWords(dexPick.Copied <= 0 ? W("Choose the file...") : W("Copying the file into Lustre: {0} MB", dexPick.Copied >> 20));
                BoxButtons((W("Stop"), "stop", MenuLayer.Tone.Red, dexPick.Cancel));
                return;
            }
            bool choosers = PcTarget.Phone && PcFilePicker.ForGames, home = PcTarget.Phone && dexFiles.Dir == Folders.Home;
            BoxWords(dexNote != null ? Told(dexNote) : dexFiles.Problem ?? (valid != null ? W("This folder is a copy of this game.") : W("Open the folder of your own copy of this game.")));
            var buttons = new List<(string, string, MenuLayer.Tone, Action)>();
            if (valid != null) buttons.Add((W("Use folder"), "use", MenuLayer.Tone.Blue, () => DexChoose(valid)));
            if (choosers) buttons.Add((W(PcNatDexJob.Image(dexSlot) ? "Choose a file" : "Choose a folder"), "choose", MenuLayer.Tone.Blue, DexPick));
            // (a phone shows an app its own folder only)
            if (!home) buttons.Add((W("Up one level"), "up", MenuLayer.Tone.Light, dexFiles.Dir == null ? null : () => Go("f " + dexFiles.Up())));
            if (!PcTarget.Phone)
            {
                buttons.Add((W("Home folder"), "home", MenuLayer.Tone.Light, () => { dexFiles.Open(Folders.Home); Go("f 0"); }));
                buttons.Add((W("Drives"), "drives", MenuLayer.Tone.Light, () => { dexFiles.Open(null); Go("f 0"); }));
            }
            if (dexPaths[dexSlot] != null) buttons.Add((W("Clear source"), "clear", MenuLayer.Tone.Red, () => DexChoose(null)));
            BoxButtons(buttons.ToArray());
        }

        // Only Scarlet/Violet's new files are missing, and no other game was chosen than those of the import that is there: they are added to it.
        bool DexAdds
        {
            get
            {
                if (PcNatDexJob.StartPlan?.Adds != true || dexPaths[1] == null || dexLeft != null) return false;
                var saved = PcNatDexJob.SavedMatching();
                for (int i = Math.Max(dexFirst, 0); i < dexPaths.Length; i++) if (i != 1 && dexPaths[i] != null && dexPaths[i] != saved[i]) return false;
                return true;
            }
        }

        // Which chosen games are not up to date, read from their tables beside the menu (a second or less): for the page before the
        // import, and the one after it.
        string dexOldOf;
        System.Threading.Tasks.Task<List<PcConvert.NatDexContents.Older>> dexOld;
        bool dexOldShown;

        void LookOlder()
        {
            string of = string.Join("\n", dexPaths);
            if (dexOldOf == of) return;
            dexOldOf = of;
            dexOldShown = false;
            var paths = (string[])dexPaths.Clone();
            dexOld = System.Threading.Tasks.Task.Run(() => PcNatDexJob.Older(paths));
        }

        // every frame: the review page is drawn again when it is known
        void OlderKnown()
        {
            if (dexOld == null || dexOldShown || !dexOld.IsCompleted) return;
            dexOldShown = true;
            if (dexOld.IsFaulted) UnityEngine.Debug.LogWarning("[National Dex] " + dexOld.Exception.GetBaseException().Message);
            if (Here_ == Part.Mods && job == Job.None && dexView == DexView.Review) Draw();
        }

        /// <summary>A line for each game that is not up to date, with what its copy lacks; null: none is, or it is not known yet.</summary>
        string DexOlder()
        {
            if (dexOld == null || !dexOld.IsCompletedSuccessfully || dexOld.Result.Count == 0) return null;
            var said = new List<string>();
            foreach (var game in dexOld.Result)
                said.Add(W(PcConvert.NatDexContents.Said, PcNatDexJob.Titles[game.Slot], string.Join(", ", game.Lacks.ConvertAll(l => W(l.words, l.with)))));
            said.Add(W(PcConvert.NatDexContents.Later));
            return string.Join("\n", said);
        }

        // The Pokemon of the save that would be missing afterwards, looked for beside the menu as well: in the save first, and only when it has any that
        // come from an import in the games' own lists.
        string lostOf;
        System.Threading.Tasks.Task<List<string>> lostTask;
        bool lostShown, lostWaited;             // (Import was pressed before it was known)

        /// <summary>`paths`: the games of an import; null: without the National Dex.</summary>
        void LookLost(string[] paths)
        {
            var games = paths == null ? new[] { PcNatDexJob.Luminescent() } : (string[])paths.Clone();
            string of = (paths == null ? "none\n" : "") + string.Join("\n", games);
            if (lostOf == of) return;
            lostOf = of;
            lostShown = lostWaited = false;
            lostTask = System.Threading.Tasks.Task.Run(() =>
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var mine = PcSaveSpecies.OfGame("luminescent");
                var absent = PcNatDexJob.Absent(mine.ConvertAll(p => (p.Species, p.Form)), games);
                UnityEngine.Debug.Log("[National Dex] looked at the save: " + mine.Count + " Pokemon, " + absent.Count + " kinds would be missing, " + clock.ElapsedMilliseconds + " ms");
                return mine.FindAll(p => absent.Contains((p.Species, p.Form))).ConvertAll(p => p.Name);
            });
        }

        // every frame: the page is drawn again when it is known, with Back selected when there is something to think about
        void LostKnown()
        {
            if (lostTask == null || lostShown || !lostTask.IsCompleted) return;
            lostShown = true;
            if (lostTask.IsFaulted) UnityEngine.Debug.LogWarning("[National Dex] the save could not be looked at: " + lostTask.Exception.GetBaseException().Message);
            if (Here_ != Part.Mods || job != Job.None) return;
            bool page = dexView == DexView.Review && modRows.Count > modRow && modRows[modRow].kind == RowDex, wanted = lostWaited;
            lostWaited = false;
            if (page && Lost != null) Go("back");
            else if (page && wanted) { StartDex(); return; }
            Draw();
        }

        List<string> Lost => lostTask != null && lostTask.IsCompletedSuccessfully && lostTask.Result.Count > 0 ? lostTask.Result : null;

        /// <summary>The words about them with the first few names; null: there are none, or it is not known yet.</summary>
        string LostWords(string words)
        {
            if (Lost == null) return null;
            var names = new List<string>();
            foreach (string name in Lost) if (!names.Contains(name) && names.Count < 3) names.Add(name);
            int more = Lost.FindAll(n => !names.Contains(n)).Count;
            string said = string.Join(", ", names);
            return W(words, more > 0 ? W("{0} and {1} more", said, more) : said);
        }

        void ImportDex()
        {
            if (lostTask != null && !lostTask.IsCompleted) { lostWaited = true; Draw(); return; }
            StartDex();
        }

        void DexReview()
        {
            if (DexAdds)
            {
                Heading("dna", "National Dex", "", 0f);
                Paragraph(W("Your National Dex lacks only new files of {0}. They are added to it, and nothing is imported again.", PcNatDexJob.Titles[1]), 132f, 20f);
                Strip(W("Import"), 24f);
                BoxButtons((W("Import"), "go", MenuLayer.Tone.Blue, (Action)StartDex), (W("Back"), "back", MenuLayer.Tone.Light, () => { OpenDex(); Go("review"); }));
                return;
            }
            LookOlder();
            Heading("dna", "National Dex", dexPaths[5] != null ? W("With Mega Evolution") : "", 0f);
            long needed = PcConvert.DataDisk.NationalDex(dexPaths);
            string summary = W(DexInstalled ? "This replaces the previous National Dex selection. It needs up to {0} GB of free room." : "It needs up to {0} GB of free room.",
                (needed / 1e9).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
            int selected = 0;
            string chosen = "";
            for (int i = dexFirst; i < dexPaths.Length; i++)
            {
                if (dexPaths[i] == null) continue;
                selected++;
                chosen += "\n" + PcNatDexJob.Titles[i] + ":  " + Path.GetFileName(dexPaths[i].TrimEnd('/', '\\'));
            }
            LookLost(dexPaths);
            string older = DexOlder(), lost = LostWords("In your save, but not in these games: {0}. They stay in the save, but you cannot use them until they are imported again.");
            bool small = selected > 6 || older != null;                                    // (all nine games have to fit)
            Paragraph(summary + (small ? "" : "\n") + chosen + (older == null ? "" : "\n\n" + older), 132f, small ? 17f : 20f);
            Strip(W("Import"), 24f);
            string full = PcPhoneWays.NoRoom(PcConvert.DataPlaces.Cache, needed - (dexLeft?.Bytes ?? 0));
            string little = PcTarget.Phone ? PcPhoneWays.TooLittleMemory(PcPhoneWays.DexMemory) : null;
            BoxWords(full != null ? Told(full) : lostWaited ? W("Looking at your save...") : lost ?? W(little ?? (PcTarget.Phone ? PcPhoneWays.KeepOpen : "Please keep these games afterwards: a later version of Lustre can need them again to improve the National Dex.")));
            BoxButtons((W(little != null ? PcPhoneWays.Anyway : lost != null ? "Import anyway" : "Import"), "go", lost != null ? MenuLayer.Tone.Light : MenuLayer.Tone.Blue, full != null ? null : (Action)ImportDex), (W("Back"), "back", lost != null ? MenuLayer.Tone.Blue : MenuLayer.Tone.Light, () => { OpenDex(); Go("review"); }));
        }

        void DexHelp()
        {
            Heading("info", "National Dex", W("Help"), 0f);
            var t = PcNatDexJob.Titles;
            Paragraph(W("Choose at least one game. Of a Switch game take the folder that contains romfs, of a 3DS game the decrypted image or its RomFS folder.") + "\n\n" +
                (dexFirst > 0 ? "" : W("Luminescent Platinum's original files are needed as well: choose their folder, or import the mod once more under Mods.") + "\n\n") +
                W("{0} is needed for Mega Evolution. {1} adds more forms, {2} the effects of Primal Reversion.", t[5], t[4], t[6]) + "\n\n" +
                W("All chosen games are imported together. A new import replaces the one before.") + "\n\n" +
                W("{0}: the folders of a finished import stay noted in Lustre's settings, so that a newer Lustre can improve the National Dex by itself when it starts. {1} removes them.",
                    W("Remember folders"), W("Forget saved folders")), 132f, 17f);
            Strip(W("Help"), 24f);
            BoxButtons((W("Back"), "back", MenuLayer.Tone.Light, () => { OpenDex(); Go("help"); }));
        }

        /// <summary>The import at work: everything as one bar, and a row for each game and for what is made out of all of them. False: it is a finished file that is only installed.</summary>
        bool DexWork()
        {
            var rows = dexJob.Parts.Rows();
            if (rows.Count == 0 && dexJob.Installing) return false;
            if (dexJob.Installing && import.Total > 0 && import.Now == PcConvert.ModImport.Phase.Converting) dexJob.Parts.Did("installing", import.Done, import.Total);
            float all = dexJob.Parts.All, y = 126f;
            Heading("dna", "National Dex", rows.Count > 0 ? Percent(all) : "", 0f);
            if (dexJob.Anew != null)
            {
                d.Say(new Rect(Bar.x + 14f, y, Bar.width - 28f, 44f), Told(dexJob.Anew), 17f, Ink, TMPro.TextAlignmentOptions.TopLeft, true, 0.6f);
                y += 48f;
            }
            if (rows.Count == 0) { d.Say(new Rect(Bar.x + 14f, y, Bar.width - 28f, 40f), W("Reading the game data"), 20f, Ink); return true; }
            d.Gauge(new Rect(Bar.x + 12f, y + 4f, Bar.width - 24f, 20f), all, Look.Top, Look.Tile);
            y += 34f;
            float high = Mathf.Min(34f, (506f - y) / rows.Count);
            foreach (var (row, done) in rows)
            {
                var r = new Rect(Bar.x, y, Bar.width, high - 2f);
                string name = row == PcConvert.NatDexProgress.Motions ? W("Animations") : row == PcConvert.NatDexProgress.Mega ? W("Mega Evolution")
                    : row == PcConvert.NatDexProgress.Rest ? W("Putting it into its file") : PcNatDexJob.Titles[row];
                d.Pic(new Rect(r.x, r.yMax, r.width, 1.5f), null, LineGrey);
                d.Say(new Rect(r.x + 12f, r.y, 330f, r.height), name, 18f, Ink, TMPro.TextAlignmentOptions.MidlineLeft, false, 0.6f);
                d.Gauge(new Rect(r.x + 354f, r.center.y - 6f, r.width - 354f - 92f, 12f), done, Look.Top, Look.Tile);
                if (done >= 1f) d.Tick(r.xMax - 36f, r.center.y - 11f, 22f, true);
                else d.Say(new Rect(r.xMax - 84f, r.y, 72f, r.height), Percent(done), 16f, Soft, TMPro.TextAlignmentOptions.MidlineRight);
                y += high;
            }
            return true;
        }

        // (never 100 before it is all there)
        static string Percent(float part) => Mathf.Min(part >= 1f ? 100 : 99, Mathf.FloorToInt(part * 100f)) + " %";

        // what the import says at its end, in the game's language as far as it has a word for it (all of it is in the log)
        string DexSaid(string summary)
        {
            var said = new List<string>();
            foreach (string line in (summary ?? "").Split('\n'))
            {
                var m = System.Text.RegularExpressions.Regex.Match(line, @"^National Dex added (\d+) species and (\d+) forms\.");
                if (m.Success) said.Add(W("{0} Pokémon and {1} forms were added.", m.Groups[1].Value, m.Groups[2].Value));
                else if (line == PcConvert.ModImport.AfterRestart || line == "The raid scenes and the Tera Shards were added to the National Dex.") said.Add(W(line));
                else if (line.Length > 0 && !line.StartsWith("Prepared ", StringComparison.Ordinal) && !line.StartsWith("Full source and coverage", StringComparison.Ordinal)) said.Add(line);
            }
            return string.Join("\n", said);
        }

        void StartDex()
        {
            importName = "National Dex";
            dexProblem = null;
            LookOlder();
            import = PcNatDexJob.NewImporter(out importProblem);
            dexView = DexView.Sources;
            if (import == null || !HasLumi)
            {
                import = null;
                importProblem = importProblem ?? "Install Luminescent Platinum first.";
                ShowResult();
                return;
            }
            dexJob = new PcNatDexJob(dexPaths, import, adding: DexAdds);
            dexLeft = null;
            dexAnew = null;
            dexGiven = dexLooked = false;                   // (what is kept is looked at anew after it)
            askedBase = false;
            importThread = new Thread(dexJob.Run) { IsBackground = true, Name = "National Dex import" };
            importThread.Start();
            job = Job.Importing;
            Go("stop");
        }
    }
}
#endif
