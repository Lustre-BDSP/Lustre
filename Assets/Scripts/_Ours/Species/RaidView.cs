#if !SWITCH
// Raids: what BDSP's battle view lacks for five battlers and four trainers. Our own.
// The view has seven places (near 1-4, far 1-3) for models and trainers. Missing were: rows for the raid rule in the placement table (every place gave the
// middle of the field, and the camera row was null), the loading of the other places, a branch for the raid's start, and windows past the fourth.
using System;
using System.Collections.Generic;
using Dpr.Battle.Logic;
using Dpr.Battle.View.Systems;
using Dpr.Battle.View.UI;
using Pml.PokePara;
using UnityEngine;
using XLSXContent;

namespace NatDex
{
    public static class RaidView
    {
        // Near 1 is always the player at this machine; the engine's own table turns the others round it (MainModule.rule_raid_vpos4). A shallow half
        // circle; the player left of the middle, so the menu at the right hides nobody. (The camera looks along -z, so +x is left on screen.)
        static readonly (BtlvPos pos, Vector3 poke, Vector3 trainer, int turn)[] s_places =
        {
            (BtlvPos.BTL_VPOS_NEAR_1, new Vector3(1.5f, 0f, 2.6f), new Vector3(1.0f, 0f, 5.4f), 185),
            (BtlvPos.BTL_VPOS_NEAR_2, new Vector3(-1.5f, 0f, 2.6f), new Vector3(-2.2f, 0f, 5.4f), 175),
            (BtlvPos.BTL_VPOS_NEAR_3, new Vector3(-4.3f, 0f, 1.3f), new Vector3(-5.2f, 0f, 3.9f), 155),
            (BtlvPos.BTL_VPOS_NEAR_4, new Vector3(4.3f, 0f, 1.3f), new Vector3(4.6f, 0f, 4.2f), 205),
            (BtlvPos.BTL_VPOS_FAR_1, new Vector3(0f, 0f, -4.8f), new Vector3(0f, 0f, -8f), 0),
        };
        static readonly Vector3 s_cameraAt = new Vector3(-.6f, 4.4f, 17f), s_cameraTurn = new Vector3(11f, 177f, 0f);
        const float CameraView = 33f;

        static bool On(BattleViewSystem view) => view != null && view.GetBattleRule() == BtlRule.BTL_RULE_RAID;

        /// <summary>BattleViewSystem.StartLoadObject (entry_skip): in a raid every place that exists, not near 1 and far 1 only.</summary>
        public static bool Load(BattleViewSystem self)
        {
            if (!On(self)) return false;
            Rows(self.m_defaultPlacementData);
            var chars = self.m_iPtrCharacterSystem;
            var main = self.GetMainModule();
            var poke = new bool[(int)BtlvPos.BTL_VPOS_NUM];
            var trainer = new bool[(int)BtlvPos.BTL_VPOS_NUM];
            for (int p = 0; p < PokemonPosition.BTL_POS_RAID_NUM; p++)
            {
                if (!main.IsPokePosExist((BtlPokePos)p)) continue;
                int v = (int)main.BtlPosToViewPos((BtlPokePos)p);
                poke[v] = true;
                trainer[v] = p != (int)BtlPokePos.POS_RAID_BOSS;
            }
            int left = 3;
            Action done = () => { if (--left == 0) self.m_isFinishLoadObjects = true; };
            SmartPoint.AssetAssistant.Sequencer.Start(chars.StartLoadAllCharacter(poke, trainer, done));
            SmartPoint.AssetAssistant.Sequencer.Start(chars.StartLoadMigawari(done));
            SmartPoint.AssetAssistant.Sequencer.Start(chars.StartLoadDigudaStone(done));
            return true;
        }

        // Rows of the raid rule only: no other battle reads them.
        static void Rows(BattleDefaultPlacementData table)
        {
            if (table == null || Array.Exists(table.DefaultCharaPlacementData, r => r.BtlRule == BtlRule.BTL_RULE_RAID)) return;
            var chara = new List<BattleDefaultPlacementData.SheetDefaultCharaPlacementData>(table.DefaultCharaPlacementData);
            var camera = new List<BattleDefaultPlacementData.SheetDefaultCameraPlacementData>(table.DefaultCameraPlacementData);
            for (var size = Size.XS; size <= Size.XL; size++)
            {
                foreach (var place in s_places)
                    for (int use = 0; use < 2; use++)
                        chara.Add(new BattleDefaultPlacementData.SheetDefaultCharaPlacementData {
                            BtlRule = BtlRule.BTL_RULE_RAID, BtlvPos = place.pos, Size = size, PokePos = place.poke, TrainerPos = place.trainer,
                            RotY = place.turn, UseSituation = (Dpr.SequenceEditor.SEQ_DEF_DEFAULT_PLACEMENT)use });
                for (var foe = Size.XS; foe <= Size.XL; foe++)
                    camera.Add(new BattleDefaultPlacementData.SheetDefaultCameraPlacementData {
                        BtlRule = BtlRule.BTL_RULE_RAID, PokeSizeP = size, PokeSizeE = foe, MainCamPos = s_cameraAt, MainCamRot = s_cameraTurn,
                        MainCamNear = 0.3f, MainCamFar = 450f, MainCamFov = CameraView });
            }
            table.DefaultCharaPlacementData = chara.ToArray();
            table.DefaultCameraPlacementData = camera.ToArray();
        }

