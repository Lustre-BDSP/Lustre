#if !SWITCH
// PC platform layer: the start menu's Randomizer page: the wild Pokemon randomizer of the game's save, or of its next new game (PcRandomizer; user 2026-11-28 - Pokemon Infinite Fusion's, adapted). NOT
// shipped code. Written to the save's folder at once; "Reshuffle" draws a new seed.
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static PcPlatform.PcMenuKit;
using static PcPlatform.PcStartMenuWords;
using R = PcRandomizer;

namespace PcPlatform
{
    public sealed partial class PcStartScreen
    {
        sealed class Choice
        {
            public string Label, Help;
            public (string label, Action<R.Settings> set)[] Values;
            public int At;                                  // (-1: none of them, Now says it)
            public string Now;
            public bool Original;
            public int Depth;                               // (set in under the choice it belongs to)
        }

        static Choice Make(string label, string help, int at, params (string, Action<R.Settings>)[] values) => new Choice { Label = label, Help = help, At = at, Values = values, Original = at == 0 };

        static List<Choice> RandomChoices(R.Settings s)
        {
            var l = new List<Choice>
            {
                Make("Wild Pokémon", "Global: each species becomes one other species everywhere. Per area: every place's Pokémon are drawn on their own.",
                    s.Mode == R.RMode.Off ? 0 : s.Mode == R.RMode.Global ? 1 : 2, ("Off", x => x.Mode = R.RMode.Off), ("Global", x => x.Mode = R.RMode.Global), ("Per area", x => x.Mode = R.RMode.Area)),
                Make("Randomize items", "Shuffle common pickups and scripted gifts by area. Key items stay unchanged.",
                    s.FieldItems ? 1 : 0, ("Off", x => x.FieldItems = false), ("On", x => x.FieldItems = true)),
                Make("Randomize trainer Pokémon", "Choose trainer species by area and original level. Levels are set separately.",
                    s.TrainerSpecies ? 1 : 0, ("Off", x => x.TrainerSpecies = false), ("On", x => x.TrainerSpecies = true)),
            };
            if (s.Mode != R.RMode.Off || s.TrainerSpecies)
            {
                var degrees = new List<(string, Action<R.Settings>)>();
                foreach (var (label, degree) in R.Presets.Select(p => (p.label, p.degree)))
                    degrees.Add((label + (degree < R.Anything ? " (±" + degree + ")" : ""), x => x.Degree = degree));
                int preset = Array.FindIndex(R.Presets.ToArray(), p => p.degree == s.Degree);
                var c = Make("Randomness", "How far a replacement's base stat total may be from the original's (custom: 25 to 500).", preset, degrees.ToArray());
                c.Now = "Custom (±" + s.Degree + ")";
                c.Original = false;
                l.Add(c);
                if (s.Degree < R.Anything)
                    l.Add(new Choice
                    {
                        Depth = 1,
                        Label = "Fine tuning", Help = "How far a replacement's base stat total may be from the original's (custom: 25 to 500).", At = 1, Now = "±" + s.Degree,
                        Values = new (string, Action<R.Settings>)[] { (null, x => x.Degree = Math.Max(R.CustomMin, x.Degree - 5)), ("±" + s.Degree, _ => { }), (null, x => x.Degree = Math.Min(R.CustomMax, x.Degree + 5)) },
                    });
                l.Add(Make("Keep evolution stage", "A first stage becomes a first stage, a fully evolved Pokémon a fully evolved one.", s.KeepStage ? 0 : 1, ("On", x => x.KeepStage = true), ("Off", x => x.KeepStage = false)));
                l.Add(Make("Allow legendaries", "On: ordinary Pokémon can become legendary ones. Legendaries always become legendaries.", s.Legendaries ? 1 : 0, ("Off", x => x.Legendaries = false), ("On", x => x.Legendaries = true)));
            }
            if (s.Mode != R.RMode.Off)
            {
                l.Add(Make("Starters", "The Pokémon you get from the starter's bag.", s.Starters == R.RStarters.Off ? 0 : s.Starters == R.RStarters.FirstStage ? 1 : 2,
                    ("Off", x => x.Starters = R.RStarters.Off), ("First stage", x => x.Starters = R.RStarters.FirstStage), ("Any", x => x.Starters = R.RStarters.Any)));
                l.Add(Make("Static encounters", "Pokémon you meet in the overworld and legendary battles.", s.Statics ? 1 : 0, ("Off", x => x.Statics = false), ("On", x => x.Statics = true)));
                l.Add(Make("Gift Pokémon", "Pokémon and Eggs people give you (not revived fossils).", s.Gifts ? 1 : 0, ("Off", x => x.Gifts = false), ("On", x => x.Gifts = true)));
                for (int i = 1; i < l.Count; i++) l[i].Depth++;                 // (all of them belong to the first)
            }
            // the level options - with the species randomized or not
            Choice Levels(string label, string help, int now, Action<R.Settings, int> set)
            {
                var c = Make(label, help, Array.IndexOf(R.LevelPcts.ToArray(), now), R.LevelPcts.Select(p => (Pct(p), (Action<R.Settings>)(x => set(x, p)))).ToArray());
                c.Now = Pct(now);
                c.Original = now == 0;
                return c;
            }
            l.Add(Levels("Wild Pokémon levels", "Every wild Pokémon's level raised or lowered by this much.", s.WildLevelPct, (x, v) => x.WildLevelPct = v));
            l.Add(Levels("Trainer Pokémon levels", "Every trainer's Pokémon's level raised or lowered by this much.", s.TrainerLevelPct, (x, v) => x.TrainerLevelPct = v));
            var evolved = Make("Fully evolved from", "Wild and trainer Pokémon at or above this level come fully evolved.", Array.IndexOf(R.FullyLevels.ToArray(), s.FullyEvolvedLevel),
                R.FullyLevels.Select(v => (v == 0 ? "Off" : "Level " + v, (Action<R.Settings>)(x => x.FullyEvolvedLevel = v))).ToArray());
            evolved.Now = "Level " + s.FullyEvolvedLevel;
            evolved.Original = s.FullyEvolvedLevel == 0;
            l.Add(evolved);
            return l;
        }

