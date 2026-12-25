#if !SWITCH
// PC platform layer: the X menu's Multiplayer window - the game's Options window in a multiplayer mode, with its own pages.
//
// The multiplayer settings have their own button in the X menu so they do not clutter the Options window. Up to 10 profiles of them
// can be saved and loaded, and everything is set in the game in the same way as the other options: the Options window's rows, pages (L / R, tabs),
// left / right values, "save these settings?" on leaving, Y back to defaults - and A on a row that does something (as the
// Controls page's key rows). Pages:
//   Host     - session name, port, password, LAN visibility, players (2-16), cheats, boosts (MpHostSettings: saved with the
//              window's yes); Start / Stop hosting (uses the rows as they are, and saves them); the join code (A copies it);
//              a joiner waiting for an answer (Allow / Deny / Block, A answers).
//   Join     - join code (A types it, X pastes), password, whether to remember it, Join / Leave, the session's state (what differs, if refused),
//              the LAN's sessions (heard only while this page is shown: the beacon port is open only then - rule 1), and the sessions joined
//              before (MpSavedSessions): Join / Favourite / Change address / Forget, A does it.
//   Players  - this player's id (A copies it); every other player in the session now: Chat on / Muted (at once, for this
//              session - docs/MULTIPLAYER_SECURITY.md rule 6); every remembered player: Allowed / Blocked / Forget (saved with the yes).
//   Profiles - Save as a new profile (at most 10); each profile: Load / Save over / Rename / Delete, A does it (Save over and
//              Delete ask first). Loading fills the Host page's rows.
// Text comes from the game's own keyboard (SoftwareKeyboard); a password never leaves the keyboard's answer: its key is made
// at once (MpHostSettings.SetPassword) and the text dropped.
using System;
using System.Collections.Generic;
using Dpr.Message;
using Dpr.UI;
using Udpr.Multiplayer;
using UnityEngine;
using UnityEngine.Events;

namespace PcPlatform
{
    public static class PcMultiplayerOptions
    {
        /// <summary>The next Options window opens in multiplayer mode (XMenuTop's Multiplayer item).</summary>
        public static bool Opening;
        /// <summary>The Options window is in multiplayer mode now.</summary>
        public static bool Active { get; private set; }

        public const int Base = 400, Last = 499;
        const int HName = 400, HPort = 401, HPassword = 402, HLan = 403, HPlayers = 404, HCheats = 405, HBoosts = 406, HStart = 407,
            HCode = 408, HWaiting = 409;
        const int JCode = 420, JPassword = 421, JStart = 422, JStatus = 423, JLan = 424, LanRows = 8, JRemember = 432;
        const int JSaved = 350, SavedRows = MpSavedSessions.MaxFavourites + MpSavedSessions.MaxRecent;      // .. 389
        const int PMe = 440, PList = 441, PlayerRows = 28;
        const int SList = 469, SessionRows = 15;     // .. 483: the other players in the session now (chat mute)
        const int PInvite = 484;                     // the invite waiting for this player's answer (MpTalk; first on the Players page)
        const int FSave = 485, FList = 486;          // .. 495

        static readonly string[] PageNamesEn = { "Host", "Join", "Players", "Profiles" };
        public static int PageCount => PageNamesEn.Length;
        public static string[] PageNames => Array.ConvertAll(PageNamesEn, s => PcStartMenuWords.W(s));

        static SettingWindow window;
        static Transform content, cursor;
        static UnityAction<SettingMenuItem> onChanged;
        static readonly Dictionary<int, SettingMenuItem> rows = new Dictionary<int, SettingMenuItem>();

        static MpHostSettings edit, saved;
        static string joinCode = "", joinPassword = "";
        static bool remember;                // the Remember password row
        static int triedRow = -1;            // the saved session being joined: its description says how that ended
        static readonly List<string> savedIds = new List<string>();      // the hosts of the saved sessions' rows
        // the target the password was last used for ("code:..." / "lan:<certificate>"; null: not used yet): another target
        // does not get it (a retry of the same one does)
        static string passwordTarget;
        static bool lanFailed;      // the LAN list's port could not be opened (not: in a session)
        static readonly List<MpKnownPlayers.Entry> players = new List<MpKnownPlayers.Entry>();
        static readonly Dictionary<string, int> playerChoice = new Dictionary<string, int>();     // id -> 0 allowed, 1 blocked, 2 forget
        static List<MpBeaconBrowser.Host> lanHosts = new List<MpBeaconBrowser.Host>();
        static MpBeaconBrowser browser;
        static float nextRefresh;
        static string notice;                // a line for the description (a copied code, a refused value ...)
        static int noticeRow;

        static string W(string s) => PcStartMenuWords.W(s);

        public static bool Owns(SettingMenuItem item) => item != null && ((int)item.configId >= Base && (int)item.configId <= Last || IsSaved((int)item.configId));
        static bool IsSaved(int id) => id >= JSaved && id < JSaved + SavedRows;

        /// <summary>A row whose A does something (a click on it, not on a value, is that A): all but the plain choices.</summary>
        public static bool TakesA(SettingMenuItem item)
        {
            if (!Active || !Owns(item)) return false;
            int id = (int)item.configId;
            return !(id == JRemember || id == HLan || id == HPlayers || id == HCheats || id == HBoosts || (id >= PList && id < PList + PlayerRows) || (id >= SList && id < SList + SessionRows));
        }

        /// <summary>Which page a row is on (PcOptionsPages).</summary>
        public static int PageOf(SettingMenuItem item)
        {
            int id = (int)item.configId;
            return IsSaved(id) ? 1 : id < JCode ? 0 : id < PMe ? 1 : id < FSave ? 2 : 3;
        }

        static string RowName(int id) => "PcMp_" + id;

