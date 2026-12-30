#if !SWITCH
// -pcinput commands for music from other games (PcMusicPlayer).
//   music state                          what plays now, one line per moment
//   music plays <place|battle|title> <game|original> [track]    that song is replaced by a track of that game (or not), and can be heard: samples arrive, the volume is up
//   music silent                         the game's own music is off (a track plays) ; music back: it is on
//   music mode <Moment> <0|1|2>          the option of a moment;  music pick <Moment> <game/id>: a song for it (again: out)
//   music list                           every source with its number of tracks, and per moment how many Shuffle has
//   music next                           another one
//   music own <Folder_name> <file>       copies a file into the own music folder ("_" for a space, "-": no folder) and reads it again
//   music tabs <n>                       the menus' pages show n tabs at most, then arrows (to see them scroll)
//   music import <seconds> <path>        imports a game copy, as the Music page does ("|" for a space)
//   music import start <path>            the same without waiting; music importing: it is still at work; music import <seconds> <path>: until it is done
//   music remove <game>                  takes an imported game away
//   music capture <file> <seconds>       what Wwise plays, into a .wav file
using System;
using PcMusic;
using UnityEngine;

namespace PcPlatform
{
    public static partial class PcTest
    {
        static PcMusicImport musicImport;
        static bool musicCaptures;
        static float musicLoudest;

        static bool MusicStep(string[] a, float t)
        {
            switch (a[1])
            {
                case "state": Log("music: " + PcMusicPlayer.Describe()); return true;
                case "list":
                    foreach (var g in PcMusicPlayer.Library.Games) Log("music: " + g.Id + " (" + g.Name + ") " + g.Tracks.Count);
                    foreach (var (m, _) in MusicLibrary.MomentFolders) Log("music: " + m + " shuffles " + PcMusicPlayer.Library.For(m).Count + ", chosen " + PcMusicPlayer.Choices.Of(m.ToString()).Count);
                    return true;
                case "mode":
                {
                    var d = PcGameOptions.Find(PcMusicPlayer.OptionPrefix + a[2]);
                    Check(d != null, "music mode: there is a moment " + a[2]);
                    if (d != null) PcGameOptions.Set(PcMods.Game, d.Key, Array.FindIndex(d.Values, v => v.value == a[3]));
                    return true;
                }
                case "pick":
                    Check(PcMusicPlayer.Library.Find(a[3]) != null, "music pick: there is a track " + a[3]);
                    PcMusicPlayer.Choices.Toggle(MusicChoices.Target(a[2]), a[3]);
                    PcMusicPlayer.Changed();
                    return true;
                case "own":
                {
                    string dir = PcMusicPlayer.MakeOwnFolder(), from = a[3].Replace('|', ' ');
                    if (a[2] != "-") dir = System.IO.Path.Combine(dir, a[2].Replace('_', ' '));
                    System.IO.File.Copy(from, System.IO.Path.Combine(dir, System.IO.Path.GetFileName(from)), true);
                    PcMusicPlayer.Reload();
                    Log("music own: " + PcMusicPlayer.Library.All.Count + " tracks");
                    return true;
                }
                case "tabs": PcMenuScreen.TabsFit = int.Parse(a[2]); return true;
                case "folder": PcMusicScreen.FirstFolder = a[2].Replace('|', ' '); return true;
                case "remove":
                    PcMusicPlayer.Drop();
                    PcMusicImport.Delete(a[2]);
                    PcMusicPlayer.Reload();
                    Check(!PcMusicPlayer.Library.Games.Exists(g => g.Id == a[2]), "music remove: " + a[2] + " is gone");
                    return true;
                case "listed":
                    // music listed <s>: the game's own songs are in the library, by then
                    if (PcMusicPlayer.Listed != null && t < F(a[2])) return false;
                    Check(PcMusicPlayer.Library.Games.Exists(g => g.Id == OwnMusic.Id), "music listed: the game's own songs, after " + t.ToString("0") + " s");
                    return true;
                case "listing": Check(PcMusicPlayer.Listed != null, "music listing: the list is being made"); return true;
                case "importing":
                    // (between "import start" and "import <s>": the import is still at work here)
                    Check(musicImport != null && !musicImport.Finished, "music importing: at work" + (musicImport == null ? " (none)" : ""));
                    return true;
                case "import":
                {
                    string path = a[3].Replace('|', ' ');
                    if (musicImport == null)
                    {
                        var (source, game) = MusicSources.Recognise(path);
                        Check(game != null, "music import: a game is recognised in " + path);
                        if (game == null) return true;
                        musicImport = new PcMusicImport(source, game, path).Start();
                        PcMusicPlayer.Replace(musicImport);
                    }
                    if (a[2] == "start") return true;
                    if (!musicImport.Finished)
                    {
                        if (t >= F(a[2])) musicImport.Cancel();     // (too slow: it fails, but only when it has ended)
                        return false;
                    }
                    Check(musicImport.Finished && musicImport.Tracks > 0, "music import: " + musicImport.Name + ", " + musicImport.Tracks + " tracks, " + musicImport.Bytes / 1000000 + " MB, " + t.ToString("0") + " s " + musicImport.Problem);
                    musicImport = null;
                    PcMusicPlayer.Reload();
                    return true;
                }
                case "capture":
                    if (!musicCaptures) { musicCaptures = true; Log("music capture: " + AkSoundEngine.StartOutputCapture(a[2])); return false; }
                    if (t < F(a[3])) return false;
                    musicCaptures = false;
                    Log("music capture ends: " + AkSoundEngine.StopOutputCapture());
                    return true;
                case "name":
                {
                    // music name <text or none>: the song's name over the game (| for a blank)
                    string want = a[2].Replace('|', ' '), is_ = PcSongNotice.Showing;
                    bool right = want == "none" ? is_ == null : is_ != null && (want == "any" || is_.Contains(want));
                    if (!right && t < 5f) return false;
                    Check(right, "music name: " + want + " (" + (is_ ?? "nothing") + ")");
                    return true;
                }
                case "next": Check(PcMusicPlayer.Next(), "music next: another track"); return true;
                case "plays":
                {
                    // (up to 6 seconds: a track is opened and fades in)
                    var (key, level, loudest, problem) = PcMusicPlayer.Now(a[2]);
                    if (t == 0f) musicLoudest = 0f;
                    loudest = musicLoudest = Mathf.Max(musicLoudest, loudest);
                    bool original = a[3] == "original";
                    bool good = original ? key == null : key != null && (a[3] == "any" || key.StartsWith(a[3] + "/", StringComparison.Ordinal)) && (a.Length < 5 || key == a[3] + "/" + a[4]) && level > 0.5f && loudest > 0.01f;
                    if (!good && t < 6f) return false;
                    Check(good, "music plays: " + string.Join(" ", a, 2, a.Length - 2) + " (" + (key ?? "the game's own") + ", level " + level.ToString("0.00") + ", loudest " + loudest.ToString("0.000") + problem + ")");
                    return true;
                }
                case "silent": case "back":
                    if (PcMusicPlayer.OriginalOff != (a[1] == "silent") && t < 6f) return false;
                    Check(PcMusicPlayer.OriginalOff == (a[1] == "silent"), "music " + a[1] + ": the game's own music is " + (PcMusicPlayer.OriginalOff ? "off" : "on"));
                    return true;
            }
            Check(false, "music: no such command: " + a[1]);
            return true;
        }
    }
}
#endif
