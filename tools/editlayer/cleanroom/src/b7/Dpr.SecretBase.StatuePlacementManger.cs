// Clean-room implementation of Dpr.SecretBase.StatuePlacementManger.SetPlacementCursorRect(RectInt) and
// SetStatueDir(PlacementData, int), written only from
// the clean-room batch 7 spec,
// the clean-room batch 7 spec and
// its interface. (Shipped spelling "Manger".)

namespace Dpr.SecretBase
{
    public partial class StatuePlacementManger
    {
        /// <summary>Grid position = rect origin, cursor gets the whole rect, then the cursor position is re-applied.</summary>
        public void SetPlacementCursorRect(global::UnityEngine.RectInt rect)
        {
            // In place on the struct field.
            gridPosition.x = rect.x;
            gridPosition.y = rect.y;
            placementCursor.SetRect(rect);
            ApplyCursorPos();
        }

        /// <summary>Turns the carried statue to placement_dir (footprint swapped, non-square shifted and room-checked).</summary>
        public bool SetStatueDir(global::Dpr.SecretBase.PlacementData target, int placement_dir)
        {
            if (target.IsRotation())
            {
                return false;
            }

            // Same origin, width and height swapped.
            global::UnityEngine.RectInt current = placementCursor.GetRect();
            global::UnityEngine.RectInt rect = new global::UnityEngine.RectInt(current.x, current.y, current.height, current.width);

            if (rect.width != rect.height)
            {
                target.StopNGMotion();
                global::UnityEngine.Vector2Int room = masterData.GetRoomSize();

                // Subtracted offsets: x -1, 1, 0 and y 0, -1, 1 for directions 0, 1, 2; anything else no shift.
                int offsetX = 0;
                int offsetY = 0;
                switch (placement_dir)
                {
                    case 0:
                        offsetX = -1;
                        offsetY = 0;
                        break;
                    case 1:
                        offsetX = 1;
                        offsetY = -1;
                        break;
                    case 2:
                        offsetX = 0;
                        offsetY = 1;
                        break;
                }
                rect.x = rect.x - offsetX;
                rect.y = rect.y - offsetY;

                if (rect.x < 0 || rect.x + rect.width > room.x || rect.y < 0 || rect.y + rect.height > room.y)
                {
                    target.PlayNGMotion();
                    return false;
                }
            }

            audioManager.PlaySe(global::Dpr.SecretBase.SecretBaseAudioManager.SeId.Select, 0f);
            SetPlacementCursorRect(rect);
            target.data.dir = placement_dir; // raw value stored (also out-of-range directions)
            target.UpdateGraphic(true);
            return true;
        }
    }
}
