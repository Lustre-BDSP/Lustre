#if !SWITCH
// Multiplayer: the host hears that a first-time joiner is waiting (docs/MULTIPLAYER_SECURITY.md, "Host approval"). NOT
// shipped code.
//
// A host is told when somebody joins for the first time, so that they can verify them, but the message must not
// interrupt the host. So nothing opens and the input is never taken: the chat
// feed (MpChatBox) gets a line, "<name> wants to join: Multiplayer > Host", and while any joiner waits a pinned row above the
// feed counts down ("Join request, 42 s: <name> <player id>, +1 more"). The host answers when they choose, on the Multiplayer
// window's Host page (its "Waiting to join" row: Allow / Deny / Block - the Options window's rows, so pad, keyboard and mouse);
// that window opens on the Host page while someone waits. Unchanged: remembered players are never asked, the joiner sees it is
// waiting, an unanswered joiner times out after MpSession.PromptSeconds and is told, and up to MpSession's cap wait in order.
// Names are cleaned text (MpText.Plain), shown with no tags.
using System.Collections.Generic;
using PcPlatform;

namespace Udpr.Multiplayer
{
    public static class MpJoinNotice
    {
        static void Log(string s) { UnityEngine.Debug.Log("[MpJoinNotice] " + s); }

        internal static void Install()
        {
            MpSession.PromptAdded -= OnPromptAdded;
            MpSession.PromptAdded += OnPromptAdded;
        }

        static void OnPromptAdded(MpSession.Prompt p)
        {
            var s = MpSession.Current;
            if (s == null || !s.IsHost || p == null) return;
            Log("a joiner is waiting: " + p.ShortId);
            // (the menu and page names as the window shows them, so the notice always points at what is on screen)
            MpChat.Notice(PcStartMenuWords.W("{0} wants to join: {1} > {2}", MpText.Plain(p.Name), PcStartMenuWords.W("Multiplayer"), PcStartMenuWords.W("Host")));
        }

        /// <summary>Someone is waiting for this host's answer.</summary>
        public static bool Waiting
        {
            get
            {
                var s = MpSession.Current;
                return s != null && s.IsHost && s.Prompts.Count > 0;
            }
        }

        /// <summary>The pinned row's text while someone waits (the first in line, the seconds left, how many more), else null.</summary>
        public static string Pinned()
        {
            var s = MpSession.Current;
            if (s == null || !s.IsHost) return null;
            IReadOnlyList<MpSession.Prompt> list = s.Prompts;
            if (list.Count == 0) return null;
            var p = list[0];
            int left = UnityEngine.Mathf.Max(0, UnityEngine.Mathf.CeilToInt(MpSession.PromptSeconds - (UnityEngine.Time.realtimeSinceStartup - p.Shown)));
            // (the countdown first: a long name is cut at the row's end, never the time left)
            string text = PcStartMenuWords.W("Join request, {0} s: {1}", left, MpText.Plain(p.Name) + " " + p.ShortId);
            if (list.Count > 1) text += PcStartMenuWords.W(", +{0} more", list.Count - 1);
            return text;
        }
    }
}
#endif
