#if !SWITCH
// National Dex mod: battle lines that a newer game has and BDSP's text table does not.
// Our own (2026-12-18, one table since 2026-12-22). The National Dex import adds the lines to each language's btl_set and btl_std from
// the player's own dumps, under those games' label names (NatDexLabels.ApplyBattle). Two kinds:
//  - BDSP's own list of labels (BTL_STRID_SET / _STD.LABEL) names the line and the game's code asks for it; only the row was missing.
//    Nothing to do here once the row is there.
//  - a line past that list. It gets an id past it, is asked for as a SET line, and is made here by its label (BattleStr.MakeStringSet
//    reaches this through the m184 hook). Without the texts (that game's dump was not supplied) an id shows BDSP's closest line, or
//    nothing.
// A line without a text never shows: BDSP puts its placeholder row ("two dots", BTL_STRID_STD_NULL) in its place; the message queue drops
// that row (Placeholder, m214) and the log names the line once.
using System.Collections.Generic;
using Dpr.Battle.Logic;
using Dpr.Message;

namespace NatDex
{
    public static class BattleText
    {
        // Arguments in brackets; the first is the Pokemon whose side picks the variant.
        public const int
            Corrode = 2100,             // Corrosive Gas (user, target, item)
            CorrodeFail = 2101,         // ... on a target it cannot affect (target)
            ShedTail = 2102,            // the doll (user)
            TeraShell = 2103,           // (holder; the ability, for the fallback only)
            MeteorBeam = 2104,          // the charge (user)
            Poltergeist = 2105,         // (target, item)
            ThunderCage = 2106,         // (target, user)
            Revived = 2107,             // Revival Blessing (the one that is back)
            QuickDraw = 2108,           // (holder, ability)
            SaltCure = 2109,            // (target)
            ChillyReception = 2110,     // before the move (user)
            DoubleShock = 2111,         // (user)
            LingeringAroma = 2112,      // (the one that has it now; the ability, for the fallback only)
            WindCharge = 2113,          // Wind Power, Electromorphosis (holder, the move)
            ZeroToHero = 2114,          // (holder)
            SunBoost = 2115, SunBoostEnd = 2116,                // Protosynthesis (holder)
            TerrainBoost = 2117, TerrainBoostEnd = 2118,        // Quark Drive (holder)
            Heightened = 2119,          // ... 2119-2123: the stat, in the order of ParadoxStat (holder)
            VesselOfRuin = 2124, SwordOfRuin = 2125, TabletsOfRuin = 2126, BeadsOfRuin = 2127,     // (holder)
            SupremeOverlord = 2128,     // (holder)
            SunPulse = 2130, SunPulseBasked = 2131,             // Orichalcum Pulse: it brings the sun / the sun is there (holder)
            TerrainEngine = 2132, TerrainEngineUsed = 2133,     // Hadron Engine, the same
            Hospitality = 2134,         // (holder, ally)
            MaskTeal = 2135, MaskWellspring = 2136, MaskHearthflame = 2137, MaskCornerstone = 2138,        // Embody Aspect (holder)
            SyrupBomb = 2139,           // (target)
            SupersweetSyrup = 2140,     // (holder)
            ElectroShot = 2141,         // the charge (user)
            FickleBeam = 2142,          // (user)
            TidyUp = 2143,              // (the user, for nothing: the line names nobody)
            TwiceInARow = 2144,         // Gigaton Hammer, Blood Moon (the move)
            AsOne = 2145;               // (holder)

        enum Kind { One, Two, Same, Numbered }      // variants by one battler, by two; one text for all; Sword/Shield's _T_00..03
        readonly struct Line
        {
            public readonly string Stem; public readonly Kind Kind; public readonly int Fallback; public readonly bool Std;
            public Line(string stem, int fallback = -1, Kind kind = Kind.One, bool std = false) { Stem = stem; Fallback = fallback; Kind = kind; Std = std; }
        }