        /// <summary>BattleViewSystem.CMD_StartSetup (exit): the state RAID_WAIT has no branch in the start's routine (it would wait for ever).
        /// The short start shows the boss's entrance, then everybody.</summary>
        public static void Begin(BattleViewSystem self)
        {
            if (!On(self)) return;
            self.SetComTargetReset();
            self.m_comTargetDamage[0] = BtlvPos.BTL_VPOS_FAR_1;
            self.m_comTargetPoke[0] = BtlvPos.BTL_VPOS_FAR_1;
            self.SetupSequenceState = BattleViewSystem.SetupSequenceStateType.SIMPLE_IN;
        }

        /// <summary>BattleCameraSystem.StartWaitCamera (entry_skip): its cameras frame one battler a side; a raid keeps the wide view.</summary>
        public static bool NoIdleCamera(BattleCameraSystem self) => On(self._viewSystem as BattleViewSystem);

        /// <summary>The engine's raid effects (its numbers 126 to 151 but for the two PP / power ones before) have no sequence in BDSP: nothing plays.</summary>
        public static bool NoEffect(MainModule main, int effect) =>
            RaidBattle.Is(main) && effect >= (int)BtlEff.BTLEFF_GWALL_BREAK && effect <= (int)BtlEff.BTLEFF_RAID_GWALL;

        /// <summary>BOPokemon.Initialize (exit, m221): the boss stands larger than its species (RaidTable). A very large Pokemon of the four (Wailord) would
        /// hide the boss and everybody else: above a height it is drawn smaller, the less the smaller it is, so it still is the largest of them.
        /// drawn: the size it would have without this.</summary>
        public static float Growth(Dpr.Battle.View.Objects.BOPokemon poke, float drawn)
        {
            if (RaidBattle.Boss == null) return 1f;
            float height = PcPlatform.PcAlphas.Height((int)poke.Param.GetMonsNo(), poke.Param.GetFormNo(), drawn);
            if (poke.m_vPos == BtlvPos.BTL_VPOS_FAR_1) return Mathf.Min(RaidTable.Larger, Mathf.Max(RaidTable.TallestBoss / height, .3f));
            float fit = height <= RaidTable.Tallest ? 1f : Mathf.Pow(RaidTable.Tallest / height, .6f);
            if (fit != 1f) Debug.Log("[Raid] " + poke.Param.GetMonsNo() + " of " + height.ToString("0.0") + " m drawn at " + (height * fit).ToString("0.0") + " m");
            return fit;
        }

        // ---- the windows: near 3 is number 4 and near 4 is number 6 of an array that has four ----
        static BattleViewUISystem s_ui;
        static BUIStatusWindow[] s_own;
        const float Small = .58f;
        static readonly int[] s_column = { (int)BtlvPos.BTL_VPOS_NEAR_4, (int)BtlvPos.BTL_VPOS_NEAR_2, (int)BtlvPos.BTL_VPOS_NEAR_3 };
        static readonly List<Action> s_putBack = new();         // the game's own windows as they were
        static void Remember(BUIStatusWindow w)
        {
            var at = w._transitionParams;
            var scale = w.transform.localScale;
            bool numbers = w._hpText != null && w._hpText.gameObject.activeSelf, exp = w._expSlider != null && w._expSlider.gameObject.activeSelf;
            s_putBack.Add(() =>
            {
                w._transitionParams = at;
                w.transform.localScale = scale;
                if (w._hpText != null) w._hpText.gameObject.SetActive(numbers);
                if (w._expSlider != null) w._expSlider.gameObject.SetActive(exp);
            });
        }

