// Clean-room implementation of Dpr.UI.PoketchAppMapMarking.OnOpen() and .OnClose(), written only from
// the clean-room batch 8 spec, the clean-room batch 8 spec and
// its interface.

namespace Dpr.UI
{
    public partial class PoketchAppMapMarking
    {
        /// <summary>Moves every placed marker button (both saved coordinates non-zero) to its saved position.</summary>
        protected override void OnOpen()
        {
            global::DPData.POKETCH_DATA data = global::PlayerWork.PoketchData;
            for (int i = 0; i < data.mark_map_pos.Length; i++)
            {
                if (data.mark_map_pos[i].x != 0 && data.mark_map_pos[i].y != 0)
                {
                    // Stored y is a downward distance: local y is its negation.
                    Buttons[i].transform.localPosition =
                        new global::UnityEngine.Vector3((float)data.mark_map_pos[i].x, (float)(-data.mark_map_pos[i].y), 0f);
                }
            }

            // Shipped: the unchanged copy is written back once through the setter.
            global::PlayerWork.PoketchData = data;
        }

        /// <summary>Saves every marker button's position (x, negated y; truncated, low 16 bits), then resets the button images.</summary>
        protected override void OnClose()
        {
            global::DPData.POKETCH_DATA data = global::PlayerWork.PoketchData;
            for (int i = 0; i < data.mark_map_pos.Length; i++)
            {
                global::UnityEngine.Vector3 local = Buttons[i].transform.localPosition;
                data.mark_map_pos[i].x = unchecked((ushort)(int)local.x);
                data.mark_map_pos[i].y = unchecked((ushort)(int)(-local.y));
            }

            global::PlayerWork.PoketchData = data;
            ResetButtonsState(null);
        }
    }
}
