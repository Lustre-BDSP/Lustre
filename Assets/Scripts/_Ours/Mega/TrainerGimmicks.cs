#if !SWITCH
// Trainers use the battle gimmicks (PcGameOptions "mega.trainers", "zmoves.trainers", "tera.trainers"; all off by default). Our own
// (2026-12-26). No trainer of Luminescent's data holds a Mega Stone, an orb or a Z-Crystal, so the strong ones - Gym Leaders, the Elite
// Four, the Champion, the rival, Team Galactic's commanders and their boss - get what fits their team while the battle is set up. The
// game's data stays as it is.
//   Mega Evolution   the highest-level Pokemon that has a Mega Stone holds it, once the player has the Mega Ring
//   Z-Move           the next one with a move for it holds the Z-Crystal: its own signature one, else its strongest move's type
//   Terastallization the next one (none of the first two), into a type of its own that it has a move of
// The rest is the battle's own: MegaBattle.OnAiFight asks for it, and the host allows each once a battle as for the player.
using System;
using System.Collections.Generic;
using Dpr.Battle.Logic;
using Dpr.Trainer;
using Pml;
using Pml.PokePara;
using PcPlatform;

namespace Mega
{
    public static class TrainerGimmicks
    {
        // the Pokemon that Terastallizes: the battle it was chosen for, its trainer and its place in the team
        static readonly WeakReference<BATTLE_SETUP_PARAM> s_setup = new(null);
        static int s_teraMember = -1;

        /// <summary>After EncountTools.SetupBattleTrainer: the teams are made, the battle has not begun.</summary>
        public static void Apply(BATTLE_SETUP_PARAM setup)
        {
            s_teraMember = -1;
            s_setup.SetTarget(setup);
            // (a session's battles compare both players' Pokemon and options; these are this game's own)
            if (setup?.tr_data == null || setup.party == null || Udpr.Multiplayer.MpSession.InSession)
                return;
            bool mega = MegaOptions.Mega && PcGameOptions.On("mega.trainers") && MegaTable.PlayerHasKeyStone();
            bool z = MegaOptions.Z && PcGameOptions.On("zmoves.trainers");
            if (mega || z || NatDex.TeraCommands.Trainers)
                foreach (var enemy in new[] { BTL_CLIENT_ID.BTL_CLIENT_ENEMY1, BTL_CLIENT_ID.BTL_CLIENT_ENEMY2 })
                    if ((int)enemy < setup.tr_data.Length && (int)enemy < setup.party.Length && setup.party[(int)enemy] != null && Strong(setup.tr_data[(int)enemy]))
                        Equip(setup.party[(int)enemy], (int)setup.tr_data[(int)enemy].GetTrainerID(), mega, z, enemy == BTL_CLIENT_ID.BTL_CLIENT_ENEMY1);
        }

        static bool Strong(BSP_TRAINER_DATA trainer) => trainer != null
            && (trainer.GetTrainerGroup() is TrainerTypeGroup.RIVAL or TrainerTypeGroup.LEADER or TrainerTypeGroup.BIGFOUR or TrainerTypeGroup.CHAMPION
                || trainer.GetTrainerType() is TrainerType.GINGALBOSS or TrainerType.GINGALEADER1 or TrainerType.GINGALEADER2 or TrainerType.GINGALEADER3);

        static void Equip(Pml.PokeParty party, int trainer, bool mega, bool z, bool first)
        {
            // the strongest first; of the same level the later one, as the game keeps an ace for the end
            var team = new List<(int place, PokemonParam poke)>();
            for (uint i = 0; i < party.GetMemberCount(); i++)
                if (party.GetMemberPointer(i) is { } p && !p.IsNull() && !p.IsEgg(EggCheckType.BOTH_EGG))
                    team.Add(((int)i, p));
            team.Sort((a, b) => a.poke.GetLevel() != b.poke.GetLevel() ? b.poke.GetLevel().CompareTo(a.poke.GetLevel()) : b.place.CompareTo(a.place));
            if (mega && Take(team, p => MegaStone(p, trainer), out int stone, out var user))
                Give(user, stone, trainer, "Mega Stone");
            if (z && Take(team, Crystal, out int crystal, out user))
                Give(user, crystal, trainer, "Z-Crystal");
            if (first && NatDex.TeraCommands.Trainers)
                for (int i = 0; i < team.Count; i++)
                    if (NatDex.TeraCommands.TrainerType(team[i].poke) is var type and >= 0)
                    {
                        s_teraMember = team[i].place;
                        UnityEngine.Debug.Log("[Mega] trainer " + trainer + ": " + (int)team[i].poke.GetMonsNo() + " Terastallizes (type " + type + ")");
                        break;
                    }
        }

