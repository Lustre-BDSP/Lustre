// Music from other games: what a reader of a game gives, and how a track is stored and played. Owned code.
//
// Import: an IMusicSource per kind of game reads the player's own copy and writes one folder per game, Music/<game>/: tracks.tsv (MusicTable) and
// a file per track in the codec the game has it in (nothing is encoded anew). Playing: MusicFiles.Open(file) gives an ITrackReader that hands out
// samples piece by piece on a sound thread, looping by itself.
using System;
using System.Collections.Generic;

namespace PcMusic
{
    /// <summary>A track being played: interleaved samples, piece by piece. One thread at a time; no allocations in Read once it runs.</summary>
    public interface ITrackReader : IDisposable
    {
        int Rate { get; }
        /// <summary>1 or 2. (A reader of a track with more channels mixes them down.)</summary>
        int Channels { get; }
        /// <summary>Its length in frames without repeats (to the loop's end; a sequence: one time through), or -1 when that is not known.</summary>
        long Frames { get; }
        /// <summary>It goes on for ever: at the loop's end Read goes on at its start without a gap.</summary>
        bool Loops { get; }
        /// <summary>Fills up to <paramref name="frames"/> frames from the buffer's start; fewer only at the end of a track that does not loop. Values may be over 1 (the
        /// player limits).</summary>
        int Read(float[] buffer, int frames);
        /// <summary>Back to the first sample.</summary>
        void Restart();
    }

    /// <summary>When a track is played in its own game, so that "wild battles" can be shuffled over all games. The names are the ones in tracks.tsv.</summary>
    public enum MusicKind
    {
        Other,
        BattleWild, BattleTrainer, BattleRival, BattleGym, BattleElite, BattleChampion, BattleTeam, BattleTeamBoss, BattleLegend, BattleSpecial, BattleFacility,
        Town, Route, Cave, Building, PokemonCenter, Bicycle, Surf,
        Title, Credits, Scene, Encounter, Jingle,
    }

    /// <summary>One track of a game, a line of tracks.tsv.</summary>
    public sealed class MusicTrack
    {
        /// <summary>Stable name inside the game, [a-z0-9_.-], from the game's own name of it where there is one. Playlists keep "game/id": it never changes with the language
        /// or a later version of Lustre.</summary>
        public string Id;
        /// <summary>What the player reads, English, our own plain words: "Wild battle", "Violet City", "Battle: Champion Cynthia". Never empty.</summary>
        public string Title;
        public MusicKind Kind;
        /// <summary>The file beside tracks.tsv, and for a file with several tracks the part's name.</summary>
        public string File, Part;
        /// <summary>Seconds of one time through, 0 when not known.</summary>
        public float Seconds;
        /// <summary>Loudness to bring all tracks to about the same level, in dB (0: as it is).</summary>
        public float Gain;
        /// <summary>While importing: the same text for tracks that are one piece under two names, null when that is not known. (Not in tracks.tsv.)</summary>
        public string Same;
    }

    /// <summary>Whether to import a track, asked once for each before anything of it is written; bytes: about what it will take, 0 when that is not known yet.</summary>
    public delegate bool MusicWanted(MusicTrack track, long bytes);

    /// <summary>Reads the music of one kind of game.</summary>
    public interface IMusicSource
    {
        /// <summary>The games it reads: id ("swsh") and name ("Sword and Shield").</summary>
        IReadOnlyList<(string id, string name)> Games { get; }
        /// <summary>The game in this folder or file (a dump's folder, its romfs, a .3ds / .cci / .nds file), or null. Quick: a few reads at most, never throws.</summary>
        string Recognise(string path);
        /// <summary>Writes the game's tracks into the folder (new and empty; the caller puts it in place when all is well) and returns them. Throws when nothing can be read; a single
        /// bad track is left out and said. `want` (null: all) leaves tracks out: with it an empty result is no error, and one that wants none only looks what there is. `progress`
        /// 0..1; stops with OperationCanceledException.</summary>
        List<MusicTrack> Import(string path, string game, string folder, MusicWanted want, Action<string> say, Action<float> progress, System.Threading.CancellationToken stop);
        /// <summary>The endings of the files it writes (".lmt"), and how to open one.</summary>
        IReadOnlyList<string> Endings { get; }
        ITrackReader Open(string file, string part);
    }
}
