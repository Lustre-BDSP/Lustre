#if !SWITCH
// Nuzlocke mode: raw (non-msbt) text in the game's own message windows.
// Backported from uDPRE 0.5.15 (NzText of its player: Wrap, Sentences, Boxes, Model,
// Plural, File, Show, Ask (+ <>c__DisplayClass14_0/670/700),
// BattleId, BattleModel, .cctor; NzText.Measure .ctor, Width),
// reproduced as read from that build.
//
// The text is split into sentences, the sentences are packed into boxes of BoxLines lines wrapped to the style's width, and the
// boxes become one label of WordData (new line inside a box, page scroll between boxes, end on the last line). The battle message
// system gets raw text through reserved string ids BattleIdBase..BattleIdBase+BattleSlots-1 (BattleId hands one out, BattleModel
// reads it back).
// uDPR's one-line helper PcDisplayOptions.TextModel (PcPlatform/PcDisplay.cs) builds the same kind of label for the options window.
using System;
using System.Collections.Generic;
using Dpr.Message;
using Dpr.MsgWindow;
using UnityEngine;

namespace Nuzlocke
{
    public static class NzText
    {
        public const int BoxLines = 2;
        public const float Fill = 0.97f;
        public const float FallbackAdvance = 15f;
        public const string FieldFile = "ss_bag";
        public const string FieldStyleLabel = "SS_bag_337";
        public const int BattleIdBase = 32000;
        public const int BattleSlots = 16;

        const string NoStart = "，。、！？：；…）」』”’,.!?:;)";      // (Lustre)

        // words ending in '.' that do not end a sentence
        static HashSet<string> Abbrev;
        static string[] _battleText;
        static int _nextSlot;

        static NzText()
        {
            Abbrev = new HashSet<string>();
            Abbrev.Add("Mt");
            Abbrev.Add("Mr");
            Abbrev.Add("Mrs");
            Abbrev.Add("Ms");
            Abbrev.Add("Dr");
            Abbrev.Add("Jr");
            Abbrev.Add("St");
            Abbrev.Add("Lv");
            Abbrev.Add("No");
            Abbrev.Add("vs");
            _battleText = new string[BattleSlots];
        }

        // Word widths in the message font at a style's size (cached), and the line width they must fit in.
        public sealed class Measure
        {
            FontAssetInfo _font;
            float _scale;
            Dictionary<string, float> _cache = new Dictionary<string, float>();
            public float Limit;
            public float Space;

            public Measure(StyleInfo style)
            {
                int fontSize = style != null && style.fontSize > 0 ? style.fontSize : 54;
                int maxWidth = style != null && style.maxWidth > 0 ? style.maxWidth : 1080;
                Limit = maxWidth * Fill;
                var fm = FontManager.Instance;
                _font = null;
                if (fm != null)
                {
                    _font = fm.GetFontAssetInfo();
                    if (_font != null && _font.fontAsset != null && _font.fontAsset.creationSettings.pointSize > 0)
                        _scale = (float)fontSize / (float)_font.fontAsset.creationSettings.pointSize;
                    else
                        _font = null;
                }
                if (_font == null)
                    _scale = fontSize * 0.03125f;
                Space = Width(" ");
            }

            public float Width(string s)
            {
                float w;
                if (_cache.TryGetValue(s, out w))
                    return w;
                w = -1f;
                if (_font != null)
                    w = MessageHelper.CheckMessageWidth(_font, s, _scale);
                if (_font == null || w < 0f)
                    w = s.Length * FallbackAdvance * _scale;
                _cache[s] = w;
                return w;
            }
        }

