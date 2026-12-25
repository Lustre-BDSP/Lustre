#if !SWITCH
// Multiplayer: the sessions this player joined, to join them again without a new code (docs/MULTIPLAYER_SECURITY.md, "Saved sessions").
//
// Every hosting has a new certificate, so an old join code never works again. What stays is the host's identity (MpIdentity). An entry is one host:
// its public key, learnt inside the encrypted connection after a join that worked, and the address and port used then. MpSession lets the host at
// that address prove the key before anything is sent to it. saves/Multiplayer/sessions.txt, owner-only, the last joined first:
//   version 1
//   session key=<type>:<public key> at=<address>:<port> date=<yyyy-mm-dd> fav=0|1 name=<session name> pw=-|asked|<salt>:<key>
// Key, name, salt and password key in base64 (the name as UTF-8). pw: no password, one that is not remembered, or the key made from it
// (MpHostSettings.KeyOf), never the text. Words and lines this version does not know stay. A newer Lustre's file, or one that cannot be opened, is
// neither used nor written over; a damaged one is put aside. No address or name of an entry goes into a log (rule 7).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Udpr.Multiplayer
{
    public static class MpSavedSessions
    {
        /// <summary>Sessions kept that are no favourites, and favourites.</summary>
        public const int MaxRecent = 10, MaxFavourites = 30;
        const int Version = 1;

        public sealed class Entry
        {
            public byte KeyType;
            public byte[] PublicKey;
            public string Id;                       // MpIdentity.IdOf(key)
            public string Address;                  // as MpJoinCode takes it
            public ushort Port;
            public string Date;                     // yyyy-mm-dd, the last join
            public bool Favourite;
            public string Name;                     // cleaned
            public bool AsksPassword;
            public byte[] PasswordSalt, PasswordKey;        // remembered, or null
            internal string More = "";
        }

        static List<Entry> entries;
        static readonly List<string> others = new List<string>();        // lines this version does not use
        static string kept;                                              // why the file there is not written over
        static string pathOverride;

        public static string FilePath => pathOverride ?? Path.Combine(PcPlatform.PcPaths.Multiplayer, "sessions.txt");

        /// <summary>(tests) Another file, or null for the normal one.</summary>
        public static void UseFile(string path) { pathOverride = path; entries = null; Problem = null; }

        /// <summary>For the player: why nothing can be saved or the last change was not, or null.</summary>
        public static string Problem { get; private set; }

        /// <summary>Favourites first, each part with the last joined first.</summary>
        public static List<Entry> All { get { Load(); return entries.OrderByDescending(e => e.Favourite).ToList(); } }

        public static Entry Find(string id) { Load(); return entries.Find(e => e.Id == id); }

        /// <summary>A join that worked: the host goes to the top, with the address it was found at. passwordKey is what let the player in (null: no
        /// password); it is kept when remember says so, or when it is the one that was remembered already.</summary>
        public static void Joined(byte keyType, byte[] publicKey, string address, ushort port, string name, byte[] salt, byte[] passwordKey, bool remember)
        {
            Reload();
            string id = MpIdentity.IdOf(keyType, publicKey);
            var e = entries.Find(x => x.Id == id) ?? new Entry { KeyType = keyType, PublicKey = publicKey, Id = id };
            entries.Remove(e);
            entries.Insert(0, e);
            e.Address = address.ToLowerInvariant();
            e.Port = port;
            e.Date = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            e.Name = MpText.Clean(name, MpHostSettings.MaxNameChars);
            e.AsksPassword = passwordKey != null;
            bool same = MpProtocol.FixedTimeEquals(e.PasswordKey, passwordKey) && MpProtocol.FixedTimeEquals(e.PasswordSalt, salt);
            if (!same)
            {
                bool keep = remember && passwordKey != null;
                e.PasswordSalt = keep ? salt : null;
                e.PasswordKey = keep ? passwordKey : null;
            }
            Save();
        }

        /// <summary>False: there are MaxFavourites already.</summary>
        public static bool SetFavourite(string id, bool on)
        {
            Reload();
            if (on && entries.Count(x => x.Favourite) >= MaxFavourites) return false;
            Change(id, e => e.Favourite = on);
            return true;
        }

        public static void SetAddress(string id, string address, ushort port) { Reload(); Change(id, e => { e.Address = address; e.Port = port; }); }

        /// <summary>The remembered password is no longer the host's, or there was none: asked for at the next join.</summary>
        public static void AskPassword(string id) { Reload(); Change(id, e => { e.AsksPassword = true; e.PasswordSalt = e.PasswordKey = null; }); }

        public static void Forget(string id) { Reload(); if (entries.RemoveAll(e => e.Id == id) > 0) Save(); }

        static void Change(string id, Action<Entry> change)
        {
            var e = entries.Find(x => x.Id == id);
            if (e == null) return;
            change(e);
            Save();
        }

        /// <summary>"address:port" as a player types it; what follows a slash (a whole join code) is left out.</summary>
        public static bool TryAddress(string text, out string address, out ushort port)
        {
            address = null; port = 0;
            text = (text ?? "").Trim().ToLowerInvariant();
            int slash = text.IndexOf('/');
            if (slash >= 0) text = text.Substring(0, slash);
            int colon = text.LastIndexOf(':');
            if (colon <= 0 || !ushort.TryParse(text.Substring(colon + 1), NumberStyles.None, CultureInfo.InvariantCulture, out port) || port < 1024 || port > 65533) return false;
            address = text.Substring(0, colon);
            return MpJoinCode.IsAddress(address);
        }

        // ------------------------------------------------------------------ the file

        // (before a change: another Lustre window may have written it since. A list that could not be saved stays as it is here)
        static void Reload() { if (Problem == null) entries = null; Load(); }

        static void Load()
        {
            if (entries != null) return;
            entries = new List<Entry>();
            others.Clear();
            kept = Problem = null;
            string path = FilePath;
            try
            {
                if (!File.Exists(path)) return;
                bool tooLong = new FileInfo(path).Length > 256 * 1024;                // (for this version: only its number is looked for)
                var lines = tooLong ? Start(path) : File.ReadAllLines(path, Encoding.UTF8);
                int first = Array.FindIndex(lines, l => l.Length > 0 && l[0] != '#');
                int version = first >= 0 && lines[first].StartsWith("version ", StringComparison.Ordinal) &&
                              int.TryParse(lines[first].Substring(8), NumberStyles.None, CultureInfo.InvariantCulture, out int v) ? v : 0;
                if (version > Version)
                {
                    kept = Problem = "A newer version of Lustre wrote your saved sessions. Please update Lustre.";
                    return;
                }
                if (version < 1 || tooLong)
                {
                    string aside = path + ".unread-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
                    File.Move(path, aside);
                    UnityEngine.Debug.LogWarning("[MpSavedSessions] the file is damaged: kept as " + Path.GetFileName(aside));
                    return;
                }
                int bad = 0;
                foreach (string line in lines.Skip(first + 1))
                {
                    if (line.Length == 0 || line[0] == '#') continue;
                    var e = Parse(line);
                    if (e == null) { others.Add(line); bad++; }
                    else if (!entries.Exists(x => x.Id == e.Id)) entries.Add(e);
                }
                if (bad > 0) UnityEngine.Debug.LogWarning("[MpSavedSessions] " + bad + " line(s) not understood (kept as they are)");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                kept = Problem = "Your saved sessions cannot be read, so none are added. Is the file open in another program?";
                UnityEngine.Debug.LogWarning("[MpSavedSessions] not read: " + e.GetType().Name);
            }
        }

        static string[] Start(string path)
        {
            using var file = new StreamReader(path, Encoding.UTF8);
            var text = new char[4096];
            return new string(text, 0, file.ReadBlock(text)).Split('\r', '\n');
        }

        static Entry Parse(string line)
        {
            var f = line.Split(' ');
            if (f[0] != "session") return null;
            var e = new Entry();
            var seen = new HashSet<string>();
            try
            {
                foreach (string word in f.Skip(1))
                {
                    int eq = word.IndexOf('=');
                    string k = eq < 0 ? "" : word.Substring(0, eq), v = word.Substring(eq + 1);
                    switch (k)
                    {
                        case "key":
                            var key = v.Split(':');
                            if (key.Length != 2 || !byte.TryParse(key[0], NumberStyles.None, CultureInfo.InvariantCulture, out e.KeyType)) return null;
                            e.PublicKey = Convert.FromBase64String(key[1]);
                            if (e.PublicKey.Length != MpIdentity.PublicKeyLength(e.KeyType)) return null;
                            e.Id = MpIdentity.IdOf(e.KeyType, e.PublicKey);
                            break;
                        case "at": if (!TryAddress(v, out e.Address, out e.Port)) return null; break;
                        case "date":
                            if (!DateTime.TryParseExact(v, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)) return null;
                            e.Date = v;
                            break;
                        case "fav": if (v != "0" && v != "1") return null; e.Favourite = v == "1"; break;
                        case "name": e.Name = MpText.Clean(Encoding.UTF8.GetString(Convert.FromBase64String(v)), MpHostSettings.MaxNameChars); break;
                        case "pw":
                            e.AsksPassword = v != "-";
                            if (v == "-" || v == "asked") break;
                            var pw = v.Split(':');
                            if (pw.Length != 2) return null;
                            e.PasswordSalt = Convert.FromBase64String(pw[0]);
                            e.PasswordKey = Convert.FromBase64String(pw[1]);
                            if (e.PasswordSalt.Length != MpProtocol.SaltSize || e.PasswordKey.Length != MpProtocol.MacSize) return null;
                            break;
                        default: e.More += " " + word; continue;
                    }
                    if (!seen.Add(k)) return null;
                }
            }
            catch (FormatException) { return null; }
            return seen.Count == 6 ? e : null;
        }

        static void Save()
        {
            foreach (var old in entries.Where(e => !e.Favourite).Skip(MaxRecent).ToList()) entries.Remove(old);
            if (kept != null) { Problem = kept; return; }
            var sb = new StringBuilder("# Lustre multiplayer: the sessions you joined (X menu > Multiplayer > Join). A remembered password is kept as a key made from it.\nversion ");
            sb.Append(Version).Append('\n');
            foreach (var e in entries)
                sb.Append("session key=").Append(e.KeyType).Append(':').Append(Convert.ToBase64String(e.PublicKey)).Append(" at=").Append(e.Address).Append(':').Append(e.Port)
                  .Append(" date=").Append(e.Date).Append(" fav=").Append(e.Favourite ? 1 : 0).Append(" name=").Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(e.Name ?? "")))
                  .Append(" pw=").Append(e.PasswordKey != null ? Convert.ToBase64String(e.PasswordSalt) + ":" + Convert.ToBase64String(e.PasswordKey) : e.AsksPassword ? "asked" : "-")
                  .Append(e.More).Append('\n');
            foreach (string line in others) sb.Append(line).Append('\n');
            try { PcPlatform.PcFileMode.WriteOwnerOnly(FilePath, sb.ToString()); Problem = null; }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Problem = "Your saved sessions could not be written. Make the Lustre folder writable to keep them.";
                UnityEngine.Debug.LogWarning("[MpSavedSessions] not saved: " + e.GetType().Name);
            }
        }
    }
}
#endif
