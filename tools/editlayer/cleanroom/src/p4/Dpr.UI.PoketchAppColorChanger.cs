using UnityEngine;

namespace Dpr.UI
{
    public partial class PoketchAppColorChanger
    {
        private void SetKnob(int index)
        {
            // Slot spacing in world pixels: (Scale * 52) * PcUnit, single precision; Scale read first, then PcUnit.
            float span = _poketchInstance.Scale * _knobSpan;
            span = span * _poketchInstance.PcUnit;

            Transform knob = _knob.transform;
            float rootX = _rootKnob.position.x;
            Vector3 current = knob.position;

            float x = span * (float)index;
            x = x + rootX;
            knob.position = new Vector3(x, current.y, 0f);
        }

        protected override void OnUpdateControl(bool isAppControlEnable = false, PoketchButton targetButton = null,
            PoketchWindow.TouchState state = (PoketchWindow.TouchState)0)
        {
            if (targetButton != Buttons[0])
            {
                return;
            }

            // Ours: UI-unit lengths to world pixels, PcUnit read once.
            float unit = _poketchInstance.PcUnit;

            if (Mathf.Abs(_poketchInstance.CursorY - _rootKnob.position.y) > _rootKnob.sizeDelta.y * unit)
            {
                return;
            }

            float span = _poketchInstance.Scale * _knobSpan;
            span = span * unit;

            float best = span;
            int slot = 0;
            int count = (int)global::DPData.POKETCH_COLOR.POKETCH_COLOR_TYPE_MAX;
            for (int i = 0; i < count; i++)
            {
                float distance = Mathf.Abs(_poketchInstance.CursorX - (span * (float)i + _rootKnob.position.x));
                if (distance < best)
                {
                    best = distance;
                    slot = i;
                }
            }

            if (state == PoketchWindow.TouchState.Hold)
            {
                float halfWidth = (_rootKnob.sizeDelta.x * 0.5f) * unit;
                float rootX = _rootKnob.position.x;
                float cursorX = _poketchInstance.CursorX;
                if (cursorX > rootX - halfWidth && cursorX < (rootX + halfWidth) + span * 7f)
                {
                    SetColorType((global::DPData.POKETCH_COLOR)slot);
                }
            }
        }
    }
}
