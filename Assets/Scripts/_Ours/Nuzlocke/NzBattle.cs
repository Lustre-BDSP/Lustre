#if !SWITCH
// Nuzlocke mode, battle side: refusing balls / items / moves in the battle UI, healing-item counting, forced Set style, EXP
// clamping at the level cap, must-capture, and recording the area's encounter and the deaths after a battle.
// Backported from uDPRE 0.5.15 (NzBattle of its player: BallRefused, ClampExp, ForceSet,
// HealingUsed, IsHealing, IsRevive, ItemRefused, Kill,
// MoveRefused, MustCapture, OnItemReserved, OnItemRestored,
// OnPostBattle, OnTeamLinkLost, OnTeamPostBattle, Opponent, PickCatch,
// Qualifies, RecordDeaths, RecordEncounter /, Refuse, SameMon,
// SuperEffective, .cctor), reproduced as read from that build.
// uDPRE's LAN team battles (PcPlatform.PcTeamBattle) are not in uDPR: their checks are left out where noted.
using System.Collections.Generic;
using Dpr.Battle.Logic;
using Pml;
using Pml.PokePara;
using ItemManager = Pml.Item.ItemManager;
using PrmID = Pml.Item.ItemData.PrmID;
using TypeAffinity = Pml.Battle.TypeAffinity;

namespace Nuzlocke
{
    public static class NzBattle
    {
        private static MainModule _countedBattle;
        private static int _healingUsed;
        private static MainModule _expBattle;
        private static Dictionary<BTL_POKEPARAM, uint[]> _expGranted = new Dictionary<BTL_POKEPARAM, uint[]>();

        // Healing items used in this battle (the count restarts with each battle)
        public static int HealingUsed(MainModule mm)
        {
            if (mm != _countedBattle)
            {
                _countedBattle = mm;
                _healingUsed = 0;
            }
            return _healingUsed;
        }

        public static void Refuse(BTLV_STRPARAM sp, string text)
        {
            if (sp != null)
                BTLV_STRPARAM.Setup(sp, BtlStrType.BTL_STRTYPE_STD, NzText.BattleId(text));
        }

        public static bool BallRefused(BTLV_STRPARAM sp, MainModule mm, BTL_POKEPARAM target)
        {
            if (!NzRun.Active || mm == null || target == null)
                return false;
            // PcTeamBattle.OwnCatchesThisBattle: the Pokemon caught earlier in a LAN team battle; empty outside one
            var own = Udpr.Multiplayer.MpTeamBattle.OwnCatches;
            PokemonParam caughtHere = null;
            foreach (var pp in own)
            {
                if (Qualifies(pp))
                {
                    caughtHere = pp;
                    break;
                }
            }
            string why = NzRules.CatchRefusal(mm.GetBattleSetupParam(), target.GetSrcData(), caughtHere, own);
            if (why != null)
            {
                Refuse(sp, why);
                return true;
            }
            return false;
        }

        public static bool IsHealing(ushort itemno)
        {
            var im = ItemManager.Instance;
            if (im == null)
                return false;
            // HP, revive, status and PP recovery
            var healing = new PrmID[]
            {
                PrmID.HP_RCV, PrmID.DEATH_RCV, PrmID.ALL_DEATH_RCV, PrmID.SLEEP_RCV, PrmID.POISON_RCV, PrmID.BURN_RCV,
                PrmID.ICE_RCV, PrmID.PARALYZE_RCV, PrmID.PANIC_RCV, PrmID.PP_RCV, PrmID.ALL_PP_RCV,
            };
            foreach (var prm in healing)
                if (im.GetParam(itemno, prm, true) != 0)
                    return true;
            return false;
        }

        public static bool IsRevive(ushort itemno)
        {
            var im = ItemManager.Instance;
            if (im == null)
                return false;
            return im.GetParam(itemno, PrmID.DEATH_RCV, true) != 0 || im.GetParam(itemno, PrmID.ALL_DEATH_RCV, true) != 0;
        }

