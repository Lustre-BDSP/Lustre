#if !SWITCH
// Raids: the player's menu and what a raid shows on screen. Our own; plain bars and words, no picture of another game.
// Menu: Fight and Cheer (the Bag's button; no Bag, no switching, no running in a raid). Cheer opens the same list again with the three cheers.
// Screen, top centre: the turns left from the start, cheers left, the charge of one's own Terastal; under it the boss's wide bar with the shield on it.
using System;
using System.Collections.Generic;
using Dpr.Battle.Logic;
using Dpr.Battle.View;
using Dpr.Battle.View.Systems;
using Dpr.Battle.View.UI;
using PcPlatform;
using Pml;
using UnityEngine;
using UnityEngine.UI;

namespace NatDex
{
    public static class RaidUi
    {
        const int Fight = 0, Pokemon = 1, Bag = 2;
        static bool s_cheers, s_out;                // the list shows the cheers; the player's Pokemon has fainted
        static int s_choice = RaidRules.NoCheer;
        static BattleViewSystem View => BattleViewCore.Instance?.ViewSystem as BattleViewSystem;
        static bool On(BattleViewSystem view) => view != null && RaidBattle.Is(view.m_pMainModule);
        static BattleEnv Env(BattleViewSystem view) => view.m_pMainModule.m_battleEnvForClient;

        /// <summary>BUIActionList.Initialize (entry): which buttons there are.</summary>
        public static void Buttons(BattleViewBase.SelectActionParam p)
        {
            var view = View;
            if (!On(view)) return;
            byte me = view.m_pMainModule.GetPlayerClientID();
            s_out = p.pActPoke == null || p.pActPoke.IsDead();
            p.isBallShortcutEnable = false;
            p.buttonMode_Fight = BattleViewBase.ButtonMode.ACTIVE;
            p.buttonMode_Pokemon = s_cheers ? BattleViewBase.ButtonMode.ACTIVE : BattleViewBase.ButtonMode.INVISIBLE;
            p.buttonMode_Bag = s_cheers || RaidRules.CheersLeft(Env(view), me) > 0 ? BattleViewBase.ButtonMode.ACTIVE : BattleViewBase.ButtonMode.PASSIVE;
            p.buttonMode_Escape = s_cheers ? BattleViewBase.ButtonMode.ACTIVE : BattleViewBase.ButtonMode.INVISIBLE;
            p.fReturnable = s_cheers;
        }

        /// <summary>BUIActionList.Initialize (exit): what they say.</summary>
        public static void Labels(BUIActionList list)
        {
            var view = View;
            if (!On(view)) return;
            var b = list._actionButtons;
            if (s_cheers)
            {
                b[Fight].Text = RaidText.Word(RaidWords.Attack);
                b[Pokemon].Text = RaidText.Word(RaidWords.Hold);
                b[Bag].Text = RaidText.Word(RaidWords.Heal);
            }
            else
            {
                if (s_out) b[Fight].Text = RaidText.Word(RaidWords.Wait);
                b[Bag].Text = RaidText.Word(RaidWords.Cheer) + " (" + RaidRules.CheersLeft(Env(view), view.m_pMainModule.GetPlayerClientID()) + ")";
            }
            if (b[Bag]._iconImage != null) b[Bag]._iconImage.gameObject.SetActive(false);
        }

        /// <summary>BattleViewUISystem.CMD_UI_SelectAction_Wait (entry_skip).</summary>
        public static bool Choose(BattleViewUISystem ui, out BtlAction result)
        {
            result = BtlAction.BTL_ACTION_NULL;
            var view = View;
            if (!On(view)) return false;
            var list = ui.ActionList;
            if (!list.IsValid) return true;
            var chosen = list.Result;
            if (!s_cheers)
            {
                if (chosen == BtlAction.BTL_ACTION_ITEM) { Page(ui, list, true); return true; }
                if (chosen != BtlAction.BTL_ACTION_FIGHT) { Page(ui, list, false); return true; }
                if (!s_out) return false;                                               // the move list: the game's own way
                s_choice = RaidRules.NoCheer;
            }
            else
            {
                if (chosen == BtlAction.BTL_ACTION_ESCAPE) { Page(ui, list, false); return true; }
                s_choice = chosen == BtlAction.BTL_ACTION_FIGHT ? 0 : chosen == BtlAction.BTL_ACTION_CHANGE ? 1 : 2;
                s_cheers = false;
                list.CurrentIndex = Fight;                                               // (the list remembers its place: the next turn starts on Battle)
            }
            ui.StartCoroutine(ui.SwitchActionListCoroutine(false, true, true));
            result = BtlAction.BTL_ACTION_CHEER;
            return true;
        }
        static void Page(BattleViewUISystem ui, BUIActionList list, bool cheers)
        {
            s_cheers = cheers;
            list.Initialize(ui._actionParam);
            list.isButtonAction = false;
            list.CurrentIndex = Fight;
            list.UpdateActionButton(false);
            ui.CursorFrame.gameObject.SetActive(false);         // (it still plays the press that opened this page)
            ui.CursorFrame.gameObject.SetActive(true);
        }

