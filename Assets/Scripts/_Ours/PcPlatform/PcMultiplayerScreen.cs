#if !SWITCH
// PC platform layer: the Multiplayer menu, from the X menu's Multiplayer item (PcStartMenu.OpenMultiplayer). NOT shipped code.
//   Host     - left: how this player hosts (MpHostSettings) and Start / Stop hosting; right: the join code, a joiner waiting for an answer, who is in the session.
//   Join     - PcMultiplayerScreenJoin.cs: with a code, a session on this network, or one joined before.
//   Players  - PcMultiplayerScreenPlayers.cs: who is in the session, the players remembered, invites, this player's id.
//   Profiles - there too: up to 10 sets of the Host page's settings under names.
// The settings are kept when the page is left (and by hosting with them). The rules of docs/MULTIPLAYER_SECURITY.md that this page carries: the LAN's port is open only while the Join page is shown
// (ListenLan); a password never goes further than the keyboard's answer - its key is made at once (MpHostSettings.SetPassword), the text dropped; an Allow is remembered for good, so an answer goes to the
// joiner on the screen and to nobody who has just taken their place (Settled); a mute is for this session.
using System;
using System.Collections.Generic;
using Dpr.UI;
using Udpr.Multiplayer;
using UnityEngine;
using static PcPlatform.PcMenuKit;
using static PcPlatform.PcStartMenuWords;

namespace PcPlatform
{
    public sealed partial class PcMultiplayerScreen : PcMenuScreen
    {
        const int Host = 0, Join = 1, Players = 2, Profiles = 3;
        static readonly (string, Theme)[] tabs = { ("antenna", Teal), ("door", Violet), ("people", Orange), ("folder", Purple) };
        static readonly string[] names = { "Host", "Join", "Players", "Profiles" };
        static int lastTab;                                 // where the menu was left

        readonly Action leave;
        MpHostSettings edit, saved;
        MpHostSettings undo;                                // the settings before Defaults (its second press brings them back)
        string note, noteOf;                                // what the last thing done came to, and the spot it is about
        float drawn;                                        // when

        public PcMultiplayerScreen(BackUpReport w, Func<Transform, UIText> newText, Action leave) : base(w, newText)
        {
            this.leave = leave;
            edit = MpProfiles.Current;
            saved = edit.Copy();
            if (MpTalk.Pending != null) playersRow = Invites;
            KeepTab(MpJoinNotice.Waiting ? Host : MpTalk.Pending != null ? Players : lastTab);
            TabTurned();
        }

        protected override (string glyph, Theme look)[] Tabs => tabs;
        protected override string Title => W("Multiplayer").ToUpperInvariant() + "   <size=80%>" + W(names[Tab]) + "</size>";
        protected override bool Marked(int tab) => tab == Host ? MpJoinNotice.Waiting : tab == Players && MpTalk.Pending != null;

        /// <summary>Tests: the open tab and the chosen spot.</summary>
        internal string Says => names[Tab] + " / " + Cursor + (note != null ? " / " + note : "");

        protected override void TabTurned()
        {
            lastTab = Tab;
            Keep();
            note = null;
            asked = null;
            undo = null;
            ListenLan();
            if (Tab == Join) OrderSaved();
            if (Tab == Players) OrderKnown();
        }

        // the keyboard is over the page
        protected override bool Held => PcTextInput.Captures;

        protected override bool Frame(float dt)
        {
            ListenLan();
            if (Time.unscaledTime - drawn > 0.5f) Draw();
            return false;
        }

        protected override void CursorMoved() => Draw();        // (the box tells about what the cursor is on)

        protected override void Page()
        {
            drawn = Time.unscaledTime;
            if (asked != null && !On(asked)) asked = null;
            if (note != null && noteOf != null && !On(noteOf)) note = null;
            if (shown is MpDeal.Invitation && !(Tab == Players && playersRow == Invites)) shown = null;        // (out of sight: it has to be read again)
            switch (Tab)
            {
                case Host: HostPage(); break;
                case Join: JoinPage(); break;
                case Players: PlayersPage(); break;
                default: ProfilesPage(); break;
            }
        }

