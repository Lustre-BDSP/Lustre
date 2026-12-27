#if !SWITCH
// Multiplayer: the sums over this game's own tables that MpTeamRules compares.
//
// Taken in: what a battle reads of a Pokemon. Left out: what it does not (machine lists, egg data, prices, icons, the position of a
// form in the table), so that imports which differ only there still battle each other.
using System;
using Pml;
using Pml.Personal;
using Pml.PokePara;

namespace Udpr.Multiplayer
{
    public static class MpRuleRecords
    {
        const int Metronome = 118, NaturePower = 267, Struggle = 165;

        /// <summary>Which Pokemon this is, the same in both games: its numbers, not its bytes.</summary>
        public static ulong TagOf(PokemonParam p)
        {
            var s = new MpSum().Add((int)p.GetMonsNo()).Add(p.GetFormNo()).Add(p.GetItem()).Add((int)p.GetTokuseiNo()).Add(p.GetPersonalRnd()).Add(p.GetExp());
            for (byte i = 0; i < 4; i++) s = s.Add((int)p.GetWazaNo(i));
            return s.Long;
        }

        public static MpPokeSums Of(PokemonParam p)
        {
            int species = (int)p.GetMonsNo(), form = p.GetFormNo(), item = p.GetItem();
            var r = new MpPokeSums();
            var s = Species(new MpSum(), species, form);
            foreach (int f in BattleForms(species, form)) if (f != form) s = Species(s.Add(f), species, f);
            r.Values = s.Value;
            s = new MpSum();
            for (byte i = 0; i < 4; i++)
            {
                int no = (int)p.GetWazaNo(i), inBattle = NatDex.FormAbilities.BattleMove(p, no);
                s = Move(s, no);
                if (inBattle != no) s = Move(s, inBattle);         // (Behemoth Blade, Behemoth Bash)
            }
            for (byte i = 0; i < 4; i++) if ((int)p.GetWazaNo(i) is Metronome or NaturePower) { s = AnyMove(s); break; }
            r.Moves = s.Value;
            r.Item = Item(new MpSum(), item).Value;
            r.Change = Change(new MpSum(), p, species, form, item).Value;
            return r;
        }

        /// <summary>The rules of every battle: the move of a Pokemon without any left, which of Mega Evolution and Z-Moves are on, and with
        /// one of them that there is a table for it, its Key Stone and its Z-Power Ring.</summary>
        public static uint General()
        {
            var s = Move(new MpSum(), Struggle);
            bool mega = PcPlatform.PcGameOptions.On("mega"), z = PcPlatform.PcGameOptions.On(PcPlatform.PcGameOptions.ZMovesKey);
            return s.Add(mega ? 1 : 0).Add(z ? 1 : 0).Add((mega || z) && Mega.MegaTable.Present ? 1 : 0).Add(mega ? Mega.MegaTable.KeyStoneItem : 0).Add(z ? Mega.MegaTable.ZRingItem : 0).Value;
        }

        /// <summary>The forms this one can take during a battle by itself (Mega Evolution and the rest of the Mega table: Change). A form it cannot
        /// reach is not compared: an import without it still battles.</summary>
        static int[] BattleForms(int species, int form)
        {
            switch (species)
            {
                case 351: return new[] { 0, 1, 2, 3 };
                case 421: case 648: case 681: case 716: case 746: case 778: case 875: case 877: case 888: case 889: case 964: case 1024: return new[] { 0, 1 };
                case 555: return form < 2 ? new[] { 0, 1 } : new[] { 2, 3 };
                case 658: return form is 1 or 2 ? new[] { 1, 2 } : Array.Empty<int>();
                case 718: return form is 2 or 3 or 4 ? new[] { 2, 3, 4 } : Array.Empty<int>();
                case 774: return new[] { form % 7, form % 7 + 7 };
                case 845: return new[] { 0, 1, 2 };
                default: return Array.Empty<int>();
            }
        }

        static MpSum Species(MpSum s, int species, int form)
        {
            if (!PersonalSystem.CheckPokeExist((MonsNo)species, (ushort)form)) return s.Add(-1);
            var d = PersonalSystem.GetPersonalData((MonsNo)species, (ushort)form);
            s = s.Add(d.basic_hp).Add(d.basic_atk).Add(d.basic_def).Add(d.basic_agi).Add(d.basic_spatk).Add(d.basic_spdef).Add(d.type1).Add(d.type2)
                .Add(d.sex).Add(d.tokusei1).Add(d.tokusei2).Add(d.tokusei3).Add(d.weight).Add(d.grow);
            // (the level comes from the experience)
            foreach (uint e in PersonalSystem.GetGrowTable((uint)d.grow).exps) s = s.Add(e);
            // (Eviolite: whether it can still evolve)
            var evolve = PersonalSystem.Pc_AllEvolve?.Evolve;
            return s.Add(evolve != null && d.id < evolve.Length && evolve[d.id].ar is { Length: > 0 } ? 1 : 0);
        }