        /// <summary>BTL_CLIENT.setupSelActReturnData (entry): SetCheer writes no choice; it goes into the free bits of the action.</summary>
        public static void Send(BTL_CLIENT client)
        {
            if (!RaidBattle.Is(client.m_mainModule)) return;
            for (int i = 0; i < client.m_actionParam.Length; i++)
                if (BTL_ACTION.GetAction(in client.m_actionParam[i]) == BtlAction.BTL_ACTION_CHEER)
                    client.m_actionParam[i].gen_param = (ulong)s_choice;
            s_choice = RaidRules.NoCheer;
        }

        // ---- the screen ----
        static string[] s_words;                    // turns, cheers, Tera, ready, in use, focus, full
        static GameObject s_panel;
        static TMPro.TextMeshProUGUI s_text;
        static readonly List<Image> s_pieces = new();
        static GameObject s_shield;
        static bool s_catching;
        static RectTransform s_life;
        static Image s_lifeColour;
        static TMPro.TextMeshProUGUI s_name;
        const float Wide = 600f;

        /// <summary>BattleViewUISystem.OnUpdate (entry).</summary>
        public static void Update(BattleViewUISystem ui)
        {
            var view = View;
            // (the battle takes its models down a few frames before its view is gone)
            if (!On(view) || view.m_iPtrCharacterSystem == null)
            {
                if (s_panel != null) Drop();
                return;
            }
            var env = Env(view);
            var main = view.m_pMainModule;
            if (s_panel == null) Make(ui);
            if (s_panel == null || env == null) return;
            byte me = main.GetPlayerClientID();
            var mine = env.GetPokeCon().GetPartyData(me)?.GetMemberData(0);
            int turns = RaidRules.TurnsLeft(env), charge = RaidRules.Charge(env, mine);
            // (the charge: of one's own Terastal while there is one to come, else the focus)
            bool tera = RaidRules.ForTera(main, env, mine);
            string full = tera ? TeraCommands.IsTerastallized(mine) ? s_words[4] : s_words[3] : s_words[6];
            s_text.text = s_words[0] + "  <size=130%>" + turns + "</size>     " + s_words[1] + "  " + RaidRules.CheersLeft(env, me) + "     " + s_words[tera ? 2 : 5] + "  "
                + (charge >= RaidTable.FullCharge || tera && TeraCommands.IsTerastallized(mine) ? full : charge + "/" + RaidTable.FullCharge);
            s_text.color = turns <= 3 ? new Color(1f, .55f, .45f) : Color.white;
            // (the catch belongs to the ball, the last scenes to Violet's camera: nothing of the raid stands over them)
            bool away = s_catching || RaidLook.Final(view);
            if (s_panel.activeSelf == away) s_panel.SetActive(!away);
            var wall = env.GetPokeCon().GetFrontPokeDataConst(BtlPokePos.POS_RAID_BOSS).GetRaidBossParam().GetGWallConst();
            bool up = wall.IsActive() && !env.GetPokeCon().GetFrontPokeDataConst(BtlPokePos.POS_RAID_BOSS).IsDead();
            s_shield.SetActive(up);
            RaidLook.Update(view, up);
            for (int i = 0; i < s_pieces.Count; i++) s_pieces[i].enabled = i < wall.GetGaugeNow();
            // (the game's own bar of the boss, out of sight, runs its animation; this one shows the same value)
            float life = Mathf.Clamp01(ui._statusWindows[(int)BtlvPos.BTL_VPOS_FAR_1]._hpBar.barSlider.value);
            s_life.sizeDelta = new Vector2((Wide - 12f) * life, 14f);
            s_lifeColour.color = life > .5f ? new Color(.45f, .9f, .4f) : life > .2f ? new Color(.98f, .8f, .25f) : new Color(.95f, .35f, .3f);
        }

