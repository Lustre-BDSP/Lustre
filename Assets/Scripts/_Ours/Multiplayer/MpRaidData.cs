#if !SWITCH
// Multiplayer raids: what goes over the wire about one raid (NatDex.RaidSpec), and the checks of it. The frame around it, the place and the people's
// sides are those of every team battle (MpTeamData). docs/MULTIPLAYER_SECURITY.md "Raids".
//
// The boss is caught by everybody who wins, so it is checked like a traded Pokemon, and like something that can be behind a tear. Its moves, HP and
// Tera type follow from it: every game works them out itself and what the starter's game says is only compared.
using System;
using NatDex;

namespace Udpr.Multiplayer
{
    public static class MpRaidData
    {
        /// <summary>The spec of a raid in this place, as MpTeamData sends it.</summary>
        public static MpTeamSpec Of(RaidSpec raid, byte arena, byte weather, ushort effect, short effectBattle)
        {
            var s = new MpTeamSpec { Kind = MpTeam.FightKind.Raid, Arena = arena, Weather = weather, Effect = effect, EffectBattle = effectBattle, Raid = raid };
            Name(s);
            return s;
        }

        static void Name(MpTeamSpec s)
        {
            s.Foes[0].Add(s.Raid.Fighter); s.Foes[0].Add(s.Raid.Found);
            foreach (var p in s.Raid.Partners) s.Foes[1].Add(p.Poke);
        }

        internal static MpWriter Write(MpWriter w, RaidSpec raid)
        {
            var boss = raid.Boss;
            w.U8((byte)raid.Difficulty).U8(raid.Tera ? 1 : 0);
            MpTeamData.Write(w, raid.Found);
            w.U16(raid.HpHundredths).U8(boss.TeraType + 1);
            for (int i = 0; i < 4; i++) w.U16(i < boss.Moves.Length ? boss.Moves[i] : 0);
            w.U16(boss.ExtraMove).U8(raid.Partners.Count);
            foreach (var p in raid.Partners) { w.U8(p.TrainerType).U8(p.Tera ? 1 : 0); MpTeamData.Write(w, p.Poke); }
            return w;
        }

        internal static bool Read(MpReader r, MpTeamSpec into, ref string why, ref MpLack lack)
        {
            why = "a raid cut short";
            if (!r.U8(out var difficulty) || !r.U8(out var tera)) return false;
            if (difficulty > (byte)RaidTable.Difficulty.Hard || tera > 1) { why = "a raid out of range"; return false; }
            var raid = new RaidSpec { Difficulty = (RaidTable.Difficulty)difficulty, Tera = tera == 1 };
            if (!MpTeamData.Read(r, true, out raid.Found, ref why, ref lack)) return false;
            why = "a raid cut short";
            if (!r.U16(out var hp) || !r.U8(out var type) || type > 18) return false;
            var moves = new ushort[4];
            for (int i = 0; i < 4; i++) if (!r.U16(out moves[i])) return false;
            if (!r.U16(out var extra) || !r.U8(out var n) || n > RaidSpec.Places - 2) return false;
            for (int i = 0; i < n; i++)
            {
                if (!r.U8(out var trainer) || !r.U8(out var its) || its > 1) { why = "a partner"; return false; }
                if (!MpTeamData.Read(r, true, out var poke, ref why, ref lack)) return false;
                raid.Partners.Add(new RaidMaker.Partner { TrainerType = trainer, Tera = its == 1, Poke = poke });
            }
            into.Raid = raid;
            if (lack != MpLack.None) return true;                       // (this game cannot know what the maker does with it: no battle)
            why = raid.Fault();
            if (why != null) return false;
            raid.WorkOut();
            var boss = raid.Boss;
            into.Differs = Math.Abs(hp - raid.HpHundredths) > 1 || type != boss.TeraType + 1 || extra != boss.ExtraMove;
            for (int i = 0; i < 4; i++) into.Differs |= moves[i] != (i < boss.Moves.Length ? boss.Moves[i] : 0);
            boss.HpFactor = hp / 100f;                                  // (as in the starter's game: another processor may round the last digit differently)
            Name(into);
            return true;
        }
    }
}
#endif
