#if !SWITCH
// Multiplayer team battles: what goes over the wire about the people and the foes of one battle, and the checks of it.
// docs/MULTIPLAYER_SECURITY.md "Team battles". The behaviour is backported from uDPRE's Team Up; format and checks are Lustre's.
//
// Side: one person - name, look, trainer number, level limits, Pokedex, party. It is used for this battle only: on the other machines
// it makes that person's battle client, nothing of it is kept. Spec: the foes and the place, from the leader. One of the foes may be
// caught and kept, so each is checked like a traded Pokemon. Neither carries text for an asset or a message, only numbers in ranges.
using System;
using System.Collections.Generic;
using Dpr.Battle.Logic;
using Pml;
using Pml.PokePara;

namespace Udpr.Multiplayer
{
    /// <summary>One person of a team battle.</summary>
    public sealed class MpTeamSide
    {
        public uint TrainerId;
        public string Name = "";
        public bool Male;
        public byte Language, Fashion, Body, Hat, Shoes;
        public byte FollowLevel = 100, CaptureCap = 100, ExpCap = 100;      // (by badges and options, on the person's own machine)
        public byte BadgeCap, RunCap;                                       // the "level cap" option's and a Nuzlocke run's level cap (0: none)
        public bool ReduceHighLevel, CatchCharm, KeyStone, ZRing, SureCatch, ExpShare, TeraFiles;
        public bool Scenes;                                                 // this game can play the scenes of a raid (PcRaidFiles): nobody is in one without
        public byte Tera;                                                   // the Terastallization option (its index; 0: off)
        public ushort DexCaught;
        public byte[] Dex = Array.Empty<byte>();                            // a bit per species: caught
        public readonly List<PokemonParam> Party = new List<PokemonParam>();

        public bool HasCaught(int species) => species >= 0 && species / 8 < Dex.Length && (Dex[species / 8] >> (species % 8) & 1) != 0;

        public MyStatus Status() => new MyStatus { id = TrainerId, name = Name, sex = Male, lang = (Dpr.Message.MessageEnumData.MsgLangId)Language,
            fashion = Fashion, body_type = Body, hat = Hat, shoes = Shoes };

        public PokeParty ToParty()
        {
            var p = new PokeParty();
            foreach (var m in Party) p.AddMember(m);
            return p;
        }
    }

    /// <summary>The foes and the place of a team battle.</summary>
    public sealed class MpTeamSpec
    {
        public MpTeam.FightKind Kind;
        public byte Arena, Weather;
        public ushort Effect;                       // BattleSetupEffectData row
        public short EffectBattle = -1;
        public uint StatusFlags, WildAi;
        public ushort Trainer1, Trainer2;           // (trainers) the foes of clients 1 and 3; the same one twice: its party dealt out
        /// <summary>(a raid) What it is made of; Foes then only names its Pokemon for the comparison of the rules: the boss twice, as it fights and as it is caught,
        /// and the computer partners.</summary>
        public NatDex.RaidSpec Raid;
        /// <summary>(a raid from somebody else) Sound, but this game makes another boss of it: the games have different tables.</summary>
        public bool Differs;
        public readonly List<PokemonParam>[] Foes = { new List<PokemonParam>(), new List<PokemonParam>() };
    }

    public static class MpTeamData
    {
        const int PokeBytes = MpDeal.CoreBytes + 3, DexBytes = 160;
        public const int MaxSide = 4 + 1 + 48 + 6 + 5 + 1 + 2 + 1 + DexBytes + 1 + 1 + 6 * PokeBytes;
        public const int MaxSpec = 1 + 1 + 1 + 2 + 2 + 4 + 4 + 2 + 2 + 2 * (1 + 6 * PokeBytes);       // (a raid is smaller: MpRaidData)
        /// <summary>The status flags a team battle can carry over from the leader's encounter: fishing, surfing, Cycling Road, a visible Pokemon.</summary>
        public const uint FlagsKept = (uint)(BTL_STATUS_FLAG.BTL_STATUS_FLAG_FISHING | BTL_STATUS_FLAG.BTL_STATUS_FLAG_SWIM
            | BTL_STATUS_FLAG.BTL_STATUS_FLAG_CYCLINGROAD | BTL_STATUS_FLAG.BTL_STATUS_FLAG_SYMBOL);

        // ------------------------------------------------------------------ this player's own side

