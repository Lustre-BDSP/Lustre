#if !SWITCH
// PC platform layer: the Multiplayer menu's Players and Profiles pages. NOT shipped code.
//   Players  - left: this session, the players remembered (MpKnownPlayers), invites (MpTalk), this player's id; right: the open one.
//   Profiles - left: Save as a new profile, and the profiles (MpProfiles, at most 10); right: the settings of the open one; below: Load / Save over / Rename / Delete.
using System;
using System.Collections.Generic;
using System.Linq;
using Dpr.UI;
using Udpr.Multiplayer;
using UnityEngine;
using static PcPlatform.PcMenuKit;
using static PcPlatform.PcStartMenuWords;

namespace PcPlatform
{
    public sealed partial class PcMultiplayerScreen
    {
        const int Present = 0, Remembered = 1, Invites = 2, MyId = 3;
        int playersRow;
        int player = -1;                                    // of the players remembered: the chosen one
        readonly List<string> knownOrder = new List<string>();      // ... as listed (the newest first; nothing moves while the page is open)
        readonly Lines knownLines = new Lines { Prefix = "k ", Rows = 7, Area = Window, Bar = new Rect(1234f, 124f, 7f, 378f) };

        void OrderKnown()
        {
            knownOrder.Clear();
            knownOrder.AddRange(MpKnownPlayers.All.OrderByDescending(e => e.Date, StringComparer.Ordinal).Select(e => e.Id));
            player = -1;
        }

        void PlayersPage()
        {
            var s = MpSession.Current;
            var known = MpKnownPlayers.All.ToDictionary(e => e.Id);
            knownOrder.RemoveAll(id => !known.ContainsKey(id));
            foreach (string id in known.Keys) if (!knownOrder.Contains(id)) knownOrder.Add(id);
            if (player >= knownOrder.Count) player = -1;
            var invite = MpTalk.Pending;
            void Entry(int i, string glyph, string name, string value)
            {
                var r = new Rect(LeftPanel.x + 13f, LeftPanel.y + 13f + i * 54f, LeftPanel.width - 26f, 53f);
                bool open = i == playersRow;
                if (open) Chosen(r); else d.Pic(new Rect(r.x, r.yMax - 1f, r.width, 1f), null, new Color(1f, 1f, 1f, 0.35f));
                d.Tile(glyph, r.x + 8f, r.y + 10f, 32f, Look.Tile);
                d.Say(new Rect(r.x + 50f, r.y, r.width - 120f, r.height), W(name), 20f, open ? Ink : Look.Ink);
                d.Say(new Rect(r.xMax - 70f, r.y, 58f, r.height), value, 18f, open ? Soft : Look.Ink, TMPro.TextAlignmentOptions.MidlineRight);
                Add(new Spot { Key = "p " + i, At = r, Group = 0, Home = open, Enter = () => { if (playersRow != i) { playersRow = i; note = null; } },
                    A = i == Invites && open && invite != null ? () => Reply(invite, true) : null, Says = "Accept" });
            }
            Entry(Present, "people", "In this session", s != null ? s.Members.Count.ToString() : "");
            Entry(Remembered, "person", "Remembered players", knownOrder.Count > 0 ? knownOrder.Count.ToString() : "");
            Entry(Invites, "vs", "Invites", invite != null ? "1" : "");
            Entry(MyId, "tag", "Your player id", "");
            d.Sheet(Window);
            switch (playersRow)
            {
                case Present:
                    Heading("people", W("In this session"), s == null || s.Members.Count == 0 ? "" : s.IsHost ? Of(s.Members.Count, Mathf.Max(s.Members.Count, s.MaxPlayers)) : W("{0} players", s.Members.Count));
                    if (s == null || s.Members.Count == 0) Paragraph(W("You are in no session. Host one, or join one."));
                    else MemberRows(s, 126f);
                    Strip(W("In this session"), 24f);
                    BoxWords(note ?? (s == null || s.Members.Count == 0 ? "" : MemberWords()), true);
                    break;
                case Remembered: KnownWindow(known); break;
                case Invites: InviteWindow(invite); break;
                default: IdWindow(); break;
            }
        }

