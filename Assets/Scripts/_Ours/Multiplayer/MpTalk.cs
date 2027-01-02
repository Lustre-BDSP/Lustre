#if !SWITCH
// Multiplayer stage 4: talking to another player in the overworld - the field half of MpDeal.
//
// A (the game's talk button) facing another player's avatar, close by, while the field is idle: "<name>. What would you like to
// do?" with Trade / Cancel (Battle once it is built) -> the invite goes to the host (MpDeal), and "Waiting for <name>..." stays
// up until the answer (closing it withdraws the invite). An invite TO this player never stops them (as with
// the host's join requests, MpJoinNotice): the chat feed says who invites and a pinned row counts down
// (PinnedInvite) and says where to answer for as long as it runs: talking to the inviter asks Accept / Decline first (Asked), and the
// Multiplayer menu opens on its Players page, with the same two (Choose), while an invite waits. A Decline goes at once; an Accept is sent when the player is back in the field (Tick), so a battle or a
// trade never starts under an open menu. An unanswered invite times out (MpDeal.AnswerWait) and the inviter is told, as before.
// Short notices (declined, busy, too far, ...) follow in the message box. Names are cleaned text (MpText.Plain).
// Talking needs the field idle (the FieldManager gate: no menu, event, transition or demo) and no deal of this player's.
using System;
using System.Collections.Generic;
using Dpr.MsgWindow;
using UnityEngine;

namespace Udpr.Multiplayer
{
    public static class MpTalk
    {
        const float TalkReach = 1.6f;          // world units in front (a tile and a half)
        static MsgWindow window;
        static MpDeal.Invitation accepted;         // accepted in the menu: sent when the field is idle again (Tick)
        static bool waiting;                   // "Waiting for ..." is up (this player's own invite)
        static bool menuOpen;
        static int teamAsk = -1;               // whom to ask to team up once the field is idle (the Players page)
        static readonly Queue<string> notices = new Queue<string>();

        static void Log(string s) { UnityEngine.Debug.Log("[MpTalk] " + s); }

        internal static void Install()
        {
            MpDeal.InviteGone -= OnInviteGone; MpDeal.InviteGone += OnInviteGone;
            MpDeal.Invited -= OnInvited; MpDeal.Invited += OnInvited;
            MpDeal.Started -= OnStarted; MpDeal.Started += OnStarted;
            MpDeal.Cancelled -= OnCancelled; MpDeal.Cancelled += OnCancelled;
            MpTrade.Install();
            MpBattle.Install();
            MpTrade.SessionStarted();
        }

        /// <summary>A short notice in the field's message box (queued until the field is idle).</summary>
        public static void Tell(string text)
        {
            if (string.IsNullOrEmpty(text) || notices.Count >= 8) return;
            notices.Enqueue(text);
            Log("notice queued");
        }

        static bool Open => window != null && window.IsOpen;

        /// <summary>Gives the input back - unless a trade or battle took it (a window's close callback can run after one starts).</summary>
        static void Release()
        {
            if (MpTrade.Now == MpTrade.Step.None && MpBattle.Now == MpBattle.Step.None && !MpTeamBattle.Active && !MpTeamField.Holding) PlayerWork.isPlayerInputActive = true;
        }

        static void Close()
        {
            var w = window;
            window = null;
            if (w != null && w.IsOpen) w.CloseWindow();
            Release();
        }

        // ------------------------------------------------------------------ deal events

        static void OnInviteGone(MpDeal.Invitation inv)
        {
            if (accepted == inv) { Log("the accepted invite was withdrawn before it was sent"); accepted = null; }
        }

        static void OnInvited(MpDeal.Invitation inv)
        {
            string who = NameOf(inv.From);
            string menu = PcPlatform.PcStartMenuWords.W("Multiplayer"), page = PcPlatform.PcStartMenuWords.W("Players");
            string line = PcPlatform.PcStartMenuWords.W(inv.Kind == MpDeal.Kind.Trade ? "{0} invites you to trade: {1} > {2}"
                : inv.Kind == MpDeal.Kind.Team ? "{0} wants to team up with you: {1} > {2}"
                : inv.Mode == MpDeal.Mode.Double ? "{0} invites you to a Double Battle: {1} > {2}" : "{0} invites you to a Single Battle: {1} > {2}", who, menu, page);
            MpChat.Notice(line);
        }

        /// <summary>The invite waiting for this player's answer (the oldest), or null.</summary>
        public static MpDeal.Invitation Pending
        {
            get
            {
                if (MpDeal.Current != null) return null;
                foreach (var inv in MpDeal.Invites) if (inv != accepted) return inv;
                return null;
            }
        }

