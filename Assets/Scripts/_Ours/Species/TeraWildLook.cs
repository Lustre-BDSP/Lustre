#if !SWITCH
// National Dex: how a wild Terastallized Pokemon looks in battle. Its crown and crystal are those of any Terastallized Pokemon (TeraCommands.BindCrown), there
// from the first picture; when they break, Violet's scene for exactly that plays (PcConvert.RaidScenes.WildBreaks), its pieces being those of the crystal's
// ordinary end, which the crown itself plays. Without the scene, or with the game's battle effects off, only the pieces fly.
using System;
using System.Runtime.CompilerServices;
using Dpr.Battle.Logic;
using Dpr.Battle.View;
using Dpr.Battle.View.Objects;
using Dpr.Battle.View.Systems;
using PcPlatform;
using UnityEngine;
using Scene = PcConvert.RaidScenes;
using State = BattlePokemonEntity.AnimationState;

namespace NatDex
{
    public static class TeraWildLook
    {
        /// <summary>The battle server's command for it, a number no effect of the game has (as TeraCommands.OpeningEffect).</summary>
        public const ushort BreakEffect = 19605;
        const int Waiting = 19606;
        const float Pieces = 5.7f,              // seconds until the crown's end is over (334 ticks)
            Alone = 2.4f,                       // ... the line of text waits for without the scene
            Longest = 20f;                      // a scene that is still not over then hangs: it goes, the battle goes on

        sealed class Fall { public float At; public bool Scene; }
        static readonly ConditionalWeakTable<BTL_POKEPARAM, Fall> s_falls = new();

        /// <summary>For the crown (BindCrown): the battle knows that the crystal is broken before the picture gets there.</summary>
        internal static bool Keeps(BTL_POKEPARAM p) => TeraWildBattle.Is(p) && (!s_falls.TryGetValue(p, out var fall) || Time.time - fall.At < Pieces);
        internal static bool Falls(BTL_POKEPARAM p) => p != null && s_falls.TryGetValue(p, out _);

        /// <summary>... it is to be seen: in the scene a battle begins with, the game shows it without saying so (IsDisp), or hides it by its layer.</summary>
        internal static bool Shown(BOPokemon model) => model.IsDisp
            || model.IsVisibleTame && model.gameObject.activeInHierarchy && model.GetComponentInChildren<SkinnedMeshRenderer>() is { } body && body.gameObject.layer != s_hidden;
        static readonly int s_hidden = LayerMask.NameToLayer("NoRenderer");

        static readonly GameObject[] s_model = new GameObject[2];      // (by place: a battle can have two wild ones)
        static readonly int[] s_from = new int[2];

        /// <summary>Every frame of a battle (m276): the crown goes on as soon as the Pokemon's model is there.</summary>
        public static void Update()
        {
            var view = BattleViewCore.Instance?.ViewSystem;
            if (view == null || !TeraWildBattle.In(view.GetMainModule())) return;
            Bind(view, BtlvPos.BTL_VPOS_FAR_1, 0);
            Bind(view, BtlvPos.BTL_VPOS_FAR_2, 1);
        }
        static void Bind(BattleViewSystem view, BtlvPos at, int i)
        {
            var owner = view.GetBattlePokeParam(at);
            if (!TeraWildBattle.Stands(owner)) return;
            var model = view.GetPokeModel(at);
            if (model == null || s_model[i] == model.gameObject && s_from[i] < 0 || PcMegaSequence.HasTeraCrown(model.gameObject)) return;
            // (its rig is made in its first frame)
            if (s_model[i] != model.gameObject)
            {
                s_model[i] = model.gameObject;
                s_from[i] = Time.frameCount + 2;
                PcMegaSequence.PrewarmCrown(TeraCommands.ActiveType(owner), (int)owner.GetHenshinMonsNo());     // (a scene's end clears what was read ahead)
            }
            if (Time.frameCount < s_from[i]) return;
            s_from[i] = -1;                        // (once for each model, also if it fails)
            TeraCommands.BindCrown(view, at, owner, false);
            PcTest.Probe("wild_tera_crown");
        }