        /// <summary>The window opens as Options: the multiplayer rows (an earlier multiplayer opening's) hidden.</summary>
        public static void HideRows(Transform content)
        {
            for (int i = 0; i < content.childCount; i++)
                if (content.GetChild(i).name.StartsWith("PcMp_", StringComparison.Ordinal))
                    content.GetChild(i).gameObject.SetActive(false);
            ShowOwnTitle(content, false);
        }

        // ------------------------------------------------------------------ opening

        /// <summary>SettingWindow.OpOpen in multiplayer mode: every other row hidden, these set up (the pages do the rest).</summary>
        public static void Open(SettingWindow w, Transform c, List<SettingMenuItem> activeItems, UnityAction<SettingMenuItem> changed, Transform cur)
        {
            Opening = false;
            Active = true;
            window = w; content = c; cursor = cur; onChanged = changed;
            rows.Clear();
            shownValue.Clear();
            for (int i = 0; i < c.childCount; i++) c.GetChild(i).gameObject.SetActive(false);
            saved = MpProfiles.Current;
            edit = saved.Copy();
            notice = null;
            players.Clear(); playerChoice.Clear();
            foreach (var e in MpKnownPlayers.All) { players.Add(e); playerChoice[e.Id] = e.Blocked ? 1 : 0; }
            players.Sort((a, b) => string.CompareOrdinal(b.Date, a.Date));      // (the newest first)
            if (players.Count > PlayerRows) players.RemoveRange(PlayerRows, players.Count - PlayerRows);

            // Host
            Add(activeItems, HName, "Session name", new[] { NameValue() });
            Add(activeItems, HPort, "Port", new[] { edit.Port.ToString() });
            Add(activeItems, HPassword, "Password", new[] { PasswordValue() });
            Add(activeItems, HLan, "On the LAN", new[] { W("Visible"), W("Hidden") }, edit.Lan ? 0 : 1);
            var counts = new string[MpProtocol.MaxPlayers - MpHostSettings.MinPlayers + 1];
            for (int i = 0; i < counts.Length; i++) counts[i] = (i + MpHostSettings.MinPlayers).ToString();
            Add(activeItems, HPlayers, "Players", counts, edit.MaxPlayers - MpHostSettings.MinPlayers);
            Add(activeItems, HCheats, "Cheats", new[] { W("Not allowed"), W("Allowed") }, edit.Cheats ? 1 : 0);
            Add(activeItems, HBoosts, "Boosts", new[] { W("Allowed"), W("Not allowed") }, edit.Boosts ? 0 : 1);
            Add(activeItems, HStart, "Hosting", new[] { "" });
            Add(activeItems, HCode, "Join code", new[] { "" });
            Add(activeItems, HWaiting, "Waiting to join", new[] { W("Allow"), W("Deny"), W("Block") });
            // Join
            Add(activeItems, JCode, "Join code", new[] { "" });
            Add(activeItems, JPassword, "Password", new[] { "" });
            remember = false;
            triedRow = -1;
            Add(activeItems, JRemember, "Remember password", new[] { W("No"), W("Yes") });
            Add(activeItems, JStart, "Session", new[] { "" });
            Add(activeItems, JStatus, "State", new[] { "" });
            Add(activeItems, JLan, "LAN", new[] { "" });                 // (more LAN rows as sessions are heard: Refresh)
            lanShown = 1;
            savedIds.Clear();
            foreach (var e in MpSavedSessions.All)
                if (savedIds.Count < SavedRows) { Add(activeItems, JSaved + savedIds.Count, "", new[] { "" }); savedIds.Add(e.Id); }      // (a file can hold more)
            savedRows = SavedShown;
            if (savedRows > savedIds.Count) Add(activeItems, JSaved, "", new[] { "" });
            // Players
            Add(activeItems, PInvite, "Invite", new[] { W("Accept"), W("Decline") });
            Add(activeItems, PMe, "Your player id", new[] { MpIdentity.Short(MpIdentity.Mine.Id) });
            Add(activeItems, SList, "Nobody else in a session", new[] { W("Chat on"), W("Muted") });
            sessionShown = 1;
            if (players.Count == 0) Add(activeItems, PList, "No players yet", new[] { "" });
            for (int i = 0; i < players.Count; i++)
                Add(activeItems, PList + i, MpText.Show(players[i].Name), new[] { W("Allowed"), W("Blocked"), W("Forget") }, playerChoice[players[i].Id]);
            // Profiles
            Add(activeItems, FSave, "Save as a new profile", new[] { "" });
            profilesShown = MpProfiles.All.Count;
            for (int i = 0; i < profilesShown; i++) Add(activeItems, FList + i, "", new[] { "" });

            if (players.Count == 0) rows[PList].SetPcLocked(true);
            others.Clear();
            ShowOwnTitle(c, true);
            // (the pages are set up after this, PcOptionsPages.Open: until then the page index is the last window's - no LAN
            // listening and no row changes from it)
            building = true;
            Refresh(true);
            building = false;
        }

        static int lanShown, savedRows, profilesShown, sessionShown;
        static MpSession.Prompt shownPrompt;           // the joiner the Host page's waiting row shows (answered by its A)
        static MpDeal.Invitation shownInvite;          // the invite the Players page's row shows
        static readonly List<MpSession.Member> others = new List<MpSession.Member>();

        // the Players page's rows: the player id, one row per other player in the session (one line when none), the
        // remembered players
        static void ShowSessionRows(int count)
        {
            int n = Mathf.Clamp(count, 1, SessionRows);
            if (n == sessionShown || building || PcOptionsPages.CurrentPageIndex < 0) return;
            var list = new List<SettingMenuItem> { Row(PMe) };
            for (int i = 0; i < n; i++) { var r = MakeRow(SList + i, "", new[] { W("Chat on"), W("Muted") }); if (r != null) list.Add(r); }
            for (int i = 0; i < Math.Max(1, players.Count); i++) list.Add(Row(PList + i));
            list.RemoveAll(r => r == null);
            sessionShown = n;
            PcOptionsPages.ReplacePageRows(window, 2, list);
        }
        static bool building;

