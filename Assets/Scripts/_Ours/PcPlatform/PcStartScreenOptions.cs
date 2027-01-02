#if !SWITCH
// PC platform layer: the start menu's Options tab: a game's options (PcGameOptions) by their groups, what each does below. NOT shipped code. They take effect as the game plays.
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static PcPlatform.PcMenuKit;
using static PcPlatform.PcStartMenuWords;

namespace PcPlatform
{
    public sealed partial class PcStartScreen
    {
        string optGame;                                     // whose options show
        int groupAt;
        readonly Lines optionLines = new Lines { Prefix = "o ", Rows = WindowRows, Area = Window, Bar = new Rect(1234f, 128f, 7f, 376f) };

        static readonly Dictionary<string, string> groupGlyphs = new Dictionary<string, string>
        {
            { PcGameOptions.Difficulty, "sword" }, { PcGameOptions.Nuzlocke, "skull" }, { PcGameOptions.Comfort, "heart" }, { PcGameOptions.DayNight, "sun" }, { PcGameOptions.Encounters, "grass" },
            { PcGameOptions.NatDex, "dna" }, { PcGameOptions.Mega, "gem" }, { PcGameOptions.ZMoves, "z" }, { PcGameOptions.Tera, "star" }, { PcGameOptions.Music, "note" }, { PcGameOptions.Cheats, "star" },
        };

        void NextGame()
        {
            if (games.Count < 2 || OnPhone) return;
            Se(AK.EVENTS.UI_COMMON_SELECT);
            OtherGame(1);
        }

        void OtherGame(int by)
        {
            int now = Math.Max(0, games.FindIndex(g => g.Id == optGame));
            string group = Groups().ElementAtOrDefault(groupAt);
            optGame = games[(now + by + games.Count) % games.Count].Id;
            groupAt = Math.Max(0, Groups().IndexOf(group));
            optionLines.First = 0;
        }

        List<string> Groups()
        {
            var l = new List<string>();
            foreach (var o in PcGameOptions.For(optGame)) if (!l.Contains(o.Group)) l.Add(o.Group);
            return l;
        }

        void OptionsPage()
        {
            if (!games.Exists(g => g.Id == optGame)) optGame = games.Count > 0 ? games[0].Id : PcMods.Game;
            var all = PcGameOptions.For(optGame);
            var groups = Groups();
            bool files = PhonePossible;                     // (the row after them: Prepare for a phone; on a phone, Add to Lustre)
            int rows = groups.Count + (files ? 1 : 0);
            float high = PcTarget.Phone ? Mathf.Clamp(560f / Mathf.Max(1, rows), 47f, 60f) : rows > 11 ? 47f : 50f;
            groupAt = Mathf.Clamp(groupAt, 0, Math.Max(0, rows - 1));
            LeftList(rows, rows > 11 ? 12 : 11);
            foreach (int i in left.Shown())
            {
                int k = i;
                bool open = i == groupAt;
                if (i == groups.Count) { PhoneRow(i, open, high); continue; }
                var r = LeftRow(i, open, high);
                d.Tile(groupGlyphs.TryGetValue(groups[i], out string glyph) ? glyph : "gear", r.x + 7f, r.center.y - 16f, 32f, Look.Tile);
                int changed = all.Count(o => o.Group == groups[i] && PcGameOptions.Shown(optGame, o.Key) != PcGameOptions.DefaultOf(optGame, o));
                d.Say(new Rect(r.x + 49f, r.y, r.width - 150f, r.height), W(groups[i]), 20f, open ? Ink : Look.Ink);
                if (changed > 0) d.Say(new Rect(r.xMax - 104f, r.y, 96f, r.height), W("{0} changed", changed), 15f, open ? Soft : Look.Ink, TMPro.TextAlignmentOptions.MidlineRight);
                if (!PhoneBusy && !TakeBusy) Add(new Spot { Key = left.Prefix + i, At = r, Group = 0, Home = open, Enter = () => { if (groupAt != k) { CloseTake(); groupAt = k; optionLines.First = 0; } }, A = () => Go("o 0") });
            }
            Listed(left);
            d.Sheet(Window);
            if (files && groupAt == groups.Count) { PhonePage(); return; }
            if (groups.Count == 0) return;
            var game = games.Find(g => g.Id == optGame);
            string group = groups[groupAt];
            Heading(groupGlyphs.TryGetValue(group, out string big) ? big : "gear", W(group), "", 296f);
            if (game != null && games.Count > 1) Selector(new Rect(Bar.xMax - 294f, Bar.y + 6f, 282f, 34f), TitleOf(game), "game", OtherGame);
            var list = all.FindAll(o => o.Group == group);
            optionLines.Count = list.Count;
            optionLines.Clamp();
            foreach (int i in optionLines.Shown())
            {
                var o = list[i];
                int at = PcGameOptions.Shown(optGame, o.Key), usual = PcGameOptions.DefaultOf(optGame, o);
                if (PcGameOptions.Lacks(optGame, o))
                {
                    LockedSetting(new Rect(Bar.x, 124f + (i - optionLines.First) * WindowRow, Bar.width, WindowRow - 1f), W(o.Label), W(o.Values[at].label), optionLines.Prefix + i, PcGameOptions.Depth(o, all));
                    continue;
                }
                Setting(new Rect(Bar.x, 124f + (i - optionLines.First) * WindowRow, Bar.width, WindowRow - 1f), W(o.Label), W(o.Values[at].label), at != usual, optionLines.Prefix + i,
                    by => PcGameOptions.Set(optGame, o.Key, (at + by + o.Values.Length) % o.Values.Length), at != usual ? () => PcGameOptions.Set(optGame, o.Key, usual) : (Action)null, PcGameOptions.Depth(o, all));
            }
            Listed(optionLines);
            // what the one under the cursor does
            PcGameOptions.Def on = null;
            if (Cursor != null && Cursor.StartsWith(optionLines.Prefix, StringComparison.Ordinal) && int.TryParse(Cursor.Substring(optionLines.Prefix.Length), out int n) && n < list.Count) on = list[n];
            helpOf = Cursor;
            Strip(on != null ? W(on.Label) : W(group), 24f);
            if (on == null) { BoxWords(W("Every option starts at the original game's way. Changed ones are red."), true); return; }
            d.Say(new Rect(Box.x + 24f, Box.y + 42f, Box.width - 48f, 58f), W(PcGameOptions.Lacks(optGame, on) ? on.NeedsWords : on.Help ?? ""), 18.5f, Ink, TMPro.TextAlignmentOptions.TopLeft, true, 0.7f);
            string rule = on.Mp switch
            {
                PcGameOptions.MpRule.Match => W("In multiplayer the host decides"), PcGameOptions.MpRule.Cheat => W("In multiplayer only if the host allows cheats"),
                PcGameOptions.MpRule.Boost => W("In multiplayer only if the host allows boosts"), _ => null,
            };
            d.Say(new Rect(Box.x + 24f, Box.y + 104f, Box.width - 48f, 24f), W("Original value") + ": " + W(on.Values[PcGameOptions.DefaultOf(optGame, on)].label) + (rule != null ? "   ·   " + rule : ""), 15.5f, Soft);
        }

        string helpOf;                                      // (the spot the box speaks of)
        protected override void CursorMoved() { if (Here_ == Part.Options && helpOf != Cursor || Here_ == Part.Games && (view == View.Random || startAsk)) Draw(); }
    }
}
#endif
