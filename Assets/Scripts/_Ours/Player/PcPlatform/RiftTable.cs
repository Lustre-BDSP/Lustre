// PC platform layer: everything about the distortion rifts that somebody may want to change - names, texts, who gives the key item,
// levels, odds, the Pokemon and their hint lines (where tears may open: RiftSpots). Nothing in the game tells the player where a tear is:
// they are found by exploring. Pure data (the rules: RiftRules; the game side:
// Species/Rifts.cs). All lines are ours, not quotes from a game or a Pokedex.
using System.Collections.Generic;

namespace PcPlatform
{
    public static class RiftTable
    {
        // ---- the key item (made at run time, Species/RiftItem.cs). The number is where the save keeps its count: never change it.
        public const int KeyItem = 2990;
        public const string ItemName = "Griseous Flute", ItemPlural = "Griseous Flutes";
        public const string ItemInfo = "A flute carved from a stone that isn’t from our world. {giratina} answers it and tears open a distortion rift, or mends it.";

        // ---- who gives it: every script of this person after which it may be handed over, once the player is Champion and has none
        public const string GiverZone = "T02R0101";
        /// <summary>One of this person's own lines: ours are shown like it, with the name in the game's language.</summary>
        public const string GiverFile = "dp_scenario1", GiverLabel = "16-msg_t02r0101_doctor_13";
        public static readonly string[] GiverScripts = { "ev_t02r0101_doctor", "ev_doctor_zukan_hyouka" };      // Professor Rowan (and what these jump to)
        public static readonly string[] GiverLines =
        {
            "Hm! One more thing. Since you became Champion, tears have been opening in the air, like cracks in a mirror.",
            "Behind them, neither time nor space holds. I wonder if that place reflects every world there is, not only ours!",
            "This flute is carved from the same stone as the {orb}. A stone that isn’t from our world!",
            "It seems that {giratina} answers its sound. Take it and see for yourself!",
        };

        // ---- how many, and what is behind them
        public static readonly int[] PerDay = { 3, 6, 9, 12 };
        public const int PerDayDefault = 6;
        // (1 in 4, as Dynamax Adventures: three ordinary battles, then a legendary; and those not caught yet first.
        // Never tell the player the odds or what is left.)
        public static readonly int LegendPercent = 25;  // of the tears: a legendary, mythical or Ultra Beast (the list below)
        public static readonly int ParadoxPercent = 20; // of the others: a Paradox Pokemon (here and not in the wild)
        /// <summary>Those the Pokedex does not have as caught come first; the whole list comes again when none is left. For the
        /// Paradox Pokemon likewise. A tear that is there already is never changed.</summary>
        public static readonly bool UncaughtFirst = true;
        public const int LegendLevel = 80, LegendIVs = 3;
        public const int StrongLevel = 100, StrongMinTotal = 480;       // base stats added up (level and perfect IVs: the Paradox Pokemon too)
        public static readonly int[] StrongIVWeights = { 50, 35, 15 };  // 4, 5, 6 perfect IVs
        /// <summary>Caught or beaten, a rift Pokemon gives the items of its forms and fusions (NatDex.FormItemTable): once, all of its kinds
        /// together, and only those the player has none of.</summary>
        public static readonly bool GiveFormItems = true;

        /// <summary>The distorted room upside down, as Luminescent shows it in its story; false: the right way up.</summary>
        public static readonly bool UpsideDown = false;

        /// <summary>A visit is on the wide ground of the Distortion World's battle arena (false, or without it in the player's data: on the
        /// room's own walkway).</summary>
        public static readonly bool WideFloor = true;
        /// <summary>The sky around that ground, here and in the battle: 1 the whirl (Platinum), 2 the net of light (the film), 3 the whirl in the
        /// violet grey of the tears, 0 the game's own.</summary>
        public static readonly int Sky = 1;
        /// <summary>How strongly the place where the tear was opened shows in the whirl (0 not at all, 1 as strong as it gets).</summary>
        public static readonly float SkyOutside = .9f;

        // ---- what the player reads (English; the other languages: RiftWords. A text changed here needs its translations changed there.)
        /// <summary>A text of the field (at the rocks for Rock Smash): the tears' lines are shown like it.</summary>
        public const string TextFile = "dp_scenario3", TextLabel = "97-msg_rock_01";
        public static readonly string[] StrongLines =       // 4, 5, 6 perfect IVs
        {
            "You sense a strong presence beyond the tear.",
            "You sense a very strong presence beyond the tear.",
            "An overwhelming presence presses against the tear!",
        };
        public const string Open = "Open it", Close = "Close it", Enter = "Enter", Leave = "Leave", GoBack = "Go back through the tear?", Yes = "Yes", No = "No",
            Got = "You obtained the {0}!";

        // The lines of a kind, one of them for each tear (always the same for that tear). Paradox Pokemon and Ultra Beasts have
        // general hints; for the others the player can hardly see, and the text is about its presence, not about lore.
        // Nothing calls a Paradox Pokemon past or future (they could be from alternate timelines).
        public static readonly string[] ParadoxLines =
        {
            "You sense something familiar beyond the tear. And yet it is all wrong.",
            "A presence you almost recognize. Almost.",
            "For a moment you think you know what is in there. Then you are no longer sure.",
            "It feels like a Pokémon you have met before, in a world you have never been to.",
        };
        public static readonly string[] BeastLines =        // Ultra Beasts
        {
            "You sense something that belongs neither here nor anywhere you know.",
            "A strange presence. Nothing about it reminds you of a Pokémon.",
            "Whatever is in there seems just as lost as you feel.",
            "The air around the tear is foreign. Every breath feels strange.",
        };

        public sealed class Legend
        {
            public int Species, Form;
            public string[] Lines;
            public Legend(int species, params string[] lines) { Species = species; Lines = lines; }
        }

