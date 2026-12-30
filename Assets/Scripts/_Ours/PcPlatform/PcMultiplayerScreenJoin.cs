#if !SWITCH
// PC platform layer: the Multiplayer menu's Join page. NOT shipped code.
//   left: a join code (typed or pasted), the password, whether to remember it, Join / Leave, and how the session stands.
//   right: the sessions heard on this network (only while this page is shown and there is no session; not on an iPhone: PcTarget.LanList), and those joined before (MpSavedSessions); below, what can be done with the chosen one.
using System;
using System.Collections.Generic;
using System.Net.Sockets;
using Dpr.UI;
using Udpr.Multiplayer;
using UnityEngine;
using static PcPlatform.PcMenuKit;
using static PcPlatform.PcStartMenuWords;

namespace PcPlatform
{
    public sealed partial class PcMultiplayerScreen
    {
        static string joinCode = "", joinPassword = "";     // (for as long as the game runs)
        // what the password was last used for ("code:..." / "lan:..." / "saved:..."; null: nothing yet): another target does not get it, a retry of the same one does
        static string passwordFor;
        bool remember;
        MpBeaconBrowser browser;
        bool lanFailed;                                     // the list's port could not be opened
        List<MpBeaconBrowser.Host> heard = new List<MpBeaconBrowser.Host>();
        readonly List<string> savedOrder = new List<string>();      // the saved sessions as listed: nothing moves under the cursor while the page is open
        string chosen;                                      // "lan:<certificate>" or "saved:<host>"
        string tried;                                       // the saved session being joined: its box says how that ended

        readonly Lines lanLines = new Lines { Prefix = "n ", Columns = 2, Area = Window };
        readonly Lines savedLines = new Lines { Prefix = "v ", Columns = 2, Area = Window };

        // the LAN's port: open only here, and only without a session
        void ListenLan()
        {
            if (Tab != Join || MpSession.Current != null || !PcTarget.LanList) { Hush(); return; }
            if (browser != null || lanFailed) return;
            try { browser = new MpBeaconBrowser(); }
            catch (SocketException e) { lanFailed = true; UnityEngine.Debug.LogWarning("[PcMultiplayerScreen] LAN list: " + e.Message); }
        }

        void Hush()
        {
            browser?.Dispose();
            browser = null;
            lanFailed = false;
            heard.Clear();
        }

        void OrderSaved()
        {
            savedOrder.Clear();
            foreach (var e in MpSavedSessions.All) savedOrder.Add(e.Id);
        }

        string ChosenSpot
        {
            get
            {
                if (chosen == null) return null;
                int i = chosen.StartsWith("lan:", StringComparison.Ordinal) ? heard.FindIndex(h => "lan:" + h.Key == chosen) : savedOrder.IndexOf(chosen.Substring(6));
                return i < 0 ? null : (chosen[0] == 'l' ? lanLines : savedLines).Prefix + i;
            }
        }