        // the label's stem, and BDSP's closest line (-1: none, so nothing shows without the text)
        static readonly Dictionary<int, Line> s_lines = new Dictionary<int, Line>
        {
            { Corrode, new Line("Fushokugasu", BTL_STRID_SET.Hatakiotosu, Kind.Two) },
            { CorrodeFail, new Line("FushokugasuMiss", BTL_STRID_SET.WazaFailPoke, Kind.Numbered) },
            { ShedTail, new Line("ShippoKiri", BTL_STRID_SET.MigawariAppear) },
            { TeraShell, new Line("terasushell", BTL_STRID_SET.TokuseiChange) },
            { MeteorBeam, new Line("Meteoburasuta", BTL_STRID_SET.SolarBeam) },
            { Poltergeist, new Line("Porutagaisuto") },
            { ThunderCage, new Line("Sandapurizun_Start", BTL_STRID_SET.Uzusio_Start, Kind.Two) },
            { Revived, new Line("Sosei", BTL_STRID_SET.Relive) },
            { QuickDraw, new Line("QuickDraw") },
            { SaltCure, new Line("Shiozuke") },
            { ChillyReception, new Line("DeochiGag") },
            { DoubleShock, new Line("DenkouSougeki") },
            { LingeringAroma, new Line("TorenaiNioi", BTL_STRID_SET.TokuseiChange) },
            { WindCharge, new Line("KazeUkeHatsuden", BTL_STRID_SET.Juuden) },
            { ZeroToHero, new Line("MightyChange") },
            { SunBoost, new Line("TaiyoNoChikara_Start2") }, { SunBoostEnd, new Line("TaiyoNoChikara_End") },
            { TerrainBoost, new Line("MiraiEngine_Start2") }, { TerrainBoostEnd, new Line("MiraiEngine_End") },
            { Heightened, new Line("up_attack") }, { Heightened + 1, new Line("up_deffence") }, { Heightened + 2, new Line("up_spattack") },
            { Heightened + 3, new Line("up_spdeffence") }, { Heightened + 4, new Line("up_speed") },
            { VesselOfRuin, new Line("WazawaiNoUtsuwa") }, { SwordOfRuin, new Line("WazawaiNoTsurugi") },
            { TabletsOfRuin, new Line("WazawaiNoOfuda") }, { BeadsOfRuin, new Line("WazawaiNoTama") },
            { SupremeOverlord, new Line("SouDaisho") },
            { SunPulse, new Line("HihiironoKodo") }, { SunPulseBasked, new Line("HihiironoKodo2") },
            { TerrainEngine, new Line("HydroEngine") }, { TerrainEngineUsed, new Line("HydroEngine2") },
            { Hospitality, new Line("MotenashiNoKokoro") },
            { MaskTeal, new Line("KamenNoShinkaMidori") }, { MaskWellspring, new Line("KamenNoShinkaido") },
            { MaskHearthflame, new Line("KamenNoShinkakamado") }, { MaskCornerstone, new Line("KamenNoShinkaishizue") },
            { SyrupBomb, new Line("MitsuMamire") },
            { SupersweetSyrup, new Line("kanronamitu") },
            { ElectroShot, new Line("TyoudenkiHou") },
            { FickleBeam, new Line("KimaguLaser", -1, Kind.Same) },
            { TidyUp, new Line("Okatazuke", -1, Kind.Same, std: true) },
            { AsOne, new Line("Zinbaittai") },
            { TwiceInARow, new Line("GigaHammerWarn", BTL_STRID_STD.Waza_NG, Kind.Same, std: true) },
        };

        // BattleStr.get_setStrID's order: own (0), wild (1), opposing (2), trainer (3).
        static readonly string[] OneBattler = { "", "_Y", "_E", "_T" };

        // BattleStr.get_setStrID_Poke2's order: own user + target side (0-3), then wild, opposing, trainer users (and same side).
        static readonly string[] TwoBattlers = { "", "_2Y", "_2E", "_2T", "_Y", "_Y2Y", "_E", "_E2E", "_T", "_T2T" };

        static MessageTextParseDataModel Find(BattleStr battle, in Line line, string label)
        {
            var model = battle.GetMsgFile(line.Std ? BattleStr.MsgSrcID.STD : BattleStr.MsgSrcID.SET)
                ?.GetTextDataModel((line.Std ? "BTL_STRID_STD_" : "BTL_STRID_SET_") + label);
            return model == null || model.IsLabelNull ? null : model;
        }

        // One battler's variant. Corrosive Gas' failure has labels of its own in Sword/Shield, by number.
        static MessageTextParseDataModel FindOne(BattleStr battle, in Line line, int variant) =>
            Find(battle, line, line.Stem + OneBattler[variant])
                ?? (line.Kind == Kind.Numbered ? Find(battle, line, "Fushokugasu_T_0" + variant) : null);

        /// <summary>The imported texts carry this line (for lines with no close one in BDSP; the host's texts decide).</summary>
        internal static bool Has(int strID)
        {
            if (BattleStr.Instance == null || !s_lines.TryGetValue(strID, out var line)) return false;
            return Find(BattleStr.Instance, line, line.Stem) != null;
        }