        /// <summary>This player's side; one: with this Pokemon alone, healed (a raid).</summary>
        public static MpTeamSide Mine(PokemonParam one = null)
        {
            var st = new MyStatus();
            st.Deserialize(PlayerWork.playerStatus);
            var bsp = new BATTLE_SETUP_PARAM();
            // (the level limits as the game sets them for this player's own battles)
            Limits(bsp);
            var s = new MpTeamSide
            {
                TrainerId = st.id, Name = st.name ?? "", Male = st.sex, Language = (byte)st.lang, Fashion = st.fashion, Body = st.body_type, Hat = st.hat, Shoes = st.shoes,
                FollowLevel = bsp.maxFollowPokeLevel, CaptureCap = bsp.captureLevelCap, ExpCap = bsp.expLevelCap, ReduceHighLevel = bsp.reduceHighLevelCaptureRate,
                CatchCharm = ItemData.HaveItem((ushort)ItemNo.HOKAKUOMAMORI),
                BadgeCap = (byte)(Lumi.Toggles.Hook("levelcap") && Lumi.Toggles.LevelCap ? Math.Max(1, Math.Min(100, (int)Lumi.Toggles.MaxLevel)) : 0),
                RunCap = (byte)Math.Max(0, Math.Min(100, Nuzlocke.NzRules.Cap())),
                KeyStone = Mega.MegaTable.PlayerHasKeyStone(), ZRing = Mega.MegaTable.PlayerHasZRing(), SureCatch = Nuzlocke.NzRun.Active && Nuzlocke.NzConfig.MasterBalls, ExpShare = Lumi.Toggles.ExpShare,
                Tera = NatDex.TeraCommands.OwnChoice, TeraFiles = NatDex.TeraCommands.FilesComplete(), Scenes = PcPlatform.PcRaidFiles.Ready,
                Dex = new byte[DexBytes],
            };
            for (int no = 1; no < DexBytes * 8; no++)
                if (Pml.Personal.PersonalSystem.CheckPokeExist((MonsNo)no, 0) && ZukanWork.IsGet((uint)no)) { s.Dex[no / 8] |= (byte)(1 << (no % 8)); s.DexCaught++; }
            if (one != null) { var fit = new PokemonParam(one); fit.RecoverAll(); s.Party.Add(fit); return s; }
            var party = PlayerWork.playerParty;
            for (uint i = 0; i < party.GetMemberCount(); i++) s.Party.Add(party.GetMemberPointer(i));
            return s;
        }

        static void Limits(BATTLE_SETUP_PARAM bsp)
        {
            PokeParty none = null;
            var place = new BTL_FIELD_SITUATION();
            Setup.BATTLE_SETUP_FIELD_SITUATION_Init(place);
            Setup.BATTLE_SETUP_Comm(bsp, in none, place, BtlCommMode.BTL_COMM_NONE, 0);
        }

        // ------------------------------------------------------------------ wire

        internal static void Write(MpWriter w, PokemonParam p)
        {
            var core = new byte[MpDeal.CoreBytes];
            p.Serialize_Core(core);
            w.Raw(core).U16((int)Math.Min(p.GetHp(), ushort.MaxValue)).U8((int)p.GetSick());
        }

        internal static bool Read(MpReader r, bool foe, out PokemonParam p, ref string why, ref MpLack lack)
        {
            p = null;
            if (!r.Bytes(MpDeal.CoreBytes, MpDeal.CoreBytes, out var core) || !r.U16(out var hp) || !r.U8(out var sick)) { why = "short"; return false; }
            if (sick >= (byte)Sick.MAX) { why = "status " + sick; return false; }
            if (!(foe ? MpPeerData.Traded(core, out why, out var l, out p) : MpPeerData.Pokemon(core, out why, out l, out p))) return false;
            if (l == MpLack.Ball) l = MpLack.None;                 // (the ball throw falls back to an ordinary one)
            if (l != MpLack.None) { if (lack == MpLack.None) lack = l; return true; }
            if (foe && (p.IsEgg(EggCheckType.BOTH_EGG) || hp == 0)) { why = "a foe that cannot fight"; return false; }
            if (hp > p.GetMaxHp()) { why = "HP " + hp + " of " + p.GetMaxHp(); return false; }
            p.SetHp(hp);
            if (sick != 0) p.SetSick((Sick)sick);
            return true;
        }

