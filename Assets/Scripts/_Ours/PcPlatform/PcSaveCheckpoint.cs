#if !SWITCH
// PC platform layer: automatic save checkpoints for play-testing.
//
// Every save the game COMMITS is copied aside as a restorable checkpoint: manual saves (the report window), autosaves and event
// saves all end in Dpr.NX.SaveSystem.Save -> nn.fs.FileSystem.Commit, which reaches PcFs.Commit on the save thread after
// SaveData.bin / Backup.bin are written and closed. The save folder's files are copied to
//   <project>/../work/saves/<NNNNN>_<yyyyMMdd-HHmmss>_<kind>_<zone>/   + info.json
// kind = "auto" while PlayerWork's autosave coroutine runs, else "save"; "-scripted" when the play driver loaded an input script.
// While Play mode runs, <checkpoints>/.playing exists (removed when the last running player ends; each player also keeps its own
// .playing-<pid>), so a tool that loads a checkpoint
// can tell that the game is running and leave its save files alone.
// OPT-IN (upstream uDPR 049342dbe6): only a work/saves folder holding the file
// `.checkpoints` turns checkpoints on, and nothing creates that folder. Before, any work/saves up to four folders above the
// player got a copy of every save (upstream issue #1: C:\Users\<user>\work\saves).
using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace PcPlatform
{
    public static class PcSaveCheckpoint
    {
        public static bool Enabled = true;

        // Gregorian, whatever the Windows locale: the th-TH culture formats DateTime in the Buddhist calendar (2026 -> 2569).
        static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;
        static readonly object gate = new object();
        static readonly Regex numbered = new Regex(@"^([0-9]{5,9})_");
        const string OptInFile = ".checkpoints";
        static string _dir;

        // <project>/../work/saves - the editor's working directory is the project folder. A player build has no project folder: the
        // first opted-in work/saves found walking up from the folder that holds the executable (<workspace>/build/<name>/Lustre.exe), or
        // null = checkpoints off.
        public static string Dir
        {
            get
            {
                if (_dir == null)
                {
                    if (Application.isEditor)
                    {
                        string c = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "..", "work", "saves"));
                        _dir = OptedIn(c) ? c : null;
                    }
                    else
                        _dir = FindWorkspaceSaves();
                }
                return _dir;
            }
        }

        static bool OptedIn(string saves) { return File.Exists(Path.Combine(saves, OptInFile)); }

        static string FindWorkspaceSaves()
        {
            var d = new DirectoryInfo(Path.GetDirectoryName(Application.dataPath));
            for (int i = 0; d != null && i < 4; i++, d = d.Parent)
            {
                string c = Path.Combine(d.FullName, "work", "saves");
                if (OptedIn(c))
                    return c;
            }
            return null;
        }

        static string PlayingMarker { get { return Path.Combine(Dir, ".playing"); } }

        // each running player also leaves .playing-<pid>; .playing goes only when no other live player still has one
        static string OwnMarker { get { return PlayingMarker + "-" + System.Diagnostics.Process.GetCurrentProcess().Id.ToString(Inv); } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void MarkPlaying()
        {
            if (Dir == null)
            {
                Enabled = false;
                PcConfig.Log("save checkpoints: off (a development tool: a work/saves folder holding a " + OptInFile + " file turns it on)");
                return;
            }
            try
            {
                Directory.CreateDirectory(Dir);
                string stamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", Inv) + " pid " +
                    System.Diagnostics.Process.GetCurrentProcess().Id;
                File.WriteAllText(OwnMarker, stamp);
                File.WriteAllText(PlayingMarker, stamp);
                Application.quitting += ClearPlaying;
                PcConfig.Log("save checkpoints: every committed save is copied to " + Dir);
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[PcPlatform] save checkpoints disabled: " + e.Message);
                Enabled = false;
            }
        }

        static void ClearPlaying()
        {
            try
            {
                File.Delete(OwnMarker);
                foreach (var f in Directory.GetFiles(Dir, ".playing-*"))
                    if (int.TryParse(Path.GetFileName(f).Substring(".playing-".Length), System.Globalization.NumberStyles.None, Inv, out int pid)
                        && Alive(pid))
                        return;         // another player still runs on this workspace: the marker stays
                File.Delete(PlayingMarker);
            }
            catch (Exception)
            {
            }
        }

        static bool Alive(int pid)
        {
            try
            {
                using (var p = System.Diagnostics.Process.GetProcessById(pid))
                    return !p.HasExited;
            }
            catch (Exception)
            {
                return false;           // (not running: a crashed player's leftover)
            }
        }

        // Called by PcFs.Commit (the game's save thread) once a save mount is flushed. Never throws: a failed copy must not fail the
        // game's save.
        public static void Snapshot(string saveRoot)
        {
            if (!Enabled)
                return;
            try
            {
                lock (gate)
                {
                    string kind = AutoSaveRunning() ? "auto" : "save";
                    if (PcInput.Scripted)
                        kind += "-scripted";
                    int zoneId;
                    string zone = Zone(out zoneId);
                    DateTime now = DateTime.Now;
                    // copied into a staging folder first (its name is not a checkpoint's; this process's own, so another player on
                    // the workspace never touches it), published by one rename once complete. The number is chosen at the rename:
                    // a number another player published meanwhile is skipped (the rename does not replace a checkpoint)
                    string stage = Path.Combine(Dir, ".part-" + System.Diagnostics.Process.GetCurrentProcess().Id.ToString(Inv));
                    string name = null;
                    try
                    {
                        if (Directory.Exists(stage))
                            Directory.Delete(stage, true);
                        Directory.CreateDirectory(stage);
                        long bytes = 0;
                        foreach (var file in Directory.GetFiles(saveRoot))
                        {
                            File.Copy(file, Path.Combine(stage, Path.GetFileName(file)), true);
                            bytes += new FileInfo(file).Length;
                        }
                        for (int attempt = 0; ; attempt++)
                        {
                            int seq = NextSequence();
                            name = seq.ToString("00000", Inv) + "_" + now.ToString("yyyyMMdd-HHmmss", Inv) + "_" + kind + "_" + zone;
                            string final = Path.Combine(Dir, name);
                            File.WriteAllText(Path.Combine(stage, "info.json"), Info(seq, now, kind, zone, zoneId, bytes), new UTF8Encoding(false));
                            try
                            {
                                if (!Directory.Exists(final))
                                {
                                    Directory.Move(stage, final);
                                    break;
                                }
                            }
                            catch (IOException) when (attempt < 9 && Directory.Exists(final) && Directory.Exists(stage))
                            {
                            }
                            if (attempt >= 9)
                                throw new IOException("no free checkpoint number for " + name);
                        }
                    }
                    catch (Exception)
                    {
                        try { Directory.Delete(stage, true); } catch (Exception) { }
                        throw;
                    }
                    PcConfig.Log("save checkpoint " + name);
                }
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[PcPlatform] save checkpoint failed: " + e);
            }
        }

        static bool AutoSaveRunning()
        {
            try
            {
                return PlayerWork.IsAutoSaveSystemBusy();
            }
            catch (Exception)
            {
                return false;
            }
        }

        static string Zone(out int zoneId)
        {
            zoneId = -1;
            try
            {
                ZoneID z = PlayerWork.zoneID;
                zoneId = (int)z;
                return Enum.IsDefined(typeof(ZoneID), z) ? z.ToString() : "zone" + zoneId;
            }
            catch (Exception)
            {
                return "unknown";
            }
        }

        // Highest number in the folder + 1, re-read every time (other copies may have been added).
        static int NextSequence()
        {
            int next = 1;
            if (Directory.Exists(Dir))
            {
                foreach (var d in Directory.GetDirectories(Dir))
                {
                    var m = numbered.Match(Path.GetFileName(d));
                    if (m.Success)
                        next = Math.Max(next, int.Parse(m.Groups[1].Value) + 1);
                }
            }
            return next;
        }

        static string Info(int seq, DateTime now, string kind, string zone, int zoneId, long bytes)
        {
            string player = "", rival = "";
            int badges = -1;
            try
            {
                player = PlayerWork.userName ?? "";
                rival = PlayerWork.rivalName ?? "";
                badges = 0;
                for (int b = PlayerWork.badge; b != 0; b &= b - 1)
                    badges++;
            }
            catch (Exception)
            {
            }
            var sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"number\": ").Append(seq).Append(",\n");
            sb.Append("  \"time\": \"").Append(now.ToString("yyyy-MM-dd HH:mm:ss", Inv)).Append("\",\n");
            sb.Append("  \"kind\": \"").Append(kind).Append("\",\n");
            sb.Append("  \"zone\": \"").Append(zone).Append("\",\n");
            sb.Append("  \"zoneId\": ").Append(zoneId).Append(",\n");
            sb.Append("  \"player\": \"").Append(Escape(player)).Append("\",\n");
            sb.Append("  \"rival\": \"").Append(Escape(rival)).Append("\",\n");
            sb.Append("  \"badges\": ").Append(badges).Append(",\n");
            sb.Append("  \"bytes\": ").Append(bytes).Append("\n");
            sb.Append("}\n");
            return sb.ToString();
        }

        static string Escape(string s)
        {
            var sb = new StringBuilder();
            foreach (char c in s)
            {
                if (c == '"' || c == '\\')
                    sb.Append('\\').Append(c);
                else if (c < ' ')
                    sb.Append("\\u").Append(((int)c).ToString("x4"));
                else
                    sb.Append(c);
            }
            return sb.ToString();
        }
    }
}
#endif