        protected override void Keys(List<(SharedSpriteID key, string words)> keys)
        {
            keys.Add((SharedSpriteID.KEY_L, ""));
            keys.Add((SharedSpriteID.KEY_R, W("Page")));
            var on = Here;
            if (on != null && on.A != null) keys.Add((SharedSpriteID.KEY_A, W(on.Says ?? (on.Change != null ? "Change" : "Select"))));
            if (on?.X != null) keys.Add((SharedSpriteID.KEY_X, W("Clear")));
            else if (Tab == Join) keys.Add((SharedSpriteID.KEY_X, W("Paste code")));
            if (on?.Y != null) keys.Add((SharedSpriteID.KEY_Y, W(MpTeam.InTeam ? "Leave the team" : "Team up")));
            else if (Tab == Host) keys.Add((SharedSpriteID.KEY_Y, W(undo != null ? "Undo" : "Defaults")));
            keys.Add((SharedSpriteID.KEY_B, W(Answerable != null ? "Decline" : "Back")));
        }

        protected override void X() { if (Tab == Join) Paste(); }

        protected override void Y()
        {
            if (Tab != Host) return;
            if (undo != null) { edit = undo; undo = null; Note(W("As they were before.")); return; }
            undo = edit;
            edit = new MpHostSettings();
            Note(W("All back to the defaults."));
        }

        protected override void Back()
        {
            asked = null;
            if (Answerable is MpDeal.Invitation invite) { Reply(invite, false); return; }
            if (Here?.Group == 2 && BackTo() is string to) { Go(to); return; }
            if (Here?.Group > 0 && LeftSpot != null) { Go(LeftSpot); return; }
            leave();
        }

        // where Back goes from the box: what its buttons are about
        string BackTo() => Tab == Join ? ChosenSpot : Tab == Players && playersRow == Remembered && player >= 0 ? "k " + player : null;
        string LeftSpot => Tab == Host ? "host" : Tab == Join ? "type" : Tab == Players ? "p " + playersRow : "f " + profile;

        public override void Close()
        {
            base.Close();
            Hush();
            Keep();
        }

        // the Host page's settings into the file
        void Keep()
        {
            // (a change that could not be written is in use all the same: taken back, it has to be told that too)
            if (edit.SameAs(saved) && edit.SameAs(MpProfiles.Current)) return;
            MpProfiles.SaveCurrent(edit);
            if (!MpProfiles.SaveFailed) saved = edit.Copy();        // (else tried again the next time)
        }

        void Note(string words, string of = null) { note = words; noteOf = of ?? Cursor; }

        static void Done() => Se(AK.EVENTS.UI_COMMON_DONE);
        static void Beep() => Se(AK.EVENTS.UI_COMMON_BEEP);

        // ------------------------------------------------------------------ the keyboard

        // the game's keyboard; done gets the text (not called when it is left)
        void Ask(string header, string text, int max, SoftwareKeyboard.KeyboardMode mode, bool hidden, Action<string> done, bool allowEmpty = false)
        {
            var param = new SoftwareKeyboard.Param
            {
                keyboardMode = mode,
                passwordMode = hidden ? SoftwareKeyboard.PasswordMode.Hide : SoftwareKeyboard.PasswordMode.Show,
                text = text ?? "",
                textMaxLength = max,
                textMinLength = allowEmpty ? 0 : 1,
                headerText = header,
                isUseBlurBackground = true,
            };
            SoftwareKeyboard.Open(param, (t, err) => (true, string.Empty), (ok, t) =>
            {
                if (ok && t != null) done(t);
                Draw();
            });
        }

        // ------------------------------------------------------------------ pieces

        // a row of the coloured panel: its symbol, its name, its value (between arrows where left / right change it)
        void Row(float y, string key, string glyph, string name, string value, Action a, Action<int> change = null, Action x = null, string says = null)
        {
            var r = new Rect(LeftPanel.x + 13f, y, LeftPanel.width - 26f, 53f);
            bool on = On(key);
            if (on) Chosen(r); else d.Pic(new Rect(r.x, r.yMax - 1f, r.width, 1f), null, new Color(1f, 1f, 1f, 0.35f));
            var ink = on ? Ink : Look.Ink;
            d.Tile(glyph, r.x + 8f, r.y + 10f, 32f, Look.Tile);
            var words = d.Say(new Rect(r.x + 50f, r.y, change != null ? 172f : 214f, r.height), name, 20f, ink, TMPro.TextAlignmentOptions.MidlineLeft, false, 0.6f);
            if (change != null)
            {
                d.Arrow(new Rect(r.xMax - 158f, r.center.y - 9f, 16f, 18f), false);
                d.Arrow(new Rect(r.xMax - 24f, r.center.y - 9f, 16f, 18f), true);
                d.Say(new Rect(r.xMax - 140f, r.y, 114f, r.height), value, 18.5f, ink, TMPro.TextAlignmentOptions.Center, false, 0.55f);
            }
            else if (value != null)
            {
                float from = 62f + Mathf.Min(words.preferredWidth, 214f);
                d.Say(new Rect(r.x + from, r.y, r.width - from - 10f, r.height), value, 18.5f, on ? Soft : Look.Ink, TMPro.TextAlignmentOptions.MidlineRight, false, 0.6f);
            }
            Add(new Spot { Key = key, At = r, Group = 0, A = a ?? (() => change(1)), Change = change, Sided = change != null, X = x, Says = says });
        }