        /// <summary>BattleViewUISystem.Startup (exit), InitStatusWindows (entry): the start of the battle.</summary>
        public static void Windows(BattleViewUISystem ui)
        {
            if (!On(Dpr.Battle.View.BattleViewCore.Instance?.ViewSystem as BattleViewSystem) || s_ui == ui && s_own != null) return;
            s_ui = ui;
            s_own = ui._statusWindows;
            var all = new BUIStatusWindow[(int)BtlvPos.BTL_VPOS_NUM];
            Array.Copy(s_own, all, s_own.Length);
            for (int i = s_own.Length; i < all.Length; i++)
            {
                all[i] = UnityEngine.Object.Instantiate(s_own[(i & 1) == 0 ? 2 : 3], s_own[2].transform.parent);
                all[i].name = "RaidStatus" + i;
                all[i].Startup();
            }
            ui._statusWindows = all;
            // the partners small in a column at the left edge above the player's own, from the top as they stand from the left; name and bar only
            var own = s_own[0]._transitionParams;
            var rect = (RectTransform)s_own[0].transform;
            Vector2 box = rect.rect.size, pivot = rect.pivot;
            for (int n = 0; n < s_column.Length; n++)
            {
                var w = all[s_column[n]];
                Remember(w);
                var at = new Vector2(-pivot.x * box.x * (1f - Small), box.y + 10f + (s_column.Length - 1 - n) * (box.y * Small * .8f) - pivot.y * box.y * (1f - Small));
                var p = own;
                p.ShowAnchorPosition += at;
                p.HideAnchorPosition += at;
                w._transitionParams = p;
                w.transform.localScale = Vector3.one * Small;
                if (w._hpText != null) w._hpText.gameObject.SetActive(false);
                if (w._expSlider != null) w._expSlider.gameObject.SetActive(false);
            }
            // the boss has a wide bar of its own (RaidUi), which follows this window's
            Remember(s_own[1]);
            s_own[1].transform.localScale = Vector3.zero;
            UnityEngine.Debug.Log("[Raid] windows " + box + " pivot " + pivot + " at " + own.ShowAnchorPosition);
        }

        /// <summary>BattleViewUISystem.InitStatusWindows (exit): it counts to the fifth place; near 4 is the seventh. And no ball rows.</summary>
        public static void FillWindows(BattleViewUISystem ui, bool ability)
        {
            if (s_own == null || ui != s_ui) return;
            ui.InitializeStatusWindow(BtlvPos.BTL_VPOS_NEAR_4, ability);
            foreach (var w in ui._statusWindows)
            {
                w._enableBallBar = false;
                w.ShowBallBar(true);
            }
        }

        /// <summary>BattleViewUISystem.Remove (entry): the game keeps this object for the next battle, so it gets its own four back.</summary>
        public static void PutBack(BattleViewUISystem ui)
        {
            if (s_own == null || ui != s_ui) return;
            for (int i = s_own.Length; i < ui._statusWindows.Length; i++)
                if (ui._statusWindows[i] != null) UnityEngine.Object.Destroy(ui._statusWindows[i].gameObject);
            ui._statusWindows = s_own;
            foreach (var put in s_putBack) put();
            s_putBack.Clear();
            s_own = null;
            s_ui = null;
        }

        /// <summary>BattleViewUISystem.SetVisibleForced (entry_skip): a sequence asks for the window of a target that is not there (a missed one).</summary>
        public static bool NoWindow(BattleViewUISystem ui, BtlvPos pos) => s_own != null && ui == s_ui && (uint)pos >= (uint)ui._statusWindows.Length;

        // ---- choosing a target: the game's screen knows four places ----

        /// <summary>BattleViewSystem.CMD_UI_SelectTarget_Start / _Wait (entry_skip): one foe, so an attack needs no question. A move for a partner
        /// goes to the one with the least HP left.</summary>
        public static bool Target(BattleViewSystem self, BTL_POKEPARAM user, BTL_ACTION_PARAM_OBJ dest)
        {
            if (!On(self)) return false;
            var target = BtlPokePos.POS_RAID_BOSS;
            var move = WAZADATA.GetWazaTarget((Pml.WazaNo)dest.value.fight_waza);
            if (move == Pml.WazaData.WazaTarget.TARGET_FRIEND_SELECT || move == Pml.WazaData.WazaTarget.TARGET_FRIEND_USER_SELECT)
            {
                float least = 2f;
                for (byte p = 0; p < 4; p++)
                {
                    var bpp = self.GetBattlePokeParam(self.BtlPosToViewPos((BtlPokePos)p));
                    if (bpp == null || bpp.IsDead() || move == Pml.WazaData.WazaTarget.TARGET_FRIEND_SELECT && bpp.GetID() == user.GetID()) continue;
                    float hp = bpp.GetValue(BTL_POKEPARAM.ValueID.BPP_HP) / (float)Math.Max(1, bpp.GetValue(BTL_POKEPARAM.ValueID.BPP_MAX_HP));
                    if (hp < least) { least = hp; target = (BtlPokePos)p; }
                }
            }
            dest.value.fight_targetPos = (byte)target;
            return true;
        }
        public static bool TargetDone(BattleViewSystem self) => On(self);
    }
}
#endif