        // The first stage where a line has one (Cosmog, Type: Null, Poipole, Meltan, Kubfu evolve here).
        public static readonly Legend[] Legends =
        {
            // Unova
            new(494, "A spark of pure confidence crackles beyond the tear. Suddenly, losing feels impossible."),
            new(638, "A stern presence weighs on you. You stand up straighter."),
            new(639, "A heavy presence pushes against the tear. The ground trembles."),
            new(640, "A calm, graceful presence. The air turns fresh and still."),
            new(641, "A restless presence tugs at your clothes. The wind won’t settle."),
            new(642, "A wild presence crackles beyond the tear. Your hair stands on end."),
            new(643, "A blazing presence. It feels as if it looks right through you."),
            new(644, "A presence like a gathering storm. Your heart beats faster with every rumble."),
            new(645, "A steady, mighty presence. The air smells of rain on soil."),
            new(646, "A hollow presence. Freezing air leaks out, and you feel strangely empty."),
            new(647, "A young, eager presence. You want to break into a run."),
            new(648, "A gentle presence hums beyond the tear. Your feet won’t keep still."),
            new(649, "A cold presence fixes on you. You feel like a target."),
            // Kalos
            new(716, "A warm presence overflows from the tear. All your tiredness is gone."),
            new(717, "A dreadful presence draws the warmth out of you. Everything falls silent."),
            new(718, "A vast presence. You feel watched from every side at once."),
            new(719, "A pure, delicate presence. The air rings like crystal."),
            new(720, "A mischievous presence. You check your pockets, just in case."),
            new(721, "A boiling presence presses against the tear. Steam stings your face."),
            // Alola and the Ultra Beasts
            new(772, "A strained presence, as if something were holding it back."),
            new(785, "A hot-tempered presence sparks beyond the tear. It wants a fight."),
            new(786, "A sweet, careless presence. You feel light-headed."),
            new(787, "A drowsy presence, heavy and strong. Better not annoy it."),
            new(788, "A cool presence creeps out like mist. For a moment you forget where you are."),
            new(789, "A tiny presence, almost too faint to notice. It seems curious about you."),
            new(793, BeastLines),
            new(794, BeastLines),
            new(795, BeastLines),
            new(796, BeastLines),
            new(797, BeastLines),
            new(798, BeastLines),
            new(799, BeastLines),
            new(800, "The light around the tear is being drawn in. Something in pain is starving for it."),
            new(801, "A gentle presence. Something ticks, softly and evenly."),
            new(802, "A faint presence, right behind you. When you turn around, it is gone."),
            new(803, BeastLines),
            new(805, BeastLines),
            new(806, BeastLines),
            new(807, "A quick presence flits past the tear. The air tingles."),
            new(808, "A small, playful presence. Everything metal on you begins to hum."),
            // Galar and Hisui
            new(888, "A sharp presence, like a drawn blade. You hold your breath."),
            new(889, "An unshakeable presence, like a wall in the dark. You feel very small."),
            new(890, "A monstrous presence churns beyond the tear. Everything in you wants to run."),
            new(891, "A small presence, full of fighting spirit. You clench your fists."),
            new(893, "A wary presence is watching you. You are not welcome."),
            new(894, "A presence that never stops moving. Your skin prickles."),
            new(895, "A savage presence growls beyond the tear. You feel it in your bones."),
            new(896, "A proud presence breathes out icy air. It won’t bow to you."),
            new(897, "A lonely presence. You shiver, but not from the cold."),
            new(898, "A noble presence. Without knowing why, you lower your head."),
            new(905, "A mild presence, like the first warm day. Then you feel it glare at you."),
            // Paldea and Kitakami
            new(1001, "A bitter presence seeps out of the tear. Your strength fades."),
            new(1002, "A cutting presence slips out of the tear. You feel strangely defenseless."),
            new(1003, "A crushing presence bears down on you. Your thoughts grow slow."),
            new(1004, "A smoldering presence flickers beyond the tear. Its heat gets under your skin."),
            new(1007, ParadoxLines),
            new(1008, ParadoxLines),
            new(1009, ParadoxLines),
            new(1010, ParadoxLines),
            new(1014, "A brutish presence stamps about beyond the tear. It is looking for trouble."),
            new(1015, "A sly presence. You feel it poking around in your thoughts."),
            new(1016, "A charming presence. You take a step closer without meaning to."),
            new(1017, "A shy presence. It hides whenever you look up."),
            new(1020, ParadoxLines),
            new(1021, ParadoxLines),
            new(1022, ParadoxLines),
            new(1023, ParadoxLines),
            new(1024, "A small presence, and yet the whole tear hums with its power."),
            new(1025, "A sweet, sticky presence. Something tells you not to trust it."),
        };

        // The Paradox Pokemon that are not legendary: strong like the strong ones, their tears stay open like a legendary's (they live nowhere
        // else).
        public static readonly int[] Paradox = { 984, 985, 986, 987, 988, 989, 990, 991, 992, 993, 994, 995, 1005, 1006 };

        // ---- the strong Pokemon: every fully evolved one that is not legendary (RiftRules works it out), and these regional forms
        public static readonly (int species, int form)[] RegionalForms =
        {
            (26, 1), (28, 1), (38, 1), (53, 1), (59, 1), (76, 1), (78, 1), (80, 2), (89, 1), (101, 1), (103, 1), (110, 1), (128, 1), (128, 2), (128, 3),
            (157, 1), (199, 1), (503, 1), (549, 1), (571, 1), (628, 1), (706, 1), (713, 1), (724, 1),
        };
        /// <summary>Never a strong Pokemon although the rule would take it (none so far).</summary>
        public static readonly HashSet<int> NotStrong = new();
    }
}
