using UnityEngine;

namespace SmartPoint.Components
{
    public partial class DebugMenuCell
    {
        private static void ChangedControllerParameter(DebugMenuCell observer, Vector2 moveVector, int scale)
        {
            Item item = observer.cell.value as Item;

            switch (item.controllerType)
            {
                case Controller.Slider:
                    if (observer._slider != null)
                    {
                        float v = observer._slider.value + ((float)scale * 0.01f) * moveVector.x;
                        float extra = scale == 1 ? 0f : moveVector.y * 0.01f;
                        v = v + extra;
                        float rounded = (float)System.Math.Round((double)v, 2);
                        observer._slider.value = Mathf.Clamp(rounded, item.minValue, item.maxValue);
                    }
                    break;

                case Controller.Selector:
                    unchecked
                    {
                        int range = item.high - item.low + 1;
                        int extra = scale == 1 ? 0 : (int)moveVector.y;
                        int sum = ((item.selected - item.low) + extra) + ((range + (int)moveVector.x) * scale);
                        int value = global::PcPlatform.PcIntDiv.Rem(sum, range) + item.low;

                        item.selected = value;
                        if (observer._valueText != null)
                        {
                            observer._valueText.text = item.updateText != null ? item.updateText(value) : value.ToString();
                        }
                        if (item.outputIntegerValue != null)
                        {
                            item.outputIntegerValue(value);
                        }
                        if (item.updateInformation != null)
                        {
                            DebugMenu.SetInformationText(item.updateInformation(value));
                        }
                    }
                    break;

                case Controller.List:
                    unchecked
                    {
                        int extra = scale == 1 ? 0 : (int)moveVector.y;
                        item.selected = (item.selected + extra) + ((item.values.Length + (int)moveVector.x) * scale);
                        item.selected = global::PcPlatform.PcIntDiv.Rem(item.selected, item.values.Length);
                        if (item.onSelectedIndexChanged != null)
                        {
                            item.onSelectedIndexChanged(item.selected);
                        }
                        item.reference = item.selected;
                        if (observer._valueText != null)
                        {
                            observer._valueText.text = item.values[item.selected];
                        }
                    }
                    break;
            }
        }
    }
}