        void JoinPage()
        {
            var s = MpSession.Current;
            bool joined = s != null && !s.IsHost;
            if (remember && s != null && s.State == MpSession.Phase.Joined) remember = false;           // (kept now)
            // ---- the left
            var panel = LeftPanel;
            d.Say(new Rect(panel.x + 21f, panel.y + 20f, 360f, 24f), W("Join with a code"), 19f, Look.Ink);
            var field = new Rect(panel.x + 15f, panel.y + 48f, panel.width - 30f, 49f);
            CodeField(field, joinCode.Length > 0 ? joinCode : W("Enter a code"), 20f, joinCode.Length == 0);
            Add(new Spot { Key = "field", At = field, Group = 0, Pointer = true, A = TypeCode });
            void Half(int i, string words, string key, Action act)
            {
                var r = PcTarget.Phone ? new Rect(field.x + i * 197f, panel.y + 104f, 187f, 45f) : new Rect(field.x + i * 197f, panel.y + 109f, 187f, 37f);
                d.Button(r, W(words), MenuLayer.Tone.Light, null, 17f);
                Add(new Spot { Key = key, At = r, Group = 0, Home = i == 0, A = act });
            }
            Half(0, "Type", "type", TypeCode);
            Half(1, "Paste", "paste", Paste);
            Row(panel.y + 154f, "secret", "lock", W("Password"), W(joinPassword.Length > 0 ? "Set" : "Not set"), () => Ask(W("The session's password"), "", 32, SoftwareKeyboard.KeyboardMode.ASCII, true,
                t => { joinPassword = t; passwordFor = null; }, allowEmpty: true), null, joinPassword.Length > 0 ? () => { joinPassword = ""; passwordFor = null; } : (Action)null, "Type");
            Row(panel.y + 208f, "keep", "star", W("Remember password"), W(remember ? "Yes" : "No"), null, _ => remember = !remember);
            Big(panel.y + 280f, W(joined ? "Leave" : s != null ? "You are hosting now" : "Join"), "join", joined ? MenuLayer.Tone.Red : MenuLayer.Tone.Blue, joined ? null : "door",
                joined ? () => { MpSession.Leave(); Done(); } : s == null && joinCode.Length > 0 ? JoinByCode : (Action)null);
            d.Say(new Rect(panel.x + 18f, panel.y + 350f, panel.width - 36f, 200f), StateOf(s), 18f, Look.Ink, TMPro.TextAlignmentOptions.TopLeft, true);

            // ---- the right
            d.Sheet(Window);
            if (browser != null) heard = browser.Hosts;
            var saved = MpSavedSessions.All;
            savedOrder.RemoveAll(id => !saved.Exists(e => e.Id == id));
            foreach (var e in saved) if (!savedOrder.Contains(e.Id)) savedOrder.Add(e.Id);              // (joined while the page is open)
            if (chosen != null && ChosenSpot == null) chosen = null;
            if (tried != null && (s == null || s.State == MpSession.Phase.Joined))
            {
                if (s == null && MpSession.LastEnded != "left") 
                {
                    // (another one may be chosen by now: then it says which it was)
                    var e = saved.Find(x => x.Id == tried);
                    Note((chosen == "saved:" + tried || e == null ? "" : NameOf(e) + ": ") + Why(MpSession.LastEnded), null);
                }
                tried = null;
            }
            Heading("door", W("Sessions"), browser != null ? W("{0} on this network, {1} saved", heard.Count, savedOrder.Count) : W("{0} saved", savedOrder.Count));
            float y = 122f;
            if (PcTarget.LanList)
            {
                Label(y, W("On this network"));
                y += 24f;
                lanLines.Count = heard.Count;
                lanLines.Rows = Mathf.Clamp(lanLines.Total, 1, savedOrder.Count > 0 ? 2 : 5);
                lanLines.Bar = new Rect(1234f, y, 7f, lanLines.Rows * 62f);
                lanLines.Area = new Rect(Window.x, y, Window.width, lanLines.Rows * 62f);
                lanLines.Clamp();
                foreach (int i in lanLines.Shown())
                {
                    var h = heard[i];
                    Session(Cell(lanLines, i, y), lanLines.Prefix + i, "lan:" + h.Key, "antenna", Hex(0x1F8388), MpText.Show(h.Beacon.SessionName), Of(h.Beacon.Players, h.Beacon.Max) + " · " + MpJoinCode.Short(h.Beacon.CertSha256), false);
                }
                Listed(lanLines);
                bool other = browser != null && browser.OtherVersion;
                if (heard.Count == 0 || other && heard.Count % 2 == 1)
                    d.Say(heard.Count == 0 ? new Rect(Bar.x + 12f, y, Bar.width - 24f, 40f) : Cell(lanLines, heard.Count, y), W(other ? "A session of another version of Lustre" : s != null ? "Not searched while you are in a session" : lanFailed ? "Not searched: the port for it is in use" : "None found so far"), 18f, Ink, TMPro.TextAlignmentOptions.MidlineLeft, true);
                y += heard.Count == 0 ? 48f : lanLines.Rows * 62f + 10f;
            }
            else
            {
                d.Say(new Rect(Bar.x + 12f, y, Bar.width - 24f, 54f), W("An iPhone cannot list the sessions on this network. Join with the host's code; a session you joined is then kept here."), 18f, Ink, TMPro.TextAlignmentOptions.TopLeft, true);
                y += 66f;
            }
            Label(y, W("Saved"));
            y += 24f;
            savedLines.Count = savedOrder.Count;
            savedLines.Rows = Mathf.Max(1, (int)((510f - y) / 62f));
            savedLines.Bar = new Rect(1234f, y, 7f, savedLines.Rows * 62f);
            savedLines.Area = new Rect(Window.x, y, Window.width, savedLines.Rows * 62f);
            savedLines.Clamp();
            foreach (int i in savedLines.Shown())
            {
                var e = saved.Find(x => x.Id == savedOrder[i]);
                Session(Cell(savedLines, i, y), savedLines.Prefix + i, "saved:" + e.Id, e.Favourite ? "star" : "antenna", e.Favourite ? Hex(0xE0A23A) : Look.Tile, NameOf(e), W("Last joined") + " " + e.Date, e.AsksPassword);
            }
            Listed(savedLines);
            if (savedOrder.Count == 0 || MpSavedSessions.Problem != null && savedLines.Total < savedLines.Rows)
                d.Say(new Rect(Bar.x + 12f, y + savedLines.Total * 62f, Bar.width - 24f, 40f), W(MpSavedSessions.Problem ?? "Sessions you join are kept here."), 18f, Ink, TMPro.TextAlignmentOptions.MidlineLeft, true);
            JoinBox(s, saved);
        }