        // a row made while the window is open (shown by its page: PcOptionsPages.ReplacePageRows)
        static SettingMenuItem MakeRow(int id, string title, string[] values)
        {
            if (rows.TryGetValue(id, out var have)) return have;
            var item = PcDisplayOptions.Row(content, RowName(id), cursor);
            if (item == null) return null;
            item.SetupPc((ConfigID)id, W(title), values, 0, onChanged);
            item.SetPcLocked(false);
            item.transform.SetAsLastSibling();
            item.gameObject.SetActive(false);
            rows[id] = item;
            return item;
        }

        // (with none, one line when there is something to tell: a newer Lustre's list, or one that cannot be read)
        static int SavedShown => Math.Max(savedIds.Count, MpSavedSessions.Problem != null ? 1 : 0);

        // the Join page's rows: the fixed five, then one per LAN session heard (one line when none), then the saved sessions
        static void ShowJoinRows(int count)
        {
            int n = Mathf.Clamp(count, 1, LanRows);
            if (n == lanShown && SavedShown == savedRows || building || PcOptionsPages.CurrentPageIndex < 0) return;
            var list = new List<SettingMenuItem> { Row(JCode), Row(JPassword), Row(JRemember), Row(JStart), Row(JStatus) };
            for (int i = 0; i < n; i++) { var r = MakeRow(JLan + i, "LAN", new[] { "" }); if (r != null) list.Add(r); }
            for (int i = 0; i < SavedShown; i++) { var r = MakeRow(JSaved + i, "", new[] { "" }); if (r != null) list.Add(r); }
            list.RemoveAll(r => r == null);
            lanShown = n;
            savedRows = SavedShown;
            PcOptionsPages.ReplacePageRows(window, 1, list);
        }

        // the Profiles page's rows: Save as a new profile, then one per saved profile
        static void ShowProfileRows(int count)
        {
            if (count == profilesShown || building || PcOptionsPages.CurrentPageIndex < 0) return;
            var list = new List<SettingMenuItem> { Row(FSave) };
            for (int i = 0; i < count; i++) { var r = MakeRow(FList + i, "", new[] { "" }); if (r != null) list.Add(r); }
            list.RemoveAll(r => r == null);
            profilesShown = count;
            PcOptionsPages.ReplacePageRows(window, 3, list);
        }

        static void Add(List<SettingMenuItem> activeItems, int id, string title, string[] values, int index = 0)
        {
            var item = PcDisplayOptions.Row(content, RowName(id), cursor);
            if (item == null) { UnityEngine.Debug.LogWarning("[PcMultiplayerOptions] no row to clone"); return; }
            item.SetupPc((ConfigID)id, title.StartsWith("<noparse>", StringComparison.Ordinal) ? title : W(title), values, index, onChanged);
            item.SetPcLocked(false);
            item.gameObject.SetActive(true);
            item.transform.SetAsLastSibling();
            activeItems.Add(item);
            rows[id] = item;
        }

        static string NameValue() => edit.Name.Length > 0 ? MpText.Show(edit.Name) : W("Your name");
        static string PasswordValue() => edit.HasPassword ? W("Set") : W("None");

        // the window's title: MULTIPLAYER (a text of our own beside the shipped one, which is hidden meanwhile)
        static void ShowOwnTitle(Transform c, bool on)
        {
            var win = c != null ? c.GetComponentInParent<SettingWindow>() : null;
            var title = win != null ? win.transform.Find("Window/Title") : null;
            var shipped = title != null ? title.Find("Text_title")?.GetComponent<TMPro.TextMeshProUGUI>() : null;
            if (shipped == null) return;
            var own = title.Find("PcMpTitle")?.GetComponent<TMPro.TextMeshProUGUI>();
            if (own == null && on)
            {
                var go = UnityEngine.Object.Instantiate(shipped.gameObject, title, false);
                go.name = "PcMpTitle";
                own = go.GetComponent<TMPro.TextMeshProUGUI>();
                if (own is UIText ut) ut.useMessage = false;
            }
            if (own != null)
            {
                own.gameObject.SetActive(on);
                if (on) { own.font = shipped.font; own.fontSharedMaterial = shipped.fontSharedMaterial; own.text = W("Multiplayer").ToUpperInvariant(); }
            }
            shipped.gameObject.SetActive(!on);
        }

        // ------------------------------------------------------------------ the rows' values as things change