        static void Drop()
        {
            RaidLook.Drop();
            UnityEngine.Object.Destroy(s_panel);
            s_panel = s_shield = null;
            s_pieces.Clear();
            s_cheers = s_catching = false;
        }

        static RectTransform Box(string name, Transform parent, Vector2 anchor, Vector2 at, Vector2 size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = new Vector2(.5f, 1f);
            rt.anchoredPosition = at;
            rt.sizeDelta = size;
            if (color.a > 0f)
            {
                var image = go.AddComponent<Image>();
                image.color = color;
                image.raycastTarget = false;
            }
            return rt;
        }

        static void Make(BattleViewUISystem ui)
        {
            s_words = System.Array.ConvertAll(new[] { RaidWords.Turns, RaidWords.Cheers, RaidWords.Tera, RaidWords.Ready, RaidWords.InUse, RaidWords.Focus, RaidWords.Full }, RaidText.Word);
            var top = new Vector2(.5f, 1f);
            var back = new Color(.05f, .02f, .12f, .72f);
            var panel = Box("RaidPanel", ui.transform, top, new Vector2(0f, -8f), new Vector2(Wide, 98f), back);
            panel.SetAsFirstSibling();                  // (under the game's own windows)
            s_panel = panel.gameObject;
            s_text = Words(panel, "Words", 0f, 22f, 34f, TMPro.TextAlignmentOptions.Center);
            s_name = Words(panel, "Boss", -31f, 20f, 28f, TMPro.TextAlignmentOptions.Left);
            var boss = Env(View).GetPokeCon().GetFrontPokeDataConst(BtlPokePos.POS_RAID_BOSS);
            s_name.text = boss.GetSrcDataConst().GetNickName() + "   Lv. " + boss.GetValue(BTL_POKEPARAM.ValueID.BPP_LEVEL);
            Box("LifeBack", panel, top, new Vector2(0f, -75f), new Vector2(Wide - 8f, 18f), new Color(0f, 0f, 0f, .8f));
            s_life = Box("Life", panel, new Vector2(0f, 1f), new Vector2(6f, -77f), new Vector2(Wide - 12f, 14f), Color.white);
            s_life.pivot = new Vector2(0f, 1f);
            s_lifeColour = s_life.GetComponent<Image>();
            // the shield: a second row on the bar, only while it is up
            float step = (Wide - 12f) / RaidTable.ShieldPieces;
            var bar = Box("RaidShield", panel, top, new Vector2(0f, -61f), new Vector2(Wide - 8f, 14f), new Color(0f, 0f, 0f, .8f));
            s_shield = bar.gameObject;
            for (int i = 0; i < RaidTable.ShieldPieces; i++)
                s_pieces.Add(Box("Piece" + i, bar, new Vector2(0f, 1f), new Vector2(2f + (i + .5f) * step, -2f), new Vector2(step - 3f, 10f),
                    new Color(.5f, .9f, 1f, .95f)).GetComponent<Image>());
            s_shield.SetActive(false);
        }

        static TMPro.TextMeshProUGUI Words(RectTransform panel, string name, float y, float size, float height, TMPro.TextAlignmentOptions how)
        {
            var box = Box(name, panel, new Vector2(.5f, 1f), new Vector2(0f, y), new Vector2(Wide - 20f, height), default);
            var text = box.gameObject.AddComponent<TMPro.TextMeshProUGUI>();
            var fonts = global::Dpr.Message.FontManager.Instance;
            if (fonts != null && fonts.GetFontAsset() != null)
            {
                text.font = fonts.GetFontAsset();
                fonts.GetFontAssetInfo()?.AddCharacters(string.Concat(s_words) + " Lv. 0123456789/()!");
            }
            text.fontSize = size;
            text.alignment = how;
            text.raycastTarget = false;
            return text;
        }

        // ---- the catch (the engine's steps; the view's commands were empty) ----
        public static bool Message(BattleViewBase self, int line, params int[] args)
        {
            if (self is not BattleViewSystem view || !On(view)) return false;
            var p = new BTLV_STRPARAM();
            BTLV_STRPARAM.Setup(p, BtlStrType.BTL_STRTYPE_SET, (ushort)line);
            foreach (int arg in args) BTLV_STRPARAM.AddArg(p, arg);
            view.m_subSequence = 0;
            view.CMD_StartMsg(p);
            return true;
        }
        static bool MessageDone(BattleViewBase self, out bool done)
        {
            done = false;
            if (self is not BattleViewSystem view || !On(view)) return false;
            done = view.CMD_WaitMsg();
            return true;
        }
        public static bool CatchStart(BattleViewBase self)
        {
            if (self is not BattleViewSystem view || !On(view)) return false;
            RaidLook.Play(view, PcConvert.RaidScenes.Down);
            s_ball = ItemNo.DUMMY_DATA;
            Udpr.Multiplayer.MpTeamBattle.RaidWon();
            return Message(self, RaidText.Won, Env(view).GetPokeCon().GetFrontPokeDataConst(BtlPokePos.POS_RAID_BOSS).GetID());
        }
        public static bool CatchStartWait(BattleViewBase self, out bool done) => MessageDone(self, out done);

