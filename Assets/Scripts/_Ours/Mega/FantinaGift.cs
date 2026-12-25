#if !SWITCH
// PC platform layer: Hearthome Gym's Mega Ring and Gengarite, given while the National Dex' Mega table is loaded
// (everything they do depends on it; the option "Mega Evolution" may be off). Without the table nothing is given.
using Dpr.EvScript;
using UnityEngine;

namespace Mega
{
    public static class FantinaGift
    {
        const int Ring = 696, Stone = 656;

        // A non-consumable key item is its own receipt. This also covers players
        // who defeated the leader before the National Dex was there.
        public static void Check(EvDataManager manager)
        {
            if (!PlayerWork.GetSytemFlag(EvWork.SYSFLAG_INDEX.BADGE_ID_C05) ||
                !MegaTable.Present || MegaTable.KeyStoneItem != Ring)
                return;
            int i = manager.Lumi_eventListIndex;
            var events = manager.Lumi_eventList;
            if (events == null || i < 0 || i >= events.Length ||
                events[i]?.GetScript.Label != "ev_c05gym0113_leader")
                return;

            var ring = ItemWork.GetItemInfo(Ring);
            var stone = ItemWork.GetItemInfo(Stone);
            if (ring == null || stone == null || ring.count != 0 ||
                !ItemWork.IsAddItem(Ring, 1) || !ItemWork.IsAddItem(Stone, 1))
                return;
            ItemWork.AddItem(Ring, 1);
            ItemWork.AddItem(Stone, 1);
            PcPlatform.PcTest.Probe("mega_gift");
            Show(ring.Name + "  +  " + stone.Name);
        }

        internal static void Show(string names)
        {
            var root = new GameObject("GymReward", typeof(RectTransform), typeof(Canvas));
            Object.Destroy(root, 5f);
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1200;
            var panel = new GameObject("Items", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            var rect = (RectTransform)panel.transform;
            rect.SetParent(root.transform, false);
            rect.anchorMin = new Vector2(.25f, .82f);
            rect.anchorMax = new Vector2(.75f, .92f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var image = panel.GetComponent<UnityEngine.UI.Image>();
            image.color = new Color(.04f, .08f, .16f, .9f);
            image.raycastTarget = false;
            var label = new GameObject("Names", typeof(RectTransform)).AddComponent<TMPro.TextMeshProUGUI>();
            var textRect = label.rectTransform;
            textRect.SetParent(rect, false);
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = textRect.offsetMax = Vector2.zero;
            var fonts = Dpr.Message.FontManager.Instance;
            if (fonts != null && fonts.GetFontAsset() != null)
            {
                label.font = fonts.GetFontAsset();
                fonts.GetFontAssetInfo()?.AddCharacters(names);
            }
            label.raycastTarget = false;
            label.alignment = TMPro.TextAlignmentOptions.Center;
            label.enableAutoSizing = true;
            label.fontSizeMin = 8;
            label.fontSizeMax = Screen.height * .043f;
            label.text = names;
        }
    }
}
#endif
