#if !SWITCH
// -pcinput commands for the battle's text lines. Our own (2026-12-22).
//   mega walk moves <from> <to> | abilities <from> <to> | items <from> <to> | list <kind> <n> <n> ...
//                                       two a turn, one for the player's Pokemon and one for the opponent: a move each uses; an ability each
//                                       has and comes "in" with; an item each holds, at 30% HP. Both use Tackle for the last two. HP, PP,
//                                       stat stages and conditions are restored before each turn. FAILs when a line without a text was asked for (it names them) or a
//                                       turn does not end. Every line shown is logged ("line <label>: <text>")
//   mega enter <c> <sp> <ability>       at the start of the next turn that Pokemon has the ability and comes "in" with it
//   assert mega table                   every label of BDSP's two lists that a move, ability or item can ask for has a text, NatDex.BattleText's
//                                       in every variant, and no line has a third row that does not scroll
//   assert mega nolines <n>             n lines so far had no text
using System;
using System.Collections.Generic;
using System.Linq;
using Dpr.Battle.Logic;
using Dpr.Message;
using Pml;
using Pml.WazaData;

namespace PcPlatform
{
    public static partial class PcTest
    {
        // Labels of what Lustre does not have (NatDexLabels' list), or that another table answers.
        static readonly string[] s_noText = { "Shooter_", "TripleMove", "Kyoumei", "Izanau", "dummy_", "GShockWave", "RAID_", "Royal_", "PutRoyal",
            "PutTriple", "RotateL", "RotateR", "Rotom_", "ZROTOM", "Nusi_", "WinNusi", "DefaultPowerUp", "Intrude_", "vsJoker", "vsLegendDemo", "FR_Ready",
            "Encount_", "UseItem_Shooter", "Temp_", "OccurAPower", "SkyBattleFail", "SirenEscape", "UB_SecretName", "Captureup", "BallThrowLevelCap",
            "Ball_NG", "EscapeProhibit", "GetExp_Bench", "ResetMove", "SafariAnnounce02", "Net_btl_009" };

        // In a walk these end the battle, empty the field or cannot be chosen: forcing out, Teleport, fainting on purpose, Perish Song; or
        // they ask for a party member: U-turn, Volt Switch, Parting Shot, Flip Turn, Shed Tail, Chilly Reception.
        static readonly HashSet<int> s_walkSkips = new HashSet<int> { 18, 46, 100, 120, 153, 195, 262, 361, 369, 461, 509, 515, 521, 525, 575, 802, 812, 880, 881 };
        static bool Walks(int move) => !s_walkSkips.Contains(move) && move is not (>= 622 and <= 658 or >= 695 and <= 703 or 719 or >= 723 and <= 728 or 743
            or >= 757 and <= 774) && WAZADATA.GetMaxPP((WazaNo)move, 0) > 0;

        static List<int> s_walk;
        static int s_walkAt, s_walkDropped;
        static float s_walkFrom;
        static bool s_walkFresh;
        static string s_walkKind;
        static Action<MainModule> s_onStore;

        internal static bool ShowsLines => PcInput.Scripted;
        internal static void Line(MessageTextParseDataModel text)
        {
            var rows = text.GetLineMessageDataArray();
            Log("line " + (text.IsLabelNull ? "?" : text.labelData.labelName) + ": " + (rows == null ? "" : string.Join(" / ", rows.Select(r => r.GetText()))));
        }

        static bool LinesWalk(string[] a, float t, ref global::nn.hid.NpadButton buttons)
        {
            if (t == 0f)
            {
                bool list = a[2] == "list";
                s_walkKind = list ? a[3] : a[2];
                int[] n = a.Skip(list ? 4 : 3).Select(I).ToArray();
                IEnumerable<int> all = list ? n : Enumerable.Range(n[0], n[1] - n[0] + 1);
                if (s_walkKind == "moves" && !list) all = all.Where(Walks);
                if (s_walkKind == "items" && !list) all = all.Where(i => i is not ((int)ItemNo.REDDOKAADO or (int)ItemNo.DASSYUTUBOTAN));   // (they swap a Pokemon)
                if (s_walkKind == "items") all = all.Where(i => Dpr.Battle.Logic.Handler.Item.GET_FUNC_TABLE.Any(e => (int)e.itemno == i));
                s_walk = all.ToList();
                s_walkAt = -1;
                s_walkDropped = NatDex.BattleText.Dropped;
                Log("mega walk " + s_walkKind + ": " + s_walk.Count + " in " + (s_walk.Count + 1) / 2 + " turns");
            }
            var main = MegaMain();
            if (s_walkAt >= 0)
            {
                string[] turn = { "mega", "turn", s_walkKind == "moves" ? s_walk[s_walkAt].ToString() : "33", "t=75" };
                bool done = RulesTurn(turn, s_walkFresh ? 0f : t - s_walkFrom, ref buttons);
                s_walkFresh = false;
                if (!done) return false;
            }
            s_walkAt = s_walkAt < 0 ? 0 : s_walkAt + 2;
            if (s_walkAt >= s_walk.Count || main?.m_battleEnvForServer == null)
            {
                Check(s_walkAt >= s_walk.Count, "mega walk " + s_walkKind + ": " + Math.Min(s_walkAt, s_walk.Count) + " of " + s_walk.Count + " played");
                s_foeMove = 0;
                Check(NatDex.BattleText.Dropped == s_walkDropped, "mega walk " + s_walkKind + ": " + (NatDex.BattleText.Dropped - s_walkDropped) + " lines without a text");
                return true;
            }
            int[] ids = { s_walk[s_walkAt], s_walk[Math.Min(s_walkAt + 1, s_walk.Count - 1)] };
            Log("mega walk " + s_walkKind + " " + ids[0] + " " + ids[1]);
            s_foeMove = s_walkKind == "moves" ? ids[1] : 33;
            var driver = main.m_server.m_battleDriver;
            var fronts = new List<byte>();
            foreach (var env in new[] { main.m_battleEnvForServer, main.m_battleEnvForClient })
                foreach (uint client in new uint[] { 0, 1 })
                {
                    var b = env.m_pokecon.GetPartyData(client).GetMemberData(0);
                    bool server = env == main.m_battleEnvForServer;
                    if (server) fronts.Add(b.GetID());
                    int max = b.GetValue(BTL_POKEPARAM.ValueID.BPP_MAX_HP), hp = b.GetValue(BTL_POKEPARAM.ValueID.BPP_HP);
                    int want = s_walkKind == "items" ? Math.Max(1, max * 30 / 100) : max;
                    if (want < hp) b.HpMinus((ushort)(hp - want)); else b.HpPlus((ushort)(want - hp));
                    b.CurePokeSick();
                    b.RankReset();
                    for (byte k = 0; k < b.WAZA_GetCount(); k++) b.WAZA_IncrementPP(k, 64);
                    if (s_walkKind == "moves" && client == 0) Held(driver, b, server, 155);     // (a berry for Stuff Cheeks and Teatime)
                    if (s_walkKind == "items") Held(driver, b, server, ids[client]);
                }
            if (s_walkKind != "moves") Enter(fronts, s_walkKind == "abilities" ? ids : new[] { 0, 0 });
            s_walkFrom = t;
            s_walkFresh = true;
            return false;
        }