        static void Refresh(bool all)
        {
            var s = MpSession.Current;
            bool hosting = s != null && s.IsHost && s.State == MpSession.Phase.Hosting;
            bool joining = s != null && !s.IsHost;
            // Host
            Set(HStart, hosting ? W("Stop hosting") : joining ? W("Leave the session first") : W("Start hosting"), joining);
            Set(HCode, hosting ? Fit(s.Code) : W("While hosting"), !hosting);
            var prompt = hosting && s.Prompts.Count > 0 ? s.Prompts[0] : null;
            shownPrompt = prompt;
            var wait = Row(HWaiting);
            if (wait != null)
            {
                SetTitle(wait, prompt != null ? MpText.Show(prompt.Name) + "  " + prompt.ShortId + (s.Prompts.Count > 1 ? "  +" + (s.Prompts.Count - 1) : "")
                                              : W("Nobody is waiting"));
                if (wait.isPcLocked != (prompt == null)) wait.SetPcLocked(prompt == null);
            }
            var inv = MpTalk.Pending;
            shownInvite = inv;
            var invRow = Row(PInvite);
            if (invRow != null)
            {
                SetTitle(invRow, inv != null ? MpText.Show(MpWorld.NameOf(inv.From) ?? "?") + ": " + (inv.Kind == MpDeal.Kind.Trade ? W("Trade")
                                                 : inv.Mode == MpDeal.Mode.Double ? W("Double Battle") : W("Single Battle"))
                                             : W("No invites"));
                if (invRow.isPcLocked != (inv == null)) invRow.SetPcLocked(inv == null);
            }
            // Join
            Set(JCode, joinCode.Length > 0 ? MpText.Show(Fit(joinCode)) : W("Enter a code"), hosting);
            Set(JPassword, joinPassword.Length > 0 ? W("Set") : W("None"), hosting);
            Set(JStart, joining ? W("Leave") : hosting ? W("Hosting now") : W("Join"), hosting || (!joining && joinCode.Length == 0));
            Set(JStatus, StateText(s), true);
            bool joinPage = !building && PcOptionsPages.CurrentPageIndex == 1;
            if (joinPage && !hosting && !joining) { if (browser == null) { browser = OpenBrowser(); lanFailed = browser == null; } }
            else { if (browser != null) { browser.Dispose(); browser = null; } lanFailed = false; }
            lanHosts = browser != null ? browser.Hosts : new List<MpBeaconBrowser.Host>();
            bool other = browser != null && browser.OtherVersion;
            // (sessions saved since the page was opened go to the end: no row moves under the cursor. The next opening sorts them)
            var entries = MpSavedSessions.All;
            savedIds.RemoveAll(id => !entries.Exists(e => e.Id == id));
            foreach (var e in entries) if (!savedIds.Contains(e.Id) && savedIds.Count < SavedRows) savedIds.Add(e.Id);
            ShowJoinRows(lanHosts.Count + (other ? 1 : 0));
            if (triedRow >= 0 && (s == null || s.State == MpSession.Phase.Joined))
            {
                int row = triedRow;
                triedRow = -1;
                if (s == null && MpSession.LastEnded != "left") Notice(row, MpSession.LastDetail.Count > 0 ? string.Join("; ", MpSession.LastDetail) : W("Ended") + ": " + W(Reason(MpSession.LastEnded)) + ".");
            }
            if (remember && s != null && s.State == MpSession.Phase.Joined) { remember = false; Row(JRemember)?.SetSelectIndex(0, true, false); }
            for (int i = 0; i < savedRows; i++)
            {
                var r = Row(JSaved + i);
                if (i >= savedIds.Count)
                {
                    if (r != null) SetTitle(r, W("Saved sessions"));
                    Set(JSaved + i, W("Not available"), true);
                    continue;
                }
                var e = entries.Find(x => x.Id == savedIds[i]);
                if (r == null) continue;
                SetTitle(r, (e.Favourite ? "\u2605 " : "") + MpText.Show(e.Name.Length > 0 ? e.Name : MpIdentity.Short(e.Id)) + (e.Favourite || e.Name.Length > 16 ? "" : "  " + W("saved")));      // (told apart from the LAN's, which may be the same; a long name has no room for it)
                string want = "\u0001" + e.Id + e.Favourite;
                if (r.isPcLocked) r.SetPcLocked(false);
                if (CurrentValue(r) != want) { r.SetPcValues(new[] { W("Join"), e.Favourite ? W("No favourite") : W("Favourite"), W("Change address"), W("Forget") }, 0); shownValue[r] = want; }
            }
            for (int i = 0; i < lanShown; i++)
            {
                var r = Row(JLan + i);
                if (r == null) continue;
                if (i < lanHosts.Count)
                {
                    var b = lanHosts[i].Beacon;
                    SetTitle(r, MpText.Show(b.SessionName));
                    Set(JLan + i, b.Players + "/" + b.Max + "  " + MpJoinCode.Short(b.CertSha256), false);
                }
                else
                {
                    // (the line below the sessions, or the one when nothing is heard: while hosting or in a session the LAN is not listened to)
                    SetTitle(r, other ? W("A session of another version") : browser != null ? W("No sessions heard on the LAN") : lanFailed ? W("No LAN list: its port is in use")
                        : W("No LAN list in a session"));
                    Set(JLan + i, "", true);
                }
            }
            // Players: the others in the session now
            others.Clear();
            if (s != null) foreach (var m in s.Members) if (!s.IsMe(m) && others.Count < SessionRows) others.Add(m);
            ShowSessionRows(others.Count);
            for (int i = 0; i < sessionShown; i++)
            {
                var r = Row(SList + i);
                if (r == null) continue;
                bool has = i < others.Count;
                // (titled apart from the remembered players below, who may carry the same name)
                SetTitle(r, has ? MpText.Show(others[i].Name) + "  " + W("in this session") : W("Nobody else in a session"));
                if (r.isPcLocked != !has) r.SetPcLocked(!has);
                int want = has && MpChat.IsMuted(MpSession.SlotOf(others[i])) ? 1 : 0;
                if (has && r.selectIndex != want) r.SetSelectIndex(want, true, false);
            }
            // Profiles
            var profiles = MpProfiles.All;
            ShowProfileRows(profiles.Count);
            Set(FSave, profiles.Count < MpProfiles.MaxProfiles ? W("Name it") : W("10 profiles: delete one first"), profiles.Count >= MpProfiles.MaxProfiles);
            for (int i = 0; i < profilesShown; i++)
            {
                var r = Row(FList + i);
                if (r == null) continue;
                bool has = i < profiles.Count;
                SetTitle(r, has ? MpText.Show(profiles[i].Name) : W("Empty"));
                // (unlocked first: a locked row counts no values; the actions are set only when they were not shown, so a
                // choice being made is not reset by the refresh)
                if (r.isPcLocked != !has) r.SetPcLocked(!has);
                string want = has ? "\u0001actions" : "";
                if (all || CurrentValue(r) != want)
                {
                    if (has) r.SetPcValues(new[] { W("Load"), W("Save over"), W("Rename"), W("Delete") }, 0);
                    else r.SetPcValues(new[] { "" }, 0);
                    shownValue[r] = want;
                }
            }
        }

