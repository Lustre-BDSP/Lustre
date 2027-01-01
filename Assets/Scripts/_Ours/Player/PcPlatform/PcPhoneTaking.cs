#if !SWITCH
// PC platform layer, phones: takes the files a computer made into Lustre, one after the other, in any order: those that lie in the app's folder, and those
// chosen in Android's file chooser. The first page and the start menu's pages use it (PcFirstRun, PcMenuScreen); Look is called once a frame.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace PcPlatform
{
    public sealed class PcPhoneTaking
    {
        /// <summary>Why the last file was not taken; null after one that was.</summary>
        public string Problem;
        /// <summary>A file that is being copied into the folder, by its name; its size so far; it has not grown for a minute.</summary>
        public string Coming { get; private set; }
        public long Size { get; private set; }
        public bool Waits { get; private set; }
        /// <summary>The one that goes to its place just now.</summary>
        public PcPreparedFile Moving { get; private set; }
        public PcFilePicker.Request Picking { get; private set; }
        /// <summary>The chooser is open, a file is on its way, or more of the chosen ones wait for their turn: the page has to stay.</summary>
        public bool Busy => Moving != null || Picking != null || chosen.Count > 0 || held.Count > 0;
        /// <summary>The titles of what was taken.</summary>
        public readonly List<string> Taken = new List<string>();
        /// <summary>One of them came from Android's file chooser: what was chosen is still where it was.</summary>
        public bool Copied { get; private set; }
        /// <summary>Nothing lies in the folder that was not looked at, for a second.</summary>
        public bool Idle { get; private set; }
        /// <summary>Told before a file goes to its place (the songs of one that is replaced must not play).</summary>
        public Action<PcPreparedFile> Before;

        readonly bool again;                                            // also files that did not fit at an earlier start
        readonly HashSet<string> refused = new HashSet<string>();       // files there that do not fit, as they were: another one may still come
        readonly HashSet<string> stalled = new HashSet<string>();       // files that are not whole and did not grow: they do not hold up the others
        float lookAt, quietSince;
        string arriving;
        long arrived = -1;
        DateTime written;

        public PcPhoneTaking(bool again) { this.again = again; Clean(); }

        /// <summary>Where Android's file chooser puts its copy.</summary>
        public static string Picked => Path.Combine(PcPreparedFile.PhoneFolder, ".picked");

        /// <summary>A copy that never got to its place, because Lustre was closed: it is not found again, and may be gigabytes.</summary>
        public static void Clean()
        {
            try { if (Directory.Exists(Picked)) Directory.Delete(Picked, true); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { UnityEngine.Debug.LogWarning("[PcPhoneTaking] " + e.Message); }
        }

        static string Seen(FileInfo f) => f.FullName + "|" + f.Length + "|" + f.LastWriteTimeUtc.Ticks;

        /// <summary>Android's file chooser (several files at once; they are copied into the app's folder).</summary>
        public void Pick()
        {
            if (Busy) return;
            Problem = null;
            Picking = PcFilePicker.PickData("Choose a file made by Lustre");
            wrong.Clear();
        }

        void Refuse(string file)
        {
            var f = new FileInfo(file);
            if (!f.Exists) return;
            refused.Add(Seen(f));
            PcPreparedFile.Refuse(f);
        }

        string copy;                                                    // the chosen file that is on its way
        readonly Queue<string> chosen = new Queue<string>();            // the others that were chosen with it
        readonly List<string> wrong = new List<string>();               // what was wrong with some of them: told until all are through, and then
        readonly List<(string file, string why)> held = new List<(string, string)>();       // chosen ones that did not fit: another one of them may be what they need
        bool newer;                                                     // something was taken since those were looked at
        // (what was picked on Android is a copy of ours: it goes to its place, or away again)
        static void Forget(string picked) { try { File.Delete(picked); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { } }

        /// <summary>The player goes on although a file in the folder is not whole: the next start does not stop for it, unless it has grown.</summary>
        public void Leave()
        {
            if (Coming == null || !Waits) return;
            try { PcPreparedFile.Refuse(new FileInfo(Path.Combine(PcPreparedFile.PhoneFolder, Coming))); } catch (IOException) { }
        }

        void Take(string file)
        {
            var job = PcPreparedFile.Move(file, Before);
            Moving = job;
        }

        /// <summary>One step. The file that just went to its place (or did not: Problem), else null.</summary>
        public PcPreparedFile Look()
        {
            if (Moving != null)
            {
                if (!Moving.Done) return null;
                var done = Moving;
                Moving = null;
                Problem = done.Problem;
                if (Problem == null)
                {
                    newer = true;
                    refused.Clear();                                    // (one that did not fit before may fit now)
                    PcPreparedFile.RefuseNone();
                    Taken.Add(done.Title);
                    Copied |= done.Source == copy;
                    done.InPlaceOnPhone();
#if UNITY_ANDROID && !UNITY_EDITOR
                    // Moving a game can also move the selected update from the picker directory.
                    if (done.Companion is string companion && !File.Exists(companion))
                    {
                        for (int remaining = chosen.Count; remaining > 0; remaining--)
                        {
                            string file = chosen.Dequeue();
                            if (file != companion) chosen.Enqueue(file);
                        }
                        held.RemoveAll(item => item.file == companion);
                    }
#endif
                    UnityEngine.Debug.Log("[PcPhoneTaking] " + done.Title + " is in place" + (done.Later ? " from the next start on" : ""));
                }
                else
                {
                    UnityEngine.Debug.LogWarning("[PcPhoneTaking] " + done.Source + ": " + Problem);
#if UNITY_ANDROID && !UNITY_EDITOR
                    if (done.Source == copy) { wrong.Add(Problem); Forget(copy); } else
#endif
                    Refuse(done.Source);                                // (not tried again and again)
                }
                if (copy != null && wrong.Count > 0) Problem = string.Join("\n", wrong);
                copy = null;
                Idle = false;
                return done;
            }
            if (Picking != null)
            {
                if (!Picking.Done) return null;
                if (Picking.Path != null) foreach (string line in Picking.Path.Split('\n')) chosen.Enqueue(line);
                Problem = Picking.Problem;
                if (Problem != null) wrong.Add(Problem);
                Picking = null;
                newer = Idle = false;
                return null;
            }
            if (chosen.Count > 0)
            {
                string picked = chosen.Dequeue();
                string why = PcPreparedFile.Check(picked, out _);
                if (why == null) { copy = Path.GetFullPath(picked); Take(picked); return null; }
                held.Add((picked, why));
                return null;
            }
            if (held.Count > 0)
            {
                foreach (var (file, why) in held)
                {
                    if (newer) { chosen.Enqueue(file); continue; }
                    wrong.Add(why);
#if UNITY_ANDROID && !UNITY_EDITOR
                    Forget(file);
#endif
                }
                held.Clear();
                newer = false;
                if (wrong.Count > 0) Problem = string.Join("\n", wrong);
                return null;
            }
            InFolder();
            return null;
        }

        // A copy takes minutes, may stand still for a while (a cable, a cloud), and nothing tells when it is done: a file is looked at when it has
        // not changed for two seconds, and one that is not whole then is still coming, not damaged.
        void InFolder()
        {
            float now = Time.realtimeSinceStartup;
            if (now < lookAt) return;
            lookAt = now + 1f;
            bool Useless(FileInfo f) => refused.Contains(Seen(f)) || !again && PcPreparedFile.WasRefused(f);
            string found = PcPreparedFile.InFolder(PcPreparedFile.PhoneFolder, f => Useless(f) || stalled.Contains(Seen(f))) ?? PcPreparedFile.InFolder(PcPreparedFile.PhoneFolder, Useless);
            long size = -1;
            DateTime time = default;
            try { if (found != null) { var i = new FileInfo(found); size = i.Length; time = i.LastWriteTimeUtc; } }
            catch (IOException) { return; }
            if (found != arriving || size != arrived || time != written)
            {
                arriving = found; arrived = size; written = time; quietSince = now;
                if (found != null && !stalled.Contains(found + "|" + size + "|" + time.Ticks)) Problem = null;                                     // (one that does not fit stays named until another comes)
                Coming = found == null ? null : Path.GetFileName(found);
                Size = size;
                Waits = Idle = false;
                return;
            }
            if (found == null) { Idle = now - quietSince > 1; return; }
            if (now - quietSince < 2) return;
            if (PcPreparedFile.Partial(found))
            {
                stalled.Add(found + "|" + size + "|" + time.Ticks);                      // (Seen)
                Waits = now - quietSince > 60;
                lookAt = now + 3f;
                return;
            }
            Problem = PcPreparedFile.Check(found, out _);
            Coming = null;
            arriving = null;
            if (Problem == null) Take(found);
            else
            {
                UnityEngine.Debug.LogWarning("[PcPhoneTaking] " + found + ": " + Problem);
                Refuse(found);
            }
        }
    }
}
#endif
