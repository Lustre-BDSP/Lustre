// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation (pilot 3, batch 4) - written from pilot3/interface + pilot3/specs only.
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Dpr.UI
{
    public partial class SettingWindow
    {
        // Spec: Dpr.UI.SettingWindow.OpOpen (coroutine)
        public IEnumerator OpOpen(UIWindowID prevWindowId)
        {
            // The base window's open step.
            base.OnOpen(prevWindowId);

            // Key guide.
            var keyguide = UIManager.Instance.GetKeyguide(null, true);
            keyguide.transform.SetParent(transform, false);

            var keyguideParam = new Keyguide.Param();
            keyguideParam.itemParams = new List<KeyguideItem.Param>();
            keyguideParam.itemParams.Add(new KeyguideItem.Param { keyguideId = KeyguideID.OPTION_DECIDE });
            keyguideParam.itemParams.Add(new KeyguideItem.Param { keyguideId = KeyguideID.OPTION_INITIALIZE });
            keyguideParam.itemParams.Add(new KeyguideItem.Param { keyguideId = KeyguideID.OPTION_FINISH });
            if (global::PcPlatform.PcMultiplayerOptions.Opening)
            {
                keyguideParam.itemParams.Add(new KeyguideItem.Param
                {
                    pcButton = SharedSpriteID.KEY_X,
                    pcText = global::PcPlatform.PcStartMenuWords.W("Paste / clear"),
                });
            }
            keyguide.Open(keyguideParam);

            // Working copy of the settings; reset the active rows.
            _tempConfig = PlayerWork.config;
            _activeItems.Clear();

            // Ours: PC rows to the end; multiplayer mode read once.
            Transform content = _scrollRect.content;
            global::PcPlatform.PcDisplayOptions.MoveRowsToEnd(content);
            bool multiplayer = global::PcPlatform.PcMultiplayerOptions.Opening;
            if (!multiplayer)
                global::PcPlatform.PcMultiplayerOptions.HideRows(content);

            // The shipped rows (ConfigID 0..13); none in multiplayer mode.
            if (!multiplayer)
            {
                string[] labels = new string[]
                {
                    global::PcPlatform.PcGameText.Lit(17447), global::PcPlatform.PcGameText.Lit(17448), global::PcPlatform.PcGameText.Lit(17449), global::PcPlatform.PcGameText.Lit(17450), global::PcPlatform.PcGameText.Lit(17451),
                    global::PcPlatform.PcGameText.Lit(17452), global::PcPlatform.PcGameText.Lit(17453), global::PcPlatform.PcGameText.Lit(17454), global::PcPlatform.PcGameText.Lit(17455), global::PcPlatform.PcGameText.Lit(17456),
                    global::PcPlatform.PcGameText.Lit(17457), global::PcPlatform.PcGameText.Lit(17458), global::PcPlatform.PcGameText.Lit(17459), global::PcPlatform.PcGameText.Lit(17460),
                };

                int childCount = content.childCount;
                for (int i = 0; i < childCount && i < 14; i++)
                {
                    SettingMenuItem item = content.GetChild(i).GetComponent<SettingMenuItem>();

                    bool hide =
                        (i == (int)ConfigID.CameraShakeOfFossil && !FlagWork.GetFlag(Dpr.EvScript.EvWork.FLAG_INDEX.FE_TANKENSETTO_GET)) ||
                        (i == (int)ConfigID.LangJpnMode && UIManager.GetCurrentLangId() != Dpr.Message.MessageEnumData.MsgLangId.JPN) ||
                        (i == (int)ConfigID.BattleRule && global::Nuzlocke.NzUi.HideBattleStyle());

                    if (hide)
                    {
                        item.gameObject.SetActive(false);
                        continue;
                    }

                    item.gameObject.SetActive(true);
                    ConfigID configId = (ConfigID)i;
                    item.Setup(configId, PlayerWork.config.GetValue(configId), labels[i], OnMenuItemValueChaged);
                    _activeItems.Add(item);
                }
            }

            // Ours: PC option rows and pages.
            Transform cursorTransform = _cursor != null ? _cursor.transform : null;
            if (multiplayer)
                global::PcPlatform.PcMultiplayerOptions.Open(this, content, _activeItems, OnMenuItemValueChaged, cursorTransform);
            else
                global::PcPlatform.PcDisplayOptions.Open(content, _activeItems, OnMenuItemValueChaged, cursorTransform);
            global::PcPlatform.PcOptionsPages.Open(this, _activeItems);

            // Selection and cursor.
            SetSelectIndex(0, true);
            _cursor.SetActive(true);

            // Wait for the open animation.
            yield return OpPlayOpenWindowAnimation(prevWindowId, null);

            // Start updating and accept input.
            SmartPoint.AssetAssistant.Sequencer.update += OnUpdate;
            _input.inputEnabled = true;
            OpenDescriptionMessageWindow();
        }
    }
}
