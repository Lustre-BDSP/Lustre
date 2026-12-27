#if !SWITCH
// Multiplayer: the host's settings and saved profiles of them (docs/MULTIPLAYER_SECURITY.md, "Profiles").
//
// Players can save multiplayer settings as profiles and load them again, at most 10.
// Everything is configured in the game, as the other options are: the Multiplayer menu (X menu,
// PcMultiplayerScreen) edits the current settings and saves / loads / renames / deletes up to 10 named profiles.
// <user dir>/multiplayer/profiles.txt, owner-only:
//   current <settings>                       (what the Multiplayer menu's Host page shows; saved when the page is left, and by hosting)
//   profile <name, base64 UTF-8> <settings>  (at most MaxProfiles)
//   settings = name=<base64> port=<n> lan=0|1 cheats=0|1 boosts=0|1 players=<2..16> pw=-|<salt base64>:<key base64>
// A password is never stored: only its salt and the PBKDF2-SHA256 key made from it (what the host checks joiners against), so
// the file gives nobody the password itself. Settings with a name this version does not know stay with their profile; a line it does not
// understand is not used, but it stays in the file. A file that could not be read is never written over.
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace Udpr.Multiplayer
{
    public sealed class MpHostSettings
    {
        public const int Pbkdf2Rounds = 100000;
        public const int MinPlayers = 2;
        public const int MaxNameChars = 24;

        public string Name = "";                // the session's name (LAN list); empty = the player's name
        public ushort Port = MpSession.DefaultPort;
        public bool Lan = true;
        public bool Cheats;
        public bool Boosts = true;
        public int MaxPlayers = 8;              // (uDPRE's random-join default; 2..16)
        public byte[] PasswordSalt, PasswordKey;
        string more = "";                       // " name=value" of a newer Lustre's settings, as read

        public bool HasPassword => PasswordKey != null;
        public MpRules.Policy Policy => new MpRules.Policy { Cheats = Cheats, Boosts = Boosts };

        /// <summary>A new password (its salt and key kept, never the text); null or empty = none.</summary>
        public void SetPassword(string password)
        {
            if (string.IsNullOrEmpty(password)) { PasswordSalt = PasswordKey = null; return; }
            PasswordSalt = new byte[MpProtocol.SaltSize];
            using (var r = RandomNumberGenerator.Create()) r.GetBytes(PasswordSalt);
            PasswordKey = KeyOf(password, PasswordSalt);
        }

        public static byte[] KeyOf(string password, byte[] salt)
        {
            using (var kdf = new Rfc2898DeriveBytes(password, salt, Pbkdf2Rounds, HashAlgorithmName.SHA256))
                return kdf.GetBytes(32);
        }

        public MpHostSettings Copy()
        {
            var c = (MpHostSettings)MemberwiseClone();
            c.PasswordSalt = (byte[])PasswordSalt?.Clone();
            c.PasswordKey = (byte[])PasswordKey?.Clone();
            return c;
        }

        public bool SameAs(MpHostSettings o) => o != null && Serialize() == o.Serialize();

        public string Serialize()
        {
            return "name=" + Convert.ToBase64String(Encoding.UTF8.GetBytes(Name ?? "")) + " port=" + Port + " lan=" + (Lan ? 1 : 0)
                + " cheats=" + (Cheats ? 1 : 0) + " boosts=" + (Boosts ? 1 : 0) + " players=" + MaxPlayers
                + " pw=" + (HasPassword ? Convert.ToBase64String(PasswordSalt) + ":" + Convert.ToBase64String(PasswordKey) : "-") + more;
        }

        /// <summary>The settings of exactly that form, or null.</summary>
        public static MpHostSettings Parse(string[] f, int from)
        {
            if (f.Length - from < 7) return null;
            var s = new MpHostSettings();
            var seen = new HashSet<string>();
            for (int i = from; i < f.Length; i++)
            {
                int eq = f[i].IndexOf('=');
                if (eq <= 0) return null;
                string k = f[i].Substring(0, eq), v = f[i].Substring(eq + 1);
                if (!seen.Add(k)) return null;
                try
                {
                    switch (k)
                    {
                        case "name":
                            if (v.Length > 200) return null;
                            s.Name = MpText.Clean(Encoding.UTF8.GetString(Convert.FromBase64String(v)), MaxNameChars);
                            break;
                        case "port": if (!ushort.TryParse(v, out s.Port) || s.Port < 1024 || s.Port > 65533) return null; break;
                        case "lan": if (v != "0" && v != "1") return null; s.Lan = v == "1"; break;
                        case "cheats": if (v != "0" && v != "1") return null; s.Cheats = v == "1"; break;
                        case "boosts": if (v != "0" && v != "1") return null; s.Boosts = v == "1"; break;
                        case "players":
                            if (!int.TryParse(v, out s.MaxPlayers) || s.MaxPlayers < MinPlayers || s.MaxPlayers > MpProtocol.MaxPlayers) return null;
                            break;
                        case "pw":
                            if (v == "-") break;
                            var parts = v.Split(':');
                            if (parts.Length != 2 || parts[0].Length > 64 || parts[1].Length > 64) return null;
                            s.PasswordSalt = Convert.FromBase64String(parts[0]);
                            s.PasswordKey = Convert.FromBase64String(parts[1]);
                            if (s.PasswordSalt.Length != MpProtocol.SaltSize || s.PasswordKey.Length != 32) return null;
                            break;
                        default: seen.Remove(k); s.more += " " + f[i]; break;
                    }
                }
                catch (FormatException) { return null; }
            }
            return seen.Count == 7 ? s : null;
        }
    }

    public static class MpProfiles
    {
        public const int MaxProfiles = 10;
        public const int MaxProfileName = 20;

        public sealed class Profile { public string Name; public MpHostSettings Settings; }

        static MpHostSettings current;
        static List<Profile> profiles;
        static readonly List<string> others = new List<string>();        // lines this version does not use
        static bool unread;                                              // the file is there and could not be read
        static string pathOverride;

        public static string FilePath => pathOverride ?? Path.Combine(PcPlatform.PcPaths.Multiplayer, "profiles.txt");

        /// <summary>(tests) Another file, or null for the normal one.</summary>
        public static void UseFile(string path) { pathOverride = path; profiles = null; current = null; SaveFailed = false; }

        /// <summary>The current settings (a copy: change it, then Save it).</summary>
        public static MpHostSettings Current { get { Load(); return current.Copy(); } }

        public static IReadOnlyList<Profile> All { get { Load(); return profiles; } }

        /// <summary>Whether the last write of profiles.txt failed (the changes made since are only in memory; any later change
        /// writes everything again).</summary>
        public static bool SaveFailed { get; private set; }

        /// <summary>Whether the last Add or Rename was undone because the file could not be written (reset at the start of each of
        /// them, so it never tells of an earlier operation: the name was fine, the player is told to fix the folder).</summary>
        public static bool LastChangeNotSaved { get; private set; }

        // (the name as it is saved and read back: Clean can leave a space at the end when the length limit cuts a word off)
        static string Canon(string name) => MpText.Clean(name, MaxProfileName).TrimEnd();

        public static void SaveCurrent(MpHostSettings s) { Load(); current = s.Copy(); Write(); }

        /// <summary>Saved as a new profile (false when there are MaxProfiles already, the name is empty / taken, or the file
        /// could not be written - then nothing was added; SaveFailed tells the last case).</summary>
        public static bool Add(string name, MpHostSettings s)
        {
            Load();
            LastChangeNotSaved = false;
            name = Canon(name);
            if (name.Length == 0 || profiles.Count >= MaxProfiles || profiles.Exists(p => p.Name == name)) return false;
            var added = new Profile { Name = name, Settings = s.Copy() };
            profiles.Add(added);
            if (Write()) return true;
            profiles.Remove(added);
            LastChangeNotSaved = true;
            return false;
        }

        public static void Overwrite(int index, MpHostSettings s) { Load(); if (index < 0 || index >= profiles.Count) return; profiles[index].Settings = s.Copy(); Write(); }

        /// <summary>Renamed (false when the name is empty / taken or the file could not be written - then the old name is kept).</summary>
        public static bool Rename(int index, string name)
        {
            Load();
            LastChangeNotSaved = false;
            name = Canon(name);
            if (index < 0 || index >= profiles.Count || name.Length == 0 || profiles.Exists(p => p.Name == name && p != profiles[index])) return false;
            string old = profiles[index].Name;
            profiles[index].Name = name;
            if (Write()) return true;
            profiles[index].Name = old;
            LastChangeNotSaved = true;
            return false;
        }

        public static void Delete(int index) { Load(); if (index < 0 || index >= profiles.Count) return; profiles.RemoveAt(index); Write(); }

        /// <summary>The profile's settings as the current ones (saved).</summary>
        public static MpHostSettings LoadProfile(int index)
        {
            Load();
            if (index < 0 || index >= profiles.Count) return Current;
            current = profiles[index].Settings.Copy();
            Write();
            return current.Copy();
        }

        static void Load()
        {
            if (profiles != null) return;
            profiles = new List<Profile>();
            current = new MpHostSettings();
            others.Clear();
            unread = false;
            string path = FilePath;
            if (!File.Exists(path)) return;
            int bad = 0;
            try
            {
                if (new FileInfo(path).Length > 64 * 1024) { UnityEngine.Debug.LogWarning("[MpProfiles] " + path + " is too large, not read"); unread = true; return; }
                foreach (var line in File.ReadAllLines(path, Encoding.UTF8))
                {
                    if (line.Length == 0 || line[0] == '#') continue;
                    var f = line.Split(' ');
                    if (f[0] == "current" && MpHostSettings.Parse(f, 1) is MpHostSettings c) { current = c; continue; }
                    if (f[0] == "profile" && f.Length > 2 && profiles.Count < MaxProfiles && f[1].Length <= 128)
                    {
                        var s = MpHostSettings.Parse(f, 2);
                        string name = null;
                        try { name = Canon(Encoding.UTF8.GetString(Convert.FromBase64String(f[1]))); } catch (FormatException) { }
                        if (s != null && !string.IsNullOrEmpty(name) && !profiles.Exists(p => p.Name == name)) { profiles.Add(new Profile { Name = name, Settings = s }); continue; }
                    }
                    others.Add(line);
                    bad++;
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                unread = true;
                UnityEngine.Debug.LogWarning("[MpProfiles] " + path + ": " + e.Message);
            }
            if (bad > 0) UnityEngine.Debug.LogWarning("[MpProfiles] " + bad + " line(s) not understood in " + path + " (kept as they are)");
        }

        static bool Write()
        {
            if (unread)
            {
                UnityEngine.Debug.LogWarning("[MpProfiles] " + FilePath + " could not be read before: not written over");
                SaveFailed = true;
                return false;
            }
            var sb = new StringBuilder("# Lustre multiplayer: the host's settings and saved profiles (X menu > Multiplayer). Passwords are not stored, only a key made from them.\n");
            sb.Append("current ").Append(current.Serialize()).Append('\n');
            foreach (var p in profiles)
                sb.Append("profile ").Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(p.Name))).Append(' ').Append(p.Settings.Serialize()).Append('\n');
            foreach (var line in others) sb.Append(line).Append('\n');
            try { PcPlatform.PcFileMode.WriteOwnerOnly(FilePath, sb.ToString()); SaveFailed = false; return true; }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                UnityEngine.Debug.LogWarning("[MpProfiles] could not save " + FilePath + ": " + e.Message);
                SaveFailed = true;
                return false;
            }
        }
    }
}
#endif
