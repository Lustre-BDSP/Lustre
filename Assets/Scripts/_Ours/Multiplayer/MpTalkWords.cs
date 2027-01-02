#if !SWITCH
// What the boxes between two players say (MpTalk, MpDeal, MpBattle, MpTrade), in the game's language.
//
// Where the game's own link rooms have words that fit, those are used: read from the player's own game when a box opens, by their label
// (none of them stands here). Otherwise, and when a label is missing (a mod), our own sentence out of PcStartMenuWords.
using System;
using Dpr.Message;

namespace Udpr.Multiplayer
{
    public static class MpTalkWords
    {
        const string Link = "dp_net_communication", Rules = "ss_net_net_btl";

        public static string W(string english, params object[] args) => PcPlatform.PcStartMenuWords.W(english, args);

        public static string Waiting(string name) => Game(Link, "7-msg_union_connect_00_04", name) ?? W("Waiting for {0} to answer...", name);
        public static string NoAnswer(string name) => Game(Link, "7-msg_union_talkboy_00_06", name) ?? W("{0} did not answer.", name);
        public static string WhichBattle => Game(Link, "8-msg_connect_colosseum_02") ?? W("Which kind of battle?");
        public static string Kind(MpDeal.Kind k) => k == MpDeal.Kind.Trade ? Game(Link, "7-msg_union_select_04") ?? W("Trade")
            : k == MpDeal.Kind.Team ? W("Team up") : Game(Link, "7-msg_union_select_03") ?? W("Battle");
        public static string Rule(MpDeal.Mode m) => m == MpDeal.Mode.Double ? Game(Rules, "SS_net_net_btl_002") ?? W("Double Battle")
            : Game(Rules, "SS_net_net_btl_001") ?? W("Single Battle");

        /// <summary>The game's message `label` with this player's name in it, or null: not there, or not a sentence with the name.</summary>
        static string Game(string file, string label, string name = null)
        {
            if (PcPlatform.PcStartMenuWords.TestLang > 0) return null;           // (a test of our words in another language than the game's)
            try
            {
                var texts = MessageManager.Instance;
                var from = texts != null && texts.IsInitialize ? texts.GetMsgFile(file) : null;
                if (from == null || !from.IsValidData() || from.GetLabelIndex(label) < 0) return null;
                string text;
                if (name == null) text = from.GetFormattedMessage(label);
                else
                {
                    // (a deal can end while a person of the game is talking: the word that waits there for their next message stays)
                    var words = texts.TagWordBuffer.WordParamArray;
                    var before = words[0];
                    try
                    {
                        MessageWordSetHelper.SetPlayerNickNameWord(0, new PlayerNameData { nickName = name, lanugageId = texts.UserLanguageID });
                        text = from.GetFormattedMessage(label);
                    }
                    finally { words[0] = before; }
                    if (text == null || !text.Contains(name)) return null;
                }
                return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
            }
            catch (Exception e) { UnityEngine.Debug.Log("[MpTalk] no words of the game (" + label + "): " + e.GetType().Name); return null; }
        }
    }
}
#endif