        /// <summary>An invite is waiting for an answer, or was accepted and waits for the field.</summary>
        public static bool InviteWaiting => Pending != null || accepted != null;

        /// <summary>The answer from the Multiplayer menu's Players page (and PcTest mpreply): Decline at once; Accept when the
        /// field is idle again (Tick).</summary>
        public static bool Choose(MpDeal.Invitation inv, bool yes)
        {
            if (inv == null || !Contains(MpDeal.Invites, inv)) return false;
            if (!yes) { Log("declined deal " + inv.Id); MpDeal.Answer(inv, false); return true; }
            accepted = inv;
            Log("accepted deal " + inv.Id + " (sent in the field)");
            return true;
        }

        /// <summary>"Team up" on the Players page: the invite goes out when the field is idle again. False: not possible now.</summary>
        public static bool AskTeam(byte slot)
        {
            if (slot == MpTeam.Me || MpTeam.InTeam || MpDeal.Current != null) return false;
            teamAsk = slot;
            return true;
        }

        /// <summary>The pinned row's text for an invite (MpChatBox), or null.</summary>
        public static string PinnedInvite()
        {
            float now = Time.realtimeSinceStartup;
            if (accepted != null)
            {
                int l = Mathf.Max(0, Mathf.CeilToInt(MpDeal.AnswerWait - (now - accepted.At)));
                return PcPlatform.PcStartMenuWords.W("Invite accepted, {0} s: close the menu to start", l);
            }
            var inv = Pending;
            if (inv == null) return null;
            int left = Mathf.Max(0, Mathf.CeilToInt(MpDeal.AnswerWait - (now - inv.At)));
            string text = PcPlatform.PcStartMenuWords.W(inv.Kind == MpDeal.Kind.Team ? "Team invite, {0} s: {1}" : inv.Kind == MpDeal.Kind.Battle ? "Battle invite, {0} s: {1}" : "Trade invite, {0} s: {1}", left, NameOf(inv.From));
            int more = MpDeal.Invites.Count - 1;
            if (more > 0) text += PcPlatform.PcStartMenuWords.W(", +{0} more", more);
            return text + "\n" + PcPlatform.PcStartMenuWords.W("To answer, talk to them or open {0} > {1}.", PcPlatform.PcStartMenuWords.W("Multiplayer"), PcPlatform.PcStartMenuWords.W("Players"));
        }

        static void OnStarted(MpDeal.Deal d)
        {
            if (waiting) { waiting = false; Close(); }
        }

        static void OnCancelled(MpDeal.Deal d, MpDeal.Reason r)
        {
            if (!waiting)
            {
                // (the host's own invite refused at once - before the waiting message opened)
                if (d.Inviter && !d.Started && d.Id == 0) Tell(MpDeal.ReasonText(r, NameOf(d.Other)));
                return;
            }
            waiting = false;
            Close();
            if (r != MpDeal.Reason.Cancelled || d.Inviter) Tell(MpDeal.ReasonText(r, NameOf(d.Other)));
        }

        static string NameOf(byte slot) => MpText.Plain(MpWorld.NameOf(slot) ?? "?");

        // ------------------------------------------------------------------ every frame / the field idle

        /// <summary>FieldManager.postLateUpdate, every frame.</summary>
        public static void Watch()
        {
            if (waiting && MpDeal.Current == null) { waiting = false; Close(); }
            if (teamAsk >= 0 && !MpSession.InSession) teamAsk = -1;
            if (accepted != null && (!Contains(MpDeal.Invites, accepted) || MpDeal.Current != null)) accepted = null;
        }

        /// <summary>FieldManager.postLateUpdate while the field is idle.</summary>
        public static void Tick()
        {
            if (MpTeamField.Tick()) return;
            MpTrade.CheckJournal();
            if (Open || menuOpen || MpTeamBattle.Active || MpTeamField.Holding || MpTrade.Now != MpTrade.Step.None || MpBattle.Now != MpBattle.Step.None) return;
            if (notices.Count > 0) { Show(notices.Dequeue()); return; }
            if (accepted != null && MpDeal.Current == null)
            {
                var inv = accepted;
                accepted = null;
                if (Contains(MpDeal.Invites, inv)) { Log("sending the accepted deal " + inv.Id); MpDeal.Answer(inv, true); }
                return;
            }
            if (teamAsk >= 0)
            {
                byte to = (byte)teamAsk;
                teamAsk = -1;
                if (MpDeal.Current == null && !MpTeam.InTeam && MpWorld.NameOf(to) != null) { Invite(MpDeal.Kind.Team, to); return; }
            }
            if (MpDeal.Current == null && Dpr.SubContents.Utils.PushA && MpWorldAvatars.InFront(TalkReach, out var slot))
            {
                if (InviteFrom(slot) is MpDeal.Invitation asks) Asked(asks); else Talk(slot);
            }
            else if (FieldInput.PushL()) PickEmote();              // (the game uses L for nothing in the field)
        }

