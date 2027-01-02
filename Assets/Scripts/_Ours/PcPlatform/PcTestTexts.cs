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
                var model = PcDisplayOptions.Description(row, file);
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
            foreach (var d in PcGameOptions.Defs)
            {
                PcTextLines.Split(PcStartMenuWords.W(d.Help), max, width, out string l1, out string l2);
                Box("[" + d.Key + "]", l1, l2);
                if (d.NeedsWords == null) continue;
                PcTextLines.Split(PcStartMenuWords.W(d.NeedsWords), max, width, out l1, out l2);
                Box("[" + d.Key + ", files missing]", l1, l2);
            }
            Check(bad == 0, "setui texts (" + PcDisplayOptions.LangCode() + "): " + seen + " descriptions, " + bad + " texts too wide or too small");
        }

        static void MenuTexts()
        {
            TMPro.TMP_Text any = null;
            foreach (var t in Object.FindObjectsByType<global::Dpr.UI.UIText>()) if (t.isActiveAndEnabled && t.overflowMode == TMPro.TextOverflowModes.Ellipsis) any = t;
            if (any == null) { Check(false, "menutexts: no start menu"); return; }
            var defs = new List<PcGameOptions.Def>(PcGameOptions.Defs);
            int cut = 0;
            float least = 1f;
            bool auto = any.enableAutoSizing;
            float size = any.fontSize;
            any.enableAutoSizing = false;
            any.fontSize = 19f;
            foreach (var d in defs)
            {
                float wants = any.GetPreferredValues(PcStartMenuWords.W(d.Label), 100000f, 100000f).x, room = PcStartScreen.NameRoom(PcGameOptions.Depth(d, defs));
                least = Mathf.Min(least, room / wants);
                if (wants * .72f <= room) continue;
                cut++;
                Log("menutexts CUT " + d.Key + ": " + PcStartMenuWords.W(d.Label) + " (" + Mathf.RoundToInt(wants) + " of " + Mathf.RoundToInt(room) + ")");
            }
            any.fontSize = size;
            any.enableAutoSizing = auto;
            Check(cut == 0, "menutexts: " + defs.Count + " names, " + cut + " cut off, the longest at " + Mathf.RoundToInt(Mathf.Min(1f, least) * 100f) + " % of its size");
        }

        // talkwords <name>: every text of the boxes between two players in the game's language with this name ('_' = a space), measured in the
        // field's message window; talkwords show <n> <name>: the n-th of them in that window; talkwords menu <name> | rule: the two questions
        // talkwords feed <name> [species]: the chat feed's own lines with this name, measured and shown; talkwords ended: why a session could not
        // begin or ended, each as the Multiplayer page says it;
        // talkwords keyboard: the chat line's keyboard, talkwords keyboard off: closed again; talkwords arrow: from now on an open list's arrow is measured each frame,
        // talkwords arrow <words>: what was measured since (it stands beside the words); talkwords places on | <name>: see Places
        static void TalkWords(string[] a)
        {
            if (a[1] == "feed") { FeedWords(a[2].Replace('_', ' '), a.Length > 3 ? I(a[3]) : 25); return; }
            if (a[1] == "ended") { EndedWords(); return; }
            if (a[1] == "keyboard" && a.Length > 2) { PcTextInput.CloseSilently(); return; }
            if (a[1] == "keyboard") { Check(global::Udpr.Multiplayer.MpChatBox.OpenKeyboard(), "talkwords keyboard"); return; }
            if (a[1] == "places") { Places(a[2]); return; }
            if (a[1] == "arrow") { ArrowSaid(a.Length > 2 ? a[2] : null); return; }
            if (a[1] == "menu") { global::Udpr.Multiplayer.MpTalk.TestBox(a[2].Replace('_', ' ')); return; }
            if (a[1] == "rule") { global::Udpr.Multiplayer.MpTalk.TestBox(null); return; }
            string name = a[a.Length - 1].Replace('_', ' ');
            var all = new List<string> { global::Udpr.Multiplayer.MpTalkWords.Waiting(name), global::Udpr.Multiplayer.MpTalkWords.WhichBattle };
            foreach (global::Udpr.Multiplayer.MpDeal.Reason r in System.Enum.GetValues(typeof(global::Udpr.Multiplayer.MpDeal.Reason)))
                all.Add(global::Udpr.Multiplayer.MpDeal.ReasonText(r, name));
            foreach (string s in new[] { "{0}. What would you like to do?", "Waiting for {0} to answer...", "{0} did not answer.", "Which kind of battle?", "Cancelled.",
                "The battle could not be set up.", "{0} did not arrive.", "The link with {0} was lost.",
                "The trade is done, but the game could not be saved. Please save the game yourself.",
                "The trade with {0} could not be finished here. It is tried again when the game starts.",
                "A trade did not finish in a newer version of Lustre. Please update Lustre to finish it. Nothing was changed.", "The trade with {0} was finished.",
                "The trade with {0} was finished, but the game could not be saved. Please save the game yourself." })
                all.Add(PcStartMenuWords.W(s, name));
            all.Add(PcStartMenuWords.W("The record of a trade that did not finish cannot be read, so it is not known whether the trade was done. It is kept in saves/Multiplayer as {0}.",
                "trade.journal.unread-20261228-120000-123"));
            if (a[1] == "show") { global::Udpr.Multiplayer.MpTalk.Tell(all[I(a[2])]); return; }
            var file = Nuzlocke.NzText.File(Nuzlocke.NzText.FieldFile);
            StyleOf(file, out var style);
            var measure = new Nuzlocke.NzText.Measure(style);
            int wide = 0;
            for (int i = 0; i < all.Count; i++)
            {
                var boxes = Nuzlocke.NzText.Boxes(all[i], measure);
                float most = 0f;
                foreach (var box in boxes) foreach (string line in box) most = Mathf.Max(most, measure.Width(line));
                if (most > measure.Limit) wide++;
                Log("talkwords " + i + " (" + boxes.Count + " box, widest " + Mathf.RoundToInt(most) + " of " + Mathf.RoundToInt(measure.Limit) + "): "
                    + string.Join(" || ", boxes.ConvertAll(b => string.Join(" | ", b))));
            }
            Log("talkwords choices: " + global::Udpr.Multiplayer.MpTalkWords.Kind(global::Udpr.Multiplayer.MpDeal.Kind.Trade) + ", "
                + global::Udpr.Multiplayer.MpTalkWords.Kind(global::Udpr.Multiplayer.MpDeal.Kind.Battle) + ", " + global::Udpr.Multiplayer.MpTalkWords.Rule(global::Udpr.Multiplayer.MpDeal.Mode.Single)
                + ", " + global::Udpr.Multiplayer.MpTalkWords.Rule(global::Udpr.Multiplayer.MpDeal.Mode.Double) + ", " + PcStartMenuWords.W("Cancel"));
            Check(wide == 0, "talkwords (" + PcDisplayOptions.LangCode() + "): " + all.Count + " texts, " + wide + " lines too wide");
        }

        static void FeedWords(string name, int species)
        {
            global::Udpr.Multiplayer.MpChat.Joined(name);
            global::Udpr.Multiplayer.MpChat.Left(name);
            foreach (global::Udpr.Multiplayer.MpChat.EventKind kind in System.Enum.GetValues(typeof(global::Udpr.Multiplayer.MpChat.EventKind)))
                global::Udpr.Multiplayer.MpChat.Notice(global::Udpr.Multiplayer.MpChat.EventText(kind, name, species));
            global::Udpr.Multiplayer.MpChat.Notice(PcStartMenuWords.W("Slow down: one line a second, five every ten seconds."));
            int wide = 0, count = 0;
            var lines = global::Udpr.Multiplayer.MpChat.Lines;
            for (int i = Mathf.Max(0, lines.Count - 6); i < lines.Count; i++)
            {
                string s = global::Udpr.Multiplayer.MpChatBox.Format(lines[i]);
                float w = global::Udpr.Multiplayer.MpChatBox.WidthOf(s, out float room);
                count++;
                if (w > room || w <= 0f) wide++;
                Log("talkwords feed (" + Mathf.RoundToInt(w) + " of " + Mathf.RoundToInt(room) + "): " + s);
            }
            Check(wide == 0 && count == 6, "talkwords feed (" + PcDisplayOptions.LangCode() + "): " + count + " lines, " + wide + " too wide");
        }

        static void EndedWords()
        {
            var said = new List<string>();
            foreach (string why in new[] { "refused", "version", "game", "rules", "password", "full", "busy", "denied", "timeout", "left", "host left", "dropped", "away", "certificate",
                "unreachable", "port", "password needed", "address", "other host", "identity" })
                said.Add(why + " = " + PcMultiplayerScreen.Reason(why));
            var mine = new List<global::Udpr.Multiplayer.MpContent.Part> { new global::Udpr.Multiplayer.MpContent.Part { Id = "One", Version = "1.0" }, new global::Udpr.Multiplayer.MpContent.Part { Id = "Two", Version = "" } };
            var host = new List<global::Udpr.Multiplayer.MpContent.Part> { new global::Udpr.Multiplayer.MpContent.Part { Id = "One", Version = "1.1" }, new global::Udpr.Multiplayer.MpContent.Part { Id = "Three", Version = "2" } };
            said.AddRange(global::Udpr.Multiplayer.MpContent.Differences(host, mine, false));
            said.AddRange(global::Udpr.Multiplayer.MpContent.Differences(host, host, true));
            said.AddRange(global::Udpr.Multiplayer.MpContent.Differences(mine, mine, false));
            said.AddRange(global::Udpr.Multiplayer.MpContent.Differences(new List<global::Udpr.Multiplayer.MpContent.Part> { new global::Udpr.Multiplayer.MpContent.Part { Id = "vanilla", Version = "" } },
                new List<global::Udpr.Multiplayer.MpContent.Part> { new global::Udpr.Multiplayer.MpContent.Part { Id = "luminescent", Version = "2.2" }, new global::Udpr.Multiplayer.MpContent.Part { Id = "lustre-national-dex", Version = "53" } }, false));
            said.Add(global::Udpr.Multiplayer.MpRules.Describe(global::Udpr.Multiplayer.MpRules.UsedCheats, new List<global::Udpr.Multiplayer.MpRules.Value>()));
            foreach (string key in new[] { "roaming", "cheat.catch", "shiny" })
                said.Add(global::Udpr.Multiplayer.MpRules.Describe(key, new List<global::Udpr.Multiplayer.MpRules.Value>()));
            said.Add(new global::PcRandomizer.Settings { Mode = global::PcRandomizer.RMode.Area, Degree = 100, WildLevelPct = 10, TrainerLevelPct = -10, FullyEvolvedLevel = 40 }.InWords());
            foreach (string s in said) Log("talkwords ended: " + s);
        }

        // an open list's arrow against the words of the row it stands at, in the row's own units
        static bool arrowOn;
        static int arrowFrames;
        static float arrowGapMin, arrowGapMax, arrowLeftMin, arrowLeftMax;
        static string arrowRow;

        static void ArrowFrame()
        {
            if (!arrowOn) return;
            var menu = OpenContextMenu();
            object shown = menu != null ? Private(menu, "_cursor") : null;
            if (menu == null)
                foreach (var w in Object.FindObjectsByType<global::Dpr.UI.ContextMenuScrolledWindow>())
                    if (w.isActiveAndEnabled) shown = Private(w, "_cursor");
            if (!(shown is global::Dpr.UI.Cursor cursor) || !cursor.isActiveAndEnabled) return;
            var row = cursor.transform.parent != null ? cursor.transform.parent.GetComponent<global::Dpr.UI.ContextMenuItem>() : null;
            var words = row != null ? row.GetComponentInChildren<TMPro.TMP_Text>() : null;
            if (words == null) return;
            float left = float.MaxValue, right = float.MinValue;
            string images = "";
            var corners = new Vector3[4];
            foreach (var image in cursor.GetComponentsInChildren<UnityEngine.UI.Image>())
            {
                if (!image.enabled || image.sprite == null) continue;
                image.rectTransform.GetWorldCorners(corners);
                left = Mathf.Min(left, row.transform.InverseTransformPoint(corners[0]).x);
                right = Mathf.Max(right, row.transform.InverseTransformPoint(corners[2]).x);
                images += " " + image.name + " " + image.sprite.name + " " + image.rectTransform.rect.size.ToString("F0");
            }
            if (images.Length == 0) return;
            float text = row.transform.InverseTransformPoint(words.transform.TransformPoint(words.textBounds.min)).x;
            float gap = text - right;
            if (arrowFrames == 0) { arrowGapMin = arrowGapMax = gap; arrowLeftMin = arrowLeftMax = left; }
            arrowFrames++;
            arrowGapMin = Mathf.Min(arrowGapMin, gap); arrowGapMax = Mathf.Max(arrowGapMax, gap);
            arrowLeftMin = Mathf.Min(arrowLeftMin, left); arrowLeftMax = Mathf.Max(arrowLeftMax, left);
            arrowRow = "\"" + words.text + "\", its words begin at " + text.ToString("F1") + " (place " + words.transform.localPosition.x.ToString("F1") + "), row "
                + ((RectTransform)row.transform).rect.width.ToString("F1") + " wide, images" + images;
        }

        static void ArrowSaid(string words)
        {
            arrowOn = true;
            if (words != null)
                Check(arrowFrames > 0 && arrowGapMin >= 0f && arrowGapMax < 12f && arrowGapMax - arrowGapMin < 0.1f, "talkwords arrow " + words + ": " + (arrowFrames > 0
                    ? "beside the words, " + arrowGapMin.ToString("F1") : "no list open"));
            if (words != null)
                Log("talkwords arrow " + words + ": " + arrowFrames + " frames, room between arrow and words " + arrowGapMin.ToString("F1") + " to " + arrowGapMax.ToString("F1")
                    + ", arrow's left edge " + arrowLeftMin.ToString("F1") + " to " + arrowLeftMax.ToString("F1") + "; row " + arrowRow);
            arrowFrames = 0;
        }

        // talkwords places <name>: where every picture and text of the open windows stands, in units of the Switch's screen, whatever the
        // screen's shape is: two runs at different sizes can be compared line by line
        static void Places(string name)
        {
            PcUiRoot.Left = rt => Log("talkwords returned: " + rt.name + " in " + (rt.parent != null ? rt.parent.name : "-") + " " + rt.anchorMin.ToString("F2") + " " + rt.anchorMax.ToString("F2"));
            if (name == "on") return;
            var main = global::Dpr.UI.UIManager.GetGameObject().transform.Find("Main");
            var at = PcSafeArea.SwitchRect;
            var corners = new Vector3[4];
            foreach (var g in main.GetComponentsInChildren<UnityEngine.UI.Graphic>())
            {
                if (!g.isActiveAndEnabled) continue;
                g.rectTransform.GetWorldCorners(corners);
                string path = g.name;
                for (var t = g.transform.parent; t != null && t != main; t = t.parent) path = t.name + "/" + path;
                Vector2 low = ((Vector2)corners[0] - at.min) / PcSafeArea.Scale, high = ((Vector2)corners[2] - at.min) / PcSafeArea.Scale;
                Log("place " + name + " " + path + " | " + low.x.ToString("F0") + " " + low.y.ToString("F0") + " " + high.x.ToString("F0") + " " + high.y.ToString("F0"));
            }
        }

        static void StyleOf(global::Dpr.Message.MessageMsgFile file, out global::Dpr.Message.StyleInfo style)
        {
            style = null;
            foreach (var label in file.GetAllLabelDataArray())
                if (label != null && label.labelName == Nuzlocke.NzText.FieldStyleLabel) { style = label.styleInfo; return; }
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
