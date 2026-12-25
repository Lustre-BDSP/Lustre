#if !SWITCH
// The -pcinput step `setui texts` (PcTestSettings): the options window's texts measured with the game's own fonts.
using System.Collections.Generic;
using UnityEngine;

namespace PcPlatform
{
    public static partial class PcTest
    {
        // Every row's description on the box's two lines at the game's own size; names and values: how far they are shrunk to fit
        // their place (OneLine), a FAIL where they are cut or below 2/3 of the game's size.
        static void SetuiTexts()
        {
            var file = global::Dpr.Message.MessageManager.Instance.GetMsgFile(global::PcPlatform.PcGameText.Lit(16147));
            var width = PcDisplayOptions.LineWidth(file, out float max);
            var rows = PcOptionsPages.AllOr(null);
            if (width == null || rows == null) { Check(false, "setui texts: no window or no font"); return; }
            int bad = 0, seen = 0;
            // (every row has a number of its own: two with the same one change each other's option)
            var ids = new HashSet<ConfigID>();
            foreach (var row in rows)
                Check(ids.Add(row.configId) && ((int)row.configId < PcExtrasOptions.FirstRow || PcExtrasOptions.Owns(row)), "setui texts: row number " + (int)row.configId + " used once");
            void Box(string what, string l1, string l2)
            {
                seen++;
                float a1 = width(l1), a2 = width(l2);
                bool ok = a1 <= max && a2 <= max;
                if (!ok) bad++;
                Log("setui text " + (ok ? "ok   " : "WIDE ") + what + ": " + l1 + " | " + l2 + "  (" + a1 + ", " + a2 + " of " + max + ")");
            }
            foreach (var row in rows)
            {
                string name = (row.transform.Find("Body/Text_title_DYN")?.GetComponent<TMPro.TMP_Text>()?.text ?? row.name).Replace("\n", " ");
                var model = PcMultiplayerOptions.Active ? PcMultiplayerOptions.Description(row, file) : PcDisplayOptions.Description(row, file);
                if (model != null)
                {
                    var words = model.WordDataArray;
                    Box(name, words[0].str, words.Length > 1 ? words[1].str : "");
                }
                if (!row.isPcRow) continue;
                bad += Shrunk(name, "name", row.transform.Find("Body/Text_title_DYN")?.GetComponent<TMPro.TMP_Text>(), null);
                if (Private(row, "_texts") is List<global::Dpr.UI.UIText> texts && texts.Count > 0)
                    foreach (var v in Private(row, "_pcValues") as string[])
                        bad += Shrunk(name, "value", texts[0], v);
            }
            // (the options of the other game modes, and the lines of a multiplayer session)
            if (!PcMultiplayerOptions.Active && PcDisplayOptions.LangCode() == "en")
                foreach (var d in PcGameOptions.Defs)
                {
                    PcTextLines.Split(d.Help, max, width, out string l1, out string l2);
                    Box("[" + d.Key + "]", l1, l2);
                }
            Check(bad == 0, "setui texts (" + PcDisplayOptions.LangCode() + "): " + seen + " descriptions, " + bad + " texts too wide or too small");
        }

        static int Shrunk(string row, string what, TMPro.TMP_Text t, string text)
        {
            if (t == null) return 0;
            text ??= t.text;
            float full = t.enableAutoSizing ? t.fontSizeMax : t.fontSize, room = t.rectTransform.rect.width - t.margin.x - t.margin.z;
            bool auto = t.enableAutoSizing;
            float size = t.fontSize;
            t.enableAutoSizing = false;
            t.fontSize = full;
            float wants = t.GetPreferredValues(text, 100000f, 100000f).x;
            t.fontSize = size;
            t.enableAutoSizing = auto;
            float part = wants <= room || wants <= 0f ? 1f : room / wants;
            // (what is on screen now: nothing else may have made it smaller)
            if (part >= 1f && what == "name" && t.isActiveAndEnabled && auto && size < full * 0.97f) part = size / full * 0.66f;
            if (part >= 1f) return 0;
            Log("setui text " + (part < 0.66f ? "SMALL " : "less  ") + what + " of " + row + ": \"" + text + "\" " + Mathf.RoundToInt(part * 100f) + " % of its size"
                + (auto ? "" : ", not shrunk"));
            return part < 0.66f || !auto && wants > room ? 1 : 0;
        }
    }
}
#endif
