using UnityEngine;

namespace Dpr.Movie
{
    public partial class StaffrollPlayer
    {
        private void UpdateRow(float time, StaffrollRow row)
        {
            float rate = Mathf.Clamp((time - row.StartTime) / row.EndTime, 0f, 1f);

            int type = row.Type;
            if (type == 1)
            {
                row.SetSpriteAlpha(Mathf.Clamp(Mathf.Sin(rate * Mathf.PI) * 1.5f, 0f, 1f));
            }
            else if (type == 2)
            {
                row.SetSpriteAlpha(Mathf.Sin((rate * Mathf.PI) * 0.5f));
            }
            else
            {
                // Ours: display height + 40 UI units, both in world pixels.
                float displayHeight = PcDisplayHeightWorld;
                float sum = displayHeight + 40f * global::PcPlatform.PcUiRoot.UnitScale(this);
                float y = rate * sum;

                Vector2 pos = row.transform.position;
                pos.y = y;
                row.transform.position = pos;
            }

            if (rate >= 1f && row.Type != 2)
            {
                Vector2 pos = row.transform.position;
                pos.y = 0f;
                row.transform.position = pos;
                row.SetSpriteAlpha(0f);
                _deactiveRows.Add(row);
                _activeRows.Remove(row);
            }
        }
    }
}