        public static bool ItemRefused(BTLV_STRPARAM sp, MainModule mm, ushort itemno, PokemonParam target)
        {
            if (!NzRun.Active || mm == null || itemno == 0)
                return false;
            if (Dpr.Battle.Logic.calc.ITEM_IsBall(itemno))
                return false;
            switch (NzConfig.Items)
            {
                case BattleItems.NoHealing:
                    if (IsHealing(itemno))
                    {
                        Refuse(sp, "Nuzlocke: no healing items in battle.");
                        return true;
                    }
                    break;
                case BattleItems.OneHealing:
                    if (IsHealing(itemno) && HealingUsed(mm) > 0)
                    {
                        Refuse(sp, "Nuzlocke: you have used your one healing item for this battle.");
                        return true;
                    }
                    break;
                case BattleItems.BallsOnly:
                    Refuse(sp, "Nuzlocke (Hardcore): no items from the bag in battle - only Poké Balls.");
                    return true;
            }
            var im = ItemManager.Instance;
            if (im != null
                && (im.GetParam(itemno, PrmID.DEATH_RCV, true) != 0 || im.GetParam(itemno, PrmID.ALL_DEATH_RCV, true) != 0)
                && (target == null || target.IsHpZero() || NzMark.IsDead(target)))
            {
                Refuse(sp, "Nuzlocke: a Pokémon that faints is dead - it cannot be revived.");
                return true;
            }
            return false;
        }

        public static void OnItemReserved(MainModule mm, ushort itemno)
        {
            if (!NzRun.Active || mm == null)
                return;
            if (NzConfig.Items == BattleItems.OneHealing && IsHealing(itemno))
            {
                HealingUsed(mm);
                _healingUsed++;
            }
        }

        public static void OnItemRestored(MainModule mm, ushort itemno)
        {
            if (!NzRun.Active || mm == null)
                return;
            if (NzConfig.Items == BattleItems.OneHealing && IsHealing(itemno))
            {
                HealingUsed(mm);
                if (_healingUsed > 0)
                    _healingUsed--;
            }
        }

        public static bool MustCapture(MainModule mm)
        {
            if (mm == null || mm.GetCompetitor(false) != BtlCompetitor.BTL_COMPETITOR_WILD)
                return false;
            return Udpr.Multiplayer.MpTeamBattle.SureCatch(NzRun.Active && NzConfig.MasterBalls);      // (a team battle: the thrower's run)
        }

        public static bool MoveRefused(BTLV_STRPARAM sp, MainModule mm, BattleEnv env, BTL_POKEPARAM bpp, WazaNo waza, BTL_POKEPARAM target)
        {
            if (!NzRun.Active || bpp == null || waza == WazaNo.NULL || waza == WazaNo.WARUAGAKI)
                return false;
            if (NzConfig.BannedMoves.Contains((int)waza))
            {
                Refuse(sp, "Nuzlocke: this move is banned by your rules.");
                return true;
            }
            bool damage = WAZADATA.IsDamage(waza);
            if (NzConfig.MaxPower > 0 && damage && WAZADATA.GetPower(waza) > (uint)NzConfig.MaxPower)
            {
                Refuse(sp, "Nuzlocke: moves stronger than " + NzConfig.MaxPower + " power are banned.");
                return true;
            }
            byte type = WAZADATA.GetType(waza);
            if (!damage)
                return false;
            if (NzConfig.Stab != StabRule.Any)
            {
                bool stab = bpp.IsMatchType(type);
                if (NzConfig.Stab == StabRule.NoStab && stab)
                {
                    Refuse(sp, "Nuzlocke: same-type (STAB) moves are banned.");
                    return true;
                }
                if (NzConfig.Stab == StabRule.OnlyStab && !stab)
                {
                    Refuse(sp, "Nuzlocke: only same-type (STAB) moves are allowed.");
                    return true;
                }
            }
            if (!NzConfig.SuperEffective && mm != null && env != null)
            {
                bool hit;
                if (target == null)
                {
                    // no target chosen yet: refused only when it is super effective on every living foe in front
                    int foes = 0;
                    bool all = true;
                    var front = new FrontPokeAccessor(mm, env);
                    BTL_POKEPARAM poke;
                    while (front.GetNext(out poke))
                    {
                        if (poke == null || poke.IsDead())
                            continue;
                        if (mm.IsFriendPokeID(poke.GetID(), bpp.GetID()))
                            continue;
                        foes++;
                        byte t1, t2, tex;
                        PokeTypePair.Split(poke.GetPokeType(), out t1, out t2, out tex);
                        var aff = TypeAffinity.CalcAffinity((PokeType)type, (PokeType)t1, (PokeType)t2, false);
                        all &= TypeAffinity.ConvAboutAffinity(aff) == TypeAffinity.AboutAffinityID.ADVANTAGE;
                    }
                    if (foes == 0)
                        return false;
                    hit = all;
                }
                else
                {
                    hit = SuperEffective(type, target);
                }
                if (hit)
                {
                    Refuse(sp, "Nuzlocke: super-effective moves are banned.");
                    return true;
                }
            }
            return false;
        }

