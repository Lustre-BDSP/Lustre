#if !SWITCH
// Nuzlocke rules: encounter kind of a battle, area keys and place names, species data (personal params, evolution family,
// generation, dupes clause), catch refusals, the level cap from the next boss trainer's team, party limit, EXP room under the cap,
// type rules and evolution blocking.
// Backported from uDPRE 0.5.15 (NzRules of its player: Kind, IsUnderground, RuleOf,
// AreaKey, PlaceName, SpeciesName, Param, Family, Evolves,
// Generation, Filtered, IsDupe, SameDupe, ScanDupe (+ <>c__DisplayClass16_0
// <ScanDupe>b__0), CatchRefusal, KindName, Team, TeamStats,
// NextBoss, NextGymBadge, Cap, PartyLimit, BossName,
// IsBossBattle, ExpRoom /, Types, PartyRefusal, NextBossId,
// SpeciesNick, BlocksEvolution, .cctor), reproduced as read from that build.
using System;
using System.Collections.Generic;
using Dpr.Battle.Logic;
using Dpr.Message;
using Pml;
using Pml.Personal;
using Pml.PokePara;
using XLSXContent;
using SYSFLAG_INDEX = Dpr.EvScript.EvWork.SYSFLAG_INDEX;

namespace Nuzlocke
{
    public static class NzRules
    {
        public const int FinalEliteFour = 188;
        public const int Champion = 191;

        static Dictionary<int, int> _preEvolution;                          // evolved species -> species it evolves from
        static Dictionary<int, bool> _dupeCache = new Dictionary<int, bool>(); // (monsno << 8 | form) -> ScanDupe, one frame
        static int _dupeFrame = -1;

        // gym leader trainer IDs in badge order (Oreburgh .. Sunyshore) and the badge flag each one gives (NzField reads both)
        public static int[] LeaderIds = { 175, 240, 242, 241, 243, 179, 244, 245 };
        public static SYSFLAG_INDEX[] LeaderBadges =
        {
            SYSFLAG_INDEX.BADGE_ID_C03, SYSFLAG_INDEX.BADGE_ID_C04, SYSFLAG_INDEX.BADGE_ID_C07, SYSFLAG_INDEX.BADGE_ID_C06,
            SYSFLAG_INDEX.BADGE_ID_C05, SYSFLAG_INDEX.BADGE_ID_C02, SYSFLAG_INDEX.BADGE_ID_C09, SYSFLAG_INDEX.BADGE_ID_C08,
        };

        // last national dex number of generations 1-8 (Generation builds this array on each call in uDPRE)
        static readonly int[] GenerationEnds = { 151, 251, 386, 493, 649, 721, 809, 905 };

        public static EncKind Kind(BATTLE_SETUP_PARAM bsp)
        {
            if (bsp == null || bsp.competitor != BtlCompetitor.BTL_COMPETITOR_WILD)
                return EncKind.None;
            uint flags = bsp.btl_status_flag;
            if ((flags & (uint)BTL_STATUS_FLAG.BTL_STATUS_TUTORIAL) != 0)
                return EncKind.None;
            if (IsUnderground(PlayerWork.zoneID))
                return EncKind.Underground;
            if ((flags & (uint)BTL_STATUS_FLAG.BTL_STATUS_FLAG_MOVEPOKE) != 0)
                return EncKind.Roamer;
            if ((flags & (uint)BTL_STATUS_FLAG.BTL_STATUS_FLAG_MITU) != 0)
                return EncKind.Honey;
            if ((flags & (uint)BTL_STATUS_FLAG.BTL_STATUS_FLAG_SYMBOL) != 0)
                return EncKind.Static;
            if ((flags & (uint)BTL_STATUS_FLAG.BTL_STATUS_FLAG_FISHING) != 0)
                return EncKind.Rod;
            return (flags & (uint)BTL_STATUS_FLAG.BTL_STATUS_FLAG_SWIM) != 0 ? EncKind.Water : EncKind.Walk;
        }

        public static bool IsUnderground(ZoneID zone)
        {
            MapInfo info = GameManager.mapInfo;
            if (info == null || (int)zone < 0)
                return false;
            if ((int)zone >= info.ZoneData.Length)
                return false;
            return info.ZoneData[(int)zone].MapType == MapType.MAPTYPE_UNDERGROUND;
        }