        /// <summary>BTL_CLIENT.scProc_ACT_Effect (m193): the crystal breaks. True: not over yet.</summary>
        public static bool Break(BTL_CLIENT self, ref int sequence, int[] args)
        {
            var view = self.m_viewCore as BattleViewSystem;
            var at = view == null ? BtlvPos.BTL_VPOS_ERROR : view.BtlPosToViewPos((BtlPokePos)args[0]);
            var model = at == BtlvPos.BTL_VPOS_ERROR ? null : view.GetPokeModel(at);
            var owner = model == null ? null : view.GetBattlePokeParam(at);
            if (owner == null) { sequence = 0; return false; }
            if (sequence != Waiting)
            {
                s_falls.Remove(owner);
                bool seen = model.IsDisp && !self.IsChapterSkipMode();
                var fall = new Fall { At = seen ? Time.time : Time.time - Pieces };
                s_falls.Add(owner, fall);
                if (!seen) return false;
                try { fall.Scene = Start(view, model, owner); }
                catch (Exception e) { Debug.LogWarning("[Tera] the crystal's scene could not begin: " + e); }
                sequence = Waiting;
                return true;
            }
            if (s_falls.TryGetValue(owner, out var now))
            {
                float ran = Time.time - now.At;
                if (now.Scene ? model.gameObject.GetComponent<PcMegaSequence>() is { Busy: true } && ran < Longest : ran < Alone) return true;
                if (now.Scene && ran >= Longest) model.gameObject.GetComponent<PcMegaSequence>()?.EndRaid();
            }
            sequence = 0;
            PcTest.Probe("wild_tera_break_done");
            return false;
        }

        static bool Start(BattleViewSystem view, BOPokemon wild, BTL_POKEPARAM owner)
        {
            if (!view.GetMainModule().IsWazaEffectEnable() || !PcMegaSequence.HasRaidScene(Scene.WildBreaks)) return false;
            var own = new[] { view.GetPokeModel(BtlvPos.BTL_VPOS_NEAR_1), view.GetPokeModel(BtlvPos.BTL_VPOS_NEAR_2) };
            var side = Array.ConvertAll(own, p => p != null && p.IsDisp ? p.gameObject : null);
            // (after a knock-out nobody may stand there: the scene looks at the wild one alone)
            if (side[0] == null && side[1] == null) side[0] = view.GetTrainerModel(BtlvPos.BTL_VPOS_NEAR_1)?.gameObject;
            var hud = view.GetHUD();
            bool started = PcMegaSequence.BeginRaid(Scene.WildBreaks, wild.gameObject, side, null, (command, value) =>
            {
                switch (command)
                {
                    case "boss_hit": wild.ChangeAnimStatePoke(State.Damage, 0); break;
                    case "resume-idle": wild.ChangeAnimStatePoke(State.WaitA01, 0); break;
                    case "all":
                        if (value != 0) hud.SwitchShowStatusWindows(true);
                        else hud.HideHpGuge();
                        break;
                    case "complete":
                        hud.SwitchShowStatusWindows(true);
                        PcTest.Probe("wild_tera_scene");
                        break;
                }
            }, (who, joint) =>
            {
                var actor = who == 0 || who > 2 || own[who - 1] == null ? wild : own[who - 1];
                if (joint == 16) return actor.transform.position;
                var point = Vector3.zero;
                actor.GetNodePositionSequence((global::Dpr.SequenceEditor.SEQ_DEF_NODE)joint, ref point);
                return point;
            }, PcMegaSequence.TeraSizeClass(owner.GetHenshinMonsNo(), owner.GetFormNo(), Math.Max(0, (int)wild.GetSize() - 1)));
            return started;
        }
    }
}
#endif