        public static bool SuperEffective(byte wazaType, BTL_POKEPARAM target)
        {
            byte t1, t2, tex;
            PokeTypePair.Split(target.GetPokeType(), out t1, out t2, out tex);
            var aff = TypeAffinity.CalcAffinity((PokeType)wazaType, (PokeType)t1, (PokeType)t2, false);
            return TypeAffinity.ConvAboutAffinity(aff) == TypeAffinity.AboutAffinityID.ADVANTAGE;
        }

        // EXP a Pokemon may still get this battle without passing the level cap. _expGranted: per Pokemon
        // { its EXP when the battle's grants started, EXP granted since }.
        public static uint ClampExp(MainModule mm, BTL_POKEPARAM bpp, uint exp)
        {
            if (bpp == null)
                return exp;
            if (exp == 0)
                return 0;
            // a Pokemon the National Dex import lacks gains none (nor effort values: they come with the experience)
            if (global::NatDex.Missing.Keeps(bpp.GetSrcDataConst()))
                return 0;
            // (in a multiplayer team battle another person's Pokemon has that person's cap)
            bool other = Udpr.Multiplayer.MpTeamBattle.RunCap(out int cap);
            if (!other)
            {
                if (!NzRun.Active || !NzConfig.LevelCap)
                    return exp;
                if (NzConfig.CapBossExceed && mm != null && NzRules.IsBossBattle(mm.GetBattleSetupParam()))
                    return exp;
                cap = NzRules.Cap();
            }
            if (cap < 1)
                return exp;
            if (mm != _expBattle)
            {
                _expBattle = mm;
                _expGranted.Clear();
            }
            int current = bpp.GetValue(BTL_POKEPARAM.ValueID.BPP_EXP);
            uint[] granted;
            if (!_expGranted.TryGetValue(bpp, out granted) || granted[0] != (uint)current)
            {
                granted = new uint[2];
                granted[0] = (uint)current;
                _expGranted[bpp] = granted;
            }
            uint room = NzRules.ExpRoom(bpp.GetMonsNo(), bpp.GetFormNo(), granted[1] + (uint)current,
                bpp.GetValue(BTL_POKEPARAM.ValueID.BPP_LEVEL), cap);
            if (exp < room)
                room = exp;
            granted[1] += room;
            return room;
        }

        public static bool ForceSet()
        {
            return NzRun.Active && NzConfig.SetMode;
        }

        public static void OnPostBattle(BATTLE_SETUP_PARAM bsp, PokeParty party, bool reflected)
        {
            NzConfig.Load();
            if (!NzConfig.Enabled || bsp == null)
                return;
            if (NzRun.State == RunState.None)
                NzField.StartRun();
            if (!NzRun.Active)
                return;
            if (reflected
                && (bsp.competitor == BtlCompetitor.BTL_COMPETITOR_WILD || bsp.competitor == BtlCompetitor.BTL_COMPETITOR_TRAINER)
                && (bsp.btl_status_flag & (uint)BTL_STATUS_FLAG.BTL_STATUS_TUTORIAL) == 0)
                RecordDeaths(bsp, party);
            RecordEncounter(bsp);
        }

        // LAN team battle (two players against the wild Pokemon of party 1 and 3); uses only uDPR types, so kept.
        public static void OnTeamPostBattle(BATTLE_SETUP_PARAM bsp, PokeParty party, List<PokemonParam> ownCatches, List<PokemonParam> partnerCatches)
        {
            NzConfig.Load();
            if (!NzConfig.Enabled || bsp == null)
                return;
            if (NzRun.State == RunState.None)
                NzField.StartRun();
            if (!NzRun.Active)
                return;
            if (bsp.competitor == BtlCompetitor.BTL_COMPETITOR_WILD || bsp.competitor == BtlCompetitor.BTL_COMPETITOR_TRAINER)
                RecordDeaths(bsp, party);
            if (bsp.competitor == BtlCompetitor.BTL_COMPETITOR_WILD && bsp.party != null && bsp.party.Length > 3)
            {
                var wild = new PokeParty[] { bsp.party[1], bsp.party[3] };
                RecordEncounter(bsp, wild, PickCatch(ownCatches), PickCatch(partnerCatches));
            }
        }

        // The first caught Pokemon that counts for the area, else the first one caught
        public static PokemonParam PickCatch(List<PokemonParam> catches)
        {
            if (catches == null)
                return null;
            foreach (var pp in catches)
                if (pp != null && !pp.IsNull() && Qualifies(pp))
                    return pp;
            foreach (var pp in catches)
                if (pp != null && !pp.IsNull())
                    return pp;
            return null;
        }

