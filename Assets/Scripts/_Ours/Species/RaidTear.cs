#if !SWITCH
// Raids: starting one at an open distortion rift - how strong, with which Pokemon - and what stops it before it begins. Our own.
// Everything that would end badly afterwards is asked here, with a clear word: no room for the catch, a Nuzlocke run that does not allow it, no Pokemon
// that can fight. The visit behind the tear is the same as alone (RiftRoom); the battle is RaidBattle's.
using System.Collections;
using System.Collections.Generic;
using Dpr.Battle.Logic;
using PcPlatform;
using Pml;
using Pml.PokePara;

namespace NatDex
{
    /// <summary>A raid that was agreed on in front of the tear.</summary>
    internal sealed class RaidPlan
    {
        public RaidTable.Difficulty Difficulty;
        public uint Id, Personal;               // the player's Pokemon: by what it is, the party can be put in order before the battle
        public RaidTable.Rules Rules => RaidTable.Of(Difficulty);
        public Udpr.Multiplayer.MpTeam.Fight Fight;         // others come along (MpRaidLobby); null: computer partners

        /// <summary>The chosen one; if it is not in the party any more, the first that can fight.</summary>
        public PokemonParam Own()
        {
            var able = RaidTear.Able();
            return able.Find(p => p.GetID() == Id && p.GetPersonalRnd() == Personal) ?? (able.Count > 0 ? able[0] : null);
        }
    }

    internal static class RaidTear
    {
        public static bool On => PcGameOptions.On(RaidBattle.Option);

        /// <summary>The Pokemon of the party that can take part: no eggs, none that the National Dex import lacks, none that a Nuzlocke run counts as dead. A fainted one can: everybody comes in
        /// healed, and leaves the party as it was.</summary>
        internal static List<PokemonParam> Able()
        {
            var able = new List<PokemonParam>();
            var party = PlayerWork.playerParty;
            for (uint i = 0; i < party.GetMemberCount(); i++)
            {
                var p = party.GetMemberPointer(i);
                if (p != null && !p.IsNull() && !p.IsEgg(EggCheckType.BOTH_EGG) && !Missing.Keeps(p) && !(global::Nuzlocke.NzRun.Active && global::Nuzlocke.NzMark.IsDead(p))) able.Add(p);
            }
            return able;
        }

        // What the Nuzlocke run says to a catch here (NzRules.CatchRefusal asks by the kind of battle: a Pokemon that stands there, as alone),
        // for the place behind the tear, where the catch will be.
        static string Refused(int species, int form)
        {
            if (!global::Nuzlocke.NzRun.Active) return null;
            var kind = new BATTLE_SETUP_PARAM { competitor = BtlCompetitor.BTL_COMPETITOR_WILD, btl_status_flag = (uint)BTL_STATUS_FLAG.BTL_STATUS_FLAG_SYMBOL };
            return global::Nuzlocke.NzRules.CatchRefusal(kind, RaidBattle.Make(species, form, RaidTable.CatchLevel, 0, null), null, null, RiftRoom.Room);
        }

        /// <summary>Why this player cannot be in a raid against that Pokemon, in their language; null: they can.</summary>
        internal static string No(int species, int form)
        {
            string no = PlayerWork.playerParty.IsFull() && Dpr.Box.BoxPokemonWork.GetSpaceCountAll() < 1 ? RaidText.Word(RaidWords.NoRoom) : Refused(species, form);
            return no ?? (Able().Count > 0 ? null : Missing.InParty() ? Missing.LinkRefusal : RaidText.Word(RaidWords.Nobody));
        }

        /// <summary>The questions in front of the tear. plan[0] stays null when the player goes back or it cannot be.</summary>
        internal static IEnumerator Plan(Rift rift, RaidPlan[] plan)
        {
            string no = No(rift.Species, rift.Form);
            var able = Able();
            if (no != null)
            {
                PcTest.Probe("raid_refused");
                yield return Rifts.Say(no);
                yield break;
            }
            string back = RaidText.Word(RaidWords.Back);
            var chosen = new int[1];
            while (true)
            {
                yield return Rifts.Ask(RaidText.Word(RaidWords.HowHard), new[] { RaidText.Word(RaidWords.Normal), RaidText.Word(RaidWords.Hard), back }, chosen);
                if (chosen[0] == 2) yield break;
                var difficulty = chosen[0] == 1 ? RaidTable.Difficulty.Hard : RaidTable.Difficulty.Normal;
                var names = able.ConvertAll(TeraTypes.Named);
                names.Add(back);
                yield return Rifts.Ask(RaidText.Word(RaidWords.Who), names.ToArray(), chosen);
                if (chosen[0] == names.Count - 1) continue;
                var own = able[chosen[0]];
                plan[0] = new RaidPlan { Difficulty = difficulty, Id = own.GetID(), Personal = own.GetPersonalRnd() };
                PcTest.Probe("raid_planned_" + difficulty);
                var go = new[] { true };
                yield return Udpr.Multiplayer.MpRaidLobby.Ask(rift, plan[0], go);
                if (!go[0]) { plan[0] = null; continue; }
                yield break;
            }
        }
    }
}
#endif