        static void Show(string text)
        {
            PlayerWork.isPlayerInputActive = false;
            window = Nuzlocke.NzText.Show(text, () => { window = null; Release(); }, null, true);
        }

        static MpDeal.Invitation InviteFrom(byte slot)
        {
            foreach (var inv in MpDeal.Invites) if (inv.From == slot && inv != accepted) return inv;
            return null;
        }

        /// <summary>Talking to the player whose invite waits: what they ask, then Accept / Decline / Cancel (the invite goes on waiting).
        /// An answer is for the invite shown here only (Choose): one withdrawn meanwhile is not replaced by another.</summary>
        static void Asked(MpDeal.Invitation inv)
        {
            Log("talking to #" + inv.From + ", who invites this player");
            string text = MpTalkWords.W(inv.Kind == MpDeal.Kind.Trade ? "{0} invites you to trade." : inv.Kind == MpDeal.Kind.Team ? "{0} wants to team up with you."
                : inv.Mode == MpDeal.Mode.Double ? "{0} invites you to a Double Battle." : "{0} invites you to a Single Battle.", NameOf(inv.From));
            menuOpen = true;
            PlayerWork.isPlayerInputActive = false;
            bool picked = false;
            window = Nuzlocke.NzText.Show(text,
                () => { window = null; if (!picked) { menuOpen = false; Release(); } },
                () => MsgWindowManager.OpenCustomMenu(new[] { MpTalkWords.W("Accept"), MpTalkWords.W("Decline"), MpTalkWords.W("Cancel") }, index =>
                {
                    picked = true;
                    var w = window; window = null;
                    if (w != null && w.IsOpen) w.CloseWindow();
                    menuOpen = false;
                    Release();
                    if ((index == 0 || index == 1) && !Choose(inv, index == 0)) Tell(MpTalkWords.W("The invite is no longer open."));
                }),
                false);
        }

        static void Talk(byte slot, string name = null)
        {
            name ??= NameOf(slot);
            Log("talking to #" + slot);
            var kinds = new List<MpDeal.Kind>();
            var labels = new List<string>();
            foreach (MpDeal.Kind k in Enum.GetValues(typeof(MpDeal.Kind)))
                if (MpDeal.Supported(k) && !(k == MpDeal.Kind.Team && MpTeam.InTeam)) { kinds.Add(k); labels.Add(MpTalkWords.Kind(k)); }
            int leave = MpTeam.With(slot) ? labels.Count : -1;
            if (leave >= 0) labels.Add(MpTalkWords.W("Leave the team"));
            int emote = labels.Count;
            labels.Add(MpTalkWords.W("Emote"));
            labels.Add(MpTalkWords.W("Cancel"));
            menuOpen = true;
            PlayerWork.isPlayerInputActive = false;
            bool picked = false;
            window = Nuzlocke.NzText.Show(MpTalkWords.W("{0}. What would you like to do?", name),
                () => { window = null; if (!picked) { menuOpen = false; Release(); } },
                () => MsgWindowManager.OpenCustomMenu(labels.ToArray(), index =>
                {
                    picked = true;
                    var w = window; window = null;
                    if (w != null && w.IsOpen) w.CloseWindow();
                    menuOpen = false;
                    if (index >= 0 && index < kinds.Count && kinds[index] == MpDeal.Kind.Battle) PickRule(slot);
                    else if (index >= 0 && index < kinds.Count) Invite(kinds[index], slot);
                    else if (index == emote) PickEmote();
                    else { if (index >= 0 && index == leave) MpTeam.Leave(); Release(); }
                }),
                false);
        }

        /// <summary>The list of emotes (MpEmote): from the talk menu, or the L button in the field.</summary>
        public static bool PickEmote()
        {
            if (MpSession.Current == null || Open || menuOpen) return false;
            var labels = new string[MpEmote.Count + 1];
            for (int i = 0; i < MpEmote.Count; i++) labels[i] = MpEmote.Name(i);
            labels[MpEmote.Count] = PcPlatform.PcStartMenuWords.W("Cancel");
            menuOpen = true;
            PlayerWork.isPlayerInputActive = false;
            bool picked = false;
            window = Nuzlocke.NzText.Show(PcPlatform.PcStartMenuWords.W("Which emote?"),
                () => { window = null; if (!picked) { menuOpen = false; Release(); } },
                () =>
                {
                    MsgWindowManager.OpenCustomMenu(labels, index =>
                    {
                        picked = true;
                        var w = window; window = null;
                        if (w != null && w.IsOpen) w.CloseWindow();
                        menuOpen = false;
                        Release();
                        if (MpEmote.Ok(index)) MpEmote.Send(index);
                    });
                    SmartPoint.AssetAssistant.Sequencer.Start(Fit());
                },
                false);
            return true;
        }