        // Every party Pokemon that fainted in the battle (HP 0 now, or fainted and revived during it) dies
        public static void RecordDeaths(BATTLE_SETUP_PARAM bsp, PokeParty party)
        {
            string cause = Opponent(bsp);
            string place = null;
            NzRules.AreaKey(PlayerWork.zoneID, EncKind.Walk, ref place);
            for (uint i = 0; i < party.GetMemberCount(); i++)
            {
                var pp = party.GetMemberPointer(i);
                if (pp.IsNull() || pp.IsEgg(EggCheckType.BOTH_EGG) || NzMark.IsDead(pp))
                    continue;
                bool died = pp.IsHpZero();
                if (!died && bsp.pokeResult != null && i < bsp.pokeResult.Length)
                    died = bsp.pokeResult[i].deadCount != 0;
                if (died)
                    Kill(pp, place, cause);
            }
        }

        public static void Kill(PokemonParam pp, string place, string cause)
        {
            NzMark.Set(pp, MarkReason.Dead);
            var death = new NzDeath();
            death.MonsNo = (int)pp.GetMonsNo();
            death.Form = pp.GetFormNo();
            death.Level = (int)pp.GetLevel();
            death.Nick = NzRules.SpeciesNick(pp);
            death.Place = place;
            death.Cause = cause;
            death.Id = NzRun.Identity(pp);
            NzRun.Deaths.Add(death);
            if (NzConfig.Deathless)
                NzField.EndRun(false, NzRules.SpeciesNick(pp) + " fainted: the Deathless rule ends your Nuzlocke run, and its rules are off now.");
        }

        // LAN team battle whose link dropped: the faints so far and the encounter still count; uses only uDPR types, so kept.
        public static void OnTeamLinkLost(BATTLE_SETUP_PARAM bsp, PokeParty party, List<PokemonParam> ownCatches)
        {
            if (!NzRun.Active || bsp == null || party == null)
                return;
            if (bsp.party == null || bsp.commPos >= bsp.party.Length || bsp.pokeResult == null)
                return;
            if (bsp.competitor != BtlCompetitor.BTL_COMPETITOR_WILD && bsp.competitor != BtlCompetitor.BTL_COMPETITOR_TRAINER)
                return;
            PokeParty mine = bsp.party[bsp.commPos];
            bool fought = false;
            for (int i = 0; i < bsp.pokeResult.Length; i++)
                if (bsp.pokeResult[i].totalTurnCount != 0 || bsp.pokeResult[i].deadCount != 0)
                    fought = true;
            if (!fought || mine == null)
                return;
            string cause = Opponent(bsp) + " (link lost)";
            string place = null;
            NzRules.AreaKey(PlayerWork.zoneID, EncKind.Walk, ref place);
            for (uint i = 0; i < party.GetMemberCount() && i < mine.GetMemberCount(); i++)
            {
                var pp = party.GetMemberPointer(i);
                var inBattle = mine.GetMemberPointer(i);
                if (pp.IsNull() || pp.IsEgg(EggCheckType.BOTH_EGG) || NzMark.IsDead(pp))
                    continue;
                if (inBattle.GetPersonalRnd() != pp.GetPersonalRnd() || inBattle.GetID() != pp.GetID())
                    continue;
                bool died = inBattle.IsHpZero();
                if (!died && i < bsp.pokeResult.Length)
                    died = bsp.pokeResult[i].deadCount != 0;
                if (died)
                {
                    pp.SetHp(0);
                    Kill(pp, place, cause);
                }
            }
            if (bsp.competitor == BtlCompetitor.BTL_COMPETITOR_WILD && bsp.party.Length > 3)
            {
                var wild = new PokeParty[] { bsp.party[1], bsp.party[3] };
                RecordEncounter(bsp, wild, PickCatch(ownCatches), null);
            }
            NzConfig.Log("team battle ended on a lost link: its faints and encounter recorded");
        }

        // Who the battle was against, for a death's cause
        public static string Opponent(BATTLE_SETUP_PARAM bsp)
        {
            if (bsp.competitor != BtlCompetitor.BTL_COMPETITOR_WILD)
            {
                if (bsp.tr_data != null && bsp.tr_data.Length > 1 && bsp.tr_data[1] != null)
                    return NzRules.BossName((int)bsp.tr_data[1].GetTrainerID());
                return "a trainer";
            }
            if (bsp.party != null && bsp.party.Length > 1 && bsp.party[1] != null && bsp.party[1].GetMemberCount() != 0)
            {
                var wild = bsp.party[1].GetMemberPointer(0);
                return "wild " + NzRules.SpeciesName((int)wild.GetMonsNo());
            }
            return "a wild Pokémon";
        }