        static MpBeaconBrowser OpenBrowser()
        {
            try { return new MpBeaconBrowser(); }
            catch (System.Net.Sockets.SocketException e) { UnityEngine.Debug.LogWarning("[PcMultiplayerOptions] LAN list: " + e.Message); return null; }
        }

        static string StateText(MpSession s)
        {
            if (s == null)
                return MpSession.LastEnded == null || MpSession.LastEnded == "left" ? W("Not in a session") : W("Ended") + ": " + W(Reason(MpSession.LastEnded));
            switch (s.State)
            {
                case MpSession.Phase.Hosting: return W("Hosting") + "  " + s.Members.Count + "/" + s.MaxPlayers;
                case MpSession.Phase.Resolving:
                case MpSession.Phase.Fetching: return W("Reaching the host");
                case MpSession.Phase.Connecting: return W("Waiting for the host");
                case MpSession.Phase.Joined: return W("Joined") + "  " + s.Members.Count;
                default: return W("Ended");
            }
        }

        static string Reason(string why)
        {
            switch (why)
            {
                case "denied": return "the host said no";
                case "busy": return "the host is busy, try again in a minute";
                case "timeout": return "the host did not answer";
                case "full": return "the session is full";
                case "password": return "wrong password";
                case "password needed": return "a password is needed";
                case "game": return "other game content";
                case "rules": return "outside the host's rules";
                case "version": return "another version";
                case "certificate": return "not the host the code is for";
                case "unreachable": return "the host could not be reached";
                case "host left": return "the host left";
                case "address": return "not a join code";
                case "other host": return "not the saved host";
                case "port": return "the port is in use";
                default: return "refused";
            }
        }

        static SettingMenuItem Row(int id) => rows.TryGetValue(id, out var r) ? r : null;

        // a long value (a join code) cut for the row's value box - a phone's too; the description shows it whole
        const int ValueChars = 16;
        static string Fit(string s) => s == null || s.Length <= ValueChars ? s : s.Substring(0, ValueChars - 1) + "\u2026";

        // a row with one value (text): shown, greyed out where it does nothing now
        static void Set(int id, string value, bool locked)
        {
            var r = Row(id);
            if (r == null) return;
            if (CurrentValue(r) != value) { r.SetPcValues(new[] { value }, 0); shownValue[r] = value; }
            if (r.isPcLocked != locked) r.SetPcLocked(locked);
        }

        static readonly Dictionary<SettingMenuItem, string> shownValue = new Dictionary<SettingMenuItem, string>();
        static string CurrentValue(SettingMenuItem r) => shownValue.TryGetValue(r, out var v) ? v : null;

        static void SetTitle(SettingMenuItem r, string title)
        {
            var t = r.transform.Find("Body/Text_title_DYN")?.GetComponent<UIText>();
            if (t != null && t.text != title) { t.useMessage = false; t.text = title; }
        }

        // ------------------------------------------------------------------ the window's buttons