        static MpSum Move(MpSum s, int no)
        {
            var table = Pml.WazaData.WazaDataSystem.s_wazaTable?.Waza;
            if (no <= 0) return s.Add(0);
            if (table == null || no >= table.Length || !table[no].isValid) return s.Add(-1);
            var m = table[no];
            return s.Add(no).Add(m.type).Add(m.category).Add(m.damageType).Add(m.power).Add(m.hitPer).Add(m.basePP).Add(m.priority).Add(m.hitCountMax).Add(m.hitCountMin)
                .Add(m.sickID).Add(m.sickPer).Add(m.sickCont).Add(m.sickTurnMin).Add(m.sickTurnMax).Add(m.criticalRank).Add(m.shrinkPer).Add(m.damageRecoverRatio)
                .Add(m.hpRecoverRatio).Add(m.target).Add(m.rankEffType1).Add(m.rankEffType2).Add(m.rankEffType3).Add(m.rankEffValue1).Add(m.rankEffValue2)
                .Add(m.rankEffValue3).Add(m.rankEffPer1).Add(m.rankEffPer2).Add(m.rankEffPer3).Add(m.flags);
        }

        // (Metronome picks from the game's own list; Nature Power's moves are on it too)
        static MpSum AnyMove(MpSum s)
        {
            foreach (ushort no in Pml.WazaData.WazaDataSystem.GetYubiWoHuruPermitWazaTable() ?? Array.Empty<ushort>()) s = Move(s, no);
            return s;
        }

        static MpSum Item(MpSum s, int no)
        {
            if (no == 0) return s.Add(0);
            var d = ItemWork.GetItemData((ushort)no);
            if (d == null || d.no != no) return s.Add(-1);
            return s.Add(no).Add(d.type).Add(d.eqp).Add(d.atc).Add(d.nage_atc).Add(d.sizen_atc).Add(d.sizen_type).Add(d.tuibamu_eff).Add(d.battle_func).Add(d.wk_cmn)
                .Add(d.wk_critical_up).Add(d.wk_atc_up).Add(d.wk_def_up).Add(d.wk_agi_up).Add(d.wk_hit_up).Add(d.wk_spa_up).Add(d.wk_spd_up).Add(d.wk_prm_pp_rcv)
                .Add(d.wk_prm_hp_rcv).Add(d.flags0);
        }

        // The rows of the Mega table this Pokemon can reach with what it holds and knows, and what they lead to.
        static MpSum Change(MpSum s, PokemonParam p, int species, int form, int item)
        {
            if (!Mega.MegaOptions.On) return s.Add(0);
            bool Knows(int move) { for (byte i = 0; i < 4; i++) if ((int)p.GetWazaNo(i) == move) return true; return false; }
            if (Mega.MegaTable.FindGimmick(species, form, item, Knows, out var row) && Mega.MegaOptions.Allows(row.kind)) s = Species(s.Add((int)row.kind).Add(row.toForm), species, row.toForm);
            if (Mega.MegaOptions.Mega && Mega.MegaTable.FindPrimal(species, form, item, out row)) s = Species(s.Add((int)row.kind).Add(row.toForm), species, row.toForm);
            if (!Mega.MegaOptions.Z || !Mega.MegaTable.IsCrystal(item)) return s.Add(1);
            foreach (var x in Mega.MegaTable.Rows)
                if (x.kind == Mega.MegaTable.Kind.Signature && x.species == species && x.item == item) s = Move(s.Add(x.fromForm).Add(x.move), x.result);
            var table = Pml.WazaData.WazaDataSystem.s_wazaTable?.Waza;
            for (byte i = 0; i < 4; i++)
            {
                int no = (int)p.GetWazaNo(i);
                var (result, power) = Mega.MegaTable.ZPower(no);
                s = Move(s.Add(power).Add(Mega.MegaTable.IsZStatus(no) ? Mega.MegaTable.ZStatus(no) + 1 : 0), result);
                if (!Mega.MegaOptions.NewMoveZ || table == null || no <= 0 || no >= table.Length) continue;
                var m = table[no];
                s = s.Add(Mega.MegaTable.ZStep(m.power)).Add(Mega.MegaTable.ZHits(m.power, m.hitCountMin, m.hitCountMax)).Add(Mega.MegaTable.ZVariable(no));
            }
            return s;
        }
    }
}
#endif
