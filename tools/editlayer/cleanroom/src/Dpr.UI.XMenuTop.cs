// Clean-room implementation (pilot 2, batch 4). Written from specs/Dpr.UI.XMenuTop.UpdateSelectItem.spec.md and
// interface/Dpr.UI.XMenuTop.interface.md only.
namespace Dpr.UI
{
    public partial class XMenuTop
    {
        private void UpdateSelectItem(float deltaTime)
        {
            if (_input.IsPushButton(UIManager.StickLLeft | UIManager.StickLRight, false)
                && _input.IsPushButton(UIManager.StickLUp | UIManager.StickLDown, false))
                return;

            // Ours: the grid's column count (4 shipped, 5 with our Quit / Multiplayer items).
            int c = global::PcPlatform.PcXMenuQuit.Columns;
            int count = _activeItems.Count;

            // Horizontal (first matching).
            int sel = _selectIndex;
            int rowStart = sel / c * c;
            int column = sel % c;
            int limit = sel < c ? System.Math.Min(count, c) : count; // the first row holds at most C items
            int span = limit - rowStart; // shipped quirk: a middle row's span runs to the end of the list

            bool move = true;
            int target = sel;
            if (_input.IsPushButton(UIManager.StickLRight, false))
                target = rowStart + (column + 1) % span;
            else if (_input.IsRepeatButton(UIManager.StickLRight, false))
                target = System.Math.Min(sel + 1, limit - 1);
            else if (_input.IsPushButton(UIManager.StickLLeft, false))
                target = rowStart + (column - 1 + span) % span;
            else if (_input.IsRepeatButton(UIManager.StickLLeft, false))
                target = System.Math.Max(sel - 1, rowStart);
            else
                move = false;
            // A successful selection change plays the select sound.
            if (move && SetSelectIndex(target, false))
                global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.UI_COMMON_SELECT, null);

            // Vertical (first matching), from the selection as it is now.
            sel = _selectIndex;
            move = true;
            target = sel;
            if (_input.IsPushButton(UIManager.StickLDown, false))
            {
                if (sel + c < count)
                    target = sel + c;
                else if (sel - c >= 0)
                    target = sel - c;
                // else stay (SetSelectIndex still runs and reports no change)
            }
            else if (_input.IsRepeatButton(UIManager.StickLDown, false))
            {
                move = sel + c < count;
                target = sel + c;
            }
            else if (_input.IsPushButton(UIManager.StickLUp, false))
            {
                if (sel - c >= 0)
                    target = sel - c;
                else if (sel + c < count)
                    target = sel + c;
                // else stay
            }
            else if (_input.IsRepeatButton(UIManager.StickLUp, false))
            {
                move = sel - c >= 0;
                target = sel - c;
            }
            else
            {
                move = false;
            }
            if (move && SetSelectIndex(target, false))
                global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.UI_COMMON_SELECT, null);
        }
    }
}