        static string NameOf(MpSavedSessions.Entry e) => MpText.Show(e.Name.Length > 0 ? e.Name : MpIdentity.Short(e.Id));

        static Rect Cell(Lines l, int i, float from) => new Rect(Bar.x + i % 2 * 378f, from + (i / 2 - l.First) * 62f, 364f, 60f);

        void Session(Rect r, string key, string id, string glyph, Color tile, string name, string under, bool locked)
        {
            if (chosen == id) Chosen(r);
            d.Tile(glyph, r.x + 9f, r.y + 10f, 39f, tile);
            d.Say(new Rect(r.x + 59f, r.y + 5f, r.width - 100f, 28f), name, 19.5f, Ink);
            d.Say(new Rect(r.x + 59f, r.y + 32f, r.width - 100f, 20f), under, 15f, Soft);
            if (locked) d.Icon("lock", r.xMax - 32f, r.y + 20f, 20f, Hex(0x8A929C));
            Line(r);
            Add(new Spot { Key = key, At = r, Group = 1, Enter = () => { if (chosen != id) { chosen = id; note = null; } }, A = () => Go("b join"), Says = "Choose" });
        }

        void JoinBox(MpSession s, List<MpSavedSessions.Entry> saved)
        {
            if (chosen != null && Cursor != null && (Cursor.StartsWith("b ", StringComparison.Ordinal) || Here?.Group > 0))
            {
                if (chosen[0] == 'l')
                {
                    var h = heard.Find(x => "lan:" + x.Key == chosen);
                    Strip(MpText.Show(h.Beacon.SessionName), 24f);
                    BoxWords(note ?? W("Compare the letters {0} with the host's join code before you join.", MpJoinCode.Short(h.Beacon.CertSha256)));
                    BoxButtons((W("Join"), "b join", MenuLayer.Tone.Blue, s == null ? () => JoinHeard(h) : (Action)null));
                    return;
                }
                var e = saved.Find(x => "saved:" + x.Id == chosen);
                Strip(NameOf(e), 24f);
                BoxWords(note ?? W(s != null ? "Leave the session first." : e.PasswordKey != null ? "Its password is remembered." : e.AsksPassword ? "It asks for a password." : "You can join it as long as its host is hosting."));
                BoxButtons((W("Join"), "b join", MenuLayer.Tone.Blue, s == null ? () => JoinSaved(e) : (Action)null),
                    (W(e.Favourite ? "No favourite" : "Favourite"), "b star", MenuLayer.Tone.Light, () => { if (MpSavedSessions.SetFavourite(e.Id, !e.Favourite)) Kept(null); else { Beep(); Note(W("There are 30 favourites. Take one out first.")); } }),
                    (W("Change address"), "b address", MenuLayer.Tone.Light, () => Ask(W("Address and port"), e.Address + ":" + e.Port, 120, SoftwareKeyboard.KeyboardMode.ASCII, false, t =>
                    {
                        if (!MpSavedSessions.TryAddress(t, out var address, out var port)) { Note(W("That is no address with a port, like 203.0.113.7:7777.")); return; }
                        MpSavedSessions.SetAddress(e.Id, address, port);
                        Kept(W("Saved."));
                    })),
                    (W(asked == "b forget" ? "Sure?" : "Forget"), "b forget", asked == "b forget" ? MenuLayer.Tone.Red : MenuLayer.Tone.Light, () =>
                    {
                        if (!Sure("b forget")) return;
                        MpSavedSessions.Forget(e.Id);
                        chosen = null;
                        Go("v 0");
                        Kept(null);
                    }));
                return;
            }
            var (title, words) = (Cursor ?? "") switch
            {
                "secret" => ("Password", "The session's password, if it has one."),
                "keep" => ("Remember password", "Yes: once the password has worked, it is kept with the saved session."),
                "join" => s != null ? ("Leave", "Your game goes on by itself.") : ("Join", "The host may have to let you in first."),
                _ => ("Join code", "The host's join code: type it, or copy it from a message and paste it."),
            };
            Strip(W(title), 24f);
            BoxWords(note ?? W(words), true);
        }

