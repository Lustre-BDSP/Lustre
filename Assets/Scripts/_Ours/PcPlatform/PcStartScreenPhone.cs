#if !SWITCH
// PC platform layer: "Prepare for a phone", the last row of the start menu's Options tab. NOT shipped code. What is installed here - the game, mods, the National Dex, music - as files for a
// phone: a list with a tick for each (PcPhoneThings), which phone, the folder the files go into; then the progress, and what to copy where. What was made from is known since it was
// installed; only when it is gone it is asked for. The work is PcForPhone's, in a process of its own.
using System;
using System.Collections.Generic;
using System.IO;
using PcConvert;
using UnityEngine;
using static PcPlatform.PcMenuKit;
using static PcPlatform.PcStartMenuWords;

namespace PcPlatform
{
    public sealed partial class PcStartScreen
    {
        enum PhoneView { Choice, Folder, Work, Result }

        // a computer whose own game is prepared, and which can prepare one (a Mac: its shader libraries work)
        static bool PhonePossible => ModsPossible && (PcTarget.Phone || PcPrepare.CannotHere == null);

        PhoneView phoneView;
        string phone = PcForPhone.Ios, phoneNote;
        PcForPhone phoneJob;
        readonly Folders phoneFiles = new Folders();
        List<PcPhoneThing> phoneThings = new List<PcPhoneThing>();
        readonly Lines phoneList = new Lines { Prefix = "t ", Rows = 7, Area = Window, Bar = new Rect(1234f, 216f, 7f, 290f) };
        readonly Lines phoneMade = new Lines { Prefix = "m ", Rows = 7, Area = Window, Bar = new Rect(1234f, 128f, 7f, 252f) };
        PcPhoneThing phoneFor;                              // the folder being chosen is its game's (null: the one the files go into)
        PcFilePicker.Request phonePick;                     // ... or a mod's archive, in the system's picker
        bool phoneFits;                                     // the folder shown can be used

        bool PhoneBusy => phoneJob != null && !phoneJob.Finished;
        /// <summary>That row is the open one.</summary>
        bool OnPhone => Here_ == Part.Options && PhonePossible && groupAt == Groups().Count;

        void OpenPhone()
        {
            ForgetWays();
            if (PhoneBusy || PcTarget.Phone) return;
            phoneView = PhoneView.Choice;
            phoneNote = null;
            phoneList.First = 0;
            ReadPhone();
        }