        public static KindRule RuleOf(EncKind kind)
        {
            switch (kind)
            {
                case EncKind.Honey: return NzConfig.Honey;
                case EncKind.Static: return NzConfig.Statics;
                case EncKind.Roamer: return NzConfig.Roamers;
                case EncKind.Underground:
                    if (NzConfig.Underground == UgRule.Free)
                        return KindRule.Free;
                    return NzConfig.Underground == UgRule.Banned ? KindRule.Banned : KindRule.Area;
            }
            return KindRule.Area;
        }

        // -> the run's area key of an encounter of this kind in this zone; name = the place shown to the player
        public static string AreaKey(ZoneID zone, EncKind kind, ref string name)
        {
            name = "";
            string key = "z" + (int)zone;
            MapInfo info = GameManager.mapInfo;
            if (info != null && (int)zone >= 0 && (int)zone < info.ZoneData.Length)
            {
                MapInfo.SheetZoneData data = info.ZoneData[(int)zone];
                string label = data.PokePlaceName;
                name = PlaceName(label);
                bool byZone = NzConfig.Areas == AreaMode.Zone
                    || (kind == EncKind.Underground && NzConfig.Underground == UgRule.Hideaway);
                if (byZone)
                    name = string.Concat(new object[] { name, " (", zone, ")" });
                else if (!string.IsNullOrEmpty(label))
                    key = label;
            }
            if (string.IsNullOrEmpty(name))
                name = zone.ToString();
            if (NzConfig.SeparateMethods)
            {
                if (kind == EncKind.Water)
                {
                    key = key + "#water";
                    name = name + " (water)";
                }
                else if (kind == EncKind.Rod)
                {
                    key = key + "#rod";
                    name = name + " (fishing)";
                }
            }
            if (kind == EncKind.Honey && NzConfig.Honey == KindRule.Own)
            {
                key = key + "#honey";
                name = name + " (honey tree)";
            }
            return key;
        }

        public static string PlaceName(string label)
        {
            if (string.IsNullOrEmpty(label))
                return "";
            MessageMsgFile file = MessageManager.Instance.GetMsgFile("dp_fld_areaname");
            string name = file == null ? null : file.GetNameStr(label);
            return string.IsNullOrEmpty(name) ? "" : name.Trim();
        }

        public static string SpeciesName(int monsno)
        {
            MessageMsgFile file = MessageManager.Instance.GetMsgFile("ss_monsname");
            string name = file == null ? null : file.GetNameStr(monsno);
            if (!NatDex.Missing.Named(name))
                return "#" + monsno;
            return name.Trim();
        }

        public static uint Param(int monsno, int form, ParamID id)
        {
            return calc.PERSONAL_GetParam(monsno, form, id);
        }

        // -> the first species of the evolution line (form is not used)
        public static int Family(int monsno, int form)
        {
            if (_preEvolution == null)
            {
                var pre = new Dictionary<int, int>();
                for (int m = 1; m <= MonsLimit.End; m++)
                {
                    EvolveTable.SheetEvolve table = PersonalSystem.GetEvolutionTable((MonsNo)m, 0);
                    if (table == null)
                        continue;
                    byte routes = table.GetEvolutionRouteNum();
                    for (int r = 0; r < routes; r++)
                    {
                        int evolved = (int)table.GetEvolvedMonsNo(r);
                        if (evolved > 0 && evolved != m && !pre.ContainsKey(evolved))
                            pre.Add(evolved, m);
                    }
                }
                _preEvolution = pre;
            }
            int cur = monsno;
            int steps = 0;
            int prev;
            while (_preEvolution.TryGetValue(cur, out prev))
            {
                if (steps > 7)
                    break;
                steps++;
                cur = prev;
            }
            return cur;
        }

        public static bool Evolves(int monsno, int form)
        {
            EvolveTable.SheetEvolve table = PersonalSystem.GetEvolutionTable((MonsNo)monsno, (ushort)form);
            return table != null && table.GetEvolutionRouteNum() != 0;
        }