        // text split into lines that fit m.Limit (words split at spaces; a word wider than a line is split between its characters,
        // Lustre - the uDPRE build lets it run out of the window)
        public static List<string> Wrap(string text, Measure m)
        {
            var lines = new List<string>();
            string cur = "";
            string[] words = text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            float width = 0f;
            for (int i = 0; i < words.Length; i++)
            {
                string w = words[i];
                float ww = m.Width(w);
                if (ww > m.Limit && w.Length > 1)
                {
                    if (cur.Length != 0)
                        lines.Add(cur);
                    cur = "";
                    width = 0f;
                    for (int c = 0; c < w.Length; c++)
                    {
                        int len = char.IsHighSurrogate(w[c]) && c + 1 < w.Length ? 2 : 1;
                        string ch = w.Substring(c, len);
                        float cw = m.Width(ch);
                        if (cur.Length != 0 && width + cw > m.Limit)
                        {
                            // (no line begins with a comma, a full stop or the like: what stands before it comes along)
                            int cut = cur.Length;
                            char first = w[c];
                            while (cut > 1 && NoStart.IndexOf(first) >= 0 && !char.IsLowSurrogate(cur[cut - 1]))
                                first = cur[--cut];
                            float along = 0f;
                            for (int k = cut; k < cur.Length; k++)
                                along += m.Width(cur[k].ToString());
                            if (NoStart.IndexOf(first) >= 0 || along + cw > m.Limit)       // (nothing to bring along, or no room for it)
                            {
                                cut = cur.Length;
                                along = 0f;
                            }
                            lines.Add(cur.Substring(0, cut));
                            cur = cur.Substring(cut);
                            width = along;
                        }
                        cur += ch;
                        width += cw;
                        c += len - 1;
                    }
                    continue;
                }
                if (cur.Length != 0)
                {
                    if (width + m.Space + ww <= m.Limit)
                    {
                        cur = cur + " " + w;
                        width = width + ww + m.Space;
                        continue;
                    }
                    lines.Add(cur);
                }
                cur = w;
                width = ww;
            }
            if (cur.Length > 0)
                lines.Add(cur);
            return lines;
        }

        // text split into sentences: at each line break, and after '.', '!' or '?' (plus closing quotes/brackets) followed by a
        // space or the end of the line, except after an abbreviation in Abbrev
        public static List<string> Sentences(string text)
        {
            var list = new List<string>();
            string[] lines = (text ?? "").Split(new[] { '\n' });
            for (int l = 0; l < lines.Length; l++)
            {
                string t = lines[l].Trim();
                int start = 0;
                for (int i = 0; i < t.Length; i++)
                {
                    char c = t[i];
                    if (c != '.' && c != '!' && c != '?' && c != '。' && c != '！' && c != '？')
                        continue;
                    int j = i + 1;
                    while (j < t.Length && (t[j] == '"' || t[j] == ')' || t[j] == '”'))
                        j++;
                    if (j < t.Length && t[j] != ' ')
                        continue;
                    if (c == '.')
                    {
                        int k = i;
                        while (k > start && t[k - 1] != ' ')
                            k--;
                        if (Abbrev.Contains(t.Substring(k, i - k)))
                            continue;
                    }
                    string piece = t.Substring(start, j - start).Trim();
                    if (piece.Length > 0)
                        list.Add(piece);
                    start = j;
                }
                string rest = t.Substring(start).Trim();
                if (rest.Length > 0)
                    list.Add(rest);
            }
            return list;
        }

        // text as message boxes of at most BoxLines wrapped lines; a sentence starts a new box when it does not fit the current one
        public static List<List<string>> Boxes(string text, Measure m)
        {
            var boxes = new List<List<string>>();
            string pending = "";
            foreach (string s in Sentences(text))
            {
                string cand = pending.Length < 1 ? s : pending + " " + s;
                if (Wrap(cand, m).Count <= BoxLines)
                {
                    pending = cand;
                    continue;
                }
                if (pending.Length > 0)
                    boxes.Add(Wrap(pending, m));
                List<string> lines = Wrap(s, m);
                while (lines.Count > BoxLines)
                {
                    boxes.Add(lines.GetRange(0, BoxLines));
                    lines.RemoveRange(0, BoxLines);
                }
                pending = string.Join(" ", lines.ToArray());
            }
            if (pending.Length > 0)
                boxes.Add(Wrap(pending, m));
            if (boxes.Count == 0)
                boxes.Add(new List<string> { "" });
            return boxes;
        }

        static List<List<string>> OwnBoxes(string text, Measure m)
        {
            var lines = new List<string>();
            foreach (string line in text.Split('\n')) lines.AddRange(Wrap(line, m));
            var boxes = new List<List<string>>();
            for (int i = 0; i < lines.Count; i += BoxLines) boxes.Add(lines.GetRange(i, Math.Min(BoxLines, lines.Count - i)));
            return boxes;
        }