        /// <summary>A handler's message, at once: line `strID` about `pokeID`.</summary>
        internal static void Say(in EventFactor.EventHandlerArgs args, byte pokeID, int strID, params int[] more)
        {
            var d = new Section_FromEvent_Message.Description { pokeID = pokeID };
            Setup(d.message, strID, pokeID, more);
            Common.Message(args, d);
        }
        internal static void Setup(StrParam message, int strID, int first, params int[] more)
        {
            message.Setup(BtlStrType.BTL_STRTYPE_SET, (ushort)strID);
            message.AddArg(first);
            foreach (int arg in more) message.AddArg(arg);
        }

        public static bool MakeStringSet(BattleStr self, int strID, int[] args, out MessageTextParseDataModel result)
        {
            if (self != null && RaidText.Make(self, strID, args, out result)) return true;
            result = null;
            if (self == null || args == null || !s_lines.TryGetValue(strID, out var line) || args.Length < (line.Kind == Kind.Two ? 2 : 1)) return false;
            string stem = line.Stem;
            var text = line.Kind switch {
                Kind.Two => Find(self, line, stem + TwoBattlers[self.get_setStrID_Poke2((byte)args[0], (byte)args[1], 0)]),
                Kind.Same => Find(self, line, stem),
                _ => FindOne(self, line, self.get_setStrID((byte)args[0], 0)) };
            if (text == null)
            {
                if (line.Fallback >= 0)
                    result = line.Std ? self.MakeStringStdWithArgArray(line.Fallback, args) : self.MakeStringSet(line.Fallback, args);
                else
                {
                    Missing(strID, stem);
                    result = self.GetMsgFile(BattleStr.MsgSrcID.STD).GetTextDataModelByIndex(0);
                }
                return true;
            }
            result = text;
            var file = self.GetMsgFile(line.Std ? BattleStr.MsgSrcID.STD : BattleStr.MsgSrcID.SET);
            try
            {
                self.registerWords(file, result, args);
                result.ApplyFormat();
            }
            finally { file.ClearWordParam(); }
            return true;
        }

        /// <summary>For the tests: the labels of this table that no imported text answers, variants included.</summary>
        internal static IEnumerable<string> Absent()
        {
            var battle = BattleStr.Instance;
            foreach (var line in s_lines.Values)
            {
                string[] endings = line.Kind switch { Kind.Two => TwoBattlers, Kind.Same => new[] { "" }, _ => OneBattler };
                for (int i = 0; i < endings.Length; i++)
                    if (battle == null || (endings == OneBattler ? FindOne(battle, line, i) : Find(battle, line, line.Stem + endings[i])) == null)
                        yield return line.Stem + endings[i];
            }
        }

        // ---- a line without a text ----

        static readonly HashSet<string> s_missing = new HashSet<string>();
        static int s_placeholders;
        /// <summary>Lines dropped because they had no text (the tests want 0).</summary>
        internal static int Dropped => s_placeholders;

        /// <summary>BattleStr.getTextDataModel (m214, exit): false = it handed out the placeholder.</summary>
        internal static void Looked(BattleStr self, MessageMsgFile file, int strID, bool found)
        {
            if (found) return;
            string[] labels = self.GetMsgSrcID(file) switch {
                BattleStr.MsgSrcID.STD => BTL_STRID_STD.LABEL, BattleStr.MsgSrcID.SET => BTL_STRID_SET.LABEL, _ => null };
            Missing(strID, labels != null && strID >= 0 && strID < labels.Length ? labels[strID] : "id " + strID);
        }
        static void Missing(int strID, string label)
        {
            if (s_missing.Add(label))
                UnityEngine.Debug.Log("[NatDex] no text for battle line " + label + " (" + strID + "): it is left out");
        }

        /// <summary>BattleViewUISystem.SetMessageQueue (m214, entry; true = nothing to show): the placeholder row never reaches the window.</summary>
        internal static bool Placeholder(MessageTextParseDataModel text)
        {
            if (text == null || text.IsLabelNull || text.labelData.labelName != "BTL_STRID_STD_NULL")
            {
                if (text != null && PcPlatform.PcTest.ShowsLines) PcPlatform.PcTest.Line(text);
                return false;
            }
            s_placeholders++;
            PcPlatform.PcTest.Probe("battle_line_missing");
            return true;
        }
    }
}
#endif