        public static int Generation(int monsno)
        {
            for (int i = 0; i < GenerationEnds.Length; i++)
                if (monsno <= GenerationEnds[i])
                    return i + 1;
            return 9;
        }

        // -> why the species rules (banned list, stages, types, colours, generations) refuse this species, null when allowed
        public static string Filtered(int monsno, int form)
        {
            if (NzConfig.BannedSpecies.Contains(monsno))
                return "it is on your banned list";
            if (NzConfig.Stages != StageRule.Any)
            {
                EvolveTable.SheetEvolve table = PersonalSystem.GetEvolutionTable((MonsNo)monsno, (ushort)form);
                bool canEvolve = table != null && table.GetEvolutionRouteNum() != 0;
                bool single = !canEvolve && Family(monsno, form) == monsno;
                bool ok;
                if (NzConfig.Stages == StageRule.Single)
                    ok = single;
                else if (NzConfig.Stages == StageRule.Nfe)
                    ok = canEvolve;
                else
                    ok = single || canEvolve;
                if (!ok)
                {
                    if (NzConfig.Stages == StageRule.Single)
                        return "only single-stage Pokémon are allowed";
                    if (NzConfig.Stages == StageRule.Nfe)
                        return "only Pokémon that can evolve are allowed";
                    return "fully evolved Pokémon are banned";
                }
            }
            int t1 = (int)calc.PERSONAL_GetParam(monsno, form, ParamID.TYPE1);
            int t2 = (int)calc.PERSONAL_GetParam(monsno, form, ParamID.TYPE2);
            if (NzConfig.TypesBanned.Contains(t1))
                return "its type is banned";
            if (t1 != t2 && NzConfig.TypesBanned.Contains(t2))
                return "its type is banned";
            if (NzConfig.TypesOnly.Count > 0 && !NzConfig.TypesOnly.Contains(t1) && (t1 == t2 || !NzConfig.TypesOnly.Contains(t2)))
                return "it is not of your chosen type";
            if (t1 != t2 && NzConfig.DualTypes == DualRule.Banned)
                return "dual-type Pokémon are banned";
            if (NzConfig.DualTypes == DualRule.Only && t1 == t2)
                return "only dual-type Pokémon are allowed";
            if (NzConfig.Colors.Count > 0 && !NzConfig.Colors.Contains((int)Param(monsno, form, ParamID.COLOR)))
                return "it is not of your chosen colour";
            if (NzConfig.Generations.Count < 1)
                return null;
            if (!NzConfig.Generations.Contains(Generation(monsno)))
                return "it is not from your chosen generation";
            return null;
        }

        // dupes clause: does the player already own (or, with dupes_dead, has owned) this species / line; cached for one frame
        public static bool IsDupe(int monsno, int form)
        {
            if (NzConfig.Dupes == DupesRule.Off)
                return false;
            int frame = UnityEngine.Time.frameCount;
            if (frame != _dupeFrame)
            {
                _dupeCache.Clear();
                _dupeFrame = frame;
            }
            int key = (form & 0xff) | (monsno << 8);
            bool dupe;
            if (_dupeCache.TryGetValue(key, out dupe))
                return dupe;
            dupe = ScanDupe(monsno, form);
            _dupeCache[key] = dupe;
            return dupe;
        }

        public static bool SameDupe(int monsno, int form, int otherMonsno, int otherForm)
        {
            if (NzConfig.Dupes == DupesRule.Off)
                return false;
            if (NzConfig.Dupes == DupesRule.Line)
                return Family(monsno, form) == Family(otherMonsno, otherForm);
            return monsno == otherMonsno;
        }