        public static byte[] Write(MpTeamSide s)
        {
            var w = new MpWriter(MaxSide).U32(s.TrainerId).Utf8(s.Name, 48).U8(s.Male ? 1 : 0).U8(s.Language).U8(s.Fashion).U8(s.Body).U8(s.Hat).U8(s.Shoes)
                .U8(s.FollowLevel).U8(s.CaptureCap).U8(s.ExpCap).U8(s.BadgeCap).U8(s.RunCap).U8((s.ReduceHighLevel ? 1 : 0) | (s.CatchCharm ? 2 : 0) | (s.KeyStone ? 4 : 0) | (s.ZRing ? 8 : 0) | (s.SureCatch ? 16 : 0) | (s.ExpShare ? 32 : 0) | (s.TeraFiles ? 64 : 0) | (s.Scenes ? 128 : 0)).U16(s.DexCaught).Bytes8(s.Dex).U8(s.Tera).U8(s.Party.Count);
            foreach (var p in s.Party) Write(w, p);
            return w.ToArray();
        }

        /// <summary>False: broken (why). True with a lack: sound, but this game has not all of it - no battle.</summary>
        public static bool Read(byte[] d, out MpTeamSide side, out string why, out MpLack lack)
        {
            side = null; why = "short"; lack = MpLack.None;
            if (d == null || d.Length > MaxSide) { why = "size"; return false; }
            var r = new MpReader(d);
            var s = new MpTeamSide();
            if (!r.U32(out s.TrainerId) || !r.Utf8(48, out s.Name) || !r.U8(out var male) || !r.U8(out s.Language) || !r.U8(out s.Fashion) || !r.U8(out s.Body)
                || !r.U8(out s.Hat) || !r.U8(out s.Shoes) || !r.U8(out s.FollowLevel) || !r.U8(out s.CaptureCap) || !r.U8(out s.ExpCap) || !r.U8(out s.BadgeCap) || !r.U8(out s.RunCap) || !r.U8(out var flags)
                || !r.U16(out s.DexCaught) || !r.Bytes8(DexBytes, out s.Dex) || !r.U8(out s.Tera) || !r.U8(out var n)) return false;
            why = "a value out of range";
            if (male > 1 || s.Tera > NatDex.TeraBattle.LastChoice || s.Hat > 1 || s.Shoes > 1 || s.Body > 15 || s.Language == 0 || s.Language == 6 || s.Language >= (int)Dpr.Message.MessageEnumData.MsgLangId.Num) return false;
            if (s.FollowLevel > 100 || s.CaptureCap > 100 || s.ExpCap > 100 || s.BadgeCap > 100 || s.RunCap > 100 || s.DexCaught > DexBytes * 8 || n < 1 || n > 6) return false;
            if (MpText.Clean(s.Name, MpText.MaxName) != s.Name || s.Name.Length == 0) { why = "name"; return false; }
            // (an outfit this game does not know - another mod's - is shown as the first one)
            if (GameData.DataManager.GetCharacterDressData(s.Fashion) == null) s.Fashion = (byte)(male == 1 ? 0 : 100);
            s.Male = male == 1; s.ReduceHighLevel = (flags & 1) != 0; s.CatchCharm = (flags & 2) != 0; s.KeyStone = (flags & 4) != 0; s.ZRing = (flags & 8) != 0; s.SureCatch = (flags & 16) != 0; s.ExpShare = (flags & 32) != 0; s.TeraFiles = (flags & 64) != 0; s.Scenes = (flags & 128) != 0;
            bool able = false;
            for (int i = 0; i < n; i++)
            {
                if (!Read(r, false, out var p, ref why, ref lack)) return false;
                s.Party.Add(p);
                able |= p != null && lack == MpLack.None && !p.IsEgg(EggCheckType.BOTH_EGG) && p.GetHp() > 0;
            }
            if (!r.End()) { why = "bytes left over"; return false; }
            if (lack == MpLack.None && !able) { why = "nobody able to fight"; return false; }
            why = null; side = s;
            return true;
        }

        public static byte[] Write(MpTeamSpec s)
        {
            var w = new MpWriter(MaxSpec).U8((byte)s.Kind).U8(s.Arena).U8(s.Weather).U16(s.Effect).U16((ushort)s.EffectBattle).U32(s.StatusFlags).U32(s.WildAi).U16(s.Trainer1).U16(s.Trainer2);
            if (s.Kind == MpTeam.FightKind.Raid) return MpRaidData.Write(w, s.Raid).ToArray();
            foreach (var foe in s.Foes) { w.U8(foe.Count); foreach (var p in foe) Write(w, p); }
            return w.ToArray();
        }