        /// <summary>SettingWindow.OnUpdate in multiplayer mode, before the list's own buttons: true = taken.</summary>
        public static bool Update(SettingWindow w, SettingMenuItem selected, bool a, bool b, bool x, bool y)
        {
            if (!Active) return false;
            // (LAN listening only while Join is in front: a page change ends it now, not at the next refresh)
            if (browser != null && PcOptionsPages.CurrentPageIndex != 1) { browser.Dispose(); browser = null; }
            if (Time.unscaledTime >= nextRefresh) { nextRefresh = Time.unscaledTime + 0.5f; Refresh(false); }
            if (selected == null || !(a || x)) return false;
            int id = (int)selected.configId;
            if (a && selected.isPcLocked) { Beep(); return true; }
            if (x)
            {
                if (id == JCode) { Paste(); return true; }
                if (id == JPassword) { joinPassword = ""; passwordTarget = null; Refresh(false); return true; }
                if (id == HPassword) { edit.SetPassword(null); selected.SetPcValues(new[] { PasswordValue() }, 0); return true; }
                return false;
            }
            switch (id)
            {
                case HName:
                    Ask(W("Session name"), edit.Name, MpHostSettings.MaxNameChars, SoftwareKeyboard.KeyboardMode.LanguageSet1, false, t =>
                    {
                        edit.Name = MpText.Clean(t, MpHostSettings.MaxNameChars);
                        selected.SetPcValues(new[] { NameValue() }, 0);
                    });
                    return true;
                case HPort:
                    Ask(W("Port (1024 to 65533)"), edit.Port.ToString(), 5, SoftwareKeyboard.KeyboardMode.Numeric, false, t =>
                    {
                        if (ushort.TryParse(t, out var p) && p >= 1024 && p <= 65533) { edit.Port = p; selected.SetPcValues(new[] { p.ToString() }, 0); }
                        else Notice(id, W("A port is a number from 1024 to 65533."));
                    });
                    return true;
                case HPassword:
                    Ask(W("Session password (empty: none)"), "", 32, SoftwareKeyboard.KeyboardMode.ASCII, true, t =>
                    {
                        edit.SetPassword(t);                      // (its key now; the text goes no further)
                        selected.SetPcValues(new[] { PasswordValue() }, 0);
                    }, allowEmpty: true);
                    return true;
                case HStart: StartOrStopHosting(); return true;
                case HCode:
                    if (MpSession.Current?.Code != null) { GUIUtility.systemCopyBuffer = MpSession.Current.Code; Notice(id, W("Copied. Give it to the players you want; a host behind a router gives its public address instead.")); }
                    return true;
                case HWaiting:
                {
                    // (the joiner the row shows - never whoever is first now: the row refreshes twice a second, and an Allow is
                    // remembered for good)
                    var s = MpSession.Current;
                    var shown = shownPrompt;
                    bool still = false;
                    if (s != null && shown != null) foreach (var q in s.Prompts) if (q == shown) { still = true; break; }
                    if (!still) { Beep(); Refresh(false); return true; }
                    var ans = selected.selectIndex == 0 ? MpSession.Answer.Allow : selected.selectIndex == 2 ? MpSession.Answer.Block : MpSession.Answer.Deny;
                    s.AnswerPrompt(shown, ans);
                    Done();
                    Refresh(false);
                    return true;
                }
                case PInvite:
                {
                    // (the invite the row shows, if it still waits)
                    var inv = shownInvite;
                    bool yes = selected.selectIndex == 0;
                    if (inv == null || MpTalk.Pending != inv || !MpTalk.Choose(inv, yes)) { Beep(); Refresh(false); return true; }
                    Done();
                    if (yes) Notice(id, W("Accepted. It starts when you close the menu."));
                    Refresh(false);
                    return true;
                }
                case JCode:
                    Ask(W("Join code"), joinCode, 120, SoftwareKeyboard.KeyboardMode.ASCII, false, t => { SetJoinCode(t.Trim()); Refresh(false); }, allowEmpty: true);
                    return true;
                case JPassword:
                    Ask(W("The session's password"), "", 32, SoftwareKeyboard.KeyboardMode.ASCII, true, t => { joinPassword = t; passwordTarget = null; Refresh(false); }, allowEmpty: true);
                    return true;
                case JStart:
                    if (MpSession.Current != null && !MpSession.Current.IsHost) { MpSession.Leave(); Done(); }
                    else
                    {
                        PasswordFor("code:" + joinCode);
                        string err = MpSession.JoinCode(joinCode, joinPassword, remember);
                        if (err != null) Notice(id, W(Reason(err)));
                        else Done();
                    }
                    Refresh(false);
                    return true;
                case PMe:
                    GUIUtility.systemCopyBuffer = MpIdentity.Short(MpIdentity.Mine.Id);
                    Notice(id, W("Copied."));
                    return true;
                case FSave:
                    Ask(W("Profile name"), "", MpProfiles.MaxProfileName, SoftwareKeyboard.KeyboardMode.LanguageSet1, false, t =>
                    {
                        if (MpProfiles.Add(t, edit)) { Done(); Refresh(true); }
                        else if (MpProfiles.LastChangeNotSaved) Notice(id, W("The profile could not be saved: make the game's folder writable."));
                        else Notice(id, W("That name is taken, or there are 10 profiles."));
                    });
                    return true;
            }
            if (id >= JLan && id < JLan + LanRows)
            {
                int i = id - JLan;
                if (i >= lanHosts.Count || MpSession.Current != null) { Beep(); return true; }
                PasswordFor("lan:" + lanHosts[i].Key);
                string err = MpSession.Join(lanHosts[i], joinPassword, remember);
                if (err != null) Notice(id, W(Reason(err))); else Done();
                Refresh(false);
                return true;
            }
            if (IsSaved(id))
            {
                var e = id - JSaved < savedIds.Count ? MpSavedSessions.Find(savedIds[id - JSaved]) : null;
                if (e == null) Beep(); else SavedAction(id, e, selected.selectIndex);
                return true;
            }
            if (id >= FList && id < FList + MpProfiles.MaxProfiles)
            {
                ProfileAction(id - FList, selected.selectIndex);
                return true;
            }
            return false;
        }

        static void StartOrStopHosting()
        {
            var s = MpSession.Current;
            if (s != null && s.IsHost) { MpSession.Leave(); Done(); Refresh(false); return; }
            if (s != null) { Beep(); return; }
            // (hosting takes the rows as they are, and keeps them)
            MpProfiles.SaveCurrent(edit);
            saved = edit.Copy();
            string err = MpSession.Host(edit);
            if (err != null) Notice(HStart, W(Reason(err)));
            else Done();
            Refresh(false);
        }

        static void SavedAction(int row, MpSavedSessions.Entry e, int action)
        {
            switch (action)
            {
                case 0:   // Join
                    if (MpSession.Current != null) { Beep(); Notice(row, W("Leave the session first")); return; }
                    string target = "saved:" + e.Id;
                    if (passwordTarget == target && MpSession.LastEnded == "password") joinPassword = "";      // (the one of the last try was wrong)
                    PasswordFor(target);
                    if (e.AsksPassword && e.PasswordKey == null && joinPassword.Length == 0)
                        Ask(W("The session's password"), "", 32, SoftwareKeyboard.KeyboardMode.ASCII, true, t => { joinPassword = t; passwordTarget = target; JoinSaved(row, e); });
                    else JoinSaved(row, e);
                    return;
                case 1:   // Favourite
                    if (MpSavedSessions.SetFavourite(e.Id, !e.Favourite)) Saved(row); else Notice(row, W("30 favourites: take one out first."));
                    return;
                case 2:   // Change address
                    Ask(W("Address and port"), e.Address + ":" + e.Port, 120, SoftwareKeyboard.KeyboardMode.ASCII, false, t =>
                    {
                        if (!MpSavedSessions.TryAddress(t, out var address, out var port)) { Notice(row, W("That is no address with a port, like 203.0.113.7:7777.")); return; }
                        MpSavedSessions.SetAddress(e.Id, address, port);
                        Saved(row, W("Saved."));
                    });
                    return;
                case 3:   // Forget
                    window.PcAsk(W("Forget this session?") + " " + MpText.Plain(e.Name), yes => { if (yes) { MpSavedSessions.Forget(e.Id); Saved(row); } });
                    return;
            }
        }