        public static bool ScanDupe(int monsno, int form)
        {
            bool line = NzConfig.Dupes == DupesRule.Line;
            int target = line ? Family(monsno, form) : monsno;
            Func<int, int, bool> same = (m, f) => (line ? Family(m, f) : m) == target;

            if (NzConfig.DupesDead)
            {
                foreach (int m in NzRun.Owned)
                    if (same(m, 0))
                        return true;
                foreach (NzDeath d in NzRun.Deaths)
                    if (same(d.MonsNo, d.Form))
                        return true;
            }
            PokeParty party = PlayerWork.playerParty;
            for (uint i = 0; i < party.GetMemberCount(); i++)
            {
                PokemonParam pp = party.GetMemberPointer(i);
                if (pp.IsNull() || pp.IsEgg(EggCheckType.BOTH_EGG))
                    continue;
                if ((NzConfig.DupesDead || !NzMark.IsDead(pp)) && same((int)pp.GetMonsNo(), pp.GetFormNo()))
                    return true;
            }
            var box = new PokemonParam();
            for (int tray = 0; tray < 40; tray++)
            {
                for (int pos = 0; pos < 30; pos++)
                {
                    Dpr.Box.BoxPokemonWork.GetPokemon(box, tray, pos);
                    if (box.IsNull() || box.IsEgg(EggCheckType.BOTH_EGG))
                        continue;
                    if ((NzConfig.DupesDead || !NzMark.IsDead(box)) && same((int)box.GetMonsNo(), box.GetFormNo()))
                        return true;
                }
            }
            return false;
        }

        // -> the message refusing the catch of wild, null when the catch counts.
        // caughtHere: what the player already caught in this battle's area (null: nothing); earlier: caught earlier in this battle
        public static string CatchRefusal(BATTLE_SETUP_PARAM bsp, PokemonParam wild, PokemonParam caughtHere, IList<PokemonParam> earlier, ZoneID zone = ZoneID.UNKNOWN)
        {
            if (!NzRun.Active || wild == null)
                return null;
            EncKind kind = Kind(bsp);
            if (kind == EncKind.None)
                return null;
            int monsno = (int)wild.GetMonsNo();
            int form = wild.GetFormNo();
            string species = SpeciesName(monsno);
            string why = Filtered(monsno, form);
            if (why != null && !NzConfig.FreeSpecies.Contains(monsno))
                return string.Concat(new object[] { "Nuzlocke: you may not catch ", species, " - ", why, "." });
            if (NzConfig.ShinyClause && wild.IsRare())
                return null;
            if (NzConfig.FreeSpecies.Contains(monsno))
                return null;
            KindRule rule = RuleOf(kind);
            if (rule == KindRule.Banned)
                return "Nuzlocke: catching is not allowed here (" + KindName(kind) + ").";
            if (rule == KindRule.Free)
                return null;
            if (!NzConfig.FirstEncounter)
                return null;
            string place = null;
            string key = AreaKey(zone == ZoneID.UNKNOWN ? PlayerWork.zoneID : zone, kind, ref place);
            NzArea area = NzRun.Area(key, false);
            if (area != null && area.Status != "open")
            {
                string result = area.Status == "caught" ? ", caught" : ", " + area.Result;
                return string.Concat(new object[] { "Nuzlocke: ", place, "'s encounter is used (", SpeciesName(area.MonsNo), result,
                    "). No catching here." });
            }
            if (caughtHere != null)
                return string.Concat(new object[] { "Nuzlocke: ", place, "'s encounter is used (", SpeciesName((int)caughtHere.GetMonsNo()),
                    ", caught). No catching here." });
            bool dupe = IsDupe(monsno, form);
            if (earlier != null)
            {
                foreach (PokemonParam p in earlier)
                    if (p != null)
                        dupe |= SameDupe(monsno, form, (int)p.GetMonsNo(), p.GetFormNo());
            }
            if (!dupe)
                return null;
            string what = species;
            if (NzConfig.Dupes == DupesRule.Line)
                what = what + "'s line";
            return "Nuzlocke: you already own " + what + " (Dupes Clause). This one does not count - keep looking.";
        }

        public static string KindName(EncKind kind)
        {
            switch (kind)
            {
                case EncKind.Water: return "water";
                case EncKind.Rod: return "fishing";
                case EncKind.Honey: return "honey tree";
                case EncKind.Static: return "special encounter";
                case EncKind.Roamer: return "roaming Pokémon";
                case EncKind.Underground: return "Grand Underground";
            }
            return "wild";
        }

