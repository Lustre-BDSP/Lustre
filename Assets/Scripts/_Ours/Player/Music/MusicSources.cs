// Music from other games: the readers there are. Owned code.
using System;
using System.Collections.Generic;

namespace PcMusic
{
    public static class MusicSources
    {
        static readonly IMusicSource[] all = { new NdsMusic(), new N3dsMusic(), new SwitchMusic() };

        public static IReadOnlyList<IMusicSource> All => all;

        /// <summary>A game's name by its id, or null.</summary>
        public static string NameOf(string game)
        {
            foreach (var s in all) foreach (var (id, name) in s.Games) if (id == game) return name;
            return null;
        }

        // MB of an import, measured
        static readonly Dictionary<string, int> sizes = new Dictionary<string, int>
        {
            { "lgpe", 191 }, { "swsh", 648 }, { "pla", 381 }, { "sv", 967 }, { "plza", 691 },
            { "hgss", 2 }, { "platinum", 3 }, { "bw", 6 }, { "b2w2", 25 }, { "ranger1", 2 }, { "ranger2", 4 }, { "ranger3", 5 }, { "pmdsky", 3 }, { "dp", 3 },
            { "xy", 135 }, { "oras", 315 }, { "sm", 410 }, { "usum", 505 }, { "psmd", 525 },
        };

        // A game whose import became better since the first version: its number goes up here, with what is better, in the words the start menu's Updates page
        // shows. Its older imports go on playing.
        static readonly Dictionary<string, (int version, string better)> readers = new Dictionary<string, (int, string)>();

        /// <summary>The version of a game's reader.</summary>
        public static int ReaderOf(string game) => readers.TryGetValue(game, out var r) ? r.version : 1;

        /// <summary>What a new import of the game makes better, or null.</summary>
        public static string Better(string game) => readers.TryGetValue(game, out var r) ? r.better : null;

        /// <summary>About how many MB a game's music takes, 0 when that is not known.</summary>
        public static int SizeOf(string game) => sizes.TryGetValue(game, out int mb) ? mb : 0;

        /// <summary>What a Switch game's import reads of its folder: a phone copies no more than that (PcFilePicker.PickGameFolder).</summary>
        public static readonly string[] FolderParts =
        {
            "romfs/" + SwitchMusic.Old, "romfs/" + SwitchMusic.New, "romfs/" + SwitchNames.Places + ".dat", "romfs/" + SwitchNames.Places + ".tbl",
            SwitchMusic.Old, SwitchMusic.New, SwitchNames.Places + ".dat", SwitchNames.Places + ".tbl",
        };

        /// <summary>The game in this folder or file and who reads it, or (null, null).</summary>
        public static (IMusicSource source, string game) Recognise(string path)
        {
            foreach (var s in all) { string g = s.Recognise(path); if (g != null) return (s, g); }
            return (null, null);
        }

        /// <summary>The reader of a track; null: the engine plays the file itself (.mp3, .ogg, .wav).</summary>
        public static ITrackReader Open(MusicLibrary.Entry e)
        {
            string ending = System.IO.Path.GetExtension(e.Track.File).ToLowerInvariant();
            foreach (var s in all) foreach (string x in s.Endings) if (x == ending) return s.Open(e.Path, e.Track.Part);
            return null;
        }
    }
}