        // The choice of a ball. The wait's result argument never arrives (the original's body is empty, so its compiler passes null): the caller makes the
        // result object right before each wait, and its constructor's hook puts the chosen ball in.
        static bool s_asked;
        static ItemNo s_ball;                       // chosen, DUMMY_DATA: not yet
        const float BallTime = 30f;                 // with other players: then the ball under the cursor is thrown
        static float s_ballsAt;
        /// <summary>The ball of the catch: the chosen one, else the first of the bag.</summary>
        internal static ItemNo Ball => s_ball != ItemNo.DUMMY_DATA ? s_ball : ItemWork.GetItemInfosByCategory(1) is { Count: > 0 } balls ? (ItemNo)balls[0].Id : ItemNo.MONSUTAABOORU;
        public static bool Balls(BattleViewBase self)
        {
            if (self is not BattleViewSystem view || !On(view)) return false;
            s_catching = true;
            s_ballsAt = Time.realtimeSinceStartup;
            var balls = ItemWork.GetItemInfosByCategory(1);
            s_asked = balls != null && balls.Count > 1;
            s_ball = s_asked ? ItemNo.DUMMY_DATA : balls != null && balls.Count == 1 ? (ItemNo)balls[0].Id : ItemNo.MONSUTAABOORU;
            if (!s_asked) return true;
            var list = view.GetHUD().PokeBallList;
            list.Initialize(balls, null);
            list.SetOpenBallInfo(false);
            list.Show(null);
            return true;
        }
        /// <summary>BattleViewBase.Raid_SelectBall_Result (constructor, exit).</summary>
        public static void Chosen(BattleViewBase.Raid_SelectBall_Result result)
        {
            if (RaidBattle.Boss == null || s_ball == ItemNo.DUMMY_DATA) return;
            result.isThrow = true;
            result.itemno = s_ball;
        }
        public static bool BallsWait(BattleViewBase self, out bool done)
        {
            done = false;
            if (self is not BattleViewSystem view || !On(view)) return false;
            if (s_ball != ItemNo.DUMMY_DATA) { done = true; return true; }
            var list = view.GetHUD().PokeBallList;
            if (list.IsValid)
            {
                s_ball = list.Result;               // (told at the next result object)
                list.SetInvalid();
                view.GetHUD().CursorFrame.gameObject.SetActive(false);
            }
            else if (!list.IsShow && !list.IsTransition)
            {
                // (B closes the list and opens the action list: a won raid always ends with a throw)
                view.GetHUD().ActionList.Hide(true, null);
                list.SetOpenBallInfo(false);
                list.Show(null);
            }
            else if (list.IsShow && !list.IsTransition && Udpr.Multiplayer.MpTeamBattle.InBattle && Time.realtimeSinceStartup - s_ballsAt > BallTime) list.OnSubmit();
            return true;
        }

        public static bool Throw(BattleViewBase self, BattleViewBase.RaidCaptureParam param)
        {
            if (self is not BattleViewSystem view || !On(view)) return false;
            view.CMD_EFFECT_BallThrow(BtlvPos.BTL_VPOS_NEAR_1, BtlvPos.BTL_VPOS_FAR_1, param.itemno, (byte)param.yureCount, param.isCaptured, false);
            return true;
        }
        public static bool ThrowWait(BattleViewBase self, out bool done)
        {
            done = false;
            if (self is not BattleViewSystem view || !On(view)) return false;
            done = view.CMD_EFFECT_WaitBallThrow();
            return true;
        }
        public static bool Lose(BattleViewBase self)
        {
            if (self is BattleViewSystem view && On(view)) RaidLook.Play(view, PcConvert.RaidScenes.Lost);
            return Message(self, RaidText.Lost, 0);
        }
        public static bool LoseWait(BattleViewBase self, out bool done) => MessageDone(self, out done);
    }
}
#endif