        static void Saved(int row, string text = null)
        {
            if (MpSavedSessions.Problem != null) text = W(MpSavedSessions.Problem); else Done();
            Refresh(false);                            // (first: the row can be another session's now, or gone)
            Notice(row, text);                         // (null: an earlier one is over)
        }

        static void JoinSaved(int row, MpSavedSessions.Entry e)
        {
            string err = MpSession.Join(e, joinPassword, remember);
            if (err != null) Notice(row, W(Reason(err))); else { triedRow = row; Done(); }
            Refresh(false);
        }

        static void ProfileAction(int index, int action)
        {
            var list = MpProfiles.All;
            if (index >= list.Count) { Beep(); return; }
            string name = list[index].Name;
            switch (action)
            {
                case 0:   // Load: the Host page's rows
                    edit = list[index].Settings.Copy();
                    ShowHostRows();
                    Notice(FList + index, W("Loaded into the Host page. Save the settings when you leave to keep them."));
                    Done();
                    break;
                case 1:   // Save over
                    window.PcAsk(W("Save the Host page's settings over this profile?") + " " + name, yes =>
                    {
                        if (yes) { MpProfiles.Overwrite(index, edit); Notice(FList + index, W("Saved.")); }
                    });
                    break;
                case 2:   // Rename
                    Ask(W("Profile name"), name, MpProfiles.MaxProfileName, SoftwareKeyboard.KeyboardMode.LanguageSet1, false, t =>
                    {
                        if (MpProfiles.Rename(index, t)) { Done(); Refresh(true); }
                        else if (MpProfiles.LastChangeNotSaved) Notice(FList + index, W("The profile could not be saved: make the game's folder writable."));
                        else Notice(FList + index, W("That name is taken."));
                    });
                    break;
                case 3:   // Delete
                    window.PcAsk(W("Delete this profile?") + " " + name, yes =>
                    {
                        if (yes) { MpProfiles.Delete(index); Refresh(true); }
                    });
                    break;
            }
        }

        static void ShowHostRows()
        {
            Row(HName)?.SetPcValues(new[] { NameValue() }, 0);
            Row(HPort)?.SetPcValues(new[] { edit.Port.ToString() }, 0);
            Row(HPassword)?.SetPcValues(new[] { PasswordValue() }, 0);
            Row(HLan)?.SetSelectIndex(edit.Lan ? 0 : 1, true, false);
            Row(HPlayers)?.SetSelectIndex(edit.MaxPlayers - MpHostSettings.MinPlayers, true, false);
            Row(HCheats)?.SetSelectIndex(edit.Cheats ? 1 : 0, true, false);
            Row(HBoosts)?.SetSelectIndex(edit.Boosts ? 0 : 1, true, false);
        }

        static void Paste()
        {
            string t = GUIUtility.systemCopyBuffer ?? "";
            if (t.Length > 300) t = t.Substring(0, 300);
            t = t.Trim();
            if (!MpJoinCode.TryParse(t, out _, out _, out _)) { Notice(JCode, W("The clipboard holds no join code.")); return; }
            SetJoinCode(t);
            if (noticeRow == JCode) notice = null;              // (the last paste's "no join code" is over)
            Done();
            Refresh(false);
            window?.PcRefreshDescription();
        }

        // a new code: a password set for the code before it (or already used for another target) is not kept for it
        static void SetJoinCode(string code)
        {
            if (code == joinCode) return;
            if (passwordTarget != null || joinCode.Length > 0) { joinPassword = ""; passwordTarget = null; }
            joinCode = code;
        }

        // a join to target: the password goes with it only if it was set for it (or not used yet)
        static void PasswordFor(string target)
        {
            if (passwordTarget != null && passwordTarget != target) joinPassword = "";
            passwordTarget = target;
        }

        // the game's keyboard; done gets the text (not called when cancelled)
        static void Ask(string header, string text, int max, SoftwareKeyboard.KeyboardMode mode, bool hidden, Action<string> done, bool allowEmpty = false)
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
            global::Audio.AudioManager.Instance.PlaySe(AK.EVENTS.UI_COMMON_DECIDE, null);
            SoftwareKeyboard.Open(param, (t, err) => (true, string.Empty), (ok, t) =>
            {
                if (ok && t != null) done(t);
                window?.PcRefreshDescription();
            });
        }

        static void Notice(int row, string text)
        {
            notice = text; noticeRow = row;
            window?.PcRefreshDescription();
        }

        static void Beep() => global::Audio.AudioManager.Instance.PlaySe(AK.EVENTS.UI_COMMON_BEEP, null);
        static void Done() => global::Audio.AudioManager.Instance.PlaySe(AK.EVENTS.UI_COMMON_DONE, null);

        // ------------------------------------------------------------------ values, saving, defaults

        public static bool OnValueChanged(SettingMenuItem item)
        {
            if (!Owns(item)) return false;
            int id = (int)item.configId, i = item.selectIndex;
            switch (id)
            {
                case JRemember: remember = i == 1; break;
                case HLan: edit.Lan = i == 0; break;
                case HPlayers: edit.MaxPlayers = i + MpHostSettings.MinPlayers; break;
                case HCheats: edit.Cheats = i == 1; break;
                case HBoosts: edit.Boosts = i == 0; break;
            }
            if (id >= PList && id < PList + players.Count) playerChoice[players[id - PList].Id] = i;
            // (a mute is at once and for this session: not part of "save these settings?")
            if (id >= SList && id < SList + others.Count) MpChat.SetMuted(MpSession.SlotOf(others[id - SList]), i == 1);
            if (notice != null && noticeRow != id) notice = null;
            return true;
        }