        // -> the trainer's team row (TrainerPoke[id] when its ID matches, else the row with that ID), null when missing
        public static TrainerTable.SheetTrainerPoke Team(int id)
        {
            TrainerTable table = GameData.DataManager.TrainerTable;
            if (table == null)
                return null;
            TrainerTable.SheetTrainerPoke[] rows = table.TrainerPoke;
            if (rows == null)
                return null;
            if (id >= 0 && id < rows.Length && (int)rows[id].ID == id)
                return rows[id];
            for (int i = 0; i < rows.Length; i++)
                if ((int)rows[i].ID == id)
                    return rows[i];
            return null;
        }

        // ace = the highest level in the trainer's team, count = its Pokemon
        public static void TeamStats(int id, ref int ace, ref int count)
        {
            count = 0;
            ace = 0;
            TrainerTable.SheetTrainerPoke t = Team(id);
            if (t == null)
                return;
            ushort[] mons = { t.P1MonsNo, t.P2MonsNo, t.P3MonsNo, t.P4MonsNo, t.P5MonsNo, t.P6MonsNo };
            byte[] levels = { t.P1Level, t.P2Level, t.P3Level, t.P4Level, t.P5Level, t.P6Level };
            for (int i = 0; i < 6; i++)
            {
                if (mons[i] != 0)
                {
                    count++;
                    ace = Math.Max(ace, (int)levels[i]);
                }
            }
        }

        // -> the next boss trainer: the weakest gym leader whose badge is missing, else the first Elite Four member;
        // -1 after the game is cleared or when no team is found
        public static int NextBoss(ref int ace, ref int teamSize)
        {
            teamSize = 0;
            ace = 0;
            if (FlagWork.GetSysFlag(SYSFLAG_INDEX.SYS_FLAG_GAME_CLEAR))
                return -1;
            int best = -1;
            for (int i = 0; i < LeaderIds.Length; i++)
            {
                if (FlagWork.GetSysFlag(LeaderBadges[i]))
                    continue;
                int a = 0, n = 0;
                TeamStats(LeaderIds[i], ref a, ref n);
                if (n != 0 && (best < 0 || a < ace))
                {
                    best = LeaderIds[i];
                    ace = a;
                    teamSize = n;
                }
            }
            if (best >= 0)
                return best;
            TeamStats(FinalEliteFour, ref ace, ref teamSize);
            return teamSize < 1 ? -1 : FinalEliteFour;
        }

        // badge = the badge of the next boss when it is a gym leader
        public static bool NextGymBadge(ref SYSFLAG_INDEX badge)
        {
            badge = 0;
            int ace = 0, size = 0;
            int i = Array.IndexOf(LeaderIds, NextBoss(ref ace, ref size));
            if (i < 0)
                return false;
            badge = LeaderBadges[i];
            return true;
        }

        // -> the level cap (the next boss's ace + cap_offset, at most 100), 0 when there is none
        public static int Cap()
        {
            if (NzRun.Active && NzConfig.LevelCap)
            {
                int ace = 0, size = 0;
                if (NextBoss(ref ace, ref size) >= 0 && ace > 0)
                    return Math.Min(100, NzConfig.CapOffset + ace);
            }
            return 0;
        }

        // -> how many Pokemon the party may hold (team_size: the next boss's team size)
        public static int PartyLimit()
        {
            if (NzRun.Active && NzConfig.TeamSize)
            {
                int ace = 0, size = 0;
                if (NextBoss(ref ace, ref size) >= 0 && size > 0)
                    return Math.Min(6, size);
            }
            return 6;
        }

        public static string BossName(int id)
        {
            TrainerTable table = GameData.DataManager.TrainerTable;
            if (table != null && id >= 0 && id < table.TrainerData.Length)
            {
                MessageMsgFile file = MessageManager.Instance.GetMsgFile("dp_trainers_name");
                string name = file == null ? null : file.GetNameStr(table.TrainerData[id].NameLabel);
                if (!string.IsNullOrEmpty(name))
                    return name.Trim();
            }
            return "the next boss";
        }

