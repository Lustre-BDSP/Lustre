// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation (pilot 2). Written from specs/Dpr.UI.SettingMenuItem.SetSelectIndex.spec.md and
// interface/Dpr.UI.SettingMenuItem.interface.md only.
// Round 2: the Selector / Window-selector redraws use the stored value (after the value-changed action ran); only the gauge
// uses the value passed in. The label table is now local to the method (no new host member).
using Dpr.Message;
using UnityEngine;

namespace Dpr.UI
{
    public partial class SettingMenuItem
    {
        public bool SetSelectIndex(int selectIndex, bool isEqualChecked = true, bool isCallbacked = true)
        {
            if (isEqualChecked && _selectIndex == selectIndex)
                return false;

            _selectIndex = selectIndex;
            if (isCallbacked)
                _onValueChanged.Invoke(this);

            switch (_itemType)
            {
                case SettingMenuItem.ItemType.Selector:
                {
                    bool cursor = isSelect;
                    int stored = _selectIndex;
                    for (int i = 0; i < _texts.Count; i++)
                    {
                        bool chosen = i == stored;
                        int colorIndex = cursor ? (chosen ? 0 : 1) : (chosen ? 2 : 3);
                        _texts[i].color = _selectorParam.textColors[colorIndex];
                    }
                    break;
                }
                case SettingMenuItem.ItemType.Gauge:
                {
                    _slider.value = selectIndex;
                    int number = selectIndex;
                    _sliderText.SetFormattedText(() => MessageWordSetHelper.SetDigitWord(0, number), null, null);
                    int colorIndex = isSelect ? 0 : 1;
                    _gaugeSelectorParam.gaugeBg.color = _gaugeSelectorParam.gaugeBgColors[colorIndex];
                    _gaugeSelectorParam.gauge.color = _gaugeSelectorParam.gaugeColors[colorIndex];
                    _gaugeSelectorParam.handle.sprite = _gaugeSelectorParam.spriteHandles[colorIndex];
                    _sliderText.color = _gaugeSelectorParam.textColors[colorIndex];
                    break;
                }
                case SettingMenuItem.ItemType.WindowSelector:
                {
                    int stored = _selectIndex;
                    UIText valueText = _texts[0];
                    if (_pcValues != null)
                    {
                        // Ours: a PC row shows its own value text.
                        valueText.useMessage = false;
                        valueText.text = _pcValues[stored];
                    }
                    else
                    {
                        // The window selector's message labels by index (interface facts; the option messages have no label 100).
                        string[] labels =
                        {
                            global::PcPlatform.PcGameText.Lit(16123), global::PcPlatform.PcGameText.Lit(16124), global::PcPlatform.PcGameText.Lit(16125), global::PcPlatform.PcGameText.Lit(16126), global::PcPlatform.PcGameText.Lit(16127),
                            global::PcPlatform.PcGameText.Lit(16128), global::PcPlatform.PcGameText.Lit(16129), global::PcPlatform.PcGameText.Lit(16130), global::PcPlatform.PcGameText.Lit(16131), global::PcPlatform.PcGameText.Lit(16132),
                            global::PcPlatform.PcGameText.Lit(16133), global::PcPlatform.PcGameText.Lit(16134), global::PcPlatform.PcGameText.Lit(16135), global::PcPlatform.PcGameText.Lit(16136), global::PcPlatform.PcGameText.Lit(16137),
                            global::PcPlatform.PcGameText.Lit(16138), global::PcPlatform.PcGameText.Lit(16139), global::PcPlatform.PcGameText.Lit(16140), global::PcPlatform.PcGameText.Lit(16141), global::PcPlatform.PcGameText.Lit(16142),
                            global::PcPlatform.PcGameText.Lit(16143), global::PcPlatform.PcGameText.Lit(16144), global::PcPlatform.PcGameText.Lit(16145), global::PcPlatform.PcGameText.Lit(16146),
                        };
                        valueText.SetupMessage(null, labels[stored]);
                    }

                    int colorIndex = isSelect ? 0 : 1;
                    valueText.color = _windowSelectorParam.textColors[colorIndex];
                    var arrows = _windowSelectorParam.arrows;
                    for (int i = 0; i < arrows.Length; i++)
                        arrows[i].color = _windowSelectorParam.arrowColors[colorIndex];

                    if (_pcLocked)
                    {
                        // Ours: a locked PC row is dimmed and has no visible arrows.
                        valueText.color = Dimmed(valueText.color);
                        for (int i = 0; i < arrows.Length; i++)
                            arrows[i].color = new Color(0f, 0f, 0f, 0f);
                    }
                    break;
                }
                default:
                    break;
            }

            return true;
        }
    }
}
