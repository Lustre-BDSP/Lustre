// Clean-room implementation of the coroutine Dpr.UI.HallOfFameWindow.OpOpen(Param, UIWindowID), written only from
// the clean-room batch 7 spec and its interface.
// C# iterator method replacing <OpOpen>d__17.

namespace Dpr.UI
{
    public partial class HallOfFameWindow
    {
        /// <summary>Builds the Hall of Fame entry list (newest first, at most 30), first page, open animation, input on.</summary>
        public System.Collections.IEnumerator OpOpen(global::Dpr.UI.HallOfFameWindow.Param param, global::UIWindowID prevWindowId)
        {
            // `param` is not used.
            _voiceInstance = null;
            base.OnOpen(prevWindowId);
            SetupKeyguide();

            // Save data read once each, before _params is cleared.
            global::DPData._DENDOU_SAVEDATA dendou = global::PlayerWork.dendoudata;
            global::ReBuffnameData rename = global::PlayerWork.reBuffNameData;
            int count = global::UnityEngine.Mathf.Min((int)dendou.latestNumber, 30);
            int newestSlot = global::Dpr.UI.UIManager.Repeat((int)dendou.savePoint - 1, 0, 29);

            _params.Clear();
            for (int k = 0; k < count; k++)
            {
                int slot = global::Dpr.UI.UIManager.Repeat(newestSlot - k, 0, 29);
                global::Dpr.UI.HallOfFameWindow.HallOfFameParam entry = new global::Dpr.UI.HallOfFameWindow.HallOfFameParam();
                entry.number = (int)dendou.latestNumber - k;
                entry.record = dendou.record[slot];
                entry.rename_record = rename.DENDOU_RECORD_record[slot];
                entry.add_record = global::PlayerWork.dendouSaveAdd.data[slot]; // re-read per entry
                _params.Add(entry);
            }

            if (_params.Count < 2)
            {
                for (int i = 0; i < _arrows.Length; i++)
                {
                    _arrows[i].enabled = false;
                }
            }

            SetParamIndex(0, 0, true);
            // Overwrite what SetParamIndex just set (keep this order).
            _delayFrameCount = -1;
            _infoType = 0;
            SetupItems();
            _cursor.enabled = false;

            yield return OpPlayOpenWindowAnimation(prevWindowId, null);

            global::SmartPoint.AssetAssistant.Sequencer.update += new global::SmartPoint.AssetAssistant.Sequencer.TickCallback(OnUpdate);
            _input.inputEnabled = true;
            _cursor.enabled = true;
            SetSelectIndex(0, true);
        }
    }
}
