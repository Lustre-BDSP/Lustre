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
        enum DexView { Sources, Files, Review, Help }

        DexView dexView;
        readonly string[] dexPaths = new string[PcNatDexJob.Titles.Length];
        readonly Folders dexFiles = new Folders();
        PcNatDexJob dexJob;
        string dexProblem;
        bool dexFilled, dexKept;                            // (kept: "Forget" could not change the settings file, the page says so)
        int dexFirst;                                       // the first slot with a row: 1 when the import takes Luminescent from the installed mod, else 0
        int dexSlot;

        void OpenDex()
        {
            if (!dexFilled)          // (the remembered folders that still match; once: "Clear source" is the player's word)
            {
                dexFilled = true;
                var saved = PcNatDexJob.SavedMatching();
                for (int i = 0; i < dexPaths.Length; i++) dexPaths[i] = saved[i];
            }
            string lumi = PcNatDexJob.Luminescent();
            if (lumi != null) dexPaths[0] = lumi;
            else if (dexFirst > 0) dexPaths[0] = null;      // (the installed mod changed meanwhile)
            dexFirst = lumi != null ? 1 : 0;
            dexView = DexView.Sources;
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
            if (dexView == DexView.Sources) return false;
            if (dexView == DexView.Files && Here?.Group == 1 && dexFiles.Dir != null) { Go("f " + dexFiles.Up()); return true; }
            bool files = dexView == DexView.Files;
            OpenDex();
            Go(files ? "x " + (dexSlot - dexFirst) : "l " + modRow);
            return true;
        }

        void DexPage()
        {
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
                default: DexSources(); break;
            }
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
                : W("Pokémon, forms and animations of the newer games, out of your own copies of them. Choose at least one."));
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
            Go("f 0");
        }

        void DexChoose(string path)
        {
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
            BoxWords(dexFiles.Problem ?? (valid != null ? W("This folder is a copy of this game.") : W("Open the folder of your own copy of this game.")));
            var buttons = new List<(string, string, MenuLayer.Tone, Action)>();
            if (valid != null) buttons.Add((W("Use folder"), "use", MenuLayer.Tone.Blue, () => DexChoose(valid)));
            buttons.Add((W("Up one level"), "up", MenuLayer.Tone.Light, dexFiles.Dir == null ? null : () => Go("f " + dexFiles.Up())));
            buttons.Add((W("Home folder"), "home", MenuLayer.Tone.Light, () => { dexFiles.Open(Folders.Home); Go("f 0"); }));
            buttons.Add((W("Drives"), "drives", MenuLayer.Tone.Light, () => { dexFiles.Open(null); Go("f 0"); }));
            if (dexPaths[dexSlot] != null) buttons.Add((W("Clear source"), "clear", MenuLayer.Tone.Red, () => DexChoose(null)));
            BoxButtons(buttons.ToArray());
        }

        void DexReview()
        {
            Heading("dna", "National Dex", dexPaths[5] != null ? W("With Mega Evolution") : "", 0f);
            string summary = W("This replaces the previous National Dex selection. It needs up to {0} GB of free room.",
                (PcConvert.DataDisk.NationalDex(dexPaths) / 1e9).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)) + "\n";
            for (int i = dexFirst; i < dexPaths.Length; i++) if (dexPaths[i] != null) summary += "\n" + PcNatDexJob.Titles[i] + ":  " + Path.GetFileName(dexPaths[i].TrimEnd('/', '\\'));
            Paragraph(summary);
            Strip(W("Import"), 24f);
            BoxWords(W("Please keep these games afterwards: a later version of Lustre can need them again to improve the National Dex."));
            BoxButtons((W("Import"), "go", MenuLayer.Tone.Blue, StartDex), (W("Back"), "back", MenuLayer.Tone.Light, () => { OpenDex(); Go("review"); }));
        }

        void DexHelp()
        {
            Heading("info", "National Dex", W("Help"), 0f);
            Paragraph((dexFirst > 0 ? "Select at least one source game. Luminescent comes from the installed mod." :
                "Select the original Luminescent folder, then at least one source game. After importing Luminescent once more in Mods, its folder is no longer needed.") + " For Switch choose the folder containing romfs. For 3DS choose a decrypted image or RomFS folder.\n\nImport first shows your choices once more. Let's Go adds Mega rules. Choose Legends Z-A for additional forms and Ultra Sun for Primal effects. All selections install together.\n\nRemember folders (a Lustre extension, on by default) keeps the folders of a finished import in this computer's settings only, so that a newer Lustre can update the National Dex by itself at start. Forget saved folders removes them.", 132f, 18.5f);
            Strip(W("Help"), 24f);
            BoxButtons((W("Back"), "back", MenuLayer.Tone.Light, () => { OpenDex(); Go("help"); }));
        }

        void StartDex()
        {
            importName = "National Dex";
            dexProblem = null;
            import = PcNatDexJob.NewImporter(out importProblem);
            dexView = DexView.Sources;
            if (import == null || !HasLumi)
            {
                import = null;
                importProblem = importProblem ?? "Install Luminescent Platinum first.";
                ShowResult();
                return;
            }
            dexJob = new PcNatDexJob(dexPaths, import);
            askedBase = false;
            importThread = new Thread(dexJob.Run) { IsBackground = true, Name = "National Dex import" };
            importThread.Start();
            job = Job.Importing;
            Go("stop");
        }
    }
}
#endif
