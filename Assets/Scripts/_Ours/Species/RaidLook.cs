#if !SWITCH
// Raids: Scarlet/Violet's own scenes for what a raid does (the shield, the cheers, the boss's actions, its fall, the defeat), when the player's National Dex
// holds them (PcPlatform.PcMegaSequence.BeginRaid); without them there are no raids (PcRaidFiles). Each starts with its line of text; the line stays until the
// scene is over. With the game's battle effects off the raid shows its lines and bars alone, and a scene that fails never holds the raid up.
using System;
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
    public static class RaidLook
    {
        const int FirstLoop = 150, LastLoop = 52;           // the ticks of the two shield scenes where Violet shows and hides the lasting shield
        static PcRaidShield s_shield;
        static UnityEngine.GameObject s_shieldOn;          // the model it was made for: with a damaged file it does not last, and is not made again every frame

        static bool On(BattleViewSystem view) => view != null && RaidBattle.Is(view.m_pMainModule);
        static BOPokemon Boss(BattleViewSystem view) => view.GetPokeModel(BtlvPos.BTL_VPOS_FAR_1);

        /// <summary>BattleViewSystem.CMD_StartMsgSet (entry): a line of ours brings its scene.</summary>
        public static void Line(BattleViewSystem view, int line, int[] args)
        {
            if (!On(view)) return;
            int scene = line switch
            {
                RaidText.ShieldUp or RaidText.PlainShieldUp => Scene.ShieldUp,
                RaidText.ShieldDown => Scene.ShieldDown,
                RaidText.ResetPlayers => Scene.ResetPlayers,
                RaidText.ResetBoss => Scene.ResetBoss,
                RaidText.DrainTera or RaidText.DrainFocus => Scene.Drain,
                RaidText.CheerAttack => Scene.CheerAttack,
                RaidText.CheerDefence => Scene.CheerDefence,
                RaidText.CheerHeal => Scene.CheerHeal,
                _ => 0
            };
            if (scene != 0) Play(view, scene, args != null && args.Length > 0 && line >= RaidText.CheerAttack ? args[0] : -1);
        }

        /// <summary>client: whose trainer cheers.</summary>
        public static void Play(BattleViewSystem view, int scene, int client = -1)
        {
            try { Start(view, scene, client); }
            catch (Exception e) { Debug.LogWarning("[Raid] scene " + scene + " could not begin: " + e); }
        }

        static void Start(BattleViewSystem view, int scene, int client)
        {
            var main = view.GetMainModule();
            if (!main.IsWazaEffectEnable() || !PcMegaSequence.HasRaidScene(scene)) return;
            var boss = Boss(view);
            if (boss == null || !boss.IsDisp) return;
            var four = new BOPokemon[4];
            var party = new GameObject[4];
            bool any = false;
            for (int p = 0; p < 4; p++)
            {
                four[p] = view.GetPokeModel(main.BtlPosToViewPos((BtlPokePos)p));
                if (four[p] != null && four[p].IsDisp) { party[p] = four[p].gameObject; any = true; }
            }
            // (everybody has fallen: the last scene strikes the trainers)
            if (!any)
                for (int p = 0; p < 4; p++) party[p] = view.GetTrainerModel(main.BtlPosToViewPos((BtlPokePos)p))?.gameObject;
            var trainer = client is >= 0 and < 4 ? view.GetTrainerModel(main.BtlPosToViewPos((BtlPokePos)client)) as BOTrainer : null;
            var hud = view.GetHUD();
            bool started = PcMegaSequence.BeginRaid(scene, boss.gameObject, party, trainer?.gameObject, (command, value) =>
            {
                switch (command)
                {
                    case "attack": boss.ChangeAnimStatePoke(value switch { 1 => State.Buturi01, 2 => State.Buturi02, _ => State.Tokusyu01 }, 0); break;
                    case "boss_hit": boss.ChangeAnimStatePoke(State.Damage, 0); break;
                    case "boss_down": boss.ChangeAnimStatePoke(State.Down, 0); break;
                    case "damage_trigger":
                        if (any && value is > 0 and <= 4 && four[value - 1] != null && four[value - 1].IsDisp) four[value - 1].ChangeAnimStatePoke(State.Damage, 0);
                        break;
                    case "cheer_trigger":
                        if (trainer != null && trainer.IsEnable)
                            trainer.ChangeAnimState(global::Dpr.SequenceEditor.SEQ_DEF_TRAINER_MOTION.SEQ_DEF_TRAINER_MOTION_ORDER_B);
                        break;
                    case "all":
                        s_barsAway = value == 0 && scene != Scene.Down && scene != Scene.Lost;
                        if (value != 0) hud.SwitchShowStatusWindows(true);
                        else hud.HideHpGuge();
                        break;
                    case "complete":
                        s_barsAway = false;
                        if (scene != Scene.Down && scene != Scene.Lost) hud.SwitchShowStatusWindows(true);
                        PcTest.Probe("raid_scene_" + scene);
                        break;
                }
            }, (side, joint) =>
            {
                if (side == 5) return trainer.transform.position;
                var actor = side == 0 ? boss : four[side - 1];
                if (joint >= 100)
                {
                    var entity = actor.Entity;
                    var locator = entity != null ? entity.GetJoint((JointName)(joint % 1000 - 100)) : null;
                    if (locator != null && locator != entity.transform) return locator.position;
                    joint /= 1000;
                }
                return joint == 16 ? actor.transform.position : Point(actor, joint);
            });
            if (started) PcTest.Probe("raid_scene");
        }

        static Vector3 Point(BOPokemon poke, int joint)
        {
            var point = Vector3.zero;
            poke.GetNodePositionSequence((global::Dpr.SequenceEditor.SEQ_DEF_NODE)joint, ref point);
            return point;
        }

        /// <summary>BattleViewSystem.CMD_WaitMsg (entry_skip): true, the line waits for its scene.</summary>
        public static bool Waits(BattleViewSystem view) => On(view) && Playing(view) is { Busy: true };

        /// <summary>The boss's fall or the defeat plays.</summary>
        public static bool Final(BattleViewSystem view) => Playing(view) is { Busy: true } now && (now.RaidMoment.scene is Scene.Down or Scene.Lost);

        // No scene is longer than some ten seconds. One that is still not over after this many of real time hangs: it goes, the raid goes on.
        internal static float Longest = 40f;                // (a test makes it shorter)
        static PcMegaSequence s_now;
        static float s_ran;
        static int s_frame;
        static bool s_barsAway;                             // (a scene took the HP bars away and has not given them back)

        static PcMegaSequence Playing(BattleViewSystem view)
        {
            var boss = Boss(view);
            var now = boss == null ? null : boss.gameObject.GetComponent<PcMegaSequence>();
            if (now == null || !now.Busy) return null;
            if (now.RaidMoment.scene == 0) return now;      // (its Mega Evolution or the like, with rules of its own)
            if (now != s_now) { s_now = now; s_ran = 0f; }
            if (s_frame != Time.frameCount) { s_frame = Time.frameCount; s_ran += Mathf.Min(Time.unscaledDeltaTime, .2f); }
            if (s_ran < Longest) return now;
            Debug.LogWarning("[Raid] scene " + now.RaidMoment.scene + " did not end: stopped");
            PcTest.Probe("raid_scene_stopped");
            now.EndRaid();
            return null;
        }

        /// <summary>Every frame (RaidUi.Update). up: the boss's shield is there.</summary>
        public static void Update(BattleViewSystem view, bool up)
        {
            var (scene, tick) = Playing(view) is { } now ? now.RaidMoment : (0, 0);
            if (scene == 0 && s_barsAway) { s_barsAway = false; view.GetHUD().SwitchShowStatusWindows(true); }      // (it broke off)
            if (scene == Scene.ShieldUp) up = tick >= FirstLoop;
            if (scene == Scene.ShieldDown) up = tick < LastLoop;
            if (!up || !view.GetMainModule().IsWazaEffectEnable()) { Drop(); return; }
            if (s_shield) return;
            var boss = Boss(view);
            if (boss == null || s_shieldOn == boss.gameObject) return;
            s_shieldOn = boss.gameObject;
            s_shield = PcMegaSequence.Shield(boss.gameObject, () => Point(boss, 15), () => boss.IsDisp);
        }

        public static void Drop()
        {
            if (s_shield) s_shield.End();
            s_shield = null;
            s_shieldOn = null;
            s_barsAway = false;
        }
    }
}
#endif