        public static bool Pending
        {
            get
            {
                if (!Active || edit == null) return false;
                if (!edit.SameAs(saved)) return true;
                foreach (var e in players)
                    if (playerChoice[e.Id] != (e.Blocked ? 1 : 0)) return true;
                return false;
            }
        }

        /// <summary>The window's "save these settings?" yes.</summary>
        public static void Accept()
        {
            if (!Active) return;
            MpProfiles.SaveCurrent(edit);
            saved = edit.Copy();
            foreach (var e in players)
            {
                int c = playerChoice[e.Id];
                if (c == (e.Blocked ? 1 : 0)) continue;
                if (c == 2) MpKnownPlayers.Remove(e.Id);
                else if (c == 1) MpKnownPlayers.Block(e.Id, e.Name);
                else MpKnownPlayers.Allow(e.Id, e.Name);
            }
        }

        /// <summary>The window's Y: the Host page's settings back to the defaults (players are left as they are).</summary>
        public static void ResetToDefault()
        {
            if (!Active) return;
            edit = new MpHostSettings();
            ShowHostRows();
        }

        /// <summary>The window closes: its LAN list stops listening.</summary>
        public static void Closed()
        {
            if (!Active) return;
            Active = false;
            browser?.Dispose(); browser = null;
            if (content != null) ShowOwnTitle(content, false);
            window = null;
        }

        // ------------------------------------------------------------------ the description under the list

        public static MessageTextParseDataModel Description(SettingMenuItem item, MessageMsgFile optionFile)
        {
            if (!Owns(item) || optionFile == null) return null;
            int id = (int)item.configId;
            if (notice != null && noticeRow == id) return Two(item, optionFile, notice);
            string text;
            switch (id)
            {
                case HName: text = W("The name others see in their LAN list. A: type it."); break;
                case HPort: text = W("The port players connect to. Hosting opens this and the next. A: type it."); break;
                case HPassword: text = W("The password players must enter; it is never stored. A: set it, X: none."); break;
                case HLan: text = W("Visible: players on this network find it. Hidden: only with the join code."); break;
                case HPlayers: text = W("How many players at most, you included."); break;
                case HCheats: text = W("Whether players who use cheats, or did since their start, may join."); break;
                case HBoosts: text = W("Whether players with boosted shiny odds or Poké Radar IVs may join."); break;
                case HStart: text = W("A: start or stop. New players wait for your yes, those you allowed don't."); break;
                case HCode:
                    text = MpSession.Current?.Code != null && MpSession.Current.IsHost ? MpSession.Current.Code + "   " + W("A: copy it.")
                                                                                     : W("What players type or paste to join. A: copy it.");
                    break;
                case HWaiting:
                {
                    var p = MpSession.Current?.Prompts.Count > 0 ? MpSession.Current.Prompts[0] : null;
                    text = p != null ? W("Wants to join for the first time. Their player id:") + " " + p.ShortId + ". " + W("Choose, then A.")
                                     : W("Players joining for the first time wait here for your answer.");
                    break;
                }
                case PInvite:
                    text = MpTalk.Pending != null ? W("Another player invites you. Choose, then A; an accepted invite starts when you close the menu.")
                                                  : W("Invites from other players wait here for your answer.");
                    break;
                case JCode: text = (joinCode.Length > 0 ? MpText.Plain(joinCode) + "   " : "") + W("The host's join code. A: type it, X: paste it."); break;
                case JPassword: text = W("The session's password, if it has one. A: type it, X: clear it."); break;
                case JRemember: text = W("Yes: once a password has worked, it is kept with the session below."); break;
                case JStart: text = W("A: join with the code, or leave the session."); break;
                case JStatus:
                    text = MpSession.LastDetail.Count > 0 && MpSession.Current == null ? string.Join("; ", MpSession.LastDetail) : StateText(MpSession.Current);
                    break;
                case PMe: text = W("How hosts recognise you. Read it to a host who asks. A: copy it."); break;
                case FSave: text = W("Keep the Host page's settings under a name (up to 10)."); break;
                default:
                    if (IsSaved(id))
                    {
                        var e = id - JSaved < savedIds.Count ? MpSavedSessions.Find(savedIds[id - JSaved]) : null;
                        text = MpSavedSessions.Problem != null ? W(MpSavedSessions.Problem) : e == null ? W("Saved sessions") : W("Last joined") + " " + e.Date + ". "
                            + (e.PasswordKey != null ? W("Its password is remembered.") + " " : e.AsksPassword ? W("It asks for a password.") + " " : "") + W("Choose, then A.");
                    }
                    else if (id >= JLan && id < JLan + LanRows)
                        text = W("Sessions on this network. Check the letters with the host first. A: join.");
                    else if (id >= SList && id < SList + SessionRows)
                        text = W("In this session now. Muted: you don't see their chat lines and news.");
                    else if (id >= PList && id < PList + PlayerRows)
                        text = id - PList < players.Count ? W("Remembered") + " " + players[id - PList].Date + ", " + MpIdentity.Short(players[id - PList].Id) + ". "
                            + W("Allowed: joins at once. Blocked: always refused. Forget: asks again.") : W("Players you allow or block appear here.");
                    else text = W("Load, save over, rename or delete: choose, then A.");
                    break;
            }
            return Two(item, optionFile, text);
        }

        static MessageTextParseDataModel Two(SettingMenuItem item, MessageMsgFile file, string text)
        {
            return PcDisplayOptions.HelpModel(item, file, text);
        }
    }
}
#endif