        static bool Take(List<(int place, PokemonParam poke)> team, Func<PokemonParam, int> find, out int item, out PokemonParam user)
        {
            for (int i = 0; i < team.Count; i++)
                if ((item = find(team[i].poke)) != 0)
                {
                    user = team[i].poke;
                    team.RemoveAt(i);
                    return true;
                }
            item = 0;
            user = null;
            return false;
        }

        static void Give(PokemonParam poke, int item, int trainer, string what)
        {
            poke.SetItem((ushort)item);
            UnityEngine.Debug.Log("[Mega] trainer " + trainer + ": " + (int)poke.GetMonsNo() + " holds a " + what + " (" + item + ")");
            PcTest.Probe("trainer_gimmick_item");
        }

        // A species with two stones (Charizard, Mewtwo): the trainer's number says which, the same one each time.
        internal static int MegaStone(PokemonParam poke, int trainer)
        {
            var stones = new List<int>();
            foreach (var r in MegaTable.Rows)
                if (r.kind == MegaTable.Kind.Mega && r.item != 0 && r.move == 0 && r.species == (int)poke.GetMonsNo() && r.fromForm == poke.GetFormNo())
                    stones.Add(r.item);
            return stones.Count == 0 ? 0 : stones[trainer % stones.Count];
        }

        internal static int Crystal(PokemonParam poke)
        {
            int species = (int)poke.GetMonsNo(), form = poke.GetFormNo(), best = 0, item = 0;
            for (byte i = 0; i < poke.GetWazaCount(); i++)
            {
                var move = poke.GetWazaNo(i);
                if (move == WazaNo.NULL) continue;
                foreach (var r in MegaTable.Rows)
                    if (r.kind == MegaTable.Kind.Signature && r.species == species && r.fromForm == form && r.move == (int)move) return r.item;
                // (Dragon Ascent is Rayquaza's own Mega Evolution, which a Z-Crystal would take from it)
                if ((int)move == MegaTable.DRAGON_ASCENT) return 0;
                int crystal = UltraZMove.CrystalFor(move, out int power, out int type);
                if ((int)poke.GetType1() == type || (int)poke.GetType2() == type) power = power * 3 / 2;
                if (crystal != 0 && power > best) { best = power; item = crystal; }
            }
            return item;
        }

        /// <summary>This opponent is the one its trainer Terastallizes (singles: the first trainer's).</summary>
        public static bool Terastallizes(MainModule main, BTL_POKEPARAM poke)
        {
            if (s_teraMember < 0 || main == null || poke == null || !s_setup.TryGetTarget(out var setup) || !ReferenceEquals(setup, main.GetBattleSetupParam()))
                return false;
            return MainModule.PokeIDtoClientID(poke.GetID()) == (byte)BTL_CLIENT_ID.BTL_CLIENT_ENEMY1 && poke.GetID() % 6 == s_teraMember;
        }

        /// <summary>What a trainer's Pokemon asks for with the move the AI chose. A Mega Evolution whenever it can (Let's Go's / Ultra Sun's
        /// rule), Terastallization with its first damaging move, a Z-Move with a damaging move on a target that is not nearly beaten.</summary>
        public static Gimmick Wanted(BTL_CLIENT client, in BTL_ACTION_PARAM action, BTL_POKEPARAM poke)
        {
            var main = client.m_mainModule;
            var party = client.m_pBattleEnv.m_pokecon;
            if (MegaOptions.On && MegaBattle.CanMega(party, poke)) return Gimmick.Mega;
            var move = (WazaNo)action.fight_waza;
            if (!WAZADATA.IsDamage(move)) return Gimmick.None;
            if (NatDex.TeraCommands.Trainer(main, poke) && NatDex.TeraCommands.Eligible(main, party, poke)) return Gimmick.Tera;
            if (!UltraZMove.Available(main, poke, move)) return Gimmick.None;
            var target = action.fight_targetPos < (byte)BtlPokePos.POS_NULL ? party.GetFrontPokeDataConst((BtlPokePos)action.fight_targetPos) : null;
            return target != null && target.GetValue(BTL_POKEPARAM.ValueID.BPP_HP) * 3 <= target.GetValue(BTL_POKEPARAM.ValueID.BPP_MAX_HP)
                ? Gimmick.None : Gimmick.Z;
        }
    }
}
#endif