        // a trainer battle against a gym leader, an Elite Four member or the champion
        public static bool IsBossBattle(BATTLE_SETUP_PARAM bsp)
        {
            if (bsp == null || bsp.competitor != BtlCompetitor.BTL_COMPETITOR_TRAINER || bsp.tr_data == null)
                return false;
            for (int i = 1; i < bsp.tr_data.Length; i += 2)
            {
                BSP_TRAINER_DATA tr = bsp.tr_data[i];
                if (tr == null)
                    continue;
                Dpr.Trainer.TrainerTypeGroup group = tr.GetTrainerGroup();
                if (group == Dpr.Trainer.TrainerTypeGroup.LEADER || group == Dpr.Trainer.TrainerTypeGroup.BIGFOUR
                    || group == Dpr.Trainer.TrainerTypeGroup.CHAMPION)
                    return true;
            }
            return false;
        }

        public static uint ExpRoom(int monsno, int form, uint exp, int level)
        {
            return ExpRoom(monsno, form, exp, level, Cap());
        }

        // -> the EXP a Pokemon at this level / exp may still gain under cap (0: none), uint.MaxValue when there is no cap
        public static uint ExpRoom(int monsno, int form, uint exp, int level, int cap)
        {
            if ((uint)(cap - 1) >= 99)
                return uint.MaxValue;
            if (level <= cap)
            {
                uint min = calc.PERSONAL_GetMinExp(monsno, form, (byte)(cap + 1));
                uint top = min == 0 ? 0 : min - 1;
                if (exp < top)
                    return top - exp;
            }
            return 0;
        }

        public static void Types(PokemonParam pp, ref int t1, ref int t2)
        {
            t1 = (int)calc.PERSONAL_GetParam((int)pp.GetMonsNo(), pp.GetFormNo(), ParamID.TYPE1);
            t2 = (int)calc.PERSONAL_GetParam((int)pp.GetMonsNo(), pp.GetFormNo(), ParamID.TYPE2);
        }

        // -> why incoming may not join the party (replacing = the party slot it takes, -1: added), null when it may
        public static string PartyRefusal(PokemonParam incoming, int replacing)
        {
            if (!NzRun.Active || incoming == null || incoming.IsNull())
                return null;
            if (NzMark.IsMarked(incoming))
                return NzMark.Why(incoming);    // uDPRE inlines the same four texts here
            PokeParty party = PlayerWork.playerParty;
            int count = (int)party.GetMemberCount();
            int limit = PartyLimit();
            if (NzConfig.TeamSize && limit < 6 && limit < count + (replacing < 0 ? 1 : 0))
            {
                int ace = 0, size = 0;
                return string.Concat(new object[] { "your team holds ", limit, " until you beat ", BossName(NextBoss(ref ace, ref size)) });
            }
            if (NzConfig.UniqueTypes && !incoming.IsEgg(EggCheckType.BOTH_EGG))
            {
                int t1 = 0, t2 = 0;
                Types(incoming, ref t1, ref t2);
                for (uint i = 0; i < party.GetMemberCount(); i++)
                {
                    if ((int)i == replacing)
                        continue;
                    PokemonParam pp = party.GetMemberPointer(i);
                    if (pp.IsNull() || pp.IsEgg(EggCheckType.BOTH_EGG))
                        continue;
                    int o1 = 0, o2 = 0;
                    Types(pp, ref o1, ref o2);
                    if (t1 == o1 || t1 == o2 || t2 == o1 || t2 == o2)
                        return "it shares a type with " + SpeciesNick(pp);
                }
            }
            return null;
        }

        public static int NextBossId()
        {
            int ace = 0, size = 0;
            return NextBoss(ref ace, ref size);
        }

        public static string SpeciesNick(PokemonParam pp)
        {
            string nick = pp.GetNickName();
            if (!string.IsNullOrEmpty(nick))
                return nick;
            return SpeciesName((int)pp.GetMonsNo());
        }

        // a dead Pokemon does not evolve, nor into a species the species rules refuse (unless it is on free_species)
        public static bool BlocksEvolution(PokemonParam pp, MonsNo next)
        {
            if (!NzRun.Active || pp == null)
                return false;
            if (NzMark.IsDead(pp))
                return true;
            if (next != 0 && Filtered((int)next, 0) != null)
                return !NzConfig.FreeSpecies.Contains((int)next);
            return false;
        }
    }
}
#endif
