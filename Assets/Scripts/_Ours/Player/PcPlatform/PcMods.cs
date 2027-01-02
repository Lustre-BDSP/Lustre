#if !SWITCH
// PC platform layer: the installed mods and the game chosen at start.
//
// Mods are imported from their Switch download (.zip or folder) by PcConvert.ModImport, each a layer laid out like the converted game
// data (AssetAssistant/, Audio/, Movie/) with Lustre/mod.json. A game mod and the National Dex become data files beside the game's
// (data/Luminescent Platinum.lustre), other mods a folder in mods/. Two kinds:
//   a game mod  - its code is compiled into the player (Luminescent Platinum 2.2F: the Lumi module, Lumi.LumiMode). While one
//                 is installed the start menu (PcStartMenu) offers Brilliant Diamond or the mod. The choice is
//                 remembered (settings.ini game=); --game <id> starts one without the menu, start_menu=0 starts the last.
//   a data mod  - romfs only (textures, text, models); it belongs to one game (vanilla or a game mod, mod.json "base") and is
//                 used whenever that game is played, the latest import on top.
// The game's file readers ask Resolve(path) for every file under the data folder: the first layer that has the file wins
// (the active data mods newest first, then the game mod, then the game itself). A game mod keeps its own saves:
// saves/<its title>/ (settings stay shared). A development player carrying the game's bundles itself
// (PcData.BuiltIn) uses no mods: its bundles are built by the editor (other path IDs than the converted ones mods refer to).
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcPlatform
{
    public static class PcMods
    {
        public const string Vanilla = "vanilla";
        /// <summary>Shining Pearl: the game data's other edition (PcEdition), played like Brilliant Diamond with its own saves.</summary>
        public const string Pearl = "pearl";

        /// <summary>A game mod on Shining Pearl: "<mod id>@pearl" (Luminescent Platinum's Shining Pearl release).</summary>
        public const string OnPearl = "@pearl";

        /// <summary>The game whose data mods a game uses: Shining Pearl's are Brilliant Diamond's (the same files), a game mod's on
        /// Shining Pearl the mod's.</summary>
        public static string DataBase(string gameId) => gameId == Pearl ? Vanilla : OverhaulOf(gameId)?.Base ?? ModIdOf(gameId);

        /// <summary>The game mod's id of a game id ("luminescent@pearl" -> "luminescent").</summary>
        public static string ModIdOf(string gameId) =>
            gameId != null && gameId.EndsWith(OnPearl, StringComparison.Ordinal) ? gameId.Substring(0, gameId.Length - OnPearl.Length) : gameId;

        /// <summary>The game is played on Shining Pearl.</summary>
        public static bool IsPearl(string gameId) => gameId == Pearl || (gameId != null && gameId.EndsWith(OnPearl, StringComparison.Ordinal));

        /// <summary>A game's folder in saves/: the one it had before (PcFolder), at first its title. The same for the whole run.</summary>
        public static string SaveDirOf(string gameId) => Path.Combine(PcPaths.Saves, PcFolder.SaveFolder(PcPaths.Saves, gameId, SaveTitle(gameId)));

        /// <summary>The title a game's save folder gets, null for a mod that is not installed (a game mod played on Shining Pearl: "<title> (Shining Pearl)").</summary>
        internal static string SaveTitle(string gameId)
        {
            string title = gameId == Vanilla ? PcData.BrilliantDiamond : gameId == Pearl ? PcData.ShiningPearl : Installed.Find(m => m.Id == ModIdOf(gameId))?.Title;
            return title != null && gameId.EndsWith(OnPearl, StringComparison.Ordinal) ? title + " (" + PcData.ShiningPearl + ")" : title;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void PlugIn()
        {
            PcFolder.Titles = () =>
            {
                var titles = new List<string> { PcData.BrilliantDiamond, PcData.ShiningPearl };
                foreach (var m in Installed)
                    if (m.Code != null || m.Overhaul) { titles.Add(SaveTitle(m.Id)); titles.Add(SaveTitle(m.Id + OnPearl)); }
                return titles;
            };
            PcConvert.ModImport.CameFrom = KeepSource;
        }

        // Where a mod was imported from, so that a later version can bring it up to date by itself (docs/UPDATES.md): mod_source_<id>=<path>, in
        // settings.ini only, never in the mod's files, which may be given to somebody else. Below the Lustre folder without that folder's own path.
        const string SourceKey = "mod_source_";

        internal static void KeepSource(string id, string path)
        {
            if (PcTarget.Other) return;                         // (made for a phone: from what is known already)
            if (PcPickedCopy.IsCopy(path)) return;              // (Android's working copy goes after the import)
            path = Path.GetFullPath(path);
            string root = Path.GetFullPath(PcPaths.UserDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (path.StartsWith(root, StringComparison.Ordinal)) path = path.Substring(root.Length);
            if (path.IndexOfAny(new[] { '\n', '\r' }) < 0) PcSettingsIni.Set("# where the mods were imported from (on this computer only)", SourceKey + id + "=" + path);
        }

        /// <summary>Where the mod was imported from (KeepSource), or null. It need not be there any more.</summary>
        internal static string SourceOf(string id) =>
            PcSettingsIni.Get(SourceKey + id) is { Length: > 0 } path ? Path.Combine(Path.GetFullPath(PcPaths.UserDir), path) : null;

        public sealed class Mod
        {
            public string Id, Title, Version, Code, Base, Dir, ExefsSha1;
            /// <summary>A game mod's editions ("bd", "sp"): its imports' (mod.json "editions"; before it: its code's).</summary>
            public List<string> Editions = new List<string>();
            /// <summary>A per-base build ("Dechibified Platinum - Coronet 1.2", ModImport.BuildOf): the mod it is a build of and
            /// the mod it goes on (null: none). Null for any other mod.</summary>
            public string Family, Needs;
            /// <summary>It came with replaceable characters (mod.json "characters"; imports before it: a Dechibified Platinum
            /// title) - the start menu's Characters page (PcCharacters).</summary>
            public bool Characters;
            public long Order;
            /// <summary>The order it was imported with, which tells one import of it from the next.</summary>
            internal long Imported;
            /// <summary>It came with code (exefs) the player does not have: only its data is used.</summary>
            public bool CodeLeftOut => Code == null && ExefsSha1 != null;
            public List<string> Warnings = new List<string>();
            public string Label => string.IsNullOrEmpty(Version) ? Title : Title + " " + Version;
            /// <summary>A data mod that replaces its game mod's story and game data (OverhaulTitles): played as a game of its own,
            /// with its own saves, not layered under that game mod's other games.</summary>
            public bool Overhaul => Code == null && Array.IndexOf(OverhaulTitles, Title) >= 0;
        }

        // Overhauls: mods that need saves of their own.
        // Coronet Platinum and Reformed Platinum ship their own story scripts (Dpr/ev_script), game data (masterdatas,
        // gamesettings) and Pokemon data (Pml/personal_masterdatas) over Luminescent's - a save made with one does not fit plain
        // Luminescent or the other. The visual mods (Dechibified, Lumi Resaturated) change no such file.
        static readonly string[] OverhaulTitles = { "Coronet Platinum", "Reformed Platinum" };

        /// <summary>The overhaul a game id names (Coronet / Reformed Platinum), null for any other game.</summary>
        public static Mod OverhaulOf(string gameId) => Installed.Find(m => m.Overhaul && m.Id == gameId);

        static List<Mod> installed;

        /// <summary>Every imported mod, oldest import first.</summary>
        public static List<Mod> Installed
        {
            get
            {
                if (installed == null)
                    installed = Scan();
                return installed;
            }
        }

        /// <summary>The game mods that are on.</summary>
        public static List<Mod> Games => Installed.FindAll(m => m.Code != null && IsOn(m));

        /// <summary>The games the start menu offers besides Brilliant Diamond / Shining Pearl: the game mods that are on, then the
        /// overhauls that are on and whose game mod is.</summary>
        public static List<Mod> Playable
        {
            get
            {
                var l = Games;
                foreach (var m in Installed)
                    if (m.Overhaul && IsOn(m) && l.Exists(g => g.Id == m.Base)) l.Add(m);
                return l;
            }
        }

        // ---- on / off (settings.ini mods_off=<id>,<id>; the start menu's Mods page)
        static HashSet<string> off;

        static HashSet<string> Off
        {
            get
            {
                if (off == null)
                {
                    off = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var id in (PcSettingsIni.Get("mods_off") ?? "").Split(','))
                        if (id.Trim().Length > 0) off.Add(id.Trim());
                }
                return off;
            }
        }

        public static bool IsOn(Mod m) => m != null && !Off.Contains(m.Id);

        public static void SetOn(Mod m, bool on)
        {
            if (m == null || IsOn(m) == on) return;
            if (on) Off.Remove(m.Id); else Off.Add(m.Id);
            var ids = new List<string>(Off);
            ids.Sort(StringComparer.Ordinal);
            PcSettingsIni.Set("# mods that are installed but off (the start menu's Mods page)", "mods_off=" + string.Join(",", ids));
            Log(m.Id + (on ? " on" : " off"));
        }

        /// <summary>Deletes an imported mod (its folder or data file; its download is untouched and can be imported again). It is off the list at
        /// once; files the running game has open go at the next start (InPlace).</summary>
        public static void Delete(Mod m)
        {
            if (m == null) return;
            try
            {
                string small = PcConvert.PackUpdate.Of(m.Dir);                  // (a computer's small file beside it)
                Log("deleted " + m.Id + (PcConvert.InPlace.Delete(m.Dir) ? "" : " (in use: its files go at the next start)"));
                if (small != null) PcConvert.InPlace.Delete(small);
            }
            catch (Exception e) { Log("could not delete " + m.Id + ": " + e.Message); }
            if (Off.Remove(m.Id))
            {
                var ids = new List<string>(Off);
                PcSettingsIni.Set(null, "mods_off=" + string.Join(",", ids));
            }
            if (PcSettingsIni.Get("game") == m.Id) Remember(Vanilla);
            PcSettingsIni.Remove(SourceKey + m.Id);
            Rescan();
        }

        /// <summary>The mods in use with a game: its data mods that are on, latest import first (then the game mod itself).</summary>
        public static List<Mod> DataModsOf(string gameId)
        {
            string b = DataBase(gameId);
            var l = Installed.FindAll(m => m.Code == null && !m.Overhaul && m.Base == b && IsOn(m) && NotUsedWhy(m, gameId) == null);
            l.Reverse();
            var ov = OverhaulOf(gameId);
            if (ov != null) l.Add(ov);                  // (the lowest data mod: over its game mod, under the visual ones)
            return l;
        }

        // a per-base build's "needs" (Dechibified Platinum - Coronet 1.2 needs Coronet Platinum): an overhaul is met when it is the
        // game played, any other mod when it is on
        static bool Met(string needs, string gameId)
        {
            var n = Installed.Find(x => x.Id == needs);
            return n != null && (n.Overhaul ? gameId == n.Id : IsOn(n));
        }

        /// <summary>Why a data mod that is on is left out, null when it is used. Mods published once per base (Dechibified
        /// Platinum: Lumi 2.2F, Coronet 1.2, Reformed 1.1, Base BDSP) go one build at a time: a build made for another mod
        /// (Coronet / Reformed Platinum) needs that mod on, and of the builds left the one made for a mod wins over the plain
        /// one (both on with Coronet Platinum on: the Coronet build), then the latest import. Two builds layered would mix
        /// one base's models over another's - the chibi / wrong-model bugs Dechibified's players report.</summary>
        public static string NotUsedWhy(Mod m, string gameId = null)
        {
            // The generated personal and catalog rows are indexed against Luminescent.
            // Also protect installations reassigned by an older menu.
            if (m?.Id is "lustre-national-dex" or "lustre-mega")
            {
                if (m.Base != "luminescent") return "requires Luminescent Platinum";
                // An older standalone import may still be enabled. Its row
                // indices are incompatible even if it sits below the new layer.
                if (m.Id == "lustre-mega" && Installed.Exists(x =>
                    x.Id == "lustre-national-dex" && x.Base == m.Base && IsOn(x)))
                    return "superseded by National Dex";
            }
            if (m == null || m.Code != null || m.Family == null) return null;
            gameId = gameId ?? Game;
            if (m.Needs != null && !Met(m.Needs, gameId)) return "needs " + m.Needs;
            Mod best = null;
            foreach (var x in Installed)            // (oldest import first: a later one of equal rank wins)
            {
                if (x.Code != null || x.Base != m.Base || x.Family != m.Family || !IsOn(x)) continue;
                if (x.Needs != null && !Met(x.Needs, gameId)) continue;
                if (best == null || (x.Needs != null) || best.Needs == null) best = x;
            }
            return best == null || best == m ? null : "instead: " + best.Id;
        }

        /// <summary>The data mods of `gameId` (on or off) in the order they are layered: the one used first on top.</summary>
        public static List<Mod> DataModsInOrder(string gameId)
        {
            var l = Installed.FindAll(m => m.Code == null && m.Base == gameId);
            l.Reverse();
            return l;
        }

        /// <summary>Moves a data mod one place up (-1: used before the one above it) or down (+1) among its game's data mods.
        /// The start menu's Mods page; it takes effect when the game starts (Play starts it again if it is loaded).</summary>
        public static bool Move(Mod m, int dir)
        {
            if (m == null || m.Code != null) return false;
            var l = DataModsInOrder(m.Base);
            int i = l.FindIndex(x => x.Id == m.Id), k = i + dir;
            if (i < 0 || k < 0 || k >= l.Count) return false;
            var o = l[k];
            long a = m.Order, b = o.Order;
            if (a == b) { if (dir < 0) a = b + 1; else a = b - 1; }       // (equal orders: imports within the same tick)
            else { long t = a; a = b; b = t; }
            if (!Change((m, a, m.Base), (o, b, o.Base))) return false;
            Log("moved " + m.Id + (dir < 0 ? " up" : " down") + " (with " + o.Id + ")");
            Rescan();
            return true;
        }

        /// <summary>Gives a data mod to another game (vanilla or a game mod's id); it goes on top of that game's data mods.</summary>
        public static bool SetBase(Mod m, string gameId)
        {
            if (m == null || m.Code != null || string.IsNullOrEmpty(gameId) || m.Base == gameId) return false;
            if (m.Id == "lustre-national-dex" && gameId != "luminescent") return false;
            long top = DateTime.UtcNow.Ticks;
            foreach (var x in Installed) top = Math.Max(top, x.Order + 1);
            if (!Change((m, top, gameId))) return false;
            Log(m.Id + " is now for " + gameId);
            Rescan();
            return true;
        }

        /// <summary>The note a mod gets when its shaders come from another shader writer than this player's (PcMods.ShadersStale).</summary>
        public const string ReimportForShaders = "Its shaders were converted by an older shader converter: import the mod again to update them.";
        /// <summary>The note instead when that older converter also left some of the mod's shaders out (mod.json "shader_failures",
        /// shaders-6): this player's converter may convert them.</summary>
        public const string ReimportForShaderFailures = "Some of its shaders could not be converted by the shader converter it was imported with: import the mod again, this player's converter may convert them.";

        /// <summary>The lines on what the shader writer left out of the mod (mod.json "shader_failures"), none for older imports.</summary>
        internal static int ShaderFailures(Dictionary<string, object> j) =>
            j.TryGetValue("shader_failures", out var f) && f is List<object> fl ? fl.Count : 0;

        /// <summary>A mod whose Shader objects were converted by another writer than the one this player registers (mod.json
        /// "shaders" / "shader_objects"; an import before they were recorded counts as the shader pack's). Mods without shaders
        /// never are.</summary>
        internal static bool ShadersStale(Dictionary<string, object> j)
        {
            if (j.TryGetValue("shader_objects", out var n) && n != null && Convert.ToInt64(n) == 0) return false;
            if (!j.ContainsKey("shader_objects") && PcConvert.ShaderRewriters.Identity == null) return false;   // (old import, pack player)
            string made = j.TryGetValue("shaders", out var v) && v != null ? Convert.ToString(v) : null;
            return !PcConvert.ShaderRewriters.Current(made);
        }

        // ---- order and base game as the player changed them (settings.ini mods_changed=<id>|<order it was imported with>|<order>|<base>,...).
        // Not in the mod's own files: the running game may have them open. An import again has a new order, and what was changed before it no
        // longer counts.
        const string ChangedKey = "mods_changed";

        static Dictionary<string, (long imported, long order, string game)> Changed()
        {
            var all = new Dictionary<string, (long, long, string)>(StringComparer.Ordinal);
            foreach (var entry in (PcSettingsIni.Get(ChangedKey) ?? "").Split(','))
            {
                var f = entry.Trim().Split('|');
                if (f.Length == 4 && long.TryParse(f[1], out long was) && long.TryParse(f[2], out long order) && f[3].Length > 0) all[f[0]] = (was, order, f[3]);
            }
            return all;
        }

        static bool Change(params (Mod mod, long order, string game)[] changes)
        {
            var all = Changed();
            foreach (var id in new List<string>(all.Keys))
                if (!Installed.Exists(m => m.Id == id && m.Imported == all[id].imported)) all.Remove(id);
            foreach (var (mod, order, game) in changes) all[mod.Id] = (mod.Imported, order, game);
            var entries = new List<string>();
            foreach (var c in all) entries.Add(c.Key + "|" + c.Value.imported + "|" + c.Value.order + "|" + c.Value.game);
            entries.Sort(StringComparer.Ordinal);
            if (PcSettingsIni.Replace(Array.Empty<string>(), "# order and game of mods as changed on the start menu's Mods page", ChangedKey + "=" + string.Join(",", entries))) return true;
            Log("settings.ini could not be written: the mods stay in their order");
            return false;
        }

        /// <summary>The start menu's Characters page (PcCharacters) plugs in here at start-up. It uses the game's UI, so it is
        /// compiled with the game; this file is part of the player's own assembly, which never references game code
        /// (docs/PLAYER_PACKAGING.md 1a). Unset (no game code loaded yet): no character packs.</summary>
        public static Action CharacterPacksChanged;            // a character pack imported or deleted
        public static Func<bool> CharactersActive;             // characters chosen or borrowed: Resolve redirects
        public static Func<string, string> CharacterRedirect;  // an outfit slot with another character: that one's file (the same string when not)
        public static Func<bool> HomeColors;                   // the "HOME colours" option is on for the game played (PcGameOptions)
        public static Action<string> HomeColorsServed;         // a HOME-graded copy was handed out (tests count it)

        /// <summary>The folder (in the game data and in each data mod) holding the native Pokémon colour bundles graded to HOME's
        /// colours, under the same relative paths (PcPrepare, ModImport). The option picks them; the game's own files stay as they are.</summary>
        public const string HomeColorsDir = PcConvert.ModImport.HomeColorsDir;

        /// <summary>Reads the installed mods again (after an import). The files of this run keep their layers.</summary>
        public static void Rescan()
        {
            installed = null;
            PcRaidFiles.Forget();
            CharacterPacksChanged?.Invoke();           // (a character pack imported or deleted)
        }

        /// <summary>An installed mod that cannot be used, and why (a newer Lustre's, damaged). Its files stay as they are.</summary>
        public struct Unusable
        {
            public string Name, Why;
            /// <summary>A save hangs on it: the player is told at every start.</summary>
            public bool Saves;
        }

        /// <summary>The mods the last look could not use.</summary>
        public static readonly List<Unusable> Unused = new List<Unusable>();

        static void NotUsable(string place, string why)
        {
            string name = Path.GetFileNameWithoutExtension(PcConvert.InPlace.Place(place, out _));
            if (!place.EndsWith(PcConvert.PackFile.Extension, StringComparison.OrdinalIgnoreCase)) name = Path.GetFileName(place);
            if (name == PcData.BrilliantDiamond || name == PcData.ShiningPearl) return;         // (the game itself: the first start's page)
            Unused.Add(new Unusable { Name = name, Why = why, Saves = name == PcConvert.DataPlaces.National || System.IO.Directory.Exists(Path.Combine(PcPaths.Saves, name)) });
        }

        static List<Mod> Scan()
        {
            var list = new List<Mod>();
            Unused.Clear();
            if (Application.isEditor || !PcData.Ready)
                return list;
            var told = PcConvert.DataPlaces.Problem;
            List<string> places;
            PcConvert.DataPlaces.Problem = (file, why) =>
            {
                told?.Invoke(file, why);
                NotUsable(file, PcConvert.PackFile.Newer(file) ? PcConvert.PackFile.NewerText : "its file in data/ is damaged. Please import the mod again.");
            };
            try { places = PcConvert.DataPlaces.Files(PcConvert.DataPlaces.KindMod); }
            finally { PcConvert.DataPlaces.Problem = told; }
            places.AddRange(PcConvert.DataPlaces.ModFolders());
            var changed = Changed();
            if (PcData.BuiltIn)
            {
                if (places.Count > 0) Log("this player carries the game's bundles itself: the " + places.Count + " mods are not used");
                return list;
            }
            foreach (var d in places)
            {
                string manifest = Path.Combine(d, "Lustre", "mod.json");
                if (!File.Exists(manifest))
                    continue;
                try
                {
                    var j = PcConvert.Json.Parse(File.ReadAllText(manifest)) as Dictionary<string, object>;
                    int format = j != null && j.TryGetValue("format", out var f) ? Convert.ToInt32(f) : 0;
                    if (format != PcConvert.ModImport.Format)
                    {
                        Log(manifest + ": format " + format + ", this player reads " + PcConvert.ModImport.Format);
                        NotUsable(d, format > PcConvert.ModImport.Format ? PcConvert.PackFile.NewerText : "please import it again, this version of Lustre needs it in another form.");
                        continue;
                    }
                    if (PcFits.Why(j, false) is string unfit)
                    {
                        Log(manifest + ": " + unfit);
                        NotUsable(d, unfit);
                        continue;
                    }
                    var m = new Mod
                    {
                        Id = Str(j, "id") ?? Path.GetFileName(d), Title = Str(j, "title") ?? Path.GetFileName(d), Version = Str(j, "version") ?? "",
                        Code = Str(j, "code"), Base = Str(j, "base") ?? Vanilla, Dir = d, ExefsSha1 = Str(j, "exefs_sha1"),
                        Order = j.TryGetValue("order", out var o) && o != null ? Convert.ToInt64(o) : 0,
                    };
                    if (m.Id == PcConvert.DataPlaces.NationalId && PcConvert.NatDexImport.LayerVersion(d) > PcConvert.NatDexImport.OutputVersion)
                    {
                        Log(manifest + ": a newer Lustre's National Dex");
                        NotUsable(d, PcConvert.PackFile.NewerText);
                        continue;
                    }
                    m.Imported = m.Order;
                    if (changed.TryGetValue(m.Id, out var c) && c.imported == m.Imported) { m.Order = c.order; if (m.Code == null) m.Base = c.game; }
                    if (m.Code == null && PcConvert.ModImport.BuildOf(m.Title, out var fam, out _, out var needs)) { m.Family = fam; m.Needs = needs; }
                    m.Characters = j.TryGetValue("characters", out var ch) && ch is bool chb ? chb
                                   : m.Title.StartsWith("Dechibified Platinum", StringComparison.OrdinalIgnoreCase);
                    if (j.TryGetValue("editions", out var eds) && eds is List<object> el)
                        foreach (var e in el) m.Editions.Add(Convert.ToString(e));
                    else if (m.Code != null)
                        m.Editions.Add(PcConvert.ModImport.EditionOf(m.ExefsSha1));
                    if (j.TryGetValue("warnings", out var w) && w is List<object> wl)
                        foreach (var x in wl) m.Warnings.Add(Convert.ToString(x));
                    if (ShadersStale(j))
                    {
                        // (still loads: its shaders are valid ones, made by another shader writer than this player's)
                        int left = ShaderFailures(j);
                        m.Warnings.Add(left > 0 ? ReimportForShaderFailures : ReimportForShaders);
                        Log(manifest + ": its shaders were converted by another shader writer (" + (Str(j, "shaders") ?? "the shader pack") +
                            ", this player: " + (PcConvert.ShaderRewriters.Identity ?? "the shader pack") + ") - import the mod again to update them" +
                            (left > 0 ? " (that writer left " + left + " shader parts out)" : ""));
                    }
                    list.Add(m);
                }
                catch (Exception e)
                {
                    Log(manifest + ": " + e.Message);
                    NotUsable(d, "it cannot be read (" + e.Message + "). Please import it again.");
                }
            }
            list.Sort((a, b) => a.Order.CompareTo(b.Order));
            foreach (var m in list)
                Log("installed: " + m.Id + " (" + m.Label + (m.Code != null ? ", game, code " + m.Code : ", for " + m.Base) + ")");
            return list;
        }

        static string Str(Dictionary<string, object> j, string key) => j.TryGetValue(key, out var v) && v != null ? Convert.ToString(v) : null;

        // ------------------------------------------------------------------ the game

        static string game;
        static bool used;           // the saves or the layers were asked for: the game can no longer change in this run

        /// <summary>The game being played: "vanilla" or a game mod's id.</summary>
        public static string Game
        {
            get
            {
                return game ??= Wanted;
            }
        }

        /// <summary>The game this start asks for (--game, else the one started last), as far as it is installed now: a run that began
        /// without its game data knew no game mod, and Game is Brilliant Diamond there.</summary>
        internal static string Wanted
        {
            get
            {
                var (id, from) = Asked;
                return Known(id, from);
            }
        }

        /// <summary>What this start was asked for: --game, else the game started last (settings.ini). With --last-game (RecompLauncher's "The last game", whose
        /// games always say --game too) the game started last comes first, as long as it can start.</summary>
        internal static (string id, string from) Asked
        {
            get
            {
                const string saved = "settings.ini game";
                string g = PcArgs.Get("--game"), last = PcSettingsIni.Get("game")?.Trim().ToLowerInvariant();
                if (string.IsNullOrEmpty(g)) return (last ?? Vanilla, saved);
                return PcArgs.Has("--last-game") && !string.IsNullOrEmpty(last) && Known(last, saved) == last ? (last, saved) : (g, "--game");
            }
        }

        public static Mod GameMod
        {
            get
            {
                string id = OverhaulOf(Game)?.Base ?? ModIdOf(Game);      // (an overhaul runs on its game mod's code)
                return Installed.Find(m => m.Code != null && m.Id == id && IsOn(m));
            }
        }

        /// <summary>The layer set this run loaded (game + its data mods), to tell whether a choice needs a fresh start.</summary>
        public static string Loaded { get; private set; }

        public static string LayerKey(string gameId)
        {
            var parts = new List<string> { gameId };
            foreach (var m in DataModsOf(gameId)) parts.Add(m.Id);
            return string.Join("+", parts);
        }

        public static string GameLabel => OverhaulOf(Game) != null ? OverhaulOf(Game).Label
                                          : GameMod != null ? GameMod.Label + (IsPearl(Game) ? " (Shining Pearl)" : "")
                                          : Game == Pearl ? "Pokemon Shining Pearl" : "Pokemon Brilliant Diamond";

        static string Known(string id, string from)
        {
            id = (id ?? "").Trim().ToLowerInvariant();
            if (id == Pearl || id == "sp" || id == "shiningpearl" || id == "shining-pearl")
            {
                if (PcEdition.HasPearl) return Pearl;
                Log(from + ": Shining Pearl is not in the game data (add its RomFS: --prepare --dump <folder>) - Brilliant Diamond");
                return Vanilla;
            }
            if (id.Length == 0 || id == Vanilla || id == "bd" || id == "brilliantdiamond" || id == "brilliant-diamond")
                return PcEdition.HasDiamond ? Vanilla : Pearl;          // (data converted from Shining Pearl only: that one)
            if (Installed.Exists(m => m.Code != null && m.Id == id && IsOn(m)))
                return id;
            if (Playable.Exists(m => m.Overhaul && m.Id == id))
                return id;
            if (id.EndsWith(OnPearl, StringComparison.Ordinal))
            {
                var gm = Installed.Find(m => m.Code != null && m.Id == ModIdOf(id) && IsOn(m));
                if (gm != null && gm.Editions.Contains("sp") && PcEdition.HasPearl) return id;
                if (gm != null)
                {
                    Log(from + ": '" + id + "' needs " + (PcEdition.HasPearl ? "the mod's Shining Pearl release imported" : "Shining Pearl in the game data") + " - " + gm.Id);
                    return gm.Id;
                }
            }
            Log(from + ": '" + id + "' is not an installed game mod" + (Games.Count > 0 ? " (installed: " + string.Join(", ", Games.ConvertAll(m => m.Id)) + ")" : "") + " - Brilliant Diamond");
            return Vanilla;
        }

        /// <summary>The title of Brilliant Diamond / Shining Pearl when a start names it and it is not in the game data; else null.</summary>
        internal static string NotThere(string id)
        {
            switch ((id ?? "").Trim().ToLowerInvariant())
            {
                case Pearl: case "sp": case "shiningpearl": case "shining-pearl": return PcEdition.HasPearl ? null : PcData.ShiningPearl;
                case Vanilla: case "bd": case "brilliantdiamond": case "brilliant-diamond": return PcEdition.HasDiamond ? null : PcData.BrilliantDiamond;
                default: return null;
            }
        }

        /// <summary>The start asks which game to play: a game mod is installed, no --game, game_prompt is not 0.</summary>

        public static void Choose(string id, bool remember)
        {
            string was = Game;
            game = Known(id, "the choice");
            if (used && game != was)
                UnityEngine.Debug.LogError("[PcPlatform] mods: the game changed to " + game + " after its saves / files were in use (" + was + ")");
            layers = null;
            Log("game: " + GameLabel + (GameMod != null ? " (code " + GameMod.Code + ", saves in " + SaveRoot + ")" : ""));
            if (remember)
                PcSettingsIni.Set("# the game started last (asked at start while a game mod is installed; game_prompt=0 starts it without asking)",
                    "game=" + game);
        }

        /// <summary>The game the next start loads (settings.ini game=): the start menu's choice.</summary>
        public static void Remember(string id)
        {
            PcSettingsIni.Set("# the game started last (the start menu offers it first; start_menu=0 starts it without the menu)",
                "game=" + (id ?? Vanilla));
        }

        /// <summary>A game runs with this code module, whether it is the one played now or not.</summary>
        public static bool RunsCode(string gameId, string module)
        {
            string id = OverhaulOf(gameId)?.Base ?? ModIdOf(gameId);
            return Installed.Exists(m => m.Code != null && m.Id == id && string.Equals(m.Code, module, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>The game mod's code module is on (Lumi.LumiMode asks for "Luminescent").</summary>
        public static bool CodeOn(string module)
        {
            used = true;
            var g = GameMod;
            return g != null && string.Equals(g.Code, module, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>The save folder of the game played.</summary>
        public static string SaveRoot
        {
            get
            {
                used = true;
                var g = GameMod;
                if (g == null) return SaveDirOf(Game);
                return SaveDirOf(Game);
            }
        }

        // ------------------------------------------------------------------ files

        sealed class Layer
        {
            public Mod Mod;
            public Dictionary<string, string> Files;         // any case -> the path as the mod's folder spells it
        }

        static List<Layer> layers;

        static List<Layer> Layers
        {
            get
            {
                if (layers == null)
                    layers = Build();
                return layers;
            }
        }

        static List<Layer> Build()
        {
            used = true;
            Loaded = LayerKey(Game);
            var list = new List<Layer>();
            var mods = DataModsOf(Game);                            // the latest import on top
            if (GameMod != null)
                mods.Add(GameMod);
            foreach (var m in mods)
            {
                // Matched in any case: the game asks for Switch romfs paths, and files people add to a mod by hand (character
                // packs, "characters/" for "Characters/") work on a case-sensitive file system as they do on Windows.
                var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var f in Directory.GetFiles(m.Dir, "*", SearchOption.AllDirectories))
                {
                    string rel = f.Substring(m.Dir.Length + 1).Replace('\\', '/');
                    if (!files.TryGetValue(rel, out var had) || string.CompareOrdinal(rel, had) < 0) files[rel] = rel;   // (two spellings: one, always the same)
                }
                list.Add(new Layer { Mod = m, Files = files });
            }
            foreach (var m in Installed)
                if (m.Code == null && !m.Overhaul && m.Base == DataBase(Game) && IsOn(m) && NotUsedWhy(m) is string why)
                    Log(m.Id + " is on but not used (" + why + ")");
            if (list.Count > 0)
                Log("layers over the game data: " + string.Join(", ", list.ConvertAll(l => l.Mod.Id + " (" + l.Files.Count + " files)")));
            return list;
        }

        /// <summary>The mod folders in use, top first.</summary>
        public static List<string> LayerDirs => Layers.ConvertAll(l => l.Mod.Dir);

        /// <summary>A bundle a data mod in use ADDS (a new species' models): ModImport's Lustre/bundles.json lists every bundle of a data
        /// mod. Plain data, so this file needs none of the game's types; PcModsBundles (game side) makes the manifest records.</summary>
        public sealed class ModBundle
        {
            public string Project, Name;
            public string[] Dependencies, Assets;
            public long Size;
            public DateTime LastWriteTime;
        }

        /// <summary>The bundles the data mods in use add, top layer first (PcModsBundles.AddBundleRecords puts the ones the game's
        /// manifest lacks into it, once the manifest is loaded: AssetManager.SetupOperation).</summary>
        public static List<ModBundle> AddedBundles()
        {
            var add = new List<ModBundle>();
            foreach (var l in Layers)
            {
                if (l.Mod.Code != null) continue;
                string p = Path.Combine(l.Mod.Dir, "Lustre", "bundles.json");
                if (!File.Exists(p)) continue;
                try
                {
                    if (!(PcConvert.Json.Parse(File.ReadAllText(p)) is Dictionary<string, object> j) || !(j.TryGetValue("bundles", out var bo) && bo is List<object> bl))
                        continue;
                    foreach (var e in bl)
                    {
                        if (!(e is Dictionary<string, object> b)) continue;
                        string project = Convert.ToString(b["project"]), name = Convert.ToString(b["name"]), file = Convert.ToString(b["file"]);
                        string path = l.Files.TryGetValue("AssetAssistant/" + file, out var real) ? Path.Combine(l.Mod.Dir, real) : null;
                        if (path == null) continue;
                        add.Add(new ModBundle
                        {
                            Project = project,
                            Name = name,
                            Dependencies = ((List<object>)b["dependencies"]).ConvertAll(x => Convert.ToString(x)).ToArray(),
                            Assets = ((List<object>)b["assets"]).ConvertAll(x => Convert.ToString(x)).ToArray(),
                            Size = File.Length(path),
                            LastWriteTime = File.GetLastWriteTimeUtc(path),
                        });
                    }
                }
                catch (Exception x) { Log(l.Mod.Id + ": its bundles.json could not be read (" + x.Message + ")"); }
            }
            return add;
        }

        static string root;

        /// <summary>A loaded data / game mod carries this file (path inside the mod, e.g. "NatDex/natdex.json").</summary>
        public static bool HasModFile(string rel)
        {
            foreach (var l in Layers)
                if (l.Files.ContainsKey(rel))
                    return true;
            return false;
        }

        /// <summary>The full path of a loaded mod's file (path inside the mod, e.g. "NatDex/icons/item_2137.png"): the top
        /// layer that has it, as Resolve picks; null when no loaded mod carries it.</summary>
        public static string ModFilePath(string rel)
        {
            foreach (var l in Layers)
                if (l.Files.TryGetValue(rel, out var real))
                    return Path.Combine(l.Mod.Dir, real);
            return null;
        }

        /// <summary>A path under the data folder (a "file://" URI too): the same file in the top layer that has it, else the path.</summary>
        public static string Resolve(string path)
        {
            if (path == null || (Layers.Count == 0 && !(CharactersActive?.Invoke() ?? false) && !(HomeColors?.Invoke() ?? false)))
                return OtherEdition(path);
            string scheme = "", p = path;
            if (p.StartsWith("file://", StringComparison.Ordinal))
            {
                scheme = "file://";
                p = p.Substring(7);
            }
            if (root == null)
                root = PcData.Root.Replace('\\', '/').TrimEnd('/') + "/";
            p = p.Replace('\\', '/');
            if (!p.StartsWith(root, StringComparison.Ordinal))
                return path;
            string rel = p.Substring(root.Length);
            while (rel.Contains("//"))
                rel = rel.Replace("//", "/");
            rel = rel.TrimStart('/');
            string want = CharacterRedirect?.Invoke(rel) ?? rel;            // an outfit slot with another character: that one's file
            if (Path.IsPathRooted(want)) return scheme + want;              // (a character pack's file)
            // a native Pokémon's colours with the HOME option on: the graded copy beside the file that would serve (a layer's file
            // without one - a mod imported before the copies - keeps the layer's own)
            bool home = PcConvert.TrinityHomeGrade.MayGrade(want) && (HomeColors?.Invoke() ?? false);
            foreach (var l in Layers)
                if (l.Files.TryGetValue(want, out var real))
                {
                    if (home && l.Files.TryGetValue(HomeColorsDir + "/" + real, out var graded))
                        return Served(scheme + Path.Combine(l.Mod.Dir, graded));
                    return scheme + Path.Combine(l.Mod.Dir, real);
                }
            if (home)
            {
                string graded = root + HomeColorsDir + "/" + BaseSpelling(want);
                if (File.Exists(graded)) return Served(scheme + graded);
            }
            if (!ReferenceEquals(want, rel))
                return scheme + root + BaseSpelling(want);
            return OtherEdition(path);
        }

        // the movies of an edition prepared after the first lie in a data file of their own
        static string OtherEdition(string path)
        {
            if (path == null || path.IndexOf("Movie", StringComparison.OrdinalIgnoreCase) < 0) return path;
            string p = path.Replace('\\', '/'), at = PcData.StreamingAssets.Replace('\\', '/').TrimEnd('/') + "/";
            return p.StartsWith(at, StringComparison.Ordinal) ? PcEdition.Movie(p.Substring(at.Length).TrimStart('/')) ?? path : path;
        }

        static bool homeLogged;

        static string Served(string path)
        {
            if (!homeLogged) { homeLogged = true; Log("HOME colours: graded copies in use (" + path + ")"); }
            HomeColorsServed?.Invoke(path);
            return path;
        }

        static readonly Dictionary<string, Dictionary<string, string>> baseDirs = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

        /// <summary>A path under the game data as the folder spells it (the game data's names in any case: "P3000" for "p3000").</summary>
        static string BaseSpelling(string rel)
        {
            int slash = rel.LastIndexOf('/');
            string dir = slash < 0 ? "" : rel.Substring(0, slash), name = rel.Substring(slash + 1);
            Dictionary<string, string> names;
            lock (baseDirs)
                if (!baseDirs.TryGetValue(dir, out names))
                {
                    names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    try { foreach (var f in Directory.GetFiles(Path.Combine(PcData.Root, dir))) names[Path.GetFileName(f)] = Path.GetFileName(f); }
                    catch (Exception) { }
                    baseDirs[dir] = names;
                }
            return names.TryGetValue(name, out var real) ? (slash < 0 ? real : dir + "/" + real) : rel;
        }

        // ------------------------------------------------------------------ the player's own UI

        static Dictionary<string, object> playerUi;
        static bool playerUiRead;
        static readonly Dictionary<string, Sprite> uiSprites = new Dictionary<string, Sprite>();

        /// <summary>A game mod's changes to a UI the player builds itself (its resources.assets; PcConvert.PlayerUi): called when
        /// that UI is created (NowloadingController.Awake). Frames named in mods/&lt;id&gt;/player/ui.json get their size and
        /// position, images showing a listed picture get the mod's.</summary>
        public static void ApplyPlayerUi(GameObject root)
        {
            if (root == null || GameMod == null)
                return;
            if (!playerUiRead)
            {
                playerUiRead = true;
                string f = Path.Combine(GameMod.Dir, "player", "ui.json");
                try { if (File.Exists(f)) playerUi = PcConvert.Json.Parse(File.ReadAllText(f)) as Dictionary<string, object>; }
                catch (Exception e) { Log(f + ": " + e.Message); }
            }
            if (playerUi == null || !root.name.StartsWith(Convert.ToString(playerUi["root"]), StringComparison.Ordinal))
                return;
            int frames = 0, pictures = 0;
            var byName = new Dictionary<string, RectTransform>();
            foreach (var rt in root.GetComponentsInChildren<RectTransform>(true))
                if (!byName.ContainsKey(rt.name)) byName[rt.name] = rt;
            foreach (Dictionary<string, object> r in (List<object>)playerUi["rects"])
                if (byName.TryGetValue(Convert.ToString(r["name"]), out var rt))
                {
                    rt.sizeDelta = V2(r["size"]);
                    rt.anchoredPosition = V2(r["pos"]);
                    frames++;
                }
            foreach (Dictionary<string, object> sp in (List<object>)playerUi["sprites"])
            {
                string name = Convert.ToString(sp["name"]);
                var sprite = UiSprite(name, sp);
                if (sprite == null)
                    continue;
                foreach (var img in root.GetComponentsInChildren<UnityEngine.UI.Image>(true))
                    if (img.sprite != null && img.sprite.name == name)
                    {
                        img.sprite = sprite;
                        pictures++;
                    }
            }
            Log(GameMod.Id + ": " + root.name + " - " + frames + " frames, " + pictures + " pictures");
        }

        static Sprite UiSprite(string name, Dictionary<string, object> sp)
        {
            if (uiSprites.TryGetValue(name, out var cached))
                return cached;
            Sprite sprite = null;
            try
            {
                int w = Convert.ToInt32(sp["width"]), h = Convert.ToInt32(sp["height"]);
                byte[] data = File.ReadAllBytes(Path.Combine(GameMod.Dir, "player", Convert.ToString(sp["file"])));
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = name };
                tex.LoadRawTextureData(data);
                tex.Apply(false, true);
                var rect = new Rect(0, 0, w, h);
                Vector2 pivot = new Vector2(0.5f, 0.5f);
                float ppu = 100f;
                if (sp.TryGetValue("rect", out var ro))
                {
                    var r = (List<object>)ro;
                    // (clamped: Luminescent's first picture names a rect 10 px taller than its texture)
                    float x = Mathf.Clamp(F(r[0]), 0, w), y = Mathf.Clamp(F(r[1]), 0, h);
                    rect = new Rect(x, y, Mathf.Clamp(F(r[2]), 1, w - x), Mathf.Clamp(F(r[3]), 1, h - y));
                    pivot = V2(sp["pivot"]);
                    ppu = F(sp["ppu"]);
                }
                sprite = Sprite.Create(tex, rect, pivot, ppu);
                sprite.name = name;
            }
            catch (Exception e)
            {
                Log(name + ": " + e.Message);
            }
            uiSprites[name] = sprite;
            return sprite;
        }

        static float F(object v) => Convert.ToSingle(v, System.Globalization.CultureInfo.InvariantCulture);
        static Vector2 V2(object v) { var l = (List<object>)v; return new Vector2(F(l[0]), F(l[1])); }

        static void Log(string s) { UnityEngine.Debug.Log("[PcPlatform] mods: " + s); }
    }
}
#endif