        // the panel's large button
        void Big(float y, string words, string key, MenuLayer.Tone tone, string glyph, Action act)
        {
            var r = new Rect(LeftPanel.x + 15f, y, LeftPanel.width - 30f, 54f);
            d.Button(r, words, act == null ? MenuLayer.Tone.Off : tone, glyph, 22f);
            if (act != null) Add(new Spot { Key = key, At = r, Group = 0, A = act });
        }

        void Label(float y, string words) => d.Say(new Rect(Bar.x + 6f, y, Bar.width - 12f, 20f), words, 16f, Soft);

        void Line(Rect r) => d.Pic(new Rect(r.x, r.yMax, r.width, 1.5f), null, LineGrey);

        static readonly Color[] discs = { Hex(0x3A63C8), Hex(0xD6467F), Hex(0x4FAF6E), Hex(0xE0A23A), Hex(0x8A5CC8), Hex(0x2C9AA3), Hex(0xD0633A), Hex(0x6B7787) };

        // someone: a disc, a name, a smaller line under it
        void Person(Rect r, int colour, string name, string under, float free)
        {
            float side = Mathf.Min(36f, r.height - 10f), y = r.center.y - side / 2f;
            d.Pic(new Rect(r.x + 11f, y - 1.5f, side + 3f, side + 3f), Disc, new Color(1f, 1f, 1f, 0.9f));
            d.Pic(new Rect(r.x + 12.5f, y, side, side), Disc, discs[colour % discs.Length]);
            d.Icon("person", r.x + 12.5f + side * 0.2f, y + side * 0.2f, side * 0.6f, Color.white);
            d.Say(new Rect(r.x + 62f, r.y + 2f, r.width - 62f - free, r.height * 0.52f), name, 19.5f, Ink);
            d.Say(new Rect(r.x + 62f, r.y + r.height * 0.5f, r.width - 62f - free, r.height * 0.42f), under, 15f, Soft);
        }

        static string Of(int players, int most) => W("{0} of {1} players", players, most);

        // ------------------------------------------------------------------ the Host page

        static bool Hosting => MpSession.Current is { IsHost: true, State: MpSession.Phase.Hosting };