        public static bool Read(byte[] d, out MpTeamSpec spec, out string why, out MpLack lack)
        {
            spec = null; why = "short"; lack = MpLack.None;
            if (d == null || d.Length > MaxSpec) { why = "size"; return false; }
            var r = new MpReader(d);
            var s = new MpTeamSpec();
            if (!r.U8(out var kind) || !r.U8(out s.Arena) || !r.U8(out s.Weather) || !r.U16(out s.Effect) || !r.U16(out var eb) || !r.U32(out s.StatusFlags) || !r.U32(out s.WildAi)
                || !r.U16(out s.Trainer1) || !r.U16(out s.Trainer2)) return false;
            s.Kind = (MpTeam.FightKind)kind; s.EffectBattle = (short)eb;
            why = "a value out of range";
            int arena = s.Arena;
            bool trainer = s.Kind == MpTeam.FightKind.Trainer;
            bool raid = s.Kind == MpTeam.FightKind.Raid;
            if (!trainer && !raid && s.Kind != MpTeam.FightKind.Wild) return false;
            if (!Array.Exists(GameManager.arenaInfo.ArenaData, x => (int)x.ArenaID == arena) || s.Weather >= (int)SYS_WEATHER.MAX || s.Effect >= EffectCount || !Enum.IsDefined(typeof(EffectBattleID), (int)s.EffectBattle)) { why = "place or effect"; return false; }
            if ((s.StatusFlags & ~FlagsKept) != 0 || s.WildAi > 0xFFFF) return false;
            if (trainer ? !MpTeamField.Shareable(s.Trainer1) || !MpTeamField.Shareable(s.Trainer2) : s.Trainer1 != 0 || s.Trainer2 != 0) { why = "trainer"; return false; }
            if (raid)
            {
                if (s.StatusFlags != 0 || s.WildAi != 0 || !MpRaidData.Read(r, s, ref why, ref lack)) return false;
            }
            else foreach (var foe in s.Foes)
            {
                why = "foes";
                if (!r.U8(out var n) || n < 1 || n > (trainer ? 6 : 1)) return false;
                for (int i = 0; i < n; i++) { if (!Read(r, true, out var p, ref why, ref lack)) return false; foe.Add(p); }
            }
            if (!r.End()) { why = "bytes left over"; return false; }
            why = null; spec = s;
            return true;
        }

        static int EffectCount => BattleDataTableManager.Instance?.BattleDataTable?.BattleSetupEffectData?.Length ?? 0;

        // ------------------------------------------------------------------ a raid's people

        /// <summary>This can be somebody's side in a raid: one Pokemon, and a game with the raid scenes.</summary>
        public static bool ForRaid(MpTeamSide side) => side.Party.Count == 1 && side.Scenes;

        /// <summary>Terastallization is part of a battle of these people: somebody chose it, and everybody's game has the files to show it.</summary>
        public static bool TeraFor(IReadOnlyList<MpTeamSide> sides)
        {
            bool chosen = false;
            foreach (var s in sides) { if (s == null || !s.TeraFiles) return false; chosen |= s.Tera != 0; }
            return chosen;
        }

        /// <summary>The raid the leader made is one for these people: a computer partner in every place that is left, and Terastallization as their sides say.</summary>
        internal static bool Fits(NatDex.RaidSpec raid, MpTeam.Fight f) => Array.TrueForAll(f.Sides, s => s != null) && Fits(raid, f.People.Count, TeraFor(f.Sides));
        internal static bool Fits(NatDex.RaidSpec raid, int people, bool tera) => raid.People == people && raid.Tera == tera;

        // ------------------------------------------------------------------ do the games agree

        // (the Tera type every machine works out for it by itself: part of what the Pokemon is)
        static MpPokeSums Tera(MpPokeSums sums, PokemonParam p) { sums.Values = new MpSum().Add(sums.Values).Add(NatDex.TeraTypes.Of(p)).Value; return sums; }

        /// <summary>The sums over everybody's Pokemon and the foes (MpTeamRules): the same list on every machine when the games agree.</summary>
        public static MpTeamRules.List Sums(IReadOnlyList<MpTeamSide> sides, MpTeamSpec spec)
        {
            var l = new MpTeamRules.List { General = MpRuleRecords.General() };
            if (spec.Raid != null) l.General = new MpSum().Add(l.General).Add(NatDex.RaidTable.Sum()).Value;
            var tag = new MpSum();
            void Add(int station, IReadOnlyList<PokemonParam> list)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    l.Entries.Add(new MpTeamRules.Entry { Station = (byte)station, Slot = (byte)i, Sums = Tera(MpRuleRecords.Of(list[i]), list[i]) });
                    tag = tag.Add(station).Add(i).Add((long)MpRuleRecords.TagOf(list[i]));
                }
            }
            for (int i = 0; i < sides.Count; i++) Add(i, sides[i].Party);
            for (int i = 0; i < spec.Foes.Length; i++) Add(MpTeam.MaxPeople + i, spec.Foes[i]);
            l.Tag = tag.Long;
            return l;
        }
    }
}
#endif
