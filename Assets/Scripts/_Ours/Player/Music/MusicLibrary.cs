// Music from other games: everything the player has to choose from, and what was chosen. Owned code; nothing of UnityEngine.
//
// Where it is: an imported game is a folder of <data folder>/music/ with tracks.tsv (id, title, kind, file, part, seconds, gain); the player's own files are in
// <Lustre>/music/, a folder below it named after a moment ("Wild battles") puts its files there; a mod brings Music/ with songs.tsv and its files.
// A track's key is what lists keep: "swsh/bgm_x" (game/id), "own/Wild battles/remix.mp3", "mod:<id>/x.ogg".
//
// What was chosen (<Lustre>/music.tsv): per target - a moment ("Wild") or one song of the game ("song:BA004", "song:C01") - the player's songs for it. Whether they are used
// is the option of that moment (PcGameOptions "music.<moment>": 0 the game's own, 1 my songs, 2 shuffle).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace PcMusic
{
    /// <summary>The moments that have a setting of their own. The names are kept in files: never renamed.</summary>
    public enum MusicMoment { None = -1, Wild, Trainer, Rival, Gym, Elite, Champion, Team, TeamBoss, Legend, Victory, Town, Route, Cave, Building, PokemonCenter, Bicycle, Title }

    /// <summary>tracks.tsv.</summary>
    public static class MusicTable
    {
        public const string FileName = "tracks.tsv";
        const string Header = "# Lustre music 1: id, title, kind, file, part, seconds, gain", Reader = "# reader ";

        static string Clean(string s) => (s ?? "").Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ');

        /// <summary>`reader`: the version of the reader that made it (MusicSources.ReaderOf).</summary>
        public static void Write(string folder, IEnumerable<MusicTrack> tracks, int reader = 1)
        {
            var b = new StringBuilder(Header).Append('\n').Append(Reader).Append(reader.ToString(CultureInfo.InvariantCulture)).Append('\n');
            foreach (var t in tracks)
                b.Append(Clean(t.Id)).Append('\t').Append(Clean(t.Title)).Append('\t').Append(t.Kind.ToString()).Append('\t').Append(Clean(t.File)).Append('\t').Append(Clean(t.Part)).Append('\t')
                 .Append(t.Seconds.ToString("0.##", CultureInfo.InvariantCulture)).Append('\t').Append(t.Gain.ToString("0.##", CultureInfo.InvariantCulture)).Append('\n');
            File.WriteAllText(Path.Combine(folder, FileName), b.ToString(), new UTF8Encoding(false));
        }

        /// <summary>The version of the reader that made this import.</summary>
        public static int ReaderOf(string folder)
        {
            int n = 0;
            foreach (string line in File.ReadLines(Path.Combine(folder, FileName), Encoding.UTF8))
            {
                if (line.StartsWith(Reader, StringComparison.Ordinal) && int.TryParse(line.Substring(Reader.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v)) return v;
                if (++n == 4) break;
            }
            return 1;
        }

        /// <summary>Lines that are no track are left out; a file name never leaves the folder.</summary>
        public static List<MusicTrack> Read(string folder)
        {
            var list = new List<MusicTrack>();
            foreach (string line in File.ReadAllLines(Path.Combine(folder, FileName), Encoding.UTF8))
            {
                if (line.Length == 0 || line[0] == '#') continue;
                var c = line.Split('\t');
                if (c.Length < 7 || c[0].Length == 0 || !Inside(c[3])) continue;
                Enum.TryParse(c[2], out MusicKind kind);
                float.TryParse(c[5], NumberStyles.Float, CultureInfo.InvariantCulture, out float seconds);
                float.TryParse(c[6], NumberStyles.Float, CultureInfo.InvariantCulture, out float gain);
                list.Add(new MusicTrack { Id = c[0], Title = c[1].Length > 0 ? c[1] : c[0], Kind = kind, File = c[3], Part = c[4].Length > 0 ? c[4] : null, Seconds = seconds,
                                          Gain = float.IsNaN(gain) ? 0f : Math.Clamp(gain, -24f, 24f) });
            }
            return list;
        }

        /// <summary>A path below its folder: no "..", not absolute, no drive.</summary>
        public static bool Inside(string rel)
        {
            if (string.IsNullOrEmpty(rel) || rel.IndexOf(':') >= 0 || rel[0] == '/' || rel[0] == '\\') return false;
            foreach (string part in rel.Split('/', '\\')) if (part == ".." || part.Length == 0) return false;
            return true;
        }
    }

    public sealed class MusicLibrary
    {
        public sealed class Game
        {
            public string Id, Name, Folder;
            /// <summary>The version of the reader that imported it.</summary>
            public int Reader = 1;
            public readonly List<MusicTrack> Tracks = new List<MusicTrack>();
        }

        /// <summary>A track with its place.</summary>
        public sealed class Entry
        {
            /// <summary>The player\'s own files and mods\': dB to bring it to the level of the others (MusicLevels). A game\'s tracks have theirs in Track.Gain.</summary>
            public float Level;
            public string Key;
            public Game Of;
            public MusicTrack Track;
            /// <summary>An own file in a moment's folder: that moment (else None).</summary>
            public MusicMoment Moment = MusicMoment.None;
            /// <summary>A real file (a packed mod's: a copy among the working files).</summary>
            public string Path => PcConvert.PackFiles.OnDisk(System.IO.Path.Combine(Of.Folder, Track.File), "music");
        }

        public const string OwnId = "own", ModPrefix = "mod:";
        /// <summary>What the player's own files may be. (.m4a, .aac and .mp4 are read by our own reader, the others by the engine.)</summary>
        public static readonly string[] OwnEndings = { ".mp3", ".ogg", ".wav", ".m4a", ".aac", ".mp4" };

        /// <summary>The moments' folder names in the own folder.</summary>
        public static readonly (MusicMoment moment, string folder)[] MomentFolders =
        {
            (MusicMoment.Wild, "Wild battles"), (MusicMoment.Trainer, "Trainer battles"), (MusicMoment.Rival, "Rival battles"), (MusicMoment.Gym, "Gym Leader battles"),
            (MusicMoment.Elite, "Elite Four battles"), (MusicMoment.Champion, "Champion battle"), (MusicMoment.Team, "Team Galactic battles"), (MusicMoment.TeamBoss, "Team Galactic boss battle"),
            (MusicMoment.Legend, "Legendary battles"), (MusicMoment.Victory, "Victory"), (MusicMoment.Town, "Towns"), (MusicMoment.Route, "Routes"), (MusicMoment.Cave, "Caves"),
            (MusicMoment.Building, "Buildings"), (MusicMoment.PokemonCenter, "Pokemon Center"), (MusicMoment.Bicycle, "Bicycle"), (MusicMoment.Title, "Title screen"),
        };

        public readonly List<Game> Games = new List<Game>();
        readonly Dictionary<string, Entry> byKey = new Dictionary<string, Entry>(StringComparer.Ordinal);
        readonly List<Entry> all = new List<Entry>();

        public IReadOnlyList<Entry> All => all;
        public bool Empty => all.Count == 0;
        public Entry Find(string key) => key != null && byKey.TryGetValue(key, out var e) ? e : null;

        void Add(Game g, MusicTrack t, MusicMoment moment = MusicMoment.None)
        {
            var e = new Entry { Key = g.Id + "/" + t.Id, Of = g, Track = t, Moment = moment };
            if (!byKey.TryAdd(e.Key, e)) return;
            g.Tracks.Add(t);
            all.Add(e);
        }

        /// <summary>The songs of the game itself (OwnMusic), from the folder of their list.</summary>
        public void AddGame(string id, string name, string folder, Action<string> say)
        {
            try
            {
                var g = new Game { Id = id, Name = name, Folder = folder };
                foreach (var t in MusicTable.Read(folder)) Add(g, t);
                if (g.Tracks.Count == 0) return;
                // (first, also when they come later than the others)
                Games.Insert(0, g);
                var others = all.FindAll(e => e.Of != g);
                all.RemoveAll(e => e.Of != g);
                all.AddRange(others);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { say("the songs of " + name + " cannot be read: " + e.Message); }
        }

        /// <summary>The imported games' folders of this folder. `nameOf`: a game's name by its id.</summary>
        public void AddGames(string folder, Func<string, string> nameOf, Action<string> say)
        {
            if (!Directory.Exists(folder)) return;
            var dirs = Directory.GetDirectories(folder);
            Array.Sort(dirs, StringComparer.Ordinal);
            foreach (string dir in dirs)
            {
                string id = System.IO.Path.GetFileName(dir), name = nameOf(id);
                if (name == null || !File.Exists(System.IO.Path.Combine(dir, MusicTable.FileName))) continue;
                try
                {
                    var g = new Game { Id = id, Name = name, Folder = dir, Reader = MusicTable.ReaderOf(dir) };
                    foreach (var t in MusicTable.Read(dir)) Add(g, t);
                    if (g.Tracks.Count > 0) Games.Add(g);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { say("the music of " + name + " cannot be read: " + e.Message); }
            }
        }

        /// <summary>The player's own files, two folders deep (a moment's folder, or any other).</summary>
        public void AddOwn(string folder, string name, Action<string> say)
        {
            if (!Directory.Exists(folder)) return;
            var g = new Game { Id = OwnId, Name = name, Folder = folder };
            try
            {
                Files(g, folder, "", MusicMoment.None);
                foreach (string dir in Sorted(Directory.GetDirectories(folder)))
                {
                    string sub = System.IO.Path.GetFileName(dir);
                    if (!sub.StartsWith(".")) Files(g, dir, sub + "/", MomentOf(sub));
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { say("the own music folder cannot be read: " + e.Message); }
            if (g.Tracks.Count > 0) Games.Add(g);
        }

        static string[] Sorted(string[] names) { Array.Sort(names, StringComparer.OrdinalIgnoreCase); return names; }

        void Files(Game g, string dir, string rel, MusicMoment moment)
        {
            foreach (string f in Sorted(Directory.GetFiles(dir)))
            {
                string file = System.IO.Path.GetFileName(f);
                if (file.StartsWith(".") || Array.IndexOf(OwnEndings, System.IO.Path.GetExtension(file).ToLowerInvariant()) < 0) continue;
                Add(g, new MusicTrack { Id = rel + file, Title = System.IO.Path.GetFileNameWithoutExtension(file), File = rel + file }, moment);
            }
        }

        public static MusicMoment MomentOf(string folderName)
        {
            foreach (var (moment, folder) in MomentFolders)
                if (string.Equals(folder, folderName, StringComparison.OrdinalIgnoreCase)) return moment;
            return MusicMoment.None;
        }

        /// <summary>A mod's songs (Music/songs.tsv: target, file, title): target is a moment's name or "song:<code>". Its files get keys of their own, the choices are returned.</summary>
        public List<(string target, string key)> AddMod(string modId, string modName, string folder, Action<string> say)
        {
            var chosen = new List<(string, string)>();
            string table = System.IO.Path.Combine(folder, "songs.tsv");
            if (!PcConvert.PackFiles.Exists(table)) return chosen;       // (a mod may lie in one data file)
            var g = new Game { Id = ModPrefix + modId, Name = modName, Folder = folder };
            try
            {
                foreach (string line in PcConvert.PackFiles.ReadAllLines(table))
                {
                    if (line.Length == 0 || line[0] == '#') continue;
                    var c = line.TrimEnd('\r').Split('\t');
                    if (c.Length < 2) continue;
                    string target = MusicChoices.Target(c[0].Trim()), file = c[1].Trim().Replace('\\', '/');
                    if (target == null) { say(modName + ": songs.tsv: no such moment or song: " + c[0]); continue; }
                    if (Find(file) != null) { chosen.Add((target, file)); continue; }       // (a track of an imported game, by its key)
                    if (!MusicTable.Inside(file) || Array.IndexOf(OwnEndings, System.IO.Path.GetExtension(file).ToLowerInvariant()) < 0 ||
                        !PcConvert.PackFiles.Exists(System.IO.Path.Combine(folder, file))) { say(modName + ": songs.tsv: no such track: " + file); continue; }
                    Add(g, new MusicTrack { Id = file, File = file, Title = c.Length > 2 && c[2].Trim().Length > 0 ? c[2].Trim() : System.IO.Path.GetFileNameWithoutExtension(file) });
                    chosen.Add((target, g.Id + "/" + file));
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { say(modName + ": its music cannot be read: " + e.Message); }
            if (g.Tracks.Count > 0) Games.Add(g);
            return chosen;
        }

        static bool Fits(MusicMoment m, MusicKind k) => m switch
        {
            MusicMoment.Wild => k == MusicKind.BattleWild,
            MusicMoment.Trainer => k is MusicKind.BattleTrainer or MusicKind.BattleFacility,
            MusicMoment.Rival => k == MusicKind.BattleRival,
            MusicMoment.Gym => k == MusicKind.BattleGym,
            MusicMoment.Elite => k == MusicKind.BattleElite,
            MusicMoment.Champion => k == MusicKind.BattleChampion,
            MusicMoment.Team => k == MusicKind.BattleTeam,
            MusicMoment.TeamBoss => k == MusicKind.BattleTeamBoss,
            MusicMoment.Legend => k is MusicKind.BattleLegend or MusicKind.BattleSpecial,
            MusicMoment.Town => k == MusicKind.Town,
            MusicMoment.Route => k == MusicKind.Route,
            MusicMoment.Cave => k == MusicKind.Cave,
            MusicMoment.Building => k == MusicKind.Building,
            MusicMoment.PokemonCenter => k == MusicKind.PokemonCenter,
            MusicMoment.Bicycle => k == MusicKind.Bicycle,
            MusicMoment.Title => k == MusicKind.Title,
            _ => false,
        };

        // the readers name them "Victory: wild Pokémon" among a game's scenes and jingles
        public static bool IsVictory(MusicTrack t) => t.Kind is MusicKind.Scene or MusicKind.Jingle && t.Title.StartsWith("Victory", StringComparison.Ordinal);

        // a second version of another track: only by choice, or it would come up as often as the song itself
        static bool IsVersion(MusicTrack t) => t.Title.EndsWith("(8-bit)", StringComparison.Ordinal) || t.Title.EndsWith(", short start", StringComparison.Ordinal) ||
                                                     t.Title.EndsWith(" sound)", StringComparison.Ordinal);           // ("(DS sound)", "(day, DS sound)")

        /// <summary>What "Shuffle" of a moment plays: the tracks of that kind from every game (longer than a jingle), and the own files in its folder.</summary>
        public List<Entry> For(MusicMoment m)
        {
            var list = new List<Entry>();
            foreach (var e in all)
                if (e.Moment == m && m != MusicMoment.None ||
                    (m == MusicMoment.Victory ? IsVictory(e.Track) : Fits(m, e.Track.Kind) && !(e.Track.Seconds > 0f && e.Track.Seconds < 12f)) && !IsVersion(e.Track)) list.Add(e);
            return list;
        }
    }

    /// <summary>The player's songs per target.</summary>
    public sealed class MusicChoices
    {
        public const string SongPrefix = "song:";
        const string Header = "# Lustre: the songs chosen in the start menu's Music page. A moment or song:<code of the game's song>, then the track";
        readonly Dictionary<string, List<string>> songs = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        static readonly List<string> None = new List<string>();

        /// <summary>A target as it is kept, or null: a moment's name, or "song:" and letters, digits, _.</summary>
        public static string Target(string text)
        {
            if (text.StartsWith(SongPrefix, StringComparison.OrdinalIgnoreCase))
            {
                string code = text.Substring(SongPrefix.Length).ToUpperInvariant();
                foreach (char c in code) if (!(c is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_')) return null;
                return code.Length is > 0 and <= 32 ? SongPrefix + code : null;
            }
            return Enum.TryParse(text, true, out MusicMoment m) && m != MusicMoment.None && Enum.IsDefined(typeof(MusicMoment), m) && !char.IsDigit(text[0]) ? m.ToString() : null;
        }

        public IReadOnlyList<string> Of(string target) => songs.TryGetValue(target, out var l) ? l : None;
        public bool Has(string target, string key) => songs.TryGetValue(target, out var l) && l.Contains(key);

        /// <summary>In when it was not, out when it was. True: now in.</summary>
        public bool Toggle(string target, string key)
        {
            if (!songs.TryGetValue(target, out var l)) songs.Add(target, l = new List<string>());
            if (l.Remove(key)) return false;
            l.Add(key);
            return true;
        }

        public void Add(string target, string key)
        {
            if (!Has(target, key)) Toggle(target, key);
        }

        public void Clear(string target) => songs.Remove(target);

        public static MusicChoices Read(string file)
        {
            var c = new MusicChoices();
            if (!File.Exists(file)) return c;
            foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
            {
                if (line.Length == 0 || line[0] == '#') continue;
                int tab = line.IndexOf('\t');
                string target = tab > 0 ? Target(line.Substring(0, tab)) : null, key = tab > 0 ? line.Substring(tab + 1).TrimEnd('\r') : "";
                if (target != null && key.Length > 0) c.Add(target, key);
            }
            return c;
        }

        /// <summary>Written beside and put in place, so a full disk never costs the lists.</summary>
        public void Write(string file)
        {
            var b = new StringBuilder(Header).Append('\n');
            var targets = new List<string>(songs.Keys);
            targets.Sort(StringComparer.Ordinal);
            foreach (string t in targets) foreach (string k in songs[t]) b.Append(t).Append('\t').Append(k).Append('\n');
            string next = file + ".new";
            File.WriteAllText(next, b.ToString(), new UTF8Encoding(false));
            File.Move(next, file, true);
        }
    }
}