        void HostPage()
        {
            var s = MpSession.Current;
            bool hosting = Hosting;
            float y = LeftPanel.y + 13f;
            void Next(string key, string glyph, string name, string value, Action a, Action<int> change = null, Action x = null) { Row(y, key, glyph, W(name), value, a, change, x, a != null ? "Type" : null); y += 54f; }
            Action<int> Set(Action<MpHostSettings, int> how) => by => { undo = null; how(edit, by); };
            Next("name", "tag", "Session name", edit.Name.Length > 0 ? MpText.Show(edit.Name) : W("Your name"), () => Ask(W("Session name"), edit.Name, MpHostSettings.MaxNameChars, SoftwareKeyboard.KeyboardMode.LanguageSet1, false,
                t => { undo = null; edit.Name = MpText.Clean(t, MpHostSettings.MaxNameChars); }, allowEmpty: true));
            Next("port", "gear", "Port", edit.Port.ToString(), () => Ask(W("Port (1024 to 65533)"), edit.Port.ToString(), 5, SoftwareKeyboard.KeyboardMode.Numeric, false, t =>
            {
                if (ushort.TryParse(t, out var p) && p >= 1024 && p <= 65533) { undo = null; edit.Port = p; }
                else Note(W("A port is a number from 1024 to 65533."));
            }));
            Next("password", "lock", "Password", W(edit.HasPassword ? "Set" : "Not set"), () => Ask(W("Session password (empty: none)"), "", 32, SoftwareKeyboard.KeyboardMode.ASCII, true,
                t => { undo = null; edit.SetPassword(t); }, allowEmpty: true), null, edit.HasPassword ? () => { undo = null; edit.SetPassword(null); } : (Action)null);      // (its key now; the text goes no further)
            if (PcTarget.LanList) Next("lan", "antenna", "On the LAN", W(edit.Lan ? "Visible" : "Hidden"), null, Set((e, _) => e.Lan = !e.Lan));
            Next("most", "people", "Players", edit.MaxPlayers.ToString(), null, Set((e, by) =>
            {
                int n = MpProtocol.MaxPlayers - MpHostSettings.MinPlayers + 1;
                e.MaxPlayers = MpHostSettings.MinPlayers + (e.MaxPlayers - MpHostSettings.MinPlayers + by + n) % n;
            }));
            Next("cheats", "star", "Cheats", W(edit.Cheats ? "Allowed" : "Not allowed"), null, Set((e, _) => e.Cheats = !e.Cheats));
            Next("boosts", "up", "Boosts", W(edit.Boosts ? "Allowed" : "Not allowed"), null, Set((e, _) => e.Boosts = !e.Boosts));
            Big(LeftPanel.y + 414f, W(hosting ? "Stop hosting" : s != null ? "Leave the session first" : "Start hosting"), "host", hosting ? MenuLayer.Tone.Red : MenuLayer.Tone.Blue, hosting ? null : "antenna",
                hosting || s == null ? StartOrStop : (Action)null);
            if (hosting && !edit.SameAs(saved))
                d.Say(new Rect(LeftPanel.x + 18f, LeftPanel.y + 482f, LeftPanel.width - 36f, 60f), W("Changes hold from the next time you host."), 17f, Look.Ink, TMPro.TextAlignmentOptions.TopLeft, true);

            d.Sheet(Window);
            if (hosting) HostedWindow(s);
            else
            {
                Heading("antenna", W("Hosting"), s != null ? W("You are in another session") : W("Off"));
                Paragraph(W("Start hosting to open your game to other players. Then give them the join code; players on this network also find the session on their Join page.\n\nNew players wait for your answer, those you allowed before come straight in."));
            }
            HostBox(s, hosting);
        }

        readonly Lines members = new Lines { Prefix = "m ", Area = Window };

        void HostedWindow(MpSession s)
        {
            Heading("antenna", W("Hosting"), Of(s.Members.Count, s.MaxPlayers));
            Label(124f, W("Join code - give it to the players you want"));
            CodeField(new Rect(Bar.x, 147f, Bar.width - 80f, 50f), s.Code, 25f);
            Button(new Rect(Bar.xMax - 66f, 147f, 66f, 49f), W("Copy"), "copy", MenuLayer.Tone.Blue, () =>
            {
                GUIUtility.systemCopyBuffer = s.Code;
                Note(W("Copied. If you host behind a router, give your public address in place of the one in the code."));
            });
            float y = 206f;
            var waiting = s.Prompts.Count > 0 ? s.Prompts[0] : null;
            See(waiting);
            if (waiting != null)
            {
                Label(y, W("Waiting to join") + (s.Prompts.Count > 1 ? " (" + s.Prompts.Count + ")" : ""));
                var r = new Rect(Bar.x, y + 22f, Bar.width, 56f);
                Chosen(r);
                Person(r, 3, MpText.Show(waiting.Name), W("joins for the first time") + " · " + waiting.ShortId, 260f);
                void Reply(float x, float wide, string words, MenuLayer.Tone tone, MpSession.Answer answer) =>
                    Button(PcTarget.Phone ? new Rect(r.xMax - x, r.y + 4f, wide, 48f) : new Rect(r.xMax - x, r.y + 12f, wide, 32f), W(words), words + " " + waiting.Id, tone, () => AnswerTo(waiting, answer), null, 16.5f);
                Reply(248f, 76f, "Allow", MenuLayer.Tone.Blue, MpSession.Answer.Allow);
                Reply(164f, 72f, "Deny", MenuLayer.Tone.Light, MpSession.Answer.Deny);
                Reply(84f, 76f, "Block", MenuLayer.Tone.Red, MpSession.Answer.Block);
                y += 87f;
            }
            Label(y, W("In this session"));
            MemberRows(s, y + 22f);
        }