        // what the file of the saved sessions said to a change
        void Kept(string words)
        {
            if (MpSavedSessions.Problem != null) Note(W(MpSavedSessions.Problem));
            else { Done(); note = words; noteOf = Cursor; }
        }

        // ------------------------------------------------------------------ the code

        void TypeCode() => Ask(W("Join code"), joinCode, 120, SoftwareKeyboard.KeyboardMode.ASCII, false, t => SetCode(t.Trim()), allowEmpty: true);

        void Paste()
        {
            string t = GUIUtility.systemCopyBuffer ?? "";
            if (t.Length > 300) t = t.Substring(0, 300);
            t = t.Trim();
            if (!MpJoinCode.TryParse(t, out _, out _, out _)) { Beep(); Note(W("There is no join code to paste. Copy it first.")); return; }
            SetCode(t);
            note = null;
            Done();
        }

        // a new code: a password set for the code before it (or already used for another target) is not kept for it
        static void SetCode(string code)
        {
            if (code == joinCode) return;
            if (passwordFor != null || joinCode.Length > 0) { joinPassword = ""; passwordFor = null; }
            joinCode = code;
        }

        // the password goes to a target only if it was set for it (or not used yet)
        static void PasswordFor(string target)
        {
            if (passwordFor != null && passwordFor != target) joinPassword = "";
            passwordFor = target;
        }

        // ------------------------------------------------------------------ joining

        void Went(string err) { if (err != null) { Beep(); Note(Why(err)); } else { note = null; Done(); } }

        void JoinByCode()
        {
            PasswordFor("code:" + joinCode);
            Went(MpSession.JoinCode(joinCode, joinPassword, remember));
        }

        void JoinHeard(MpBeaconBrowser.Host h)
        {
            if (MpSession.Current != null) { Beep(); return; }
            PasswordFor("lan:" + h.Key);
            Went(MpSession.Join(h, joinPassword, remember));
        }

        void JoinSaved(MpSavedSessions.Entry e)
        {
            if (MpSession.Current != null) { Beep(); return; }
            string target = "saved:" + e.Id;
            if (passwordFor == target && MpSession.LastEnded == "password") joinPassword = "";          // (the last try's was wrong)
            PasswordFor(target);
            void Now()
            {
                string err = MpSession.Join(e, joinPassword, remember);
                Went(err);
                if (err == null) tried = e.Id;
            }
            if (e.AsksPassword && e.PasswordKey == null && joinPassword.Length == 0)
                Ask(W("The session's password"), "", 32, SoftwareKeyboard.KeyboardMode.ASCII, true, t => { joinPassword = t; passwordFor = target; Now(); });
            else Now();
        }
    }
}
#endif
