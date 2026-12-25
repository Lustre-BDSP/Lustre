#if !SWITCH
// Multiplayer: the players a host has allowed or blocked (docs/MULTIPLAYER_SECURITY.md, "Host approval").
//
// A host is told when somebody joins for the first time, to verify them. When that
// player leaves and rejoins, the prompt is no longer necessary: allowed players are remembered until the host removes
// them (Multiplayer button in the X menu). A player is their id (MpIdentity: the SHA-256 of their public key), never a name or
// an address. <user dir>/multiplayer/known_players.txt, owner-only, one entry a line:
//   allow|block <64 hex id> <yyyy-mm-dd> <the name shown then, base64 of UTF-8>
// More words after the name belong to a newer Lustre: they stay with the entry. Any other line is not used, but it stays in the file. A file
// that could not be read is never written over. No IP addresses are kept.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace Udpr.Multiplayer
{
    public static class MpKnownPlayers
    {
        public const int MaxEntries = 500;

        public sealed class Entry
        {
            public string Id;           // 64 lower-case hex
            public bool Blocked;
            public string Date;         // yyyy-mm-dd
            public string Name;         // cleaned (MpText.Clean)
            internal string More = "";  // what follows it in the file
        }

        static Dictionary<string, Entry> entries;
        static readonly List<string> others = new List<string>();        // lines this version does not use
        static bool unread;                                              // the file is there and could not be read
        static string pathOverride;

        public static string FilePath => pathOverride ?? Path.Combine(PcPlatform.PcPaths.Multiplayer, "known_players.txt");

        /// <summary>(tests) Read another file instead, or null for the normal one.</summary>
        public static void UseFile(string path) { pathOverride = path; entries = null; }

        public static IReadOnlyCollection<Entry> All { get { Load(); return entries.Values; } }

        public static bool IsAllowed(string id) { Load(); return id != null && entries.TryGetValue(id, out var e) && !e.Blocked; }

        public static bool IsBlocked(string id) { Load(); return id != null && entries.TryGetValue(id, out var e) && e.Blocked; }

        /// <summary>What became of an Allow / Block.</summary>
        public enum Outcome
        {
            Saved,          // in the list and in the file
            NotSaved,       // in the list for this run only: the file could not be written (a block holds now; the file may still say "allow")
            Full            // not in the list: MaxEntries players are all blocked, nothing was changed
        }

        public static Outcome Allow(string id, string name) => Put(id, false, name);

        public static Outcome Block(string id, string name)
        {
            var o = Put(id, true, name);
            if (IsBlocked(id)) MpSession.Current?.RevokeBlockedMember(id);
            return o;
        }

        public static bool Remove(string id) => Remove(id, out _);

        /// <summary>Whether the player was in the list; saved = the file now says so too (false: it still has the old entry).</summary>
        public static bool Remove(string id, out bool saved)
        {
            saved = true;
            Load();
            if (id == null || !entries.Remove(id)) return false;
            saved = Save();
            return true;
        }

        static Outcome Put(string id, bool blocked, string name)
        {
            if (!MpIdentity.IsId(id)) throw new ArgumentException("not a player id");
            Load();
            if (!entries.ContainsKey(id) && entries.Count >= MaxEntries)
            {
                // full: the oldest allowed entry makes room (blocked ones are kept)
                Entry oldest = null;
                foreach (var e in entries.Values)
                    if (!e.Blocked && (oldest == null || string.CompareOrdinal(e.Date, oldest.Date) < 0)) oldest = e;
                if (oldest == null) { UnityEngine.Debug.LogWarning("[MpKnownPlayers] full of blocked players: " + id.Substring(0, 16) + " not saved"); return Outcome.Full; }
                entries.Remove(oldest.Id);
            }
            entries[id] = new Entry { Id = id, More = entries.TryGetValue(id, out var had) ? had.More : "", Blocked = blocked, Date = DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), Name = MpText.Clean(name, MpText.MaxName) };
            return Save() ? Outcome.Saved : Outcome.NotSaved;
        }

        static void Load()
        {
            if (entries != null) return;
            entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
            others.Clear();
            unread = false;
            string path = FilePath;
            if (!File.Exists(path)) return;
            int bad = 0;
            try
            {
                var info = new FileInfo(path);
                if (info.Length > 256 * 1024) { UnityEngine.Debug.LogWarning("[MpKnownPlayers] " + path + " is too large, not read"); unread = true; return; }
                foreach (var line in File.ReadAllLines(path, Encoding.UTF8))
                {
                    if (line.Length == 0 || line[0] == '#') continue;
                    var e = Parse(line);
                    if (e != null && (entries.Count < MaxEntries || entries.ContainsKey(e.Id))) { entries[e.Id] = e; continue; }
                    others.Add(line);
                    if (e == null) bad++;
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                unread = true;
                UnityEngine.Debug.LogWarning("[MpKnownPlayers] " + path + ": " + ex.Message);
            }
            if (bad > 0) UnityEngine.Debug.LogWarning("[MpKnownPlayers] " + bad + " line(s) not understood in " + path + " (kept as they are)");
        }

        static Entry Parse(string line)
        {
            var f = line.Split(' ');
            if (f.Length < 4) return null;
            if (f[0] != "allow" && f[0] != "block") return null;
            if (!MpIdentity.IsId(f[1])) return null;
            if (f[2].Length != 10 || !DateTime.TryParseExact(f[2], "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out _)) return null;
            string name;
            try
            {
                if (f[3].Length > 64) return null;
                name = MpText.Clean(Encoding.UTF8.GetString(Convert.FromBase64String(f[3])), MpText.MaxName);
            }
            catch (FormatException) { return null; }
            return new Entry { Id = f[1], Blocked = f[0] == "block", Date = f[2], Name = name, More = f.Length > 4 ? line.Substring(string.Join(" ", f, 0, 4).Length) : "" };
        }

        /// <summary>Whether the file was written (every change writes the whole list, so a later save also brings an earlier one that failed).</summary>
        static bool Save()
        {
            if (unread)
            {
                UnityEngine.Debug.LogWarning("[MpKnownPlayers] " + FilePath + " could not be read before: not written over");
                return false;
            }
            var sb = new StringBuilder("# Lustre multiplayer: players this host allowed or blocked (Multiplayer in the X menu)\n");
            foreach (var e in entries.Values)
                sb.Append(e.Blocked ? "block " : "allow ").Append(e.Id).Append(' ').Append(e.Date).Append(' ')
                  .Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(e.Name ?? ""))).Append(e.More).Append('\n');
            foreach (var line in others) sb.Append(line).Append('\n');
            try { PcPlatform.PcFileMode.WriteOwnerOnly(FilePath, sb.ToString()); return true; }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                UnityEngine.Debug.LogWarning("[MpKnownPlayers] could not save " + FilePath + ": " + ex.Message);
                return false;
            }
        }
    }
}
#endif