        // The Pokemon take the ability (0: keep theirs) and enter, as the next turn begins: its commands reach the view like any other's.
        static void Enter(List<byte> who, int[] abilities)
        {
            s_onStore += m =>
            {
                var driver = m.m_server.m_battleDriver;
                var register = new PokeIDRegister();
                for (int i = 0; i < who.Count; i++)
                {
                    byte id = who[i];
                    int ability = abilities[i];
                    register.Register(id);
                    if (ability == 0) continue;
                    foreach (var env in new[] { m.m_battleEnvForServer, m.m_battleEnvForClient })
                    {
                        var b = env.m_pokecon.GetPokeParam(id);
                        bool server = env == m.m_battleEnvForServer;
                        if (server) Dpr.Battle.Logic.Handler.Tokusei.Remove(driver.m_eventSystem, b);
                        b.ChangeTokusei((TokuseiNo)ability);
                        if (server) Dpr.Battle.Logic.Handler.Tokusei.Add(driver.m_eventSystem, b);
                    }
                }
                driver.m_sectionContainer.GetSection_AfterMemberIn().Execute(new Section_AfterMemberIn.Result(),
                    new Section_AfterMemberIn.Description { targets = register });
            };
        }

        static bool LinesStep(string[] a)
        {
            if (a[1] != "enter") return false;
            var b = On(MegaMain()?.m_battleEnvForServer, a[2], I(a[3]));
            if (b == null) Check(false, "mega enter: no " + a[3] + " of client " + a[2]);
            else Enter(new List<byte> { b.GetID() }, new[] { I(a[4]) });
            return true;
        }

        static void Held(BattleDriver driver, BTL_POKEPARAM b, bool server, int item)
        {
            if (server) Dpr.Battle.Logic.Handler.Item.Remove(driver.m_eventSystem, b);
            b.SetItem((ushort)item);
            if (server) Dpr.Battle.Logic.Handler.Item.Add(driver.m_eventSystem, b);
        }

        /// <summary>FoeActions: before the turn's order is worked out, on the host.</summary>
        static void OnStore(MainModule main)
        {
            var act = s_onStore;
            s_onStore = null;
            act?.Invoke(main);
        }

        static bool LinesAssert(string[] a)
        {
            if (a[2] == "nolines")
            {
                Check(NatDex.BattleText.Dropped == I(a[3]), "battle lines without a text: " + NatDex.BattleText.Dropped + ", expected " + a[3]);
                return true;
            }
            if (a[2] != "table") return false;
            var absent = new List<string>();
            var tall = new List<string>();
            int rows = 0;
            foreach (var (name, prefix, labels) in new[] { ("ss_btl_set", "BTL_STRID_SET_", BTL_STRID_SET.LABEL), ("ss_btl_std", "BTL_STRID_STD_", BTL_STRID_STD.LABEL) })
            {
                var file = MessageManager.Instance.GetMsgFile(name);
                foreach (string label in labels)
                    if (file.GetTextDataModel(label).IsLabelNull && !s_noText.Any(x => label.StartsWith(prefix + x, StringComparison.Ordinal))) absent.Add(label);
                foreach (var data in file.GetAllLabelDataArray())
                {
                    rows++;
                    int high = 1;
                    foreach (var word in data.wordDataArray)
                        if (word.eventID == MessageEnumData.MsgEventID.NewLine) high++;
                        else if (word.eventID == MessageEnumData.MsgEventID.ScrollPage) high = 1;
                    if (high > 2) tall.Add(data.labelName);
                }
            }
            absent.AddRange(NatDex.BattleText.Absent());
            Check(absent.Count == 0, "battle lines without a text: " + absent.Count + " of " + (BTL_STRID_SET.LABEL.Length + BTL_STRID_STD.LABEL.Length) + " " + string.Join(" ", absent));
            Check(tall.Count == 0, "battle lines with a third row: " + tall.Count + " of " + rows + " " + string.Join(" ", tall));
            return true;
        }
    }
}
#endif