        static string Pct(int p) => p == 0 ? "As they are" : (p > 0 ? "+" : "−") + Math.Abs(p) + "%";

        readonly Lines randomLines = new Lines { Prefix = "r ", Rows = WindowRows, Area = Window, Bar = new Rect(1234f, 128f, 7f, 376f) };

        void RandomPage()
        {
            string id = Game.Id;
            var s = R.Read(id);
            var list = RandomChoices(s);
            Heading("grass", W("Randomizer"), TitleOf(Game), 0f);
            randomLines.Count = list.Count;
            randomLines.Clamp();
            foreach (int i in randomLines.Shown())
            {
                var c = list[i];
                Setting(new Rect(Bar.x, 124f + (i - randomLines.First) * WindowRow, Bar.width, WindowRow - 1f), W(c.Label), W(c.At >= 0 && c.Values[c.At].label != null && c.Now == null ? c.Values[c.At].label : c.At >= 0 && c.Label != "Fine tuning" ? c.Values[c.At].label : c.Now),
                    !c.Original, "r " + i, by =>
                    {
                        var now = R.Read(id);
                        int to = c.At < 0 ? 0 : c.Label == "Fine tuning" ? c.At + by : (c.At + by + c.Values.Length) % c.Values.Length;
                        c.Values[to].set(now);
                        R.Write(id, now);
                        note = null;
                    }, null, c.Depth);
            }
            Listed(randomLines);
            int at = Cursor != null && Cursor.StartsWith("r ", StringComparison.Ordinal) && int.TryParse(Cursor.Substring(2), out int n) && n < list.Count ? n : 0;
            Strip(W(list[at].Label), 24f);
            BoxWords(note ?? W(list[at].Help));
            BoxButtons((W("Reshuffle"), "again", MenuLayer.Tone.Light, s.Mode == R.RMode.Off && !s.FieldItems && !s.TrainerSpecies ? null : (Action)(() =>
            {
                R.Reshuffle(id);
                note = W("Reshuffled: the wild Pokémon are drawn again when the game starts.");
            })));
        }
    }
}
#endif