        void KnownWindow(Dictionary<string, MpKnownPlayers.Entry> known)
        {
            Heading("person", W("Remembered players"), knownOrder.Count > 0 ? knownOrder.Count.ToString() : "");
            if (knownOrder.Count == 0) Paragraph(W("Players you allow or block when they want to join appear here."));
            knownLines.Count = knownOrder.Count;
            knownLines.Clamp();
            foreach (int i in knownLines.Shown())
            {
                int k = i;
                var e = known[knownOrder[i]];
                var r = new Rect(Bar.x, 124f + (i - knownLines.First) * 54f, Bar.width, 53f);
                if (player == i) Chosen(r);
                Person(r, Colour(e.Id), MpText.Show(e.Name), e.Date + " · " + MpIdentity.Short(e.Id), 130f);
                d.Pill(new Rect(r.xMax - 110f, r.center.y - 12f, 98f, 24f), W(e.Blocked ? "Blocked" : "Allowed"), e.Blocked ? Hex(0xD2352A) : Hex(0x3E9C5E), 15f);
                Line(r);
                Add(new Spot { Key = knownLines.Prefix + i, At = r, Group = 1, Home = player == i, Enter = () => { if (player != k) { player = k; note = null; } }, A = () => Go(e.Blocked ? "b allow" : "b block"), Says = "Choose" });
            }
            Listed(knownLines);
            if (player < 0)
            {
                Strip(W("Remembered players"), 24f);
                BoxWords(W("Allowed: joins at once. Blocked: always refused. Forget: asks again."), true);
                return;
            }
            var p = known[knownOrder[player]];
            Strip(MpText.Show(p.Name), 24f);
            BoxWords(note ?? W("Allowed: joins at once. Blocked: always refused. Forget: asks again."));
            void Put(MpKnownPlayers.Outcome o)
            {
                if (o == MpKnownPlayers.Outcome.Saved) { note = null; Done(); return; }
                Beep();
                Note(W(o == MpKnownPlayers.Outcome.Full ? "The list is full of blocked players." : "This could not be saved: it holds until you quit. Make the game's folder writable."), null);
                noteOf = null;                              // (the pressed button is gone, the word stays)
            }
            BoxButtons((W("Allow"), "b allow", MenuLayer.Tone.Blue, p.Blocked ? () => Put(MpKnownPlayers.Allow(p.Id, p.Name)) : (Action)null),
                (W("Block"), "b block", MenuLayer.Tone.Red, p.Blocked ? (Action)null : () => Put(MpKnownPlayers.Block(p.Id, p.Name))),
                (W("Forget"), "b forget", MenuLayer.Tone.Light, () =>
                {
                    MpKnownPlayers.Remove(p.Id, out bool kept);
                    Put(kept ? MpKnownPlayers.Outcome.Saved : MpKnownPlayers.Outcome.NotSaved);
                    player = -1;
                    Go("k 0");
                }));
        }

        static int Colour(string id) => id.Length > 0 ? id[id.Length - 1] : 0;

        // The open invite: A accepts, B says no - on its row and on its buttons. A press that came too early was not meant for it: the wait starts over,
        // so a button pressed again and again answers nothing (one held down doesn't count as pressed).
        MpDeal.Invitation Answerable => Tab == Players && playersRow == Invites && MpTalk.Pending is MpDeal.Invitation i && Settled(i) && (Here?.Key == "p " + Invites || Here?.Group == 1) ? i : null;

        void Reply(MpDeal.Invitation invite, bool yes)
        {
            if (!Settled(invite)) { shownAt = Time.unscaledTime; Beep(); return; }
            if (MpTalk.Pending != invite || !MpTalk.Choose(invite, yes)) { Beep(); return; }
            Done();
            note = yes ? W("Accepted. It starts when you close the menu.") : null;
            noteOf = null;
        }

        void InviteWindow(MpDeal.Invitation invite)
        {
            Heading("vs", W("Invites"), "");
            See(invite);
            Strip(W("Invites"), 24f);
            BoxWords(note ?? W("An invite you accept starts when you close the menu."), true);
            if (invite == null) { Paragraph(W("Nobody has invited you to a battle or a trade.")); return; }
            var r = new Rect(Bar.x, 130f, Bar.width, 60f);
            Chosen(r);
            Person(r, invite.From, MpText.Show(MpWorld.NameOf(invite.From) ?? "?"), W(invite.Kind == MpDeal.Kind.Trade ? "Trade" : invite.Kind == MpDeal.Kind.Team ? "Team up" : invite.Mode == MpDeal.Mode.Double ? "Double Battle" : "Single Battle"), 230f);
            float top = PcTarget.Phone ? 5f : 13f;                       // (a finger needs more than a pointer)
            Button(new Rect(r.xMax - 212f, r.y + top, 96f, 60f - 2f * top), W("Accept"), "yes " + invite.Id, MenuLayer.Tone.Blue, () => Reply(invite, true), null, 17f);
            Button(new Rect(r.xMax - 106f, r.y + top, 94f, 60f - 2f * top), W("Decline"), "no " + invite.Id, MenuLayer.Tone.Light, () => Reply(invite, false), null, 17f);
        }

        void IdWindow()
        {
            string id = MpIdentity.Short(MpIdentity.Mine.Id);
            Heading("tag", W("Your player id"), "");
            CodeField(new Rect(Bar.x, 134f, Bar.width - 80f, 50f), id, 25f);
            Button(new Rect(Bar.xMax - 66f, 134f, 66f, 49f), W("Copy"), "copy", MenuLayer.Tone.Blue, () => { GUIUtility.systemCopyBuffer = id; Note(W("Copied.")); });
            Paragraph(W("Hosts recognise you by it. When you join someone for the first time, read it to them, so that they know it is you."), 204f);
            Strip(W("Your player id"), 24f);
            BoxWords(note ?? W("It stays the same for as long as you keep Lustre's folder."), true);
        }

        // ------------------------------------------------------------------ the profiles

        int profile = -1;                                   // -1: Save as a new profile