        // A text model of raw text in the style of `styleLabel` of `file` (the first label with a style when it is missing; the
        // default 54/1080 style without a file). Word widths -1 = measured at runtime with the current font.
        public static MessageTextParseDataModel Model(MessageMsgFile file, string styleLabel, string text, string name = "NZ_TEXT", bool ownLines = false)
        {
            LabelData src = null;
            StyleInfo style = null;
            LabelData[] labels = file != null ? file.GetAllLabelDataArray() : null;
            if (labels != null)
            {
                for (int i = 0; i < labels.Length; i++)
                {
                    if (labels[i] != null && string.Equals(labels[i].labelName, styleLabel))
                    {
                        src = labels[i];
                        break;
                    }
                }
                if (src == null)
                {
                    for (int i = 0; i < labels.Length; i++)
                    {
                        if (labels[i] != null && labels[i].styleInfo != null)
                        {
                            src = labels[i];
                            break;
                        }
                    }
                }
            }
            if (src != null)
                style = src.styleInfo;
            else
                style = new StyleInfo { fontSize = 54, maxWidth = 1080, colorIndex = -1 };

            // (ownLines: a text with line breaks of its own keeps them)
            List<List<string>> boxes = ownLines && text.IndexOf('\n') >= 0 ? OwnBoxes(text, new Measure(style)) : Boxes(text, new Measure(style));
            var words = new List<WordData>();
            for (int i = 0; i < boxes.Count; i++)
            {
                for (int j = 0; j < boxes[i].Count; j++)
                {
                    bool lastLine = j == boxes[i].Count - 1;
                    bool last = lastLine && i == boxes.Count - 1;
                    var wd = new WordData();
                    wd.patternID = last ? MessageEnumData.WordDataPatternID.Str : MessageEnumData.WordDataPatternID.Event;
                    wd.eventID = last ? MessageEnumData.MsgEventID.End
                        : (lastLine ? MessageEnumData.MsgEventID.ScrollPage : MessageEnumData.MsgEventID.NewLine);
                    wd.str = boxes[i][j];
                    wd.strWidth = -1f;
                    words.Add(wd);
                }
            }

            var label = new LabelData();
            label.labelIndex = src != null ? src.labelIndex : 0;
            label.arrayIndex = src != null ? src.arrayIndex : 0;
            label.labelName = name;
            label.styleInfo = style;
            label.attributeValueArray = src != null ? src.attributeValueArray : new int[0];
            label.tagDataArray = new TagData[0];
            label.wordDataArray = words.ToArray();
            var model = new MessageTextParseDataModel();
            model.SetLabelData(label, file != null ? file.LanguageID : MessageManager.Instance.UserLanguageID);
            return model;
        }

        public static string Plural(int n, string word)
        {
            return n + " " + word + (n == 1 ? "" : "s");
        }

        public static MessageMsgFile File(string name)
        {
            return MessageManager.Instance.GetMsgFile(name);
        }

        // raw text in a field message window (the bag's style, or that of another text of the game: then under its name, so a person's line
        // shows who speaks); onShown runs when all of it is shown, onClosed when it closes
        public static MsgWindow Show(string text, Action onClosed, Action onShown, bool closeEnabled, string fileName = FieldFile, string label = FieldStyleLabel)
        {
            MessageMsgFile file = File(fileName);
            var p = new MsgWindowParam();
            p.useMsgFile = file;
            p.textDataModel = Model(file, label, text, label == FieldStyleLabel ? "NZ_TEXT" : label, label != FieldStyleLabel);
            p.inputEnabled = true;
            p.inputCloseEnabled = closeEnabled;
            p.onFinishedCloseWindow = onClosed;
            p.onFinishedShowAllMessage = onShown;
            return MsgWindowManager.OpenMsg(p);
        }

        // raw text + the yes/no menu; onAnswer(true) on yes, (false) on no, cancel or the window closing first
        public static MsgWindow Ask(string text, Action<bool> onAnswer)
        {
            bool answered = false;
            MsgWindow w = null;
            Action<int> onSelect = null;
            w = Show(text,
                () =>
                {
                    if (answered)
                        return;
                    answered = true;
                    onAnswer(false);
                },
                () =>
                {
                    if (onSelect == null)
                    {
                        onSelect = index =>
                        {
                            answered = true;
                            if (w != null)
                                w.CloseWindow();
                            onAnswer(index == 0);
                        };
                    }
                    MsgWindowManager.OpenYesNoMenu(onSelect);
                },
                false);
            return w;
        }

        // a battle string id carrying raw text (one of BattleSlots slots, reused in turn)
        public static ushort BattleId(string text)
        {
            int slot = _nextSlot;
            _nextSlot = (slot + 1) % BattleSlots;
            _battleText[slot] = text;
            return (ushort)(slot + BattleIdBase);
        }

        // the text model of a BattleId string id (null for any other id), in the style of BTL_STRID_STD_Ball_NG1
        public static MessageTextParseDataModel BattleModel(int strID, MessageMsgFile stdFile)
        {
            if ((uint)(strID - BattleIdBase) > BattleSlots - 1)
                return null;
            string text = _battleText[strID - BattleIdBase] ?? "";
            MessageTextParseDataModel model = Model(stdFile, "BTL_STRID_STD_Ball_NG1", text);
            model.ApplyFormat();
            return model;
        }
    }
}
#endif
