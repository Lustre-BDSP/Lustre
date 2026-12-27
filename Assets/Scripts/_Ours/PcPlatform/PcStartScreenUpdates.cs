#if !SWITCH
// PC platform layer: the start menu's Updates tab: what this version of Lustre could improve in imported things with the original files. NOT shipped code. Most updates need nothing from the player (the
// game's own data brings itself up to date at the start, PcPrepare); a National Dex or music an older version imported can need the original files. It opens by itself once for each such thing.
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
        sealed class OldImport { public string Key, Name, Games, Glyph; public List<string> Better; public Action Open; }

        const string UpdatesSeen = "updates_seen";
        readonly List<OldImport> menuOld = new List<OldImport>();

        void ReadUpdates()
        {
            menuOld.Clear();
            var plan = PcNatDexJob.StartPlan;
            if (ModsPossible && HasLumi && plan != null && (plan.What == PcNatDexSources.Action.Ask || plan.What == PcNatDexSources.Action.Notice))
                menuOld.Add(new OldImport
                {
                    Key = "natdex" + PcConvert.NatDexImport.OutputVersion, Name = "National Dex", Glyph = "dna", Better = plan.Changes,
                    Games = plan.Asked.Count > 0 ? string.Join(", ", plan.Asked.Select(i => PcNatDexSources.Titles[i])) : W("the games you imported it from"),
                    Open = () => ShowDex(null),
                });
            foreach (var g in PcMusicPlayer.Library.Games.Where(PcMusicScreen.IsOld))
            {
                string better = PcMusic.MusicSources.Better(g.Id);
                menuOld.Add(new OldImport
                {
                    Key = g.Id + PcMusic.MusicSources.ReaderOf(g.Id), Name = W("Music") + ": " + PcMusicScreen.GameName(g), Glyph = "note", Games = PcMusicScreen.GameName(g),
                    Better = better == null ? new List<string>() : new List<string> { better }, Open = () => menu.ShowMusic(-1, g.Id),
                });
            }
        }

        /// <summary>The menu opened: this tab comes by itself when there is something the player has not seen yet.</summary>
        internal void UpdatesAtStart(bool notice)
        {
            ReadUpdates();
            // (the notice before the game led here: its words with Luminescent's save)
            int lumi = notice ? games.FindIndex(g => g.Id == "luminescent") : -1;
            if (lumi >= 0) { gameAt = lumi; note = PlanNote(); return; }
            var seen = (PcSettingsIni.Get(UpdatesSeen) ?? "").Split(' ');
            if (menuOld.Any(o => !seen.Contains(o.Key))) Open(Part.Updates);
        }

        void UpdatesPage()
        {
            int at = Cursor != null && Cursor.StartsWith(left.Prefix, StringComparison.Ordinal) && int.TryParse(Cursor.Substring(left.Prefix.Length), out int n) && n < menuOld.Count ? n : updateAt;
            updateAt = Mathf.Clamp(at, 0, Math.Max(0, menuOld.Count - 1));
            LeftList(menuOld.Count, 11);
            foreach (int i in left.Shown())
            {
                int k = i;
                bool open = i == updateAt;
                var r = LeftRow(i, open, 50f);
                d.Tile(menuOld[i].Glyph, r.x + 7f, r.y + 9f, 32f, Look.Tile);
                d.Say(new Rect(r.x + 49f, r.y, r.width - 58f, r.height), menuOld[i].Name, 19.5f, open ? Ink : Look.Ink);
                Add(new Spot { Key = left.Prefix + i, At = r, Group = 0, Home = open, Enter = () => updateAt = k, A = () => Go("open") });
            }
            Listed(left);
            d.Sheet(Window);
            if (menuOld.Count == 0)
            {
                Heading("up", W("Updates"), "", 0f);
                Paragraph(W("Everything you imported is up to date.") + "\n\n" + W("After an update, Lustre brings its own data up to date by itself. When a National Dex or music can be improved with the original game files, it is said here."));
                Strip(W("Updates"), 24f);
                BoxWords(W("Please keep your original game files: a later version of Lustre can need them again."), true);
                return;
            }
            var o = menuOld[updateAt];
            Heading(o.Glyph, o.Name, "", 0f);
            string text = W("This version of Lustre can improve something you imported earlier. For that it needs the original game files once more.");
            if (o.Better.Count > 0) text += "\n\n- " + string.Join("\n- ", o.Better);
            Paragraph(text + "\n\n" + W("Needed: {0}", o.Games), 132f, 19f);
            Strip(W("Updates"), 24f);
            BoxWords(W("You can go on playing without them: everything works as before, only without these improvements."));
            BoxButtons((W("Import again"), "open", MenuLayer.Tone.Blue, o.Open), (W("Later"), "later", MenuLayer.Tone.Light, () =>
            {
                PcSettingsIni.Set("# the start menu's Updates page: what was already shown", UpdatesSeen + "=" + string.Join(" ", menuOld.Select(x => x.Key)));
                Open(Part.Games);
            }));
        }

        int updateAt;
    }
}
#endif