        void ProfilesPage()
        {
            var list = MpProfiles.All;
            if (profile >= list.Count) profile = list.Count - 1;
            void Entry(int i, string glyph, string words)
            {
                var r = new Rect(LeftPanel.x + 13f, LeftPanel.y + 13f + (i + 1) * 50f, LeftPanel.width - 26f, 49f);
                bool open = i == profile;
                if (open) Chosen(r); else d.Pic(new Rect(r.x, r.yMax - 1f, r.width, 1f), null, new Color(1f, 1f, 1f, 0.35f));
                d.Tile(glyph, r.x + 8f, r.y + 9f, 31f, Look.Tile);
                d.Say(new Rect(r.x + 50f, r.y, r.width - 60f, r.height), words, 20f, open ? Ink : Look.Ink);
                Add(new Spot { Key = "f " + i, At = r, Group = 0, Home = open, Enter = () => { if (profile != i) { profile = i; note = null; } }, A = i < 0 ? list.Count < MpProfiles.MaxProfiles ? SaveNew : (Action)null : () => Go("b load"), Says = i < 0 ? null : "Choose" });
            }
            Entry(-1, "down", W("Save as a new profile"));
            for (int i = 0; i < list.Count; i++) Entry(i, "folder", MpText.Show(list[i].Name));

            var shows = profile < 0 ? edit : list[profile].Settings;
            d.Sheet(Window);
            Heading(profile < 0 ? "antenna" : "folder", profile < 0 ? W("The Host page's settings") : MpText.Show(list[profile].Name), "");
            void Two(int row, string a, string av, string b, string bv)
            {
                float y = 128f + row * 72f, wide = (Bar.width - 32f) / 2f;
                if (a != null) Fact(new Rect(Bar.x + 6f, y, wide, 60f), W(a), av);
                if (b != null) Fact(new Rect(Bar.x + 26f + wide, y, wide, 60f), W(b), bv);
            }
            Two(0, "Session name", shows.Name.Length > 0 ? MpText.Show(shows.Name) : W("Your name"), "Port", shows.Port.ToString());
            Two(1, "Password", W(shows.HasPassword ? "Set" : "Not set"), PcTarget.LanList ? "On the LAN" : null, W(shows.Lan ? "Visible" : "Hidden"));
            Two(2, "Players", shows.MaxPlayers.ToString(), "Cheats", W(shows.Cheats ? "Allowed" : "Not allowed"));
            Two(3, "Boosts", W(shows.Boosts ? "Allowed" : "Not allowed"), null, null);

            if (profile < 0)
            {
                Strip(W("Save as a new profile"), 24f);
                bool full = list.Count >= MpProfiles.MaxProfiles;
                BoxWords(note ?? W(full ? "There are 10 profiles. Delete one first." : "Keeps the Host page's settings under a name, to bring them back later."));
                BoxButtons((W("Save"), "b new", MenuLayer.Tone.Blue, full ? (Action)null : SaveNew));
                return;
            }
            int at = profile;
            string name = list[at].Name;
            Strip(MpText.Show(name), 24f);
            BoxWords(note ?? W("Load brings these settings to the Host page. Save over puts the Host page's settings here."));
            BoxButtons((W("Load"), "b load", MenuLayer.Tone.Blue, () => { edit = list[at].Settings.Copy(); Keep(); Done(); Note(W("Loaded into the Host page.")); }),
                (W(asked == "b over" ? "Sure?" : "Save over"), "b over", asked == "b over" ? MenuLayer.Tone.Red : MenuLayer.Tone.Light, () =>
                {
                    if (!Sure("b over")) return;
                    MpProfiles.Overwrite(at, edit);
                    Written(!MpProfiles.SaveFailed, W("Saved."), null);
                }),
                (W("Rename"), "b name", MenuLayer.Tone.Light, () => Ask(W("Profile name"), name, MpProfiles.MaxProfileName, SoftwareKeyboard.KeyboardMode.LanguageSet1, false,
                    t => Written(MpProfiles.Rename(at, t), null, "That name is taken."))),
                (W(asked == "b delete" ? "Sure?" : "Delete"), "b delete", asked == "b delete" ? MenuLayer.Tone.Red : MenuLayer.Tone.Light, () =>
                {
                    if (!Sure("b delete")) return;
                    MpProfiles.Delete(at);
                    profile = Mathf.Min(at, MpProfiles.All.Count - 1);
                    Go("f " + profile);
                    Written(!MpProfiles.SaveFailed, null, null);
                }));
        }

        void SaveNew() => Ask(W("Profile name"), "", MpProfiles.MaxProfileName, SoftwareKeyboard.KeyboardMode.LanguageSet1, false, t =>
        {
            bool done = MpProfiles.Add(t, edit);
            if (done) { profile = MpProfiles.All.Count - 1; Go("f " + profile); }
            Written(done, null, "That name is taken.");
        });

        // what the profiles' file said to a change
        void Written(bool done, string words, string refused)
        {
            if (done) { Done(); note = words; noteOf = Cursor; return; }
            Beep();
            Note(W(MpProfiles.LastChangeNotSaved || refused == null ? "This could not be saved. Make the game's folder writable." : refused));
        }
    }
}
#endif