        // Whether a wild Pokemon uses up the area's encounter (not shiny under the shiny clause, not free, not filtered, no dupe)
        public static bool Qualifies(PokemonParam wild)
        {
            int monsno = (int)wild.GetMonsNo();
            if (NzConfig.ShinyClause && wild.IsRare())
                return false;
            if (NzConfig.FreeSpecies.Contains(monsno))
                return false;
            if (NzRules.Filtered(monsno, wild.GetFormNo()) != null)
                return false;
            return !NzRules.IsDupe(monsno, wild.GetFormNo());
        }

        public static void RecordEncounter(BATTLE_SETUP_PARAM bsp)
        {
            if (bsp.party == null || bsp.party.Length <= 1)
                return;
            PokeParty wildParty = bsp.party[1];
            if (wildParty == null)
                return;
            PokemonParam caught = null;
            if (bsp.result == BtlResult.BTL_RESULT_CAPTURE && bsp.capturedPokeIdx < wildParty.GetMemberCount())
                caught = wildParty.GetMemberPointer(bsp.capturedPokeIdx);
            RecordEncounter(bsp, new PokeParty[] { wildParty }, caught, null);
        }

        // The area's first encounter: "caught" with the catch, else "used" with the first wild Pokemon that counts
        public static void RecordEncounter(BATTLE_SETUP_PARAM bsp, PokeParty[] wild, PokemonParam caught, PokemonParam partnerCaught)
        {
            if (!NzConfig.FirstEncounter)
                return;
            EncKind kind = NzRules.Kind(bsp);
            if (kind == EncKind.None)
                return;
            KindRule rule = NzRules.RuleOf(kind);
            if (rule == KindRule.Free || rule == KindRule.Banned)
                return;
            string name = null;
            string key = NzRules.AreaKey(Udpr.Multiplayer.MpTeamBattle.MetIn(PlayerWork.zoneID), kind, ref name);
            NzArea area = NzRun.Area(key, false);
            if (area != null && area.Status != "open")
                return;
            PokemonParam first = null;
            for (int p = 0; p < wild.Length; p++)
            {
                PokeParty party = wild[p];
                if (party == null)
                    continue;
                for (uint i = 0; first == null && i < party.GetMemberCount(); i++)
                {
                    var pp = party.GetMemberPointer(i);
                    if (!pp.IsNull() && Qualifies(pp))
                        first = pp;
                }
            }
            if (caught != null)
            {
                if (Qualifies(caught))
                {
                    if (area == null)
                        area = NzRun.Area(key, true);
                    area.Status = "caught";
                    area.MonsNo = (int)caught.GetMonsNo();
                    area.Form = caught.GetFormNo();
                    area.Result = "caught";
                    area.Name = name;
                    return;
                }
                if (first == null || first == caught)
                    return;
                if (first.GetPersonalRnd() == caught.GetPersonalRnd() && first.GetMonsNo() == caught.GetMonsNo())
                    return;
            }
            string result;
            if (partnerCaught != null && !partnerCaught.IsNull() && Qualifies(partnerCaught))
            {
                result = "your partner caught it";
                first = partnerCaught;
            }
            else
            {
                if (first == null)
                    return;
                switch (bsp.result)
                {
                    case BtlResult.BTL_RESULT_WIN:
                        result = "fainted";
                        break;
                    case BtlResult.BTL_RESULT_RUN:
                        result = "you ran";
                        break;
                    case BtlResult.BTL_RESULT_RUN_ENEMY:
                        if (NzConfig.EscapeRetry)
                            return;
                        result = "fled";
                        break;
                    case BtlResult.BTL_RESULT_CAPTURE:
                        result = "not caught";
                        break;
                    case BtlResult.BTL_RESULT_COMM_ERROR:
                        result = "link lost";
                        break;
                    default:
                        result = "lost";
                        break;
                }
            }
            if (area == null)
                area = NzRun.Area(key, true);
            area.Status = "used";
            area.MonsNo = (int)first.GetMonsNo();
            area.Form = first.GetFormNo();
            area.Result = result;
            area.Name = name;
        }

        public static bool SameMon(PokemonParam a, PokemonParam b)
        {
            if (a == b)
                return true;
            return a.GetPersonalRnd() == b.GetPersonalRnd() && a.GetMonsNo() == b.GetMonsNo();
        }
    }
}
#endif
