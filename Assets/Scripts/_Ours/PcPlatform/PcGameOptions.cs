#if !SWITCH
// PC platform layer: game options per game - Luminescent Platinum's extras for the unmodded game and the Nuzlocke rules. NOT
// shipped code.
//
// Luminescent's added features for the unmodded game - all four groups (difficulty, Nuzlocke,
// quality of life, encounters and shinies), switched in the start menu's Options page and in the game's own settings. Luminescent
// keeps its own switches (its save flags, set at its PCs and by its scripts - Lumi.Toggles reads those there) and has some of the extras
// always on; what a player can't choose there (VanillaOnly false) is offered there too, and the Nuzlocke rules apply to every
// game. Kept per game in settings.ini: options_<game>=key:value,... (only what differs from the default).
using System;
using System.Collections.Generic;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcPlatform
{
    public static class PcGameOptions
    {
        public sealed class Def
        {
            public string Key, Group, Label;
            /// <summary>What it does, for the options window's box (English; the other languages show the group's name): two lines
            /// of the game's own text size at most, about 88 letters - the test step `setui texts` measures them. What the
            /// player gets from On and from Off, no technical words. The names and values are measured too: about 24 and 15
            /// letters fit; "(Lustre)" marks what no game of the series has.</summary>
            public string Help;
            /// <summary>Each value's label and the setting it stands for (a Nuzlocke rule's value for NzConfig.Set).</summary>
            public (string label, string value)[] Values;
            public int Default;
            /// <summary>Luminescent's own value where it differs from the unmodded game's; -1: the same (DefaultOf).</summary>
            public int LumiDefault = -1;
            /// <summary>Only for the unmodded game: Luminescent has its own switch for it, or always has it on.</summary>
            public bool VanillaOnly = true;
            /// <summary>Shown while this option is on (a Nuzlocke rule: while Nuzlocke is); of several, "a|b", while one of them is; "a=v": while a's
            /// value is v. With one option it is that one's child (ParentOf): its place here is behind it, and the pages set it in under it.</summary>
            public string ShownWith;
            /// <summary>For this run of the player only (a cheat): never written to settings.ini, not on the start menu's page.</summary>
            public bool Session;
            /// <summary>What it means in multiplayer (docs/MULTIPLAYER_SECURITY.md, "Session rules"): a new option says it here.</summary>
            public MpRule Mp;
            /// <summary>Only with the National Dex data mod (its marker NatDex/natdex.json) on for the game.</summary>
            public bool NatDexOnly;
            /// <summary>Only in Luminescent mode (a Luminescent-based game mod with its data): off and hidden for the unmodded game.</summary>
            public bool LumiOnly;
            /// <summary>Only when there is music from other games or of the player's own to choose from (PcMusicPlayer).</summary>
            public bool MusicOnly;
            /// <summary>Its files are there for a game. Without them it is off, whatever is saved (which stays saved), its row is greyed out and says NeedsWords.</summary>
            public Func<string, bool> Needs;
            public string NeedsWords;
        }

        /// <summary>An option in multiplayer. Personal: this player's own game only, never checked. Cheat / Boost: a joiner with it
        /// on (not its default) is let in only when the host allows cheats / boosts. Match: the shared world - a joiner's value
        /// must be the host's.</summary>
        public enum MpRule { Personal, Cheat, Boost, Match }

        /// <summary>A cheat was turned on in this run (its effects stay - money, Pokémon caught - when it is turned off again).</summary>
        public static bool CheatsUsedThisRun { get; private set; }

        static readonly (string, string)[] OffOn = { ("Off", "0"), ("On", "1") };
        static readonly (string, string)[] OnOff = { ("On", "1"), ("Off", "0") };
        /// <summary>How often something rare in the wild comes (AlphaRules.OneIn). "1" is what "On" was in 1.1.</summary>
        static readonly (string, string)[] Rarity = { ("Off", "0"), ("Very rare", "1/4"), ("Rare", "1/2"), ("Normal", "1"), ("Often", "2"), ("Very often", "4") };

        public const string Difficulty = "Difficulty", Nuzlocke = "Nuzlocke", Comfort = "Quality of life", Encounters = "Encounters and shinies",
            Cheats = "Cheats", NatDex = "National Dex", Mega = "Mega Evolution", ZMoves = "Z-Moves", Tera = "Terastallization", DayNight = "Day and night", Music = "Music (Lustre)";

        public const string ZMovesKey = "zmoves", TeraKey = "mega.tera", AnyGimmick = "mega|" + ZMovesKey + "|" + TeraKey;

        /// <summary>A moment's name on the pages.</summary>
        public static string MusicLabel(PcMusic.MusicMoment m) => PcStartMenuWords.W(PcMusic.MusicLibrary.MomentFolders[Array.FindIndex(PcMusic.MusicLibrary.MomentFolders, f => f.moment == m)].folder.Replace("Pokemon", "Pokémon"));

        // the music of every moment, a Lustre extension: a sound of each player's own (also in a session)
        static Def[] WithMusic(Def[] defs)
        {
            var l = new List<Def>(defs);
            foreach (var (moment, name) in PcMusic.MusicLibrary.MomentFolders)
                l.Add(new Def { Key = PcMusicPlayer.OptionPrefix + moment, Group = Music, Label = name.Replace("Pokemon", "Pokémon"), VanillaOnly = false, MusicOnly = true, Mp = MpRule.Personal,
                                Values = new[] { ("Original", "0"), ("My songs", "1"), ("Shuffle", "2") },
                                Help = "My songs: the ones you chose in the start menu under Music. Shuffle: any song of this kind." });
            l.Add(new Def { Key = PcMusicPlayer.NamesOption, Group = Music, Label = "Song names", Values = OffOn, VanillaOnly = false, MusicOnly = true, Mp = MpRule.Personal,
                            ShownWith = string.Join("|", Array.ConvertAll(PcMusic.MusicLibrary.MomentFolders, f => PcMusicPlayer.OptionPrefix + f.moment)),
                            Help = "On: a song's name is shown for a moment when it starts. Not for the original music." });
            return l.ToArray();
        }

        public static readonly Def[] Defs = WithMusic(new Def[]
        {
            // ---- difficulty (Luminescent: src/patches/level_cap.cpp, trainer_double_battle.cpp, battle_escape.cpp)
            new Def { Key = "levelcap", Group = Difficulty, Label = "Level cap", Values = OffOn,
                      Help = "On: no Exp. Points or Rare Candies past the next Gym Leader's highest level." },
            new Def { Key = "doubles", Group = Difficulty, Label = "Only Double Battles", Values = OffOn, VanillaOnly = false,
                      Help = "On: every Trainer battle is a Double Battle if both sides have two Pokémon." },
            new Def { Key = "noescape", Group = Difficulty, Label = "No running away", Values = OffOn, VanillaOnly = false,
                      Help = "On: you can't run from wild Pokémon. Escape items and moves like Roar don't help either." },
            // (Pokemon Infinite Fusion's "No levels mode"): PcNoLevels. Match: a link battle's
            // two sides must work stats out the same way.
            new Def { Key = "nolevels", Group = Difficulty, Label = "No levels mode", Values = OffOn, VanillaOnly = false, Mp = MpRule.Match,
                      Help = "On: your badges set every Pokémon's stats. Levels still bring moves and evolution." },
            new Def { Key = "catchlevel", Group = Difficulty, Label = "No level catch penalty", Values = OffOn,
                      Help = "On: a wild Pokémon above your Pokémon's level is no harder to catch." },
            // ---- the Nuzlocke rules (Nuzlocke.NzConfig; the rest stay in StreamingAssets/uDPRE/nuzlocke.txt)
            new Def { Key = "nz.enabled", Group = Nuzlocke, Label = "Nuzlocke", Values = OffOn, VanillaOnly = false,
                      Help = "On: Pokémon that faint are gone, and only the first one met in each area can be caught." },
            new Def { Key = "nz.permadeath", Group = Nuzlocke, Label = "A fainted Pokémon", VanillaOnly = false, ShownWith = "nz.enabled",
                      Values = new[] { ("Boxed", "box"), ("Released", "release") },
                      Help = "Nuzlocke: whether a Pokémon that faints goes to a Box for good or is released." },
            new Def { Key = "nz.first_encounter", Group = Nuzlocke, Label = "First one in each area", Values = OnOff, VanillaOnly = false, ShownWith = "nz.enabled",
                      Help = "On: only the first Pokémon met in an area can be caught. Off: all of them can." },
            new Def { Key = "nz.area_mode", Group = Nuzlocke, Label = "An area is", VanillaOnly = false, ShownWith = "nz.first_encounter",
                      Values = new[] { ("A named place", "place"), ("A map", "zone") },
                      Help = "What counts as one area: everything under one place name, or each single map." },
            new Def { Key = "nz.dupes", Group = Nuzlocke, Label = "Dupes clause", VanillaOnly = false, ShownWith = "nz.first_encounter",
                      Values = new[] { ("Evolution line", "line"), ("Species", "species"), ("Off", "off") },
                      Help = "An area's first Pokémon doesn't count if you already have its species or its line." },
            new Def { Key = "nz.shiny_clause", Group = Nuzlocke, Label = "Shiny clause", Values = OnOff, VanillaOnly = false, ShownWith = "nz.enabled",
                      Help = "On: a Shiny Pokémon can always be caught. Off: it follows the rules like any other." },
            new Def { Key = "nz.nickname", Group = Nuzlocke, Label = "Nicknames", VanillaOnly = false, ShownWith = "nz.enabled",
                      Values = new[] { ("Always", "always"), ("Ask", "ask"), ("Off", "off") },
                      Help = "Always: every Pokémon you catch needs a nickname. Ask and Off: it's up to you." },
            new Def { Key = "nz.whiteout", Group = Nuzlocke, Label = "A whiteout", VanillaOnly = false, ShownWith = "nz.enabled",
                      Values = new[] { ("Ends the run", "end"), ("Continues", "continue") },
                      Help = "What happens when your whole team faints: the run ends, or you play on." },
            new Def { Key = "nz.battle_items", Group = Nuzlocke, Label = "Items in battle", VanillaOnly = false, ShownWith = "nz.enabled",
                      Values = new[] { ("Any", "any"), ("No healing", "no_healing"), ("One healing", "one_healing"), ("Balls only", "balls_only") },
                      Help = "The items you can use in battle. One healing: one healing item in each battle." },
            new Def { Key = "nz.pokecenter", Group = Nuzlocke, Label = "Pokémon Centers", VanillaOnly = false, ShownWith = "nz.enabled",
                      Values = new[] { ("Any", "any"), ("Once per town", "once"), ("None", "none") },
                      Help = "How often Pokémon Centers heal your team." },
            new Def { Key = "nz.level_cap", Group = Nuzlocke, Label = "Hard level cap", Values = OffOn, VanillaOnly = false, ShownWith = "nz.enabled",
                      Help = "On: your Pokémon don't level past the next Gym Leader's highest." },
            new Def { Key = "nz.set_mode", Group = Nuzlocke, Label = "Set battle style", Values = OffOn, VanillaOnly = false, ShownWith = "nz.enabled",
                      Help = "On: you aren't asked to switch Pokémon when an opponent's Pokémon faints." },
            // ---- quality of life (Luminescent: src/toggles/exp_share.cpp, infinitetms.cpp, everlasting_candies.cpp,
            // pla_context_menu.cpp, repel_fix.cpp)
            new Def { Key = "expshare", Group = Comfort, Label = "EXP Share", Values = OnOff,
                      Help = "On: your whole team gets Exp. Points. Off: only the Pokémon that battled." },
            new Def { Key = "reusetm", Group = Comfort, Label = "Reusable TMs", Values = OffOn,
                      Help = "On: a TM stays in your Bag when you use it. Off: each TM works once." },
            new Def { Key = "candy", Group = Comfort, Label = "Reusable Rare Candies", Values = OffOn,
                      Help = "On: a Rare Candy stays in your Bag when you use it. Off: each works once." },
            new Def { Key = "partymenu", Group = Comfort, Label = "Remember and rename", Values = OffOn,
                      Help = "On: a Pokémon in your party can remember moves and get a new name from its menu." },
            new Def { Key = "infrepel", Group = Comfort, Label = "Infinite Repel", Values = OffOn,
                      Help = "On: weak wild Pokémon stay away, as with a Repel, all the time." },
            new Def { Key = "eviv", Group = Comfort, Label = "IVs and EVs in the Box", Values = OffOn, VanillaOnly = false,
                      Help = "On: the Box shows each stat's IV and EV as numbers. Off: in words, as the Judge does." },
            // (the summary's stats have a second view without numbers; PcSigns)
            new Def { Key = PcSigns.StatsKey, Group = Comfort, Label = "IVs and EVs on the summary", Values = OffOn, VanillaOnly = false,
                      Help = "On: the second view of a Pokémon's stats (X) also shows its IVs and EVs as numbers." },
            new Def { Key = PcSigns.BattleKey, Group = Comfort, Label = "Signs in battle (Lustre)", Values = OffOn, VanillaOnly = false,
                      Help = "On: a sign beside the name shows all battle long that a Pokémon is shiny or an Alpha." },
            // (Luminescent: hidden power type in move lists, Disabled Time Travel Penalty - TeamLumi Luminescent_ExLaunch, BSD-3)
            new Def { Key = "hptype", Group = Comfort, Label = "Hidden Power's real type", Values = OffOn,
                      Help = "On: Hidden Power is shown with its real type. Off: always as Normal." },
            new Def { Key = "bikemusic", Group = Comfort, Label = "Bike music", Values = OnOff, VanillaOnly = false,
                      Help = "On: the bike has its own music. Off: the area's music plays on." },
            new Def { Key = "npcbump", Group = Comfort, Label = "Bump sound on people", Values = OffOn, VanillaOnly = false,
                      Help = "On: walking into a person makes the same sound as walking into a wall." },
            // Lustre extension, ON by default (every imported Pokemon has its real size).
            // A look only, each player's own.
            new Def { Key = "battle.stepback", Group = Comfort, Label = "Fit big Pokémon (Lustre)", Values = OffOn, Default = 1,
                      VanillaOnly = false, LumiOnly = true, Mp = MpRule.Personal,
                      Help = "On: the battle camera moves back when a very large Pokémon doesn't fit. Off: it stays." },
            new Def { Key = "notimepenalty", Group = Comfort, Label = "No clock penalty", Values = OffOn, VanillaOnly = false,
                      Help = "On: berries, the lottery and other daily events go on after the clock is changed." },
            // ---- the time of day: Lustre extensions, a look and a clock of each player's own (also in a session)
            new Def { Key = PcDaylight.Option, Group = DayNight, Label = "Moving sun (Lustre)", Values = OffOn, VanillaOnly = false, Mp = MpRule.Personal,
                      Help = "On: the sun and the shadows move all day, and light and colors change slowly." },
            new Def { Key = PcGameClock.Option, Group = DayNight, Label = "A day lasts (Lustre)", VanillaOnly = false, Mp = MpRule.Personal,
                      Values = new[] { ("24 hours", "0"), ("24 minutes", "24"), ("72 minutes", "72"), ("2 hours", "120"), ("Your own", PcGameClock.OwnValue) },
                      Help = "How long you play until a day is over. 24 hours: the real time. In multiplayer: the host's." },
            new Def { Key = PcGameClock.OwnOption, Group = DayNight, Label = "Your own day (Lustre)", VanillaOnly = false, Mp = MpRule.Personal,
                      ShownWith = PcGameClock.Option + "=" + PcGameClock.OwnValue, Values = PcGameClock.OwnLengths(), Default = 10,
                      Help = "How long you play until a day in the game is over, from 10 minutes to 12 hours." },
            // ---- encounters and shinies (Luminescent: radar_fix_ivs.cpp, shiny.cpp)
            new Def { Key = "radarfix", Group = Encounters, Label = "Poké Radar perfect IVs", Values = OffOn, Mp = MpRule.Boost,
                      Help = "On: a chain of 20 gives one perfect IV, and one more for every 20 up to 100." },
            new Def { Key = "ugshiny", Group = Encounters, Label = "Shiny look Underground", Values = OffOn, VanillaOnly = false,
                      Help = "On: Shiny Pokémon in Underground hideaways look Shiny before the battle." },
            new Def { Key = "shiny", Group = Encounters, Label = "Shiny odds", Mp = MpRule.Boost,
                      Values = new[] { ("1 in 32768", "1/8"), ("1 in 16384", "1/4"), ("1 in 8192", "1/2"), ("1 in 4096", "1"), ("1 in 2048", "2"), ("1 in 1024", "4"), ("1 in 512", "8") },
                      Default = 3, LumiDefault = 6, VanillaOnly = false,            // (Lumi.ShinyOdds reads the values)
                      Help = "How often wild Pokémon are Shiny. The game's own: 1 in 4096; Luminescent: 1 in 512." },
            // Lustre extension: Lumi.StatueTypes. Each player's hideaways are
            // their own game's, also in a session.
            new Def { Key = Lumi.StatueTypes.Option, Group = Encounters, Label = "Statue types (Lustre)", Values = OffOn,
                      VanillaOnly = false, LumiOnly = true, Mp = MpRule.Personal,
                      Help = "On: Secret Base statues bring more Pokémon of their types to Underground hideaways." },
            // ---- visible wild Pokemon (PcRoaming, uDPRE's): every game (VanillaOnly false)
            new Def { Key = "roaming", Group = Encounters, Label = "Visible wild Pokémon", VanillaOnly = false, Mp = MpRule.Match,
                      Values = new[] { ("Off", "0"), ("With random ones", "1"), ("Only these", "2") },
                      Help = "Wild Pokémon walk about in grass and water: with the random ones, or only these." },
            new Def { Key = "roaming.count", Group = Encounters, Label = "Visible at once", VanillaOnly = false, ShownWith = "roaming", Mp = MpRule.Match, Default = 3,
                      Values = new[] { ("1", "1"), ("2", "2"), ("3", "3"), ("4", "4"), ("5", "5"), ("6", "6"), ("7", "7"), ("8", "8") },
                      Help = "How many wild Pokémon walk about around you at most." },
            new Def { Key = "roaming.chase", Group = Encounters, Label = "Pokémon that chase you", VanillaOnly = false, ShownWith = "roaming", Mp = MpRule.Match, Default = 2,
                      Values = new[] { ("0%", "0"), ("10%", "10"), ("25%", "25"), ("50%", "50"), ("75%", "75"), ("100%", "100") },
                      Help = "How many of the wild Pokémon you see run after you." },
            // Lustre extension: PcAlphas. Beside the visible wild Pokemon, but not hidden
            // while those are off: it then works in the grass. Match: a link battle and the shared world show the same Pokemon.
            new Def { Key = PcAlphas.Key, Group = Encounters, Label = "Alpha Pokémon (Lustre)", Values = Rarity, VanillaOnly = false, Mp = MpRule.Match,
                      Help = "Big, strong wild Pokémon with red eyes chase you: 1 in 240, 120, 60, 30 or 15." },
            new Def { Key = PcAlphas.EyesKey, Group = Encounters, Label = "Keep red eyes (Lustre)", Values = OffOn, VanillaOnly = false, ShownWith = PcAlphas.Key,
                      Help = "On: an Alpha you caught keeps its red, glowing eyes, in battle and beside you." },
            new Def { Key = PcSigns.BoxKey, Group = Encounters, Label = "Sign in Boxes (Lustre)", Values = OffOn, VanillaOnly = false, ShownWith = PcAlphas.Key,
                      Help = "On: the icon of an Alpha has a small sign in the Boxes, as that of a shiny one has." },
            // Lustre extension: PcLivelyField. It changes no
            // encounter or script; a sleeping wild one does not notice or chase. Each player's visible wild Pokemon are
            // their own game's, also in a shared world, so each has their own setting (Personal).
            new Def { Key = PcLivelyField.Option, Group = Encounters, Label = "Livelier Pokémon (Lustre)", Values = OffOn,
                      VanillaOnly = false, Mp = MpRule.Personal,
                      Help = "On: your partner and wild Pokémon look around, eat, rest and sleep. Off: they don't." },
            // ---- the National Dex mod's evolution options (NatDexEvolveOptions): evolution by trading can be
            // restored instead of Luminescent's levels and items. Personal: evolution is each
            // player's own game (a traded Pokemon evolves by the receiver's setting).
            new Def { Key = "natdex.trade", Group = NatDex, Label = "Trade evolutions", VanillaOnly = false, NatDexOnly = true,
                      Values = new[] { ("Luminescent's way", "0"), ("By trading", "1") },
                      Help = "Luminescent's way: evolve by level or item. By trading: as in the original games." },
            new Def { Key = "natdex.palafin", Group = NatDex, Label = "Palafin evolution", VanillaOnly = false, NatDexOnly = true,
                      Values = new[] { ("Level 38", "0"), ("Level 38, together", "1") },
                      Help = "Together: Finizen evolves only while another player is in your session." },
            // 6 a day by default. NatDex.Rifts; the rest is in RiftTable. A player's rifts are
            // their own game's, also in a multiplayer session (Personal).
            new Def { Key = global::NatDex.Rifts.Option, Group = NatDex, Label = "Distortion rifts per day", VanillaOnly = false, NatDexOnly = true, LumiOnly = true,
                      Values = new[] { ("Off", "0"), ("3", "3"), ("6", "6"), ("9", "9"), ("12", "12") }, Default = 2, Mp = MpRule.Personal,
                      Help = "After you become Champion, tears open in Sinnoh, with rare Pokémon behind them." },
            // NatDex.RaidTear, RaidBattle; its numbers are in RaidTable.
            new Def { Key = global::NatDex.RaidBattle.Option, Group = NatDex, Label = "Raids at rifts (Lustre)", Needs = PcRaidFiles.For, NeedsWords = PcRaidFiles.Missing, Values = OffOn, VanillaOnly = false, NatDexOnly = true, LumiOnly = true,
                      ShownWith = global::NatDex.Rifts.Option, Mp = MpRule.Personal,
                      Help = "On: at an open tear you can also start a raid, you and three partners against one Pokémon." },
            // The HOME recolour of BDSP's own Pokémon: off by default. A look only (Personal). The graded
            // copies are made beside the game data when it is prepared (PcPrepare, ModImport); PcMods.Resolve picks them.
            new Def { Key = HomeColorsKey, Group = NatDex, Label = "Pokémon HOME colors", Values = OffOn, VanillaOnly = false,
                      LumiOnly = true, Mp = MpRule.Personal,
                      Help = "On: No. 1 to 493 also get HOME's colors, as imported Pokémon do. Restart to apply." },
            new Def { Key = "mega.illuminate", Group = NatDex, Label = "Gen 9 Illuminate", Values = OffOn, VanillaOnly = false, LumiOnly = true, Mp = MpRule.Match,
                      Help = "On: Illuminate also keeps accuracy from falling and ignores higher evasiveness." },
            // Lustre extension, ON by default: these moves and crowns have no BDSP look to keep.
            // A look only, each player's own.
            new Def { Key = "mega.svlook", Group = NatDex, Label = "Newer move look (Lustre)", Values = OffOn, Default = 1,
                      VanillaOnly = false, LumiOnly = true, Mp = MpRule.Personal,
                      Help = "On: moves from newer games and Tera crowns glow as they do there. Off: this game's glow." },
            // ---- the battle gimmicks, a group each (Lumi mode; Mega/MegaOptions.cs). The keys that begin with "mega." in the other groups are
            // from the first release, where all of them were one group: a released key keeps its name.
            // Mega Evolution, Primal Reversion and Battle Bond. Match: it changes battle logic, so both sides of a link battle must agree.
            new Def { Key = "mega", Group = Mega, Label = "Mega Evolution", Values = OffOn, VanillaOnly = false, LumiOnly = true, Mp = MpRule.Match,
                      Help = "On: Mega Stones work in battle, and Kyogre and Groudon can use their orbs." },
            // Strong trainers use it too (Mega/TrainerGimmicks.cs); not in a multiplayer session.
            new Def { Key = "mega.trainers", Group = Mega, Label = "Trainers Mega Evolve", Values = OffOn, VanillaOnly = false, LumiOnly = true,
                      ShownWith = "mega", Mp = MpRule.Personal,
                      Help = "On: Gym Leaders, the Elite Four, the rival and others use it, once you have the Mega Ring." },
            new Def { Key = "mega.bond", Group = Mega, Label = "Battle Bond Greninja", VanillaOnly = false, LumiOnly = true, ShownWith = "mega",
                      Values = new[] { ("On", "1"), ("Off", "0") },
                      Help = "On: with the Mega Ring, a special Greninja waits on Route 226's sea rocks at night." },
            // Lustre extension (Z-A post chain): a look only, so each player keeps their own choice in a link battle.
            new Def { Key = "mega.zapost", Group = Mega, Label = "Z-A scene glow (Lustre)", Values = OffOn, VanillaOnly = false,
                      LumiOnly = true, ShownWith = "mega", Mp = MpRule.Personal,
                      Help = "On: Mega Evolution scenes glow as in Legends: Z-A. Off: this game's glow." },
            // Lustre extension: a look only, each player's own. Off is Legends: Z-A's own camera for these scenes.
            new Def { Key = "mega.camerafit", Group = Mega, Label = "Fit Mega scenes (Lustre)", Values = OffOn,
                      VanillaOnly = false, LumiOnly = true, ShownWith = "mega", Mp = MpRule.Personal,
                      Help = "On: Mega Evolution scenes always show the whole Pokémon. Off: Legends: Z-A's camera." },
            // Lustre extension of Ultra Sun's Mega/Z rule (no source game has all of them). Match: battle logic.
            new Def { Key = "mega.multigimmick", Group = Mega, Label = "Mixed gimmicks (Lustre)", Values = OffOn, VanillaOnly = false,
                      LumiOnly = true, ShownWith = AnyGimmick, Mp = MpRule.Match,
                      Help = "On: one Pokémon can Mega Evolve, use a Z-Move and Terastallize in one battle." },
            new Def { Key = "mega.anim", Group = Mega, Label = "Transformation animations", VanillaOnly = false, LumiOnly = true, ShownWith = AnyGimmick,
                      Values = new[] { ("Full", "full"), ("Short", "short"), ("Off", "off") },
                      Help = "How Mega Evolution and Terastallizing look in battle. Off: only the new form is shown." },
            // Z-Moves and Ultra Burst: in the first release they came with "mega" (Carry). Match, as "mega".
            new Def { Key = ZMovesKey, Group = ZMoves, Label = "Z-Moves", Values = OffOn, VanillaOnly = false, LumiOnly = true, Mp = MpRule.Match,
                      Help = "On: a Pokémon that holds a Z-Crystal can use a Z-Move once a battle." },
            new Def { Key = "zmoves.trainers", Group = ZMoves, Label = "Trainers use Z-Moves", Values = OffOn, VanillaOnly = false, LumiOnly = true,
                      ShownWith = ZMovesKey, Mp = MpRule.Personal,
                      Help = "On: Gym Leaders, the Elite Four, the rival and others use one Z-Move in a battle." },
            // Lustre extension: Z-Moves for moves Ultra Sun has no Z-Move for (MegaOptions.NewMoveZ).
            // Match: it changes battle logic, so both sides of a link battle use the host's value.
            new Def { Key = "mega.znew", Group = ZMoves, Label = "More Z-Moves (Lustre)", Values = OffOn, VanillaOnly = false,
                      LumiOnly = true, ShownWith = ZMovesKey, Mp = MpRule.Match,
                      Help = "On: newer damaging moves have a Z-Move too, the one of their type." },
            // An offline preview cannot change a shared session's rules. (In a team battle each person's own choice goes with their side: MpTeamSide.Tera.)
            new Def { Key = TeraKey, Group = Tera, Label = "Terastallization", VanillaOnly = false, LumiOnly = true, NatDexOnly = true,
                      Mp = MpRule.Personal,
                      // (TeraBattle.Number: what a value means, by its place here)
                      Values = new[] { ("Off", "0"), ("Each Pokémon's own", global::NatDex.TeraTypes.Own), ("Primary type", "1"), ("Normal", "normal"), ("Fighting", "fighting"),
                          ("Flying", "flying"), ("Poison", "poison"), ("Ground", "ground"), ("Rock", "rock"),
                          ("Bug", "bug"), ("Ghost", "ghost"), ("Steel", "steel"), ("Fire", "fire"), ("Water", "water"),
                          ("Grass", "grass"), ("Electric", "electric"), ("Psychic", "psychic"), ("Ice", "ice"),
                          ("Dragon", "dragon"), ("Dark", "dark"), ("Fairy", "fairy"), ("Stellar", "stellar")},
                      Help = "In offline single and team battles: press R in the move list once. Your Pokémon turn this type." },
            new Def { Key = "tera.trainers", Group = Tera, Label = "Trainers Terastallize", Values = OffOn, VanillaOnly = false, LumiOnly = true, NatDexOnly = true,
                      ShownWith = TeraKey, Mp = MpRule.Personal,
                      Help = "On: Gym Leaders, the Elite Four, the rival and others do it once in a single battle." },
            // Match: the shared wild Pokemon, and a fight that two may be in.
            new Def { Key = global::NatDex.TeraWild.Key, Group = Tera, Label = "Wild Tera Pokémon", Values = Rarity, VanillaOnly = false, LumiOnly = true, NatDexOnly = true,
                      ShownWith = TeraKey + "=" + global::NatDex.TeraTypes.Own, Mp = MpRule.Match,
                      Help = "Some wild Pokémon are Terastallized: 1 in 240, 120, 60, 30 or 15. Break the crystal first." },
            // ---- cheats (MatheusAugustoGarcia/uDPR's cheats menu, MIT - Udpr.Cheats): for this
            // run only, as there
            new Def { Key = "cheat.noencounters", Group = Cheats, Label = "No random encounters", Values = OffOn, VanillaOnly = false, Session = true, Mp = MpRule.Cheat,
                      Help = "On: no wild Pokémon while you walk. Fishing and the Poké Radar still find some." },
            new Def { Key = "cheat.catch", Group = Cheats, Label = "Every ball catches", Values = OffOn, VanillaOnly = false, Session = true, Mp = MpRule.Cheat,
                      Help = "On: every Poké Ball catches, as a Master Ball does. The ball is still used up." },
            new Def { Key = "cheat.shiny", Group = Cheats, Label = "Wild Pokémon are shiny", Values = OffOn, VanillaOnly = false, Session = true, Mp = MpRule.Cheat,
                      Help = "On: every wild Pokémon you meet while walking is Shiny." },
            new Def { Key = "cheat.trainercatch", Group = Cheats, Label = "Catch trainers' Pokémon", Values = OffOn, VanillaOnly = false, Session = true, Mp = MpRule.Cheat,
                      Help = "On: Poké Balls work on Trainers' Pokémon. They join you after the battle." },
            new Def { Key = "cheat.money", Group = Cheats, Label = "Add money", VanillaOnly = false, Session = true, Mp = MpRule.Cheat,
                      Values = new[] { ("-", "0"), ("+10,000", "10000"), ("+100,000", "100000") },
                      Help = "You get this money when you save the settings. You can hold up to 999,999." },
        });

        // the cheats' values: this run only (Session)
        static readonly Dictionary<string, int> session = new Dictionary<string, int>(StringComparer.Ordinal);

        public const string HomeColorsKey = "natdex.homecolors";

        // PcMods (the player's own assembly, no game code) asks through these
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void PlugIntoMods()
        {
            PcMods.HomeColors = () => On(HomeColorsKey);
            PcMods.HomeColorsServed = _ => PcTest.Probe("home_colors_served");
        }

        public static Def Find(string key) => Array.Find(Defs, d => d.Key == key);

        static readonly Dictionary<string, Dictionary<string, int>> cache = new Dictionary<string, Dictionary<string, int>>();

        static Dictionary<string, int> Of(string game)
        {
            if (cache.TryGetValue(game, out var m)) return m;
            m = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var part in (PcSettingsIni.Get("options_" + game) ?? "").Split(','))
            {
                int c = part.IndexOf(':');
                if (c <= 0) continue;
                var d = Find(part.Substring(0, c).Trim());
                if (d == null) continue;
                string v = part.Substring(c + 1).Trim();
                int i = Array.FindIndex(d.Values, x => x.value == v);
                if (i >= 0) m[d.Key] = i;
            }
            Carry(m);
            cache[game] = m;
            return m;
        }

        /// <summary>Options saved by the first release, where "mega" was the switch of Z-Moves and Terastallization too: they stay as they were
        /// in effect. The Z-Move switch is always saved with the others (Set), so that a line without it is one of those.</summary>
        internal static void Carry(Dictionary<string, int> saved)
        {
            if (saved.ContainsKey(ZMovesKey)) return;
            if (saved.TryGetValue("mega", out int mega) && mega == 1) saved[ZMovesKey] = 1;
            else saved.Remove(TeraKey);
        }

        /// <summary>One of the options in "a|b" is on, by the values `value` gives (null: not known here). True when none of them is known.</summary>
        internal static bool AnyOn(string keys, Func<string, string> value)
        {
            bool known = false;
            foreach (var one in keys.Split('|'))
            {
                int at = one.IndexOf('=');
                var v = value(at < 0 ? one : one.Substring(0, at));
                if (v != null && (at < 0 ? v != "0" : v == one.Substring(at + 1))) return true;
                known |= v != null;
            }
            return !known;
        }

        /// <summary>The one option this one belongs to; null: none, or it is tied to several.</summary>
        internal static Def ParentOf(Def d) => d.ShownWith == null || d.ShownWith.IndexOf('|') >= 0 ? null : Find(d.ShownWith.Split('=')[0]);

        /// <summary>How far a page sets a row in: 1 under its parent, 2 under a child. A parent that is not among the page's options does not count.</summary>
        internal static int Depth(Def d, List<Def> among) => ParentOf(d) is { } p && among.Contains(p) ? 1 + Depth(p, among) : 0;

        /// <summary>What the option is tied to is on, and that is shown itself (by the values `value` gives, as AnyOn).</summary>
        internal static bool Follows(Def d, Func<string, string> value) =>
            d.ShownWith == null || (AnyOn(d.ShownWith, value) && (ParentOf(d) is not { } p || Follows(p, value)));

        /// <summary>The option's value index for a game.</summary>
        public static int Index(string game, string key)
        {
            var d = Find(key);
            if (d == null) return 0;
            if (d.Session) return session.TryGetValue(key, out int s) ? s : d.Default;
            return Of(game).TryGetValue(key, out int i) ? i : DefaultOf(game, d);
        }

        /// <summary>The value of an option nobody changed, for a game.</summary>
        public static int DefaultOf(string game, Def d) => d.LumiDefault >= 0 && IsLuminescent(game) ? d.LumiDefault : d.Default;

        /// <summary>Luminescent's code runs with this game (the editor has no imported mods: Lustre/layers.txt).</summary>
        static bool IsLuminescent(string game) => game == PcMods.Game && global::Lumi.LumiMode.On
            || PcMods.Installed.Exists(m => string.Equals(m.Code, "Luminescent", StringComparison.OrdinalIgnoreCase) && m.Id == PcMods.DataBase(game));

        /// <summary>The files an option needs are not there for this game (Def.Needs).</summary>
        public static bool Lacks(string game, Def d) => d?.Needs != null && !d.Needs(game);

        /// <summary>The value index to show for a game: the saved one, or the default while the option's files are missing.</summary>
        public static int Shown(string game, string key) => Find(key) is { } d && Lacks(game, d) ? DefaultOf(game, d) : Index(game, key);

        /// <summary>The option's setting for a game ("0" / "1", or a rule's value).</summary>
        public static string Value(string game, string key)
        {
            var d = Find(key);
            return d == null ? null : d.Values[Index(game, key)].value;
        }

        /// <summary>For the test commands: the value for this run only, nothing written.</summary>
        internal static void ForTest(string game, Def d, int index) => Of(game)[d.Key] = index;

        public static void Set(string game, string key, int index)
        {
            var d = Find(key);
            if (d == null || index < 0 || index >= d.Values.Length || Lacks(game, d)) return;
            if (d.Session)
            {
                if (key == "cheat.money")
                {
                    // an action: the money added now, the row back to "-"
                    if (int.TryParse(d.Values[index].value, out int amount) && amount > 0) { Udpr.Cheats.CheatService.AddMoney(amount); CheatsUsedThisRun = true; }
                    return;
                }
                if (index == d.Default) session.Remove(key); else { session[key] = index; if (d.Mp == MpRule.Cheat) CheatsUsedThisRun = true; }
                UnityEngine.Debug.Log("[PcGameOptions] this run: " + key + " = " + d.Values[index].value);
                return;
            }
            var m = Of(game);
            if (index == DefaultOf(game, d)) m.Remove(key); else m[key] = index;
            var parts = new List<string>();
            foreach (var def in Defs)
                if (m.TryGetValue(def.Key, out int i)) parts.Add(def.Key + ":" + def.Values[i].value);
                else if (def.Key == ZMovesKey && (m.ContainsKey("mega") || m.ContainsKey(TeraKey))) parts.Add(def.Key + ":0");      // (Carry)
            PcSettingsIni.Set("# a game's options (the start menu's Options page; Luminescent's extras for the unmodded game, Nuzlocke)",
                "options_" + game + "=" + string.Join(",", parts));
            UnityEngine.Debug.Log("[PcGameOptions] " + game + ": " + key + " = " + d.Values[index].value);
            if (key == PcAlphas.Key) PcAlphas.OptionChanged();
            if (key == PcAlphas.EyesKey) PcAlphas.EyesChanged();
            if (key == TeraKey || key == global::NatDex.TeraWild.Key) PcRoaming.RareChanged();
            if (key.StartsWith(PcMusicPlayer.OptionPrefix, StringComparison.Ordinal)) PcMusicPlayer.Changed();
            if (key == PcMusicPlayer.NamesOption) PcMusicPlayer.NamesChanged();
            if (key.StartsWith("nz.", StringComparison.Ordinal)) global::Nuzlocke.NzConfig.Reload();
            if (key.StartsWith("roaming", StringComparison.Ordinal) && game == PcMods.Game) PcRoaming.Reload();
            if (key == PcLivelyField.Option && game == PcMods.Game) PcLivelyField.Reload();
            if (key == PcDaylight.Option && game == PcMods.Game) PcDaylight.Reload();
            if ((key == PcGameClock.Option || key == PcGameClock.OwnOption) && game == PcMods.Game) PcGameClock.Reload();
        }

        /// <summary>The option is on for the game being played (a vanilla-only option is off while Luminescent's code runs); a
        /// Match option in a multiplayer session: the session's value (EffectiveIndex).</summary>
        public static bool On(string key)
        {
            var d = Find(key);
            if (d == null || (d.VanillaOnly && Lumi.LumiMode.On) || (d.LumiOnly && !Lumi.LumiMode.On)) return false;
            return d.Values[EffectiveIndex(key)].value != "0";
        }

        /// <summary>The option's value index in effect now. A Match option (MpRule.Match: the shared world and link battles - both
        /// sides must have the same value) in a multiplayer session is the session's agreed value (MpSession.AgreedMatch: the host's
        /// when it started hosting, a joiner's when admitted - the admission makes them equal), whatever the option is set to now;
        /// everything else, and every option outside a session, is the game's own (Index). Code that USES an option reads this (On,
        /// Get); the Options page and the session's own rule check (MpRules.Mine) read Index.</summary>
        public static int EffectiveIndex(string key)
        {
            var d = Find(key);
            if (d != null && d.Mp == MpRule.Match && Udpr.Multiplayer.MpSession.AgreedMatch(key, out int i) && i >= 0 && i < d.Values.Length)
                return i;
            return Shown(PcMods.Game, key);
        }

        /// <summary>The option keeps the session's value while hosting or joined: a Match option. Its row is greyed out with the
        /// reason (PcExtrasOptions), and the Y reset and the save leave it alone.</summary>
        public static bool SessionLocked(Def d) => d != null && d.Mp == MpRule.Match && Udpr.Multiplayer.MpSession.InSession;

        /// <summary>A Match option has the session's value now (hosting, or joined - or asking to join, the values sent).</summary>
        public static bool SessionValue(string key) => Find(key)?.Mp == MpRule.Match && Udpr.Multiplayer.MpSession.AgreedMatch(key, out _);

        /// <summary>The option was chosen for the game being played (not its default).</summary>
        public static bool Chosen(string key) => Of(PcMods.Game).ContainsKey(key);

        /// <summary>The option's setting for the game being played (a Match option in a session: the session's, EffectiveIndex).</summary>
        public static string Get(string key)
        {
            var d = Find(key);
            return d == null ? null : d.Values[EffectiveIndex(key)].value;
        }

        /// <summary>The options shown for a game: a game mod with code has its own menu for the rest (Nuzlocke only there).</summary>
        public static List<Def> For(string game)
        {
            var l = Applicable(game);
            l.RemoveAll(d => d.Session || !Follows(d, k => Value(game, k)));
            return l;
        }

        /// <summary>The options that apply to a game, a Nuzlocke rule also while Nuzlocke is off (the game's Options window has a row for each and
        /// shows those that Follow).</summary>
        public static List<Def> Applicable(string game)
        {
            bool modded = PcMods.Installed.Exists(m => m.Code != null && m.Id == PcMods.DataBase(game)) || PcMods.OverhaulOf(game) != null;
            bool lumi = IsLuminescent(game);
            bool natdex = false;
            foreach (var m in PcMods.DataModsOf(game))
                if (m.Dir != null && File.Exists(System.IO.Path.Combine(m.Dir, "NatDex", "natdex.json")))
                    natdex = true;
            var l = new List<Def>();
            foreach (var d in Defs)
                if (!(d.VanillaOnly && modded) && !(d.NatDexOnly && !natdex) && !(d.LumiOnly && !lumi) && !(d.MusicOnly && PcMusicPlayer.Library.Empty)) l.Add(d);
            return l;
        }
    }
}
#endif