        void CodeField(Rect r, string code, float size, bool faint = false)
        {
            d.Pic(r, Round, Hex(0xB5BFCB), 8f);
            d.Pic(new Rect(r.x + 2f, r.y + 2f, r.width - 4f, r.height - 4f), Round, Color.white, 6.5f);
            d.Say(new Rect(r.x + 15f, r.y, r.width - 30f, r.height), MpText.Show(code), size, faint ? Soft : Ink, TMPro.TextAlignmentOptions.MidlineLeft, false, 0.45f);
        }

        // ---- the joiner waiting

        object shown;                                       // who asks (a joiner, an invite), and since when they are on the screen
        float shownAt;

        void See(object who) { if (who != shown) { shown = who; shownAt = Time.unscaledTime; } }

        // (the press was meant for who has been there to be read, not for one that came in their place a moment ago)
        bool Settled(object who) => who == shown && Time.unscaledTime - shownAt > 0.6f;

        void AnswerTo(MpSession.Prompt p, MpSession.Answer answer)
        {
            var s = MpSession.Current;
            bool still = false;
            if (s != null) foreach (var q in s.Prompts) if (q == p) still = true;
            if (!still || !Settled(p)) { Beep(); return; }
            s.AnswerPrompt(p, answer);
            Done();
        }

        // ---- who is in the session

        readonly List<MpSession.Member> present = new List<MpSession.Member>();

        void MemberRows(MpSession s, float from)
        {
            present.Clear();
            if (s != null) present.AddRange(s.Members);
            present.Sort((a, b) => a.ClientId.CompareTo(b.ClientId));           // (the host first)
            members.Rows = (int)((508f - from) / 50f);
            members.Bar = new Rect(1234f, from, 7f, members.Rows * 50f);
            members.Count = present.Count;
            members.Clamp();
            foreach (int i in members.Shown())
            {
                var m = present[i];
                bool me = s.IsMe(m), host = m.ClientId == 0;
                byte slot = MpSession.SlotOf(m);
                var r = new Rect(Bar.x, from + (i - members.First) * 50f, Bar.width, 49f);
                if (On(members.Prefix + i)) Chosen(r);
                string what = me ? W(host ? "you, the host" : "you") : host ? W("the host") : null, where = Where(slot, me);
                Person(r, slot, MpText.Show(m.Name), what == null ? where : where.Length > 0 ? what + " · " + where : what, me ? 140f : 262f);
                Line(r);
                if (host && me) d.Pill(new Rect(r.xMax - 64f, r.center.y - 11f, 52f, 22f), W("Host"), Hex(0x8A929C));
                bool muted = !me && MpChat.IsMuted(slot);
                if (!me) d.Button(new Rect(r.xMax - 94f, r.center.y - 16f, 82f, 30f), W(muted ? "Muted" : "Chat on"), muted ? MenuLayer.Tone.Red : MenuLayer.Tone.Light, null, 16f);
                // (Y, or its own button: team up with this player, or leave the team with them; the talk menu has the same)
                bool with = !me && MpTeam.With(slot);
                Action team = me || MpTeam.InTeam && !with ? (Action)null : () =>
                {
                    if (with) { MpTeam.Leave(); return; }
                    if (MpTalk.AskTeam(slot)) Note(W("The invite is sent when you close the menu.")); else Beep();
                };
                Add(new Spot { Key = members.Prefix + i, At = r, Group = 1, Y = team, A = me ? (Action)null : () => MpChat.SetMuted(slot, !MpChat.IsMuted(slot)), Says = muted ? "Chat on" : "Mute" });
                if (team != null)
                {
                    var tr = new Rect(r.xMax - 222f, r.center.y - 16f, 120f, 30f);
                    d.Button(tr, W(with ? "Leave" : "Team up"), with ? MenuLayer.Tone.Red : MenuLayer.Tone.Blue, null, 16f);
                    Add(new Spot { Key = "team " + i, At = tr, Group = 1, Pointer = true, A = team });
                }
            }
            Listed(members);
        }

        // the place someone is at, as far as this game has heard
        static string Where(byte slot, bool me)
        {
            int zone;
            if (me) zone = (int)PlayerWork.zoneID;
            else
            {
                if (!MpWorld.Peers.TryGetValue(slot, out var p)) return "";
                if ((p.WhereFlags & (byte)MpWorld.Flag.Battle) != 0) return W("in a battle");
                zone = p.WhereZone;
            }
            var map = GameManager.mapInfo;
            return map == null || zone < 0 || zone >= map.ZoneData.Length ? "" : Nuzlocke.NzRules.PlaceName(map.ZoneData[zone].PokePlaceName);
        }

