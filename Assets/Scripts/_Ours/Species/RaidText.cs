#if !SWITCH
// Raids: the lines of the battle in the player's language (the words: RaidWords). The engine names a line by a number; ours lie past its own.
using System;
using Dpr.Battle.Logic;
using PcPlatform;

namespace NatDex
{
    public static class RaidText
    {
        const int First = 2200;
        public const int ShieldUp = 2200, ShieldDown = 2201, ResetPlayers = 2202, ResetBoss = 2203, DrainTera = 2204, ExtraMove = 2205, PlainShieldUp = 2206, DrainFocus = 2207,
            CheerAttack = 2210, CheerDefence = 2211, CheerHeal = 2212, Lost = 2213, Won = 2214, Back = 2215,
            CrystalBroke = 2216, CrystalHolds = 2217, Last = CrystalHolds;     // (a wild Terastallized Pokemon's, no raid's: TeraWildBattle)

        static string Line(int id) => id switch
        {
            ShieldUp => RaidWords.ShieldUpTera, PlainShieldUp => RaidWords.ShieldUp, ShieldDown => RaidWords.ShieldDown,
            ResetPlayers => RaidWords.ResetPlayers, ResetBoss => RaidWords.ResetBoss, DrainTera => RaidWords.DrainTera, DrainFocus => RaidWords.DrainFocus,
            ExtraMove => RaidWords.ExtraMove, CheerAttack => RaidWords.CheerAttack, CheerDefence => RaidWords.CheerDefence, CheerHeal => RaidWords.CheerHeal,
            Lost => RaidWords.Lost, Won => RaidWords.Won, Back => RaidWords.Returned,
            CrystalBroke => RaidWords.CrystalBroke, CrystalHolds => RaidWords.CrystalHolds,
            _ => null
        };

        /// <summary>One of our texts in the player's language.</summary>
        public static string Word(string english)
        {
            var m = global::Dpr.Message.MessageManager.Instance;
            return RaidWords.In(RiftWords.Index((int)m.UserLanguageID, m.IsKanji), english);
        }

        /// <summary>BattleStr.MakeStringSet (NatDexBattleText): true when the line is a raid's.</summary>
        public static bool Make(BattleStr self, int id, int[] args, out global::Dpr.Message.MessageTextParseDataModel model)
        {
            model = null;
            string text = id is < First or > Last ? null : Line(id);
            // A line with a trainer's name reads its arguments by a number past ten before it corrects it. The server's lists are long enough; those a
            // move's sequence makes itself hold two, and only in a raid do they name a trainer ("Mira's Metagross ...").
            if (text == null)
            {
                if (args == null || args.Length >= 16 || !RaidBattle.Is(self.mainModule)) return false;
                var longer = new int[24];
                Array.Copy(args, longer, args.Length);
                model = self.MakeStringSet(id, longer);
                return true;
            }
            string name = "";
            if (args != null && args.Length > 0)
                name = id is >= CheerAttack and <= CheerHeal or Back ? self.mainModule.GetClientTrainerName((byte)args[0])
                    : self.pokeCon.GetPokeParamConst((byte)args[0]).GetSrcDataConst().GetNickName();
            model = global::Nuzlocke.NzText.Model(self._msgFiles[0], "BTL_STRID_STD_Ball_NG1", Word(text).Replace("{0}", name));
            model.ApplyFormat();
            return true;
        }
    }
}
#endif
