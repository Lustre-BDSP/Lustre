#if !SWITCH
// PC platform layer: catching trainers' Pokemon (a cheat; CheatService.TrainerCaptureEnabled).
// From MatheusAugustoGarcia/uDPR commit 8def419990 (MIT License, Copyright (c) 2026 pkdec); Deliver is
// Lustre's own.
using System;
using System.Collections;
using System.Collections.Generic;
using Dpr.Battle.Logic;
using Pml.PokePara;
using UnityEngine;

namespace Udpr.Cheats
{
    // Battle-scoped snapshots: opponent HP/reflection and toggling cannot alter them.
    public static class TrainerCaptureCheat
    {
        static readonly Dictionary<BATTLE_SETUP_PARAM, Queue<PokemonParam>> pending =
            new Dictionary<BATTLE_SETUP_PARAM, Queue<PokemonParam>>();

        public static void Reset() { pending.Clear(); }

        public static bool CanCapture(MainModule main, BTL_POKEPARAM user)
        {
            // (Not in a team battle: there a caught Pokemon belongs to the thrower's own game, and the cheat is one player's.)
            return CheatService.TrainerCaptureEnabled && !Multiplayer.MpTeamBattle.InBattle
                && main.GetCompetitor() == BtlCompetitor.BTL_COMPETITOR_TRAINER
                && !main.IsRecordPlayMode()
                && MainModule.PokeIDtoClientID(user.GetID()) == main.GetPlayerClientID();
        }

        public static bool HasCapacity(BATTLE_SETUP_PARAM setup)
        {
            Queue<PokemonParam> queue;
            int reserved = pending.TryGetValue(setup, out queue) ? queue.Count : 0;
            int free = 6 - (int)PlayerWork.playerParty.GetMemberCount()
                + Dpr.Box.BoxPokemonWork.TRAY_MAX * Dpr.Box.BoxPokemonWork.TRAY_POKE_MAX
                - Dpr.Box.BoxPokemonWork.GetPokemonCountAll();
            return free > reserved;
        }

        public static void Store(BATTLE_SETUP_PARAM setup, BTL_POKEPARAM target)
        {
            target.ReflectToPP(true);
            var copy = new PokemonParam(target.GetSrcData());
            Queue<PokemonParam> queue;
            if (!pending.TryGetValue(setup, out queue))
                pending.Add(setup, queue = new Queue<PokemonParam>());
            queue.Enqueue(copy);
        }

        /// <summary>
        /// After the battle: shows and stores the Pokemon caught from trainers, one after the other, like a wild catch.
        /// A Pokemon stays in the queue until its scene is over, so its place stays reserved and stopping loses nothing. One whose
        /// scene fails is put into the party or a box without it.
        /// </summary>
        public static IEnumerator Deliver(BATTLE_SETUP_PARAM setup)
        {
            if (setup == null || !pending.TryGetValue(setup, out var caught))
                yield break;

            bool anyArrived = false;
            while (caught.Count > 0)
            {
                PokemonParam pokemon = caught.Peek();
                int held = Held();
                IEnumerator scene = BeginCatchScene(pokemon);
                bool failed = scene == null;
                while (!failed && AdvanceCatchScene(scene, ref failed))
                    yield return scene.Current;

                // (A scene can also fail after it has stored the Pokemon.)
                if (!failed || Held() > held || StoreWithoutScene(pokemon))
                {
                    anyArrived = true;
                    CountCatch(pokemon);
                }
                caught.Dequeue();
            }

            pending.Remove(setup);
            if (anyArrived)
                FieldManager.Instance.SetAutoSaveState(FieldManager.AutoSaveState.BattleResult);
        }

        // The scene stores the Pokemon, so everything that belongs to its data comes first. Null: there is no scene.
        static IEnumerator BeginCatchScene(PokemonParam pokemon)
        {
            try
            {
                poketool.poke_memo.poketool_poke_memo.SetFromCapture(pokemon, PlayerWork.playerStatus, PlayerWork.zoneID);
                if (pokemon.GetGetBall() == (uint)Pml.BallId.HIIRUBOORU)
                    pokemon.RecoverAll();
            }
            catch (Exception e)
            {
                // Better a Pokemon with an incomplete memo than none.
                Debug.LogException(e);
            }

            try
            {
                return pokemon == null ? null : EvolveDemoTools.RegisterZukanCoroutine(pokemon);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                return null;
            }
        }

        // One step of the scene; an error ends this scene only, the next Pokemon still gets its own.
        static bool AdvanceCatchScene(IEnumerator scene, ref bool failed)
        {
            try
            {
                return scene.MoveNext();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                failed = true;
                return false;
            }
        }

        static int Held()
        {
            return (int)PlayerWork.playerParty.GetMemberCount() + Dpr.Box.BoxPokemonWork.GetPokemonCountAll();
        }

        // What the scene does to the save, without anything to see. False: there is no room, or nothing to store.
        static bool StoreWithoutScene(PokemonParam pokemon)
        {
            if (pokemon == null)
                return false;
            try
            {
                ZukanWork.SetPoke(pokemon, DPData.GET_STATUS.GET);
                bool toBox = Nuzlocke.NzUi.OnRegister(pokemon, false, false) != null || PlayerWork.playerParty.IsFull();
                int tray = 0;
                bool stored = toBox
                    ? Dpr.Box.BoxPokemonWork.PutPokemonEmptyTrayAll(pokemon, ref tray, out _)
                    : PlayerWork.playerParty.AddMember(pokemon);
                Debug.LogWarning("[TrainerCapture] " + pokemon.GetMonsNo() + ": the catch scene failed; "
                    + (!stored ? "no room to store it" : toBox ? "stored in a box" : "stored in the party"));
                if (stored)
                    FieldPoketch.AddPokemonHistory(pokemon);
                return stored;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                return false;
            }
        }

        static void CountCatch(PokemonParam pokemon)
        {
            try
            {
                PlayerWork.capturedMonsNo = pokemon.GetMonsNo();
                PlayReportManager.AddCapture();
                PlayReportManager.SaveReportLog_PokemonId((uint)pokemon.GetMonsNo(), pokemon.GetFormNo(), 0, pokemon.IsRare() ? 1u : 0u);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }
    }
}
#endif