        // ---- starting

        void StartOrStop()
        {
            if (Hosting) { MpSession.Leave(); Done(); return; }
            if (MpSession.Current != null) { Beep(); return; }
            Keep();                                         // (hosting takes the settings as they are)
            string err = MpSession.Host(edit);
            if (err != null) { Beep(); Note(Why(err)); }
            else Done();
        }

        // ---- the box

        void HostBox(MpSession s, bool hosting)
        {
            string key = Cursor ?? "";
            var (title, words) = key switch
            {
                "name" => ("Session name", "The name other players see in their list of sessions. Empty: your own name."),
                "port" => ("Port", "The port players connect to. Hosting opens this one and the next."),
                "password" => ("Password", "What players must enter to join. The password itself is never stored."),
                "lan" => ("On the LAN", "Visible: players on this network find the session by themselves. Hidden: only with the join code."),
                "most" => ("Players", "How many players at most, you included."),
                "cheats" => ("Cheats", "Whether players may join who use cheats, or have used them since they started."),
                "boosts" => ("Boosts", "Whether players may join who have raised their shiny odds or their Poké Radar Pokémon's IVs."),
                "copy" => ("Join code", "What players type or paste to join."),
                _ => (hosting ? "Stop hosting" : "Start hosting", hosting ? "The session ends for everyone in it." : "New players wait for your answer, those you allowed before come straight in."),
            };
            string of = null;
            if (key.StartsWith(members.Prefix, StringComparison.Ordinal)) (title, of) = ("In this session", MemberWords());
            if (hosting && s.Prompts.Count > 0 && key.EndsWith(s.Prompts[0].Id, StringComparison.Ordinal))
            {
                var p = s.Prompts[0];
                title = "Waiting to join";
                of = W("{0} wants to join for the first time. If you know the player, compare the id with them first.", MpText.Show(p.Name)) + "\n<size=88%><color=#647080>"
                    + W("Allowed players come straight in from then on. You can change it on the Players page.") + "</color></size>";
            }
            Strip(W(title), 24f);
            BoxWords(note ?? of ?? W(words), true);
        }

        static string MemberWords() => W("Team up: fight wild Pokémon and Trainers together, side by side.") + "\n" + W("Muted: you don't see this player's chat lines and news. It holds for this session.");

        // ------------------------------------------------------------------ what became of a session

        internal static string Reason(string why) => W(why switch
        {
            "denied" => "The host said no.",
            "busy" => "The host is busy. Try again in a minute.",
            "timeout" => "The host did not answer.",
            "full" => "The session is full.",
            "password" => "Wrong password.",
            "password needed" => "The session asks for a password.",
            "game" => "The host plays with other game content.",
            "rules" => "Your game is outside the host's rules.",
            "version" => "The host has another version of Lustre.",
            "certificate" => "This is not the host the code is for.",
            "unreachable" => "The host could not be reached.",
            "host left" => "The host left.",
            "dropped" => "The connection was ended: the host received data it could not use.",
            "away" => "The connection was lost while the game was paused.",
            "address" => "This is not a join code.",
            "other host" => "This is not the saved host.",
            "port" => "The port is in use.",
            "identity" => "Your player id could not be saved. Make the game's folder writable.",
            _ => "The host refused.",
        });

        // (what is wrong with the player's id is a whole sentence of its own)
        internal static string Why(string reason) => reason == "identity" && MpSession.LastDetail.Count > 0 ? MpSession.LastDetail[0]
            : Reason(reason) + (MpSession.LastDetail.Count > 0 ? "\n" + string.Join("; ", MpSession.LastDetail) : "");

        static string StateOf(MpSession s)
        {
            if (s == null)
                return MpSession.LastEnded == null || MpSession.LastEnded == "left" ? W("Not in a session")
                    : Why(MpSession.LastEnded);
            return s.State switch
            {
                MpSession.Phase.Hosting => W("Hosting") + "  " + Of(s.Members.Count, s.MaxPlayers),
                MpSession.Phase.Resolving or MpSession.Phase.Fetching => W("Reaching the host") + "...",
                MpSession.Phase.Connecting => W("Waiting for the host") + "...",
                MpSession.Phase.Joined => W("Joined"),
                _ => "",
            };
        }
    }
}
#endif