        // (what was ticked by hand stays ticked)
        void ReadPhone(bool keep = false)
        {
            var before = keep ? phoneThings : new List<PcPhoneThing>();
            try { phoneThings = PcPhoneThings.Read(phone, PcForPhone.Folder(phone), dexFilled ? dexPaths : null); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { phoneThings = new List<PcPhoneThing>(); phoneNote = e.Message; }
            foreach (var t in phoneThings)
                if (before.Find(x => x.Key == t.Key) is PcPhoneThing had) t.Ticked = !t.Asks && (had.Ticked || had.Asks && t.Now != PcPhoneThing.State.Made);
            PcPhoneThings.Settle(phoneThings);
        }

        void PhoneRow(int row, bool open, float high)
        {
            var r = LeftRow(row, open, high);
            d.Tile("phone", r.x + 7f, r.center.y - 16f, 32f, Look.Tile);
            d.Say(new Rect(r.x + 49f, r.y, r.width - 58f, r.height), W(PcTarget.Phone ? "Add to Lustre" : "Prepare for a phone"), 20f, open ? Ink : Look.Ink);
            if (!PhoneBusy && !TakeBusy) Add(new Spot { Key = left.Prefix + row, At = r, Group = 0, Home = open, Enter = () => { if (groupAt != row) { groupAt = row; OpenPhone(); } }, A = () => Go(PcTarget.Phone ? "take" : phoneThings.Count > 0 ? phoneList.Prefix + 0 : "p 0") });
        }

        void PhonePage()
        {
            if (Taking) { TakePage(); return; }
            if (PcTarget.Phone) { AddToPhone(); return; }
            switch (phoneView)
            {
                case PhoneView.Folder: PhoneFolder(); break;
                case PhoneView.Work: PhoneWork(); break;
                case PhoneView.Result: PhoneResult(); break;
                default: PhoneChoice(); break;
            }
        }

        // a phone: the row's place holds the two ways to more (PcMenuTake)
        void AddToPhone()
        {
            Heading("phone", W("Add to Lustre"), "", 0f);
            Paragraph((PcPhoneWays.CanConvert ? W("There are two ways, and both give the same.") + "\n\n" + W("Convert here: this phone converts the mod's archive, as you downloaded it.") + "\n\n" : "") +
                W("Take files from a computer: Lustre there makes a file of each mod, the National Dex and music, and you copy them to this phone."));
            Strip(W("Add to Lustre"), 24f);
            Ways("", PcPhoneWays.CanConvert ? () => { modRow = RowAdd; Open(Part.Mods); Go("here"); } : (Action)null);
        }

        // ---- what is prepared

        void PhoneChoice()
        {
            string folder = PcForPhone.Folder(phone);
            Heading("phone", W("Prepare for a phone"), "", 0f);
            Setting(new Rect(Bar.x, 120f, Bar.width, 42f), W("Phone"), PcForPhone.Called(phone), false, "p 0", _ => { if (phonePick != null) return; phone = phone == PcForPhone.Ios ? PcForPhone.Android : PcForPhone.Ios; phoneNote = null; ReadPhone(); }, null);
            PlaceRow(new Rect(Bar.x, 164f, Bar.width, 42f), W("Files go to"), PcStartMenu.ShortPath(folder), false, "p 1", phonePick != null ? (Action)null : () => BrowsePhone(null, folder));
            phoneList.Count = phoneThings.Count;
            phoneList.Clamp();
            foreach (int i in phoneList.Shown()) ThingRow(i, new Rect(Bar.x, 213f + (i - phoneList.First) * 42f, Bar.width - (phoneThings.Count > phoneList.Rows ? 6f : 0f), 41f));
            Listed(phoneList);
            Strip(W("Prepare for a phone"), 24f);
            var wanted = phoneThings.FindAll(t => t.Wanted);
            long size = 0;
            foreach (var t in wanted) size += t.Size;
            d.Say(new Rect(Box.x + 24f, Box.y + 38f, Box.width - 48f, 50f), Told(phoneNote) ?? (phonePick != null ? W("Choose the mod's archive in the file picker.")
                : wanted.Count == 0 ? phoneThings.TrueForAll(t => t.Now == PcPhoneThing.State.Made) ? W("Everything is made already. Tick what you want to make again.") : W("Tick what your phone shall get. Each becomes a file of its own.")
                : W("{0} chosen, about {1}. What you play on this computer stays as it is, and you can stop at any time.", wanted.Count, SizeWords(size))), 17.5f,
                phoneNote != null ? RedInk : Ink, TMPro.TextAlignmentOptions.MidlineLeft, true, 0.6f);
            bool all = phoneThings.TrueForAll(t => t.Ticked || t.Asks);
            BoxButtons((W("Start"), "phone", MenuLayer.Tone.Blue, phonePick != null || wanted.Count == 0 ? (Action)null : StartPhone), (W(all ? "None" : "All"), "all", MenuLayer.Tone.Light, () =>
            {
                foreach (var t in phoneThings) t.Ticked = !all && !t.Asks;
                PcPhoneThings.Settle(phoneThings);
                phoneNote = null;
            }));
        }

        static string SizeWords(long n) => n >= 1_000_000_000 ? (n / 1e9).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " GB" : Math.Max(1, n / 1_000_000) + " MB";

        // one thing: its tick, its name, whether it is new, its size; what it is made from can be chosen anew with X
        void ThingRow(int i, Rect r)
        {
            var t = phoneThings[i];
            string key = phoneList.Prefix + i;
            d.Pic(new Rect(r.x, r.yMax, r.width, 1.5f), null, LineGrey);
            d.Tile(t.What == PcPhoneThing.Sort.Music ? "note" : t.What == PcPhoneThing.Sort.Dex ? "dna" : t.What != PcPhoneThing.Sort.Mod || t.Base == "" ? "game" : t.Base == ModImport.CharacterPacks ? "people" : "puzzle",
                r.x + 8f, r.center.y - 14f, 28f, t.On ? Look.Tile : Hex(0x8B98A5));
            d.Say(new Rect(r.x + 46f, r.y, 362f, r.height), t.Title, 18f, Ink, TMPro.TextAlignmentOptions.MidlineLeft, false, 0.7f);
            string state = t.Asks ? W(t.What == PcPhoneThing.Sort.Dex ? "choose its games" : "choose its file") : t.Forced ? W("needed") : W(t.Now switch { PcPhoneThing.State.New => "new", PcPhoneThing.State.Changed => "changed", _ => "made already" });
            d.Say(new Rect(r.x + 414f, r.y, 130f, r.height), state, 15.5f, t.Asks ? RedInk : t.Now == PcPhoneThing.State.Made && !t.Forced ? Soft : Hex(0x1F8450), TMPro.TextAlignmentOptions.MidlineRight, false, 0.6f);
            d.Say(new Rect(r.x + 552f, r.y, 132f, r.height), t.Measured ? SizeWords(t.Size) : W("about {0}", SizeWords(t.Size)), 15.5f, Soft, TMPro.TextAlignmentOptions.MidlineRight, false, 0.7f);
            d.Tick(r.xMax - 40f, r.center.y - 13f, 26f, t.Wanted);
            bool file = t.What != PcPhoneThing.Sort.Music;
            Add(new Spot
            {
                Key = key, At = r, Group = 1, Says = t.Asks ? "Select" : "On / Off", X = file ? () => ChooseSource(t) : (Action)null,
                A = phonePick != null ? (Action)null : () =>
                {
                    phoneNote = null;
                    if (t.Asks) { ChooseSource(t); return; }
                    t.Ticked = !t.Ticked;
                    PcPhoneThings.Settle(phoneThings);
                    if (t.Forced) phoneNote = PcSaid.Of("{0} stays chosen: another one that is ticked needs it.", t.Title);
                },
            });
        }

        void ChooseSource(PcPhoneThing t)
        {
            if (phonePick != null) return;
            phoneNote = null;
            if (t.What == PcPhoneThing.Sort.Dex) { ShowDex(null); return; }
            if (t.What != PcPhoneThing.Sort.Mod) { BrowsePhone(t, t.Sources.Length > 0 ? t.Sources[0] : null); return; }
            phoneFor = t;
            phonePick = PcFilePicker.PickArchive(t.Title);
        }

        void PhonePicked()
        {
            var req = phonePick;
            phonePick = null;
            pickerClosed = Time.unscaledTime;
            if (req.Path != null) { PcMods.KeepSource(phoneFor.Id, req.Path); ReadPhone(true); }
            else if (req.Problem != null) phoneNote = req.Problem;
            phoneFor = null;
        }

        // a folder: its name, where it is, a click to choose another
        void PlaceRow(Rect r, string name, string path, bool missing, string key, Action choose)
        {
            d.Pic(new Rect(r.x, r.yMax, r.width, 1.5f), null, LineGrey);
            d.Say(new Rect(r.x + 12f, r.y, 210f, r.height), name, 19f, Ink);
            d.Icon("folder", r.xMax - 34f, r.center.y - 11f, 22f, Hex(0xE0A93A));
            d.Say(new Rect(r.x + 230f, r.y, r.width - 274f, r.height), PathEnd(path, 56), 17f, missing ? RedInk : Hex(0x3A4350), TMPro.TextAlignmentOptions.MidlineRight, false, 0.7f);
            Add(new Spot { Key = key, At = r, Group = 1, A = choose, Says = "Change" });
        }

        // (a path's end says more than its beginning)
        static string PathEnd(string path, int length) => path.Length <= length ? path : "…" + path.Substring(path.Length - length + 1);

        void StartPhone()
        {
            string folder = PcForPhone.Folder(phone);
            phoneNote = PcForPhone.Problem(phone, folder, phoneThings) ?? (phoneThings.Find(t => t.Forced && t.Asks) is PcPhoneThing lacks ? PcSaid.Of("{0} is needed too, and its file is not known: choose it in the list.", lacks.Title) : null);
            if (phoneNote != null) return;
            phoneJob = PcForPhone.Start(phone, folder, phoneThings);
            phoneView = phoneJob.Finished ? PhoneView.Result : PhoneView.Work;
            Go(phoneJob.Finished ? "ok" : "stop");
        }

        // ---- choosing a folder

        void BrowsePhone(PcPhoneThing game, string from)
        {
            phoneFor = game;
            phoneFiles.Accepts = p => game != null && NupFile.Is(p);
            while (!string.IsNullOrEmpty(from) && !Directory.Exists(from)) from = Path.GetDirectoryName(from);
            phoneView = PhoneView.Folder;
            OpenPhoneFolder(string.IsNullOrEmpty(from) ? Folders.Home : from);
        }

        void OpenPhoneFolder(string folder)
        {
            phoneFiles.Open(folder);
            LookAtPhoneFolder();
            Go(phoneFits && phoneFor != null ? "use" : phoneFiles.Entries.Count > 0 ? "f 0" : phoneFits ? "use" : "up");
        }

        void LookAtPhoneFolder() => phoneFits = phoneFiles.Dir != null && (phoneFor == null || PcPrepare.FindData(phoneFiles.Dir, out _) != null);

        void PhoneFolderUp()
        {
            int at = phoneFiles.Up();
            LookAtPhoneFolder();
            Go("f " + at);
        }

        void UsePhoneFolder(string path)
        {
            string wrong = null;
            if (phoneFor != null) wrong = PcForPhone.SetDump(phoneFor.Id == "pearl", path); else PcForPhone.SetFolder(phone, path);
            ReadPhone(phoneFor != null);
            LeavePhoneFolder();
            phoneNote = wrong;
        }

        void LeavePhoneFolder()
        {
            phoneView = PhoneView.Choice;
            phoneNote = null;
            Go(phoneFor == null ? "p 1" : phoneList.Prefix + Math.Max(0, phoneThings.FindIndex(t => t.Key == phoneFor.Key)));
            phoneFor = null;
        }

        void PhoneFolder()
        {
            string what = phoneFor != null ? phoneFor.Title : W("Files go to");
            Heading("folder", phoneFiles.Name, what, 0f);
            if (phoneFiles.Entries.Count == 0) Paragraph(phoneFiles.Problem ?? (phoneFits ? W("Choose Use folder.") : W("No matching files or folders.")));
            DrawFolders(phoneFiles, item => { if (Directory.Exists(item)) OpenPhoneFolder(item); else UsePhoneFolder(item); });
            Strip(what, 24f);
            BoxWords(phoneFiles.Entries.Count > 0 && phoneFiles.Problem != null ? phoneFiles.Problem : phoneFor == null ? W("Choose the folder the files go into.")
                : phoneFits ? W("This folder is a copy of this game.") : W("Your own copy of the game: the folder that holds exefs and romfs, or a .nup file."));
            var buttons = new List<(string, string, MenuLayer.Tone, Action)>();
            if (phoneFits) buttons.Add((W("Use folder"), "use", MenuLayer.Tone.Blue, () => UsePhoneFolder(phoneFiles.Dir)));
            buttons.Add((W("Up one level"), "up", MenuLayer.Tone.Light, phoneFiles.Dir == null ? null : PhoneFolderUp));
            buttons.Add((W("Home folder"), "home", MenuLayer.Tone.Light, () => OpenPhoneFolder(Folders.Home)));
            buttons.Add((W("Drives"), "drives", MenuLayer.Tone.Light, () => OpenPhoneFolder(null)));
            BoxButtons(buttons.ToArray());
        }

        // ---- while it runs, and what it made

        void PhoneWork()
        {
            var job = phoneJob;
            float f = Mathf.Clamp01(job.Share);
            Heading("phone", W("Preparing for {0}", PcForPhone.Called(job.Phone)), "", 0f);
            var thing = job.Things.Count > 0 ? job.Things[Mathf.Clamp(job.AtThing, 0, job.Things.Count - 1)] : null;
            d.Tile("phone", Window.center.x - 50f, 136f, 100f, Look.Tile);
            if (thing != null) d.Say(new Rect(Window.center.x - 330f, 246f, 660f, 32f), (job.Things.Count > 1 ? W("{0} of {1}", job.AtThing + 1, job.Things.Count) + "  -  " : "") + thing.Title, 21f, Ink, TMPro.TextAlignmentOptions.Center, false, 0.6f);
            d.Gauge(new Rect(Window.center.x - 240f, 294f, 480f, 20f), f, Look.Top, Look.Tile);
            d.Say(new Rect(Window.center.x - 240f, 320f, 480f, 34f), Mathf.FloorToInt(f * 100f) + " %", 22f, Ink, TMPro.TextAlignmentOptions.Center);
            string phase = thing == null || thing.What is PcPhoneThing.Sort.Game or PcPhoneThing.Sort.Edition ? PcFirstRun.PhaseWords(job.Now)
                : job.Now == PcPrepare.Phase.Converting ? "Converting its files" : job.Now == PcPrepare.Phase.Copying ? "Putting it into its file" : "";
            d.Say(new Rect(Window.center.x - 330f, 358f, 660f, 28f), job.Stopping ? W("Stopping...") : (phase == "" ? "" : W(phase)) + (job.Total > 0 ? "  -  " + W("{0} of {1}", job.Done, job.Total) : ""), 17.5f, Soft, TMPro.TextAlignmentOptions.Center);
            if (job.Shaders > 0 && !job.Stopping) d.Say(new Rect(Window.center.x - 330f, 386f, 660f, 26f), W("Shaders: {0} of {1}", job.ShadersDone, job.Shaders), 17.5f, Soft, TMPro.TextAlignmentOptions.Center);
            Strip(W("Prepare for a phone"), 24f);
            BoxWords(W("Please leave Lustre open. You can stop at any time: the next time it goes on from there."));
            BoxButtons((W("Stop"), "stop", MenuLayer.Tone.Red, job.Stopping ? null : job.Stop));
        }

        void PhoneResult()
        {
            var job = phoneJob;
            Strip(W("Prepare for a phone"), 24f);
            if (job.Failure != null && job.Files.Count == 0 && job.Problems.Count == 0)
            {
                Heading("info", W("Not finished"), "", 0f);
                Paragraph(Told(job.Failure));
                BoxButtons((W("OK"), "ok", MenuLayer.Tone.Blue, LeavePhoneResult));
                return;
            }
            bool ios = job.Phone == PcForPhone.Ios;
            Heading("phone", W(job.Files.Count == 0 || job.Failure != null ? "Not finished" : ios ? "Ready for your iPhone" : "Ready for your Android phone"), "", 0f);
            // what did not work first, then the files
            var lines = new List<(string name, string after, bool bad)>();
            foreach (var (title, why) in job.Problems) lines.Add((title + ": " + Told(why), "", true));
            long all = 0;
            foreach (var (file, size, whole) in job.Files)
            {
                all += size;
                lines.Add((Path.GetFileName(file) + (whole != null ? "   " + W("(a phone without {0}: that one instead)", Path.GetFileName(whole)) : ""), SizeWords(size), false));
            }
            phoneMade.Rows = job.Failure != null ? 6 : 7;
            phoneMade.Count = lines.Count;
            phoneMade.Clamp();
            foreach (int i in phoneMade.Shown())
            {
                var (name, after, bad) = lines[i];
                var r = new Rect(Bar.x, 124f + (i - phoneMade.First) * 36f, Bar.width - (lines.Count > phoneMade.Rows ? 6f : 0f), 35f);
                d.Pic(new Rect(r.x, r.yMax, r.width, 1.5f), null, LineGrey);
                d.Icon(bad ? "info" : "file", r.x + 8f, r.center.y - 11f, 22f, bad ? RedInk : Look.Tile);
                d.Say(new Rect(r.x + 40f, r.y, r.width - (bad ? 50f : 140f), r.height), name, 17f, bad ? RedInk : Ink, TMPro.TextAlignmentOptions.MidlineLeft, false, 0.55f);
                if (!bad) d.Say(new Rect(r.xMax - 96f, r.y, 86f, r.height), after, 16f, Soft, TMPro.TextAlignmentOptions.MidlineRight);
                if (lines.Count > phoneMade.Rows) Add(new Spot { Key = phoneMade.Prefix + i, At = r, Group = 1 });
            }
            Listed(phoneMade);
            if (job.Files.Count > 0 || job.Failure != null)
                d.Say(new Rect(Bar.x + 14f, job.Failure != null ? 348f : 388f, Bar.width - 28f, job.Failure != null ? 156f : 122f), (job.Failure != null ? Told(job.Failure) + (job.Files.Count > 0 ? "\n" : "") : "") + (job.Files.Count == 0 ? "" : W("Copy these files to your phone, in any order.") + " " + W(ios
                    ? "Connect the iPhone with its cable and put them into Lustre's folder. Mac: Finder, your iPhone, Files, Lustre. Windows: Apple Devices or iTunes, File Sharing, Lustre. Then open Lustre on the iPhone: it finds them."
                    : "Connect the phone with its cable and put them into Download. Then open Lustre on the phone and choose them one after the other: on its first page, or under Mods with Take files from a computer.")),
                    18f, Ink, TMPro.TextAlignmentOptions.TopLeft, true, 0.6f);
            BoxWords(W("They are in {0}", PathEnd(PcStartMenu.ShortPath(job.Target), 60)) + (all > 0 ? "  (" + SizeWords(all) + ")" : ""));
            BoxButtons((W("OK"), "ok", MenuLayer.Tone.Blue, LeavePhoneResult), (W("Open the folder"), "folder", MenuLayer.Tone.Light, () => Application.OpenURL(new Uri(job.Target).AbsoluteUri)));
        }

        void LeavePhoneResult()
        {
            phoneJob = null;
            OpenPhone();
            Go("phone");
        }

        // B on this page: true when it meant something here
        bool PhoneBack()
        {
            if (TakeBack()) return true;
            switch (phoneView)
            {
                case PhoneView.Work: phoneJob.Stop(); return true;
                case PhoneView.Result: LeavePhoneResult(); return true;
                case PhoneView.Folder: LeavePhoneFolder(); return true;
                case PhoneView.Choice when phonePick != null: phonePick.Cancel(); phonePick = null; phoneFor = null; return true;
            }
            return false;
        }

        // every frame. True: nothing else happens in it
        bool PhoneFrame()
        {
            if (Taking) return TakeFrame();
            if (phonePick != null && phonePick.Done) { PhonePicked(); Draw(); return true; }
            if (!PhoneBusy) return false;
            phoneJob.Look();
            if (phoneJob.Finished)
            {
                phoneView = PhoneView.Result;
                phoneMade.First = 0;
                Go("ok");
                Draw();
                return true;
            }
            if (Time.unscaledTime - drawnAt > 0.2f) { drawnAt = Time.unscaledTime; Draw(); }
            return false;
        }
    }
}
#endif