        // The game stands its lists on the message window, whatever their length: this one is a little higher than the picture. Moved down until
        // its frame is in it.
        static System.Collections.IEnumerator Fit()
        {
            var ui = Dpr.UI.UIManager.Instance;
            var menu = ui != null ? ui.GetCurrentUIWindow<Dpr.UI.ContextMenuWindow>() : null;
            // (the list measures itself for two frames and only then goes to its place)
            for (int frame = 0; menu != null && menuOpen && frame < 20; frame++)
            {
                yield return null;
                if (frame < 3) continue;
                if (menu == null || !(menu.PcTest_WindowRoot is RectTransform root)) yield break;
                var canvas = root.GetComponentInParent<Canvas>();
                if (canvas == null) yield break;
                var screen = (RectTransform)canvas.rootCanvas.transform;
                var corners = new Vector3[4];
                root.GetWorldCorners(corners);
                float over = screen.InverseTransformPoint(corners[1]).y + 4f - screen.rect.yMax;
                if (over > 0f) menu.SetPosition(root.position - screen.TransformVector(new Vector3(0f, over, 0f)));
            }
        }

        static void PickRule(byte slot)
        {
            menuOpen = true;
            bool picked = false;
            window = Nuzlocke.NzText.Show(MpTalkWords.WhichBattle,
                () => { window = null; if (!picked) { menuOpen = false; Release(); } },
                () => MsgWindowManager.OpenCustomMenu(new[] { MpTalkWords.Rule(MpDeal.Mode.Single), MpTalkWords.Rule(MpDeal.Mode.Double), MpTalkWords.W("Cancel") }, index =>
                {
                    picked = true;
                    var w = window; window = null;
                    if (w != null && w.IsOpen) w.CloseWindow();
                    menuOpen = false;
                    if (index == 0 || index == 1) Invite(MpDeal.Kind.Battle, slot, index == 0 ? MpDeal.Mode.Single : MpDeal.Mode.Double);
                    else Release();
                }),
                false);
        }

        /// <summary>Sends the invite and shows the waiting message (PcTest calls this too).</summary>
        public static bool Invite(MpDeal.Kind kind, byte slot, MpDeal.Mode mode = MpDeal.Mode.None)
        {
            if (kind == MpDeal.Kind.Battle && mode == MpDeal.Mode.None) mode = MpDeal.Mode.Single;
            if (!MpDeal.Invite(kind, slot, mode)) { Release(); return false; }
            waiting = true;
            PlayerWork.isPlayerInputActive = false;
            window = Nuzlocke.NzText.Show(MpTalkWords.Waiting(NameOf(slot)), () =>
            {
                window = null;
                Release();
                if (waiting) { waiting = false; MpDeal.Cancel(); Log("invite withdrawn"); }
            }, null, true);
            return true;
        }

        static bool Contains(IReadOnlyList<MpDeal.Invitation> list, MpDeal.Invitation x)
        {
            for (int i = 0; i < list.Count; i++) if (list[i] == x) return true;
            return false;
        }

        // ------------------------------------------------------------------ PcTest

        /// <summary>Answers the waiting invite as the Players page's row does (Choose).</summary>
        public static bool TestAnswer(bool yes) => Choose(Pending, yes);

        /// <summary>Talks to the one who invites this player, as A in front of them does.</summary>
        public static bool TestAsked() { if (Pending is not MpDeal.Invitation inv || Open || menuOpen) return false; Asked(inv); return true; }

        /// <summary>Opens the talk box (with this name) or the question for the battle's rule, with nobody there.</summary>
        public static void TestBox(string name) { if (name != null) Talk(255, name); else PickRule(255); }

        public static string Describe() => (Pending != null ? "invited " + Pending.Id : "") + (accepted != null ? " accepted " + accepted.Id : "")
            + (waiting ? " waiting" : "") + (menuOpen ? " menu" : "")
            + (Open ? " window" : "") + " notices " + notices.Count;

        /// <summary>The text of the last notice shown or queued (PcTest).</summary>
        public static int NoticesQueued => notices.Count;
    }
}
#endif
