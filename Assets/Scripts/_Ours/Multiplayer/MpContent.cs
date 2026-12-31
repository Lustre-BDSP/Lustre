#if !SWITCH
// Multiplayer: the game content players must share (docs/MULTIPLAYER_SECURITY.md, "Session rules").
//
// Players of a session must have the same mods loaded. The content is the game (Brilliant Diamond and
// Shining Pearl count as one, as in the original game: the same data), the game mod whose code runs (Luminescent ...) and every
// data mod in load order, each with its version. GameId is "vanilla" for the unmodded game, else a hash of that list; the host
// compares it at approval. The list itself (Manifest) goes to a joiner before connecting (MpCertService's info reply), so a
// mismatch can be shown as what differs.
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using PcPlatform;

namespace Udpr.Multiplayer
{
    public static class MpContent
    {
        public const int MaxParts = 16, MaxIdBytes = 32, MaxVersionBytes = 16;

        public struct Part
        {
            public string Id, Version;
            public override string ToString()
            {
                string name = NameOf(Id);
                return string.IsNullOrEmpty(Version) || name.EndsWith(Version, System.StringComparison.Ordinal) ? name : name + " " + Version;
            }
        }

        /// <summary>The game, its code mod and its data mods, in load order.</summary>
        public static List<Part> Manifest() => Build(true);

        // fit = ids and versions cut to what the wire carries (the list a joiner sees); not fit = whole (what GameId hashes, so
        // two versions that only differ past the cut stay two)
        static List<Part> Build(bool fit)
        {
            var r = new List<Part>();
            string game = PcMods.Game;
            // (Shining Pearl plays Brilliant Diamond's data: one game here)
            string id = game == PcMods.Pearl ? PcMods.Vanilla : PcMods.ModIdOf(game);
            r.Add(Make(id, VersionOf(id), fit));
            var code = PcMods.GameMod;
            if (code != null && code.Id != id) r.Add(Make(code.Id, code.Version, fit));
            foreach (var m in PcMods.DataModsOf(game))
                r.Add(Make(m.Id, m.Version, fit));
            // (the National Dex layer is made from each player's own games, so two players with the same mods can hold different tables.
            // That does not keep them apart here: what a battle or a trade needs is compared then, Pokemon by Pokemon - MpTeamCheck,
            // MpTrade.)
            return r;
        }

        static Part Make(string id, string version, bool fit)
            => fit ? new Part { Id = Fit(id, MaxIdBytes), Version = Fit(version, MaxVersionBytes) } : new Part { Id = id ?? "", Version = version ?? "" };

        /// <summary>"vanilla", or "m-" and 24 hex digits of the manifest's hash (of the whole ids and versions; the same text
        /// as before for any that fit the wire).</summary>
        public static string GameId => IdOf(Build(false));

        public static string IdOf(List<Part> parts)
        {
            if (parts.Count == 1 && parts[0].Id == PcMods.Vanilla) return PcMods.Vanilla;
            var sb = new StringBuilder();
            foreach (var p in parts) sb.Append(p.Id).Append('@').Append(p.Version ?? "").Append('+');
            using (var sha = SHA256.Create())
                return "m-" + MpIdentity.Hex(sha.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString()))).Substring(0, 24);
        }

        /// <summary>What differs, in words: "the host has X 2.1, you have X 2.0", "only the host has Y", "only you have Z".</summary>
        public static List<string> Differences(List<Part> host, List<Part> mine, bool hostCut)
        {
            var r = new List<string>();
            var h = new Dictionary<string, string>();
            foreach (var p in host) h[p.Id] = p.Version ?? "";
            var m = new Dictionary<string, string>();
            foreach (var p in mine) m[p.Id] = p.Version ?? "";
            foreach (var p in host)
            {
                if (!m.TryGetValue(p.Id, out var v)) r.Add(PcStartMenuWords.W("Only the host has {0}", p));
                else if (v != (p.Version ?? "")) r.Add(PcStartMenuWords.W("The host has {0}, you have {1}", p, new Part { Id = p.Id, Version = v }));
            }
            // (a host list the wire cut short cannot say what the host lacks)
            if (!hostCut) foreach (var p in mine) if (!h.ContainsKey(p.Id)) r.Add(PcStartMenuWords.W("Only you have {0}", p));
            if (hostCut) r.Add(PcStartMenuWords.W("The host's list is too long to show all of it"));
            else if (r.Count == 0)
            {
                bool same = host.Count == mine.Count;
                for (int i = 0; same && i < host.Count; i++) same = host[i].Id == mine[i].Id && (host[i].Version ?? "") == (mine[i].Version ?? "");
                r.Add(PcStartMenuWords.W(same ? "A mod's name or version is too long to compare here" : "The same mods, in another order"));
            }
            return r;
        }

        // a game or mod as the menus call it (the ids are Lustre's own); the id of a mod only the other player has
        static string NameOf(string id)
        {
            if (id == PcMods.Vanilla) return PcStartMenuWords.W("Brilliant Diamond") + " / " + PcStartMenuWords.W("Shining Pearl");
            if (id == PcConvert.DataPlaces.NationalId) return PcConvert.DataPlaces.National;
            if (id == "luminescent") return "Luminescent Platinum";
            string title = PcMods.Installed.Find(m => m.Id == id)?.Title;
            return string.IsNullOrEmpty(title) ? id : title;
        }

        static string VersionOf(string id) => id == PcMods.Vanilla ? "" : PcMods.Installed.Find(m => m.Id == id)?.Version ?? "";

        // (an id or version longer than the wire allows is cut, whole characters: both sides cut the same way)
        static string Fit(string s, int maxBytes)
        {
            s = s ?? "";
            while (Encoding.UTF8.GetByteCount(s) > maxBytes) s = s.Substring(0, s.Length - 1);
            return s;
        }

        public static void Write(MpWriter w, List<Part> parts)
        {
            int n = System.Math.Min(parts.Count, MaxParts);
            w.U8(n | (parts.Count > MaxParts ? 0x80 : 0));
            for (int i = 0; i < n; i++) w.Utf8(parts[i].Id, MaxIdBytes).Utf8(parts[i].Version, MaxVersionBytes);
        }

        /// <summary>The list (more = it had more parts than the wire carries; GameId still tells the whole).</summary>
        public static bool Read(MpReader r, out List<Part> parts, out bool more)
        {
            parts = null; more = false;
            if (!r.U8(out var n)) return false;
            more = (n & 0x80) != 0;
            n &= 0x7F;
            if (n > MaxParts) return false;
            parts = new List<Part>(n);
            for (int i = 0; i < n; i++)
            {
                if (!r.Utf8(MaxIdBytes, out var id) || !r.Utf8(MaxVersionBytes, out var v)) return false;
                parts.Add(new Part { Id = MpText.Clean(id, MaxIdBytes), Version = MpText.Clean(v, MaxVersionBytes) });
            }
            return true;
        }
    }
}
#endif
