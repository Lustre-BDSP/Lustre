#if !SWITCH
// PC platform layer: the start menu's Mods tab. NOT shipped code.
//   left: Add a mod, National Dex (PcStartScreenDex.cs), then the installed mods in layer order (game mods, then each game's data mods, the one used first on top), each with its tick.
//   right: what the chosen one is, for which game; below: on or off, its place among the others, Delete (asks once more).
// Add a mod opens the system's file picker (PcFilePicker) for the mod's archive (.zip, .7z, .rar, .tar.*: PcConvert.ModSource); a mod without code of its own (while a game mod is installed) asks
// which game it is for. No picker on the system: the newest archive put in the mods folder beside the game is taken instead.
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
        enum Job { None, Picking, Importing, Result }

        // the left rows: 0 Add a mod, 1 the National Dex, then the mods
        const int RowAdd = 0, RowDex = 1;
        int modRow;
        readonly List<(int kind, PcMods.Mod mod)> modRows = new List<(int, PcMods.Mod)>();
        Job job;
        PcFilePicker.Request picking;
        float pickingSince;
        PcConvert.ModImport import;
        Thread importThread;
        string importName, importProblem;
        bool askedBase, importedAfterLoad;
        bool dexAdded;                                      // (the result: added to the installed National Dex, no importer ran)

        bool Busy => job == Job.Importing || dexPick != null || PhoneBusy || TakeBusy;

        // mods are layered over converted game data only (a player's own bundles are built by our editor: other path IDs)
        static bool ModsPossible => PcData.Ready && !PcData.BuiltIn;
        static bool HasLumi => PcMods.Installed.Exists(m => m.Code != null && m.Id == "luminescent");
        static string DropFolder => PcData.ModsDir;

        // the installed mods in the order PcMods.Resolve asks them
        static List<PcMods.Mod> InOrder()
        {
            var all = PcMods.Installed;
            var l = all.FindAll(m => m.Code != null);
            var bases = new List<string> { PcMods.Vanilla };
            foreach (var g in l) bases.Add(g.Id);
            foreach (var m in all) if (m.Code == null && !bases.Contains(m.Base)) bases.Add(m.Base);
            foreach (var b in bases) l.AddRange(PcMods.DataModsInOrder(b));
            if (!HasLumi) l.RemoveAll(m => m.Id == "lustre-national-dex");
            return l;
        }

        void ReadMods()
        {
            modRows.Clear();
            if (ModsPossible)
            {
                modRows.Add((RowAdd, null));
                if (HasLumi) modRows.Add((RowDex, null));
            }
            foreach (var m in InOrder()) modRows.Add((2, m));
            modRow = Mathf.Clamp(modRow, 0, Math.Max(0, modRows.Count - 1));
        }

        void OpenMods()
        {
            if (job != Job.Importing) CloseResult();
            dexView = DexView.Sources;
            dexHere = false;
            lostOf = null;
            ForgetWays();
            ReadMods();
            if (PcTarget.Phone) { PcPickedCopy.Tidy(); TellEnded(); }
        }

        static bool toldEnded;
        string endedCopy;                                   // Android's working copy of a mod whose import was ended, or the archive there is too little memory for
        string littleMemory;

        // the phone ended the app in the middle of an import: said once
        void TellEnded()
        {
            if (!toldEnded && job == Job.None && PcStageLog.Stopped?.What == PcNatDexJob.StageName && HasLumi)
            {
                toldEnded = true;
                modRow = Math.Max(0, modRows.FindIndex(r => r.kind == RowDex));
                dexHere = true;
                OpenDex();
                return;
            }
            const string Mod = "mod: ";
            if (toldEnded || job != Job.None || PcStageLog.Stopped?.What?.StartsWith(Mod, StringComparison.Ordinal) != true) return;
            toldEnded = true;
            import = null;
            importName = PcStageLog.Stopped.What.Substring(Mod.Length);
            importProblem = W("The import was ended before it was done. Nothing of it was kept, and your other mods are as they were.") + "\n\n" + W(PcPhoneWays.EndedWhy(PcStageLog.Stopped));
            endedCopy = PcPickedCopy.Here();
            ShowResult();
        }

        // ---- a phone: files from a computer (PcMenuTake)

        protected override void Took(PcPreparedFile file)
        {
            if (file.IsMusic) return;
            CameElsewhere = true;
            LookElsewhere();
        }

        /// <summary>What another screen took is read here too.</summary>
        internal void LookElsewhere()
        {
            if (!CameElsewhere) return;
            CameElsewhere = false;
            importedAfterLoad = true;
            PcMods.Rescan();
            ModsChanged();
        }

        protected override void TakeLeft() => Go(left.Prefix + LeftAt);

        // (the games and tabs follow the mods that are on)
        void ModsChanged()
        {
            ReadGames();
            ReadParts();
            ReadMods();
        }

        void ModsPage()
        {
            const float High = 47f;
            LeftList(modRows.Count, 12);
            foreach (int i in left.Shown())
            {
                int k = i;
                var (kind, m) = modRows[i];
                bool open = i == modRow;
                var r = LeftRow(i, open, High);
                var ink = open ? Ink : Look.Ink;
                if (m == null)
                {
                    d.Tile(kind == RowAdd ? "down" : "dna", r.x + 8f, r.y + 8f, 30f, Look.Tile);
                    d.Say(new Rect(r.x + 48f, r.y, r.width - 56f, r.height), kind == RowAdd ? W("Add a mod") : "National Dex", 19.5f, ink);
                    Add(new Spot { Key = left.Prefix + i, At = r, Group = 0, Home = open, Enter = Enter(k), A = PcTarget.Phone && !(kind == RowDex && dexHere) ? () => Go("take") : kind == RowAdd ? StartPick : (Action)(() => Go("x 0")), Says = kind == RowAdd && !PcTarget.Phone ? "Add a mod" : "Select" });
                    continue;
                }
                bool on = PcMods.IsOn(m);
                d.Tile(m.Code != null ? "game" : m.Base == PcConvert.ModImport.CharacterPacks ? "people" : "puzzle", r.x + 8f, r.y + 8f, 30f, on ? Look.Tile : Hex(0x8B98A5));
                d.Say(new Rect(r.x + 48f, r.y + 3f, r.width - 94f, 25f), m.Title, 18f, ink);
                d.Say(new Rect(r.x + 48f, r.y + 25f, r.width - 94f, 18f), m.Code != null ? W("A game of its own") : W("(for {0})", GameTitle(m.Base)).Trim('(', ')', '（', '）'), 13f, open ? Soft : Look.Ink);
                var tick = new Rect(r.xMax - 38f, r.y + 10f, 27f, 27f);
                d.Tick(tick.x, tick.y, 27f, on);
                Add(new Spot { Key = left.Prefix + i, At = r, Group = 0, Home = open, Enter = Enter(k), A = Busy ? null : () => Switch(m), Says = "On / Off" });
                if (!Busy) Add(new Spot { Key = "tick " + i, At = tick, Group = 0, Pointer = true, A = () => { modRow = k; Switch(m); } });
            }
            Listed(left);
            d.Sheet(Window);
            if (Taking) { TakePage(); return; }
            if (job != Job.None) { JobPage(); return; }
            if (!ModsPossible)
            {
                Heading("puzzle", W("Mods"), "", 0f);
                Paragraph(W("This player carries its own game files, so it cannot use mods. Mods work with a player that converted your own RomFS (start it without its game files, or give it --data <folder>)."));
                Strip(null, 0f);
                return;
            }
            var (what, mod) = modRows[modRow];
            if (what == RowAdd) AddPage();
            else if (what == RowDex) DexPage();
            else ModPage(mod);
        }

        // (nothing opens while something is imported)
        Action Enter(int row) => () => { if (Busy || modRow == row && job == Job.None) return; CloseResult(); modRow = row; note = null; dexView = DexView.Sources; dexHere = false; ForgetWays(); CloseTake(); if (modRows[row].kind == RowDex) OpenDex(); };

        void AddPage()
        {
            Heading("down", W("Add a mod"), modRows.Count > 2 ? W("{0} installed", PcMods.Installed.Count) : "", 0f);
            if (PcTarget.Phone)
            {
                Paragraph((PcPhoneWays.CanConvert ? W("There are two ways, and both give the same.") + "\n\n" + W("Convert here: this phone converts the mod's archive, as you downloaded it.") + "\n\n" : "") +
                    W("Take files from a computer: Lustre there makes a file of each mod, the National Dex and music, and you copy them to this phone."));
                Strip(W("Add a mod"), 24f);
                Ways("", PcPhoneWays.CanConvert ? StartPick : (Action)null, PcPhoneWays.CanConvert);      // (the memory it needs is known when the archive is: StartImport)
                return;
            }
            Paragraph(PcMods.Installed.Count == 0 ? W("No mods yet. Add a mod opens a file picker: choose a Switch mod's archive as you downloaded it (.zip, .7z, .rar, ...).")
                : W("Choose the mod's archive in the file picker (.zip, .7z, .rar, .tar.gz, ...): a Switch mod for Brilliant Diamond v1.3.0, as you downloaded it."));
            Strip(W("Add a mod"), 24f);
            BoxButtons((W("Add a mod"), "add", MenuLayer.Tone.Blue, StartPick));
        }

        void Switch(PcMods.Mod m)
        {
            PcMods.SetOn(m, !PcMods.IsOn(m));
            ModsChanged();
        }

        // ---- a mod

        static string GameTitle(string id)
        {
            if (id == PcMods.Vanilla) return W("Brilliant Diamond");
            if (id == PcMods.Pearl) return W("Shining Pearl");
            if (id == PcConvert.ModImport.CharacterPacks) return W("Character packs");
            var g = PcMods.Installed.Find(m => m.Id == PcMods.ModIdOf(id));
            return g != null ? g.Label + (PcMods.IsPearl(id) ? " (" + W("Shining Pearl") + ")" : "") : id;
        }

        // "(needs X)" / "(X is used)" for a data mod that is on but left out (PcMods.NotUsedWhy: one build of a mod published per base at a time), else ""
        static string NotUsed(PcMods.Mod m)
        {
            if (!PcMods.IsOn(m)) return "";
            string why = PcMods.NotUsedWhy(m);
            if (why == null) return "";
            string id = why.Substring(why.IndexOf(' ') + 1).Trim(), title = GameTitle(id);
            if (id.StartsWith("coronet-platinum") && title == id) title = "Coronet Platinum";
            if (id.StartsWith("reformed-platinum") && title == id) title = "Reformed Platinum";
            return why.StartsWith("needs") ? W("(needs {0})", title) : W("({0} is used)", title);
        }

        void ModPage(PcMods.Mod m)
        {
            bool on = PcMods.IsOn(m);
            Heading(m.Code != null ? "game" : "puzzle", m.Title, m.Version, 0f);
            // (the National Dex with Pokemon of it in the save: what becomes of them is said, and turning it off asks once more too)
            bool dex = on && m.Id == PcConvert.DataPlaces.NationalId;
            if (dex) LookLost(null);
            float y = 126f;
            Setting(new Rect(Bar.x, y, Bar.width, 44f), W("Use this mod"), W(on ? "On" : "Off"), !on, "on", _ => { if (dex && Lost != null) { Go("switch"); Sure("switch"); Draw(); } else Switch(m); }, null);
            y += 48f;
            var same = m.Code == null ? PcMods.DataModsInOrder(m.Base) : null;
            int at = same == null ? -1 : same.FindIndex(x => x.Id == m.Id);
            if (m.Code == null)
            {
                // which game it is used with (the National Dex's tables are an overlay on Luminescent)
                var bases = new List<string> { PcMods.Vanilla };
                foreach (var g in PcMods.Installed) if (g.Code != null) bases.Add(g.Id);
                int now = bases.IndexOf(m.Base);
                if (m.Id != "lustre-national-dex" && now >= 0 && bases.Count > 1)
                {
                    Setting(new Rect(Bar.x, y, Bar.width, 44f), W("Used with"), GameTitle(m.Base), false, "base", by => { if (PcMods.SetBase(m, bases[(now + by + bases.Count) % bases.Count])) Follow(m); }, null);
                    y += 48f;
                }
                if (same.Count > 1 && at >= 0)
                {
                    Setting(new Rect(Bar.x, y, Bar.width, 44f), W("Order (1 wins where two mods change the same)"), (at + 1) + " / " + same.Count, false, "order",
                        by => { if ((by > 0 ? at < same.Count - 1 : at > 0) && PcMods.Move(m, by)) Follow(m); }, null);
                    y += 48f;
                }
            }
            var says = new List<string> { m.Code != null ? W("A game: it is offered on the main page (its saves are kept apart).") : m.Base == PcConvert.ModImport.CharacterPacks ? W("Its characters can now be chosen on the Characters page.")
                : W("Used whenever you play {0}.", GameTitle(m.Base)) };
            string unused = NotUsed(m);
            if (unused != "") says.Add(unused.Trim('(', ')', '（', '）'));
            if (m.CodeLeftOut) says.Add(W(PcConvert.ModImport.CodeWarning));
            foreach (string x in m.Warnings) if (!says.Contains(W(x))) says.Add(W(x));
            Paragraph(string.Join("\n", says), y + 12f, 18.5f);
            Strip(m.Label, 24f);
            string lost = dex ? LostWords("In your save, but only with the National Dex: {0}. They stay in the save, but you cannot use them without it.") : null;
            BoxWords(note ?? ((asked == "remove" || asked == "switch") && lost != null ? lost
                : asked == "remove" ? W("Press again to delete the mod. It can be imported again from its download.") : ""));
            BoxButtons((W(asked == "switch" ? "Sure?" : on ? "Turn off" : "Turn on"), "switch", MenuLayer.Tone.Blue, () => { if (lost == null || Sure("switch")) Switch(m); }),
                (W(asked == "remove" ? "Sure?" : "Delete"), "remove", MenuLayer.Tone.Red, () =>
                {
                    if (!Sure("remove")) return;
                    PcMods.Delete(m);
                    ModsChanged();
                    Go(left.Prefix + modRow);
                }));
        }

        // after a move or a new game: the row follows the mod
        void Follow(PcMods.Mod m)
        {
            ModsChanged();
            modRow = Math.Max(0, modRows.FindIndex(x => x.mod != null && x.mod.Id == m.Id));
            left.First = Mathf.Clamp(left.First, modRow - left.Rows + 1, modRow);
        }

        // ---- adding one

        bool ModsBack()
        {
            if (TakeBack()) return true;
            switch (job)
            {
                case Job.Picking: EndPick(); return true;
                case Job.Importing: StopImport(); return true;
                case Job.Result: CloseResult(); Go(left.Prefix + modRow); return true;
            }
            return modRows.Count > modRow && modRows[modRow].kind == RowDex && DexBack();
        }

        void StartPick()
        {
            if (Busy || !ModsPossible) return;
            modRow = 0;
            picking = PcFilePicker.PickArchive(W("Add a mod"));
            pickingSince = Time.unscaledTime;
            job = Job.Picking;
            Go("pick");
        }

        // Back while the picker is open closes it. Its button lies where Add a mod was: the second click of a double click, or of somebody who does not see a slow picker coming, is not meant for it.
        void EndPick()
        {
            if (Time.unscaledTime - pickingSince < 1.5f) return;
            picking?.Cancel();
            job = Job.None;
            Go(left.Prefix + RowAdd);
        }

        // the picker closed: import what was chosen; no picker on this system: the newest archive (or folder) in the mods folder
        void PickDone()
        {
            var req = picking;
            picking = null;
            string path = req.Path;
            if (path == null && req.Problem != null)
            {
                path = NewestInDropFolder();
                if (path == null)
                {
                    importName = W("No mod chosen");
                    importProblem = req.Problem + " " + W("Put the mod's archive in {0} and choose Add a mod again.", DropFolder);
                    import = null;
                    PcPickedCopy.Forget();
                    ShowResult();
                    return;
                }
            }
            if (path == null)                                                                         // (cancelled)
            {
                if (job != Job.Picking) return;
                job = Job.None;
                Go(left.Prefix + RowAdd);
                return;
            }
            modRow = 0;
            StartImport(path);
        }

        static string NewestInDropFolder()
        {
            try
            {
                Directory.CreateDirectory(DropFolder);
                string best = null;
                DateTime when = DateTime.MinValue;
                foreach (var e in Directory.GetFileSystemEntries(DropFolder))
                {
                    var t = File.GetLastWriteTimeUtc(e);
                    if (Path.GetFileName(e).StartsWith(".") || t <= when || PcConvert.DataPlaces.IsMod(e)) continue;
                    best = e; when = t;
                }
                return best;
            }
            catch (Exception) { return null; }
        }

        void StartImport(string path, bool anyway = false)
        {
            // the name the download had (an archive's extensions and Nexus Mods' numbers off) until the import knows the mod
            string n = Path.GetFileName(path);
            for (int i = 0; i < 3 && Path.GetExtension(n).Length is int l && l > 1 && l <= 5; i++) n = Path.GetFileNameWithoutExtension(n);
            string t = PcConvert.ModImport.NexusName(n, out string v);
            importName = string.IsNullOrEmpty(v) ? t : t + " " + v;
            importProblem = dexProblem = null;
            askedBase = false;
            endedCopy = null;
            littleMemory = PcTarget.Phone && !anyway ? PcPhoneWays.TooLittleMemory(PcPhoneWays.ModMemory(path)) : null;
            if (littleMemory != null)
            {
                import = null;
                importProblem = W(littleMemory);
                endedCopy = path;
                ShowResult();
                return;
            }
            import = PcPrepare.ModImporter(PcMods.Vanilla, out importProblem);
            if (import == null) { ShowResult(); return; }
            import.AskBase = PcMods.Games.Count > 0;
            var imp = import;
            importThread = new Thread(() => imp.Run(path)) { IsBackground = true, Name = "Lustre mod import" };
            importThread.Start();
            UnityEngine.Debug.Log("[PcStartMenu] importing " + path + " for " + import.ForBase);
            job = Job.Importing;
            Go("stop");
        }

        void StopImport()
        {
            if (dexJob != null) dexJob.Cancel();
            else import?.Cancel();
        }

        void ShowResult()
        {
            job = Job.Result;
            Go("ok");
        }

        // however the result is left: the copy it offered to import again is done with
        void CloseResult()
        {
            if (endedCopy != null) { endedCopy = null; PcPickedCopy.Forget(); }
            dexAdded = false;
            job = Job.None;
        }

        float drawnAt;

        // Every frame, whatever the menu shows by now: a click or a button that reached it beside the open picker must not lose the file that was chosen.
        bool Picked()
        {
            if (picking == null || !picking.Done || Busy) return false;
            pickerClosed = Time.unscaledTime;
            if (Here_ != Part.Mods && picking.Path != null) Open(Part.Mods);
            PickDone();
            Draw();
            return true;
        }

        // every frame. True: nothing else happens in it
        bool ModsFrame()
        {
            if (Taking) return TakeFrame();
            if (dexPick != null) return DexPicking();
            OlderKnown();
            LostKnown();
            if (job != Job.Importing) return false;
            PcMainThread.Pump();                            // (the import's clip upgrade loads bundles on the main thread)
            if (import != null && import.WaitingForBase)
            {
                if (askedBase) return false;
                // the question shows: the cursor on the game whose file list the mod's own matches - else the one its name suggests ("Lumi ..." -> Luminescent)
                askedBase = true;
                string t = (import.Title ?? "").ToLowerInvariant();
                var gs = PcMods.Games;
                int guess = 0;
                for (int i = 0; i < gs.Count; i++)
                    if (t.Contains(gs[i].Id.Substring(0, Math.Min(4, gs[i].Id.Length))) || t.Contains(gs[i].Title.ToLowerInvariant())) guess = i + 1;
                if (import.SuggestedBase != null)
                    guess = import.SuggestedBase == PcMods.Vanilla ? 0 : Math.Max(0, gs.FindIndex(g => g.Id == import.SuggestedBase) + 1);
                Go("for " + guess);
                Draw();
                return true;
            }
            if (askedBase) { askedBase = false; Go("stop"); Draw(); }
            if (dexJob != null ? dexJob.Finished : import != null && import.Finished)
            {
                importThread?.Join();
                if (PcTarget.Phone) PcPickedCopy.Forget();
                // The loaded file lists can change even if the replacement keeps its mod ID.
                if (PcMods.Loaded != null && (import?.Now == PcConvert.ModImport.Phase.Done || dexJob?.Installed == true)) importedAfterLoad = true;
                if (dexJob != null)
                {
                    // (installed, and only its sources could not be noted down: added, and why the rest failed)
                    importProblem = dexJob.Installed ? DexSaid(dexJob.Summary) : Told(dexJob.Problem ?? dexJob.Summary);
                    dexProblem = dexJob.Installed ? dexJob.Problem : null;
                    dexAdded = dexJob.Installed && dexJob.Adding;
                    if (dexJob.Kept) importProblem += "\n\n" + W("What is finished is kept. Open National Dex again to go on, or to throw it away.");
                    if (dexJob.Problem != null && !dexJob.Installed) import = null;
                    if (dexJob.Installed)
                    {
                        PcNatDexJob.StartPlan = null;       // (the layer is current now: no start notice)
                        if (PcTarget.Phone) { PcPickedCopy.ForgetGames(); Array.Clear(dexPaths, 0, dexPaths.Length); }
                    }
                    // (the page behind the result: what was kept, to go on with it; or a phone's two ways once more)
                    if (dexJob.Installed) dexHere = false; else OpenDex();
                    dexJob = null;
                }
                PcMods.Rescan();
                ModsChanged();
                ReadUpdates();
                ShowResult();
                Draw();
                return true;
            }
            if (Time.unscaledTime - drawnAt > 0.1f) Draw();
            return false;
        }

        void JobPage()
        {
            drawnAt = Time.unscaledTime;
            if (job == Job.Picking)
            {
                Heading("down", W("Add a mod"), "", 0f);
                Paragraph(W("Choose the mod's archive in the file picker (.zip, .7z, .rar, .tar.gz, ...): a Switch mod for Brilliant Diamond v1.3.0, as you downloaded it."));
                Strip(W("Add a mod"), 24f);
                if (picking != null && picking.Copied > 0) BoxWords(W("Copying the file into Lustre: {0} MB", picking.Copied >> 20));
                BoxButtons((W("Back"), "pick", MenuLayer.Tone.Light, EndPick));
            }
            else if (job == Job.Result) ResultPage();
            else if (import != null && import.WaitingForBase)
            {
                Heading("puzzle", import.Title ?? importName, "", 0f);
                d.Say(new Rect(Bar.x + 14f, 124f, Bar.width - 28f, 66f), W("Which game is it for? (It changes textures, text or models, and has no code of its own.)") +
                    (import.SuggestedBase != null ? "\n" + W("Its list of the game's files matches {0}.", GameTitle(import.SuggestedBase)) : ""), 18.5f, Ink, TMPro.TextAlignmentOptions.TopLeft, true, 0.6f);
                var to = new List<(string, string)> { (PcMods.Vanilla, W("Brilliant Diamond")) };
                foreach (var g in PcMods.Games) to.Add((g.Id, g.Label));
                for (int i = 0; i < to.Count && i < 14; i++)
                {
                    var (id, title) = to[i];
                    var r = new Rect(Bar.x + i % 2 * 378f, 200f + i / 2 * 44f, 364f, 40f);
                    Button(r, W("For {0}", title), "for " + i, MenuLayer.Tone.Light, () => import.AnswerBase(id), "game");
                }
                Strip(W("Add a mod"), 24f);
                BoxButtons((W("Stop"), "stop", MenuLayer.Tone.Red, StopImport));
            }
            else WorkPage();
        }

        void WorkPage()
        {
            if (dexJob != null && DexWork()) { }
            else
            {
                float f = import != null && import.Total > 0 ? (float)import.Done / import.Total : 0f;
                if (import != null && (import.Now == PcConvert.ModImport.Phase.Copying || import.Now == PcConvert.ModImport.Phase.Done)) f = 1f;
                string phase = import?.Now switch
                {
                    PcConvert.ModImport.Phase.Checking => import.Total > 0 ? W("Unpacking the archive") : W("Reading the mod"),
                    PcConvert.ModImport.Phase.Indexing => W("Reading the game data"),
                    PcConvert.ModImport.Phase.Converting => W("Converting its files"),
                    PcConvert.ModImport.Phase.Copying => W("Copying its sound and movies"),
                    _ => "",
                };
                Heading("down", import?.Title ?? importName, W("Importing"), 0f);
                d.Tile("puzzle", Window.center.x - 50f, 176f, 100f, Look.Tile);
                d.Gauge(new Rect(Window.center.x - 240f, 320f, 480f, 20f), Mathf.Clamp01(f), Look.Top, Look.Tile);
                d.Say(new Rect(Window.center.x - 240f, 346f, 480f, 34f), Mathf.RoundToInt(f * 100f) + " %", 22f, Ink, TMPro.TextAlignmentOptions.Center);
                d.Say(new Rect(Window.center.x - 300f, 384f, 600f, 28f), phase + (import != null && import.Total > 0 ? "  -  " + W("{0} of {1}", import.Done, import.Total) : ""), 17.5f, Soft, TMPro.TextAlignmentOptions.Center);
            }
            Strip(W("Importing"), 24f);
            BoxWords(W(PcTarget.Phone ? PcPhoneWays.KeepOpen : "This can take a while. The menu waits until it is done."));
            BoxButtons((W("Stop"), "stop", MenuLayer.Tone.Red, StopImport));
        }

        void ResultPage()
        {
            bool ok = dexAdded || import != null && import.Now == PcConvert.ModImport.Phase.Done;
            string why = importProblem;
            if (import != null)
                lock (import.Errors)
                {
                    if (import.Errors.Count > 0) why = Told(import.Errors[0]);
                    else if (import.Now == PcConvert.ModImport.Phase.Cancelled) why = W("Import cancelled.");
                    else if (import.Warnings.Count > 0)
                    {
                        // (the importer's usual warnings in the game's language; anything else as it is)
                        var notes = new List<string>();
                        string shaderNote = import.ShaderFailures > 0 ? string.Format(PcConvert.ModImport.ShaderFailuresWarning, import.ShaderFailures) : null;
                        foreach (var x in import.Warnings)
                            notes.Add(x == PcConvert.ModImport.CodeWarning || x == PcConvert.ModImport.BaseWarning ? W(x) : x == shaderNote ? W(PcConvert.ModImport.ShaderFailuresWarning, import.ShaderFailures) : x);
                        why = string.Join("\n", notes);
                    }
                }
            if (dexProblem != null) why = dexProblem + (why != null ? "\n" + why : "");
            if (ok && !dexAdded && importName == "National Dex" && DexOlder() is { } older) why = (why != null ? why + "\n\n" : "") + older;
            string what = !ok || dexAdded ? "" : import.Code != null ? W("A game: it is offered on the main page (its saves are kept apart).")
                : import.Base == PcConvert.ModImport.CharacterPacks ? W("Its characters can now be chosen on the Characters page.") : W("Used whenever you play {0}.", GameTitle(import.Base));
            Heading("info", ok ? W("Mod added") : W("Not added"), "", 0f);
            Paragraph((import?.Title ?? importName) + "\n" + what + (why != null ? "\n\n" + why : ""));
            Strip(ok ? W("Mod added") : W("Not added"), 24f);
            void Again() { string copy = endedCopy; endedCopy = null; StartImport(copy, littleMemory != null); }
            var again = (W(littleMemory != null ? PcPhoneWays.Anyway : "Import again"), "again", MenuLayer.Tone.Blue, (Action)Again);
            var close = (W("OK"), "ok", endedCopy != null ? MenuLayer.Tone.Light : MenuLayer.Tone.Blue, (Action)(() =>
            {
                CloseResult();
                if (ok && !dexAdded)
                {
                    int at = modRows.FindIndex(x => x.mod != null && (x.mod.Title == import.Title || x.mod.Label == import.Title));
                    if (at >= 0) modRow = at;
                }
                Go(left.Prefix + modRow);
            }));
            if (endedCopy != null) BoxButtons(again, close);
            else BoxButtons(close);
        }
    }
}
#endif
