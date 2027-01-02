// PC platform layer: the National Dex import's source slots and the remembered dump folders (a Lustre extension). NOT shipped
// code.
//
// The dump folders chosen for a National Dex import are kept in the player's own
// local settings (settings.ini, beside the game: PcNatDexJob reads and writes them) - never uploaded, never sent in
// multiplayer (they are not game options, so MpRules never sees them), and never written to a log: logs say only whether a
// saved folder is there and still matches. On start, a National Dex layer older than NatDexImport.OutputVersion is imported
// again from them when every saved folder still matches; a missing or changed folder is asked for again, naming what is out of
// date. This file is the part without Unity or the importer (tools/tests checks it): slots, folder checks, the saved entry
// format and the start plan.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcPlatform
{
    public static class PcNatDexSources
    {
        /// <summary>The import's source slots, in the order of the start menu's National Dex page and PcNatDexJob's paths.</summary>
        public static readonly string[] Titles = { "Luminescent", "Scarlet / Violet", "Sword / Shield", "Legends Arceus",
            "Legends Z-A", "Let's Go", "Ultra Sun / Moon", "Sun / Moon", "X / Y", "Omega Ruby / AS" };
        /// <summary>Each slot's --natdex-&lt;key&gt; flag and its saved setting's name (natdex_dump_&lt;key&gt;).</summary>
        public static readonly string[] Keys = { "lumi", "sv", "swsh", "la", "za", "letsgo", "usum", "sm", "xy", "oras" };

        /// <summary>settings.ini: 1 (the default) remembers the folders of a finished import, 0 does not.</summary>
        public const string RememberKey = "natdex_remember_dumps";
        /// <summary>settings.ini: natdex_dump_&lt;key&gt;=&lt;identity&gt;|&lt;path&gt; per remembered slot.</summary>
        public const string PathKeyPrefix = "natdex_dump_";
        /// <summary>settings.ini: the output version an automatic update failed for (not tried again for that version).</summary>
        public const string FailedKey = "natdex_rebuild_failed";

        /// <summary>settings.ini: the output version whose ask / notice the pre-game screen showed (a start without the start
        /// menu shows it once per version).</summary>
        public const string NoticeKey = "natdex_notice_shown";

        public static string SettingKey(int slot) => PathKeyPrefix + Keys[slot];
        public static IEnumerable<string> AllKeys => Keys.Select((k, i) => SettingKey(i)).Append(FailedKey);

        public static bool Image(int slot) => slot >= 6;

        public static bool Accepts(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            return ext is ".3ds" or ".cci" or ".ncch" or ".garc";
        }

        /// <summary>The folder the importer reads for `slot` (the folder holding romfs, or a 3DS RomFS root), or null when `path`
        /// is not that game's data.</summary>
        public static string Folder(int slot, string path)
        {
            if (Image(slot))
            {
                string file = slot == 8 ? "a/0/0/7" : slot == 9 ? "a/0/0/8" : "a/0/9/4";
                if (File.Exists(Path.Combine(path, file))) return path;
                if (File.Exists(Path.Combine(path, "romfs", file))) return Path.Combine(path, "romfs");
                return null;
            }
            if (string.Equals(Path.GetFileName(path), "romfs", StringComparison.OrdinalIgnoreCase))
                path = Path.GetDirectoryName(path);
            if (string.IsNullOrEmpty(path)) return null;
            string root = Path.Combine(path, "romfs");
            bool valid = slot switch
            {
                0 => File.Exists(Path.Combine(root, "Data/StreamingAssets/AssetAssistant/Pml/personal_masterdatas")),
                1 or 4 => Directory.Exists(Path.Combine(root, "arc")),
                _ => Directory.Exists(Path.Combine(root, "bin/archive/pokemon"))
            };
            return valid ? path : null;
        }

        /// <summary>What the importer reads of a Switch game (paths below the folder that holds romfs): Android copies no more than that of a chosen folder.</summary>
        public static string[] Parts(int slot) => slot switch
        {
            1 or 4 => new[] { "romfs/arc", "romfs/audio/wwise/bin/Switch", "exefs/main", "exefs/main.npdm" },
            _ => new[] { "romfs/bin/archive/pokemon", "romfs/bin/archive/battle", "romfs/bin/archive/field/resident", "romfs/bin/archive/field/light.gfpak", "romfs/bin/battle", "romfs/bin/effect/battle",
                "romfs/bin/pokemon", "romfs/bin/pml", "romfs/bin/message", "romfs/bin/appli", "romfs/bin/app", "romfs/bin/sound/NX64/wwise/bank", "exefs/main", "exefs/main.npdm" }
        };

        /// <summary>What the importer is given for `slot`: a 3DS image file as it is, else Folder; null when it is not usable.</summary>
        public static string Usable(int slot, string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            try
            {
                if (Image(slot) && File.Exists(path)) return Accepts(path) ? Path.GetFullPath(path) : null;
                if (!Directory.Exists(path)) return null;
                string f = Folder(slot, path);
                return f == null ? null : Path.GetFullPath(f);
            }
            catch (Exception) { return null; }            // (a path the system refuses)
        }

        /// <summary>The Luminescent an import takes by itself, so that nobody has to select it: the originals the installed mod keeps
        /// (LumiOriginals), else the folder it was imported from, when that is one and still there. Null: slot 0 has to be selected.</summary>
        public static string Luminescent(string originals, string importedFrom) => originals ?? Usable(0, importedFrom);

        /// <summary>What a remembered folder must still be: "tid:&lt;program id&gt;" from a Switch dump's exefs/main.npdm, else
        /// "size:&lt;bytes&gt;" for a 3DS image file, else "folder" (the folder check alone).</summary>
        public static string Identity(int slot, string usable)
        {
            try
            {
                if (File.Exists(usable)) return "size:" + File.Length(usable).ToString(CultureInfo.InvariantCulture);
                string tid = ProgramId(Path.Combine(usable, "exefs", "main.npdm"));
                return tid != null ? "tid:" + tid : "folder";
            }
            catch (Exception) { return "folder"; }
        }

        /// <summary>The program (title) id in a Switch main.npdm (META header, its ACI0 section at the offset in 0x70), as 16
        /// upper-case hex digits; null when the file is missing or not an NPDM.</summary>
        public static string ProgramId(string npdm)
        {
            try
            {
                if (!File.Exists(npdm)) return null;
                var b = File.ReadAllBytes(npdm);
                if (b.Length < 0x78 || b[0] != 'M' || b[1] != 'E' || b[2] != 'T' || b[3] != 'A') return null;
                int aci = BitConverter.ToInt32(b, 0x70);
                if (aci < 0 || aci + 0x18 > b.Length || b[aci] != 'A' || b[aci + 1] != 'C' || b[aci + 2] != 'I' || b[aci + 3] != '0')
                    return null;
                return BitConverter.ToUInt64(b, aci + 0x10).ToString("X16", CultureInfo.InvariantCulture);
            }
            catch (Exception) { return null; }
        }

        /// <summary>A saved entry: "&lt;identity&gt;|&lt;path&gt;"; null for a path that cannot be kept on one settings line.</summary>
        public static string Encode(string identity, string path) =>
            string.IsNullOrEmpty(path) || path.IndexOfAny(new[] { '\n', '\r' }) >= 0 || identity.Contains('|') ? null : identity + "|" + path;

        public static bool Decode(string value, out string identity, out string path)
        {
            identity = path = null;
            int bar = value == null ? -1 : value.IndexOf('|');
            if (bar <= 0 || bar == value.Length - 1) return false;
            identity = value.Substring(0, bar);
            path = value.Substring(bar + 1);
            return true;
        }

        /// <summary>`message` with the source folders in it named by their game: what is logged or shown never holds a path of
        /// theirs, not even inside an exception's text.</summary>
        public static string Redact(string message, IReadOnlyList<string> paths)
        {
            if (string.IsNullOrEmpty(message) || paths == null) return message;
            var found = new List<(string path, string title)>();
            for (int i = 0; i < paths.Count && i < Titles.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(paths[i])) continue;
                var forms = new HashSet<string> { paths[i] };
                try { forms.Add(Path.GetFullPath(paths[i])); } catch (Exception) { }
                foreach (string form in forms.ToArray()) { forms.Add(form.Replace('/', '\\')); forms.Add(form.Replace('\\', '/')); }
                foreach (string form in forms)
                {
                    string bare = form.TrimEnd('/', '\\');
                    if (bare.Length > 1) found.Add((bare, "<" + Titles[i] + " dump>"));
                }
            }
            foreach (var (path, title) in found.OrderByDescending(f => f.path.Length))
                message = message.Replace(path, title, StringComparison.OrdinalIgnoreCase);
            return message;
        }

        public enum State { NotSaved, Matches, Missing, Changed }

        /// <summary>A saved entry against the disk: Missing when the path is gone, Changed when it is no longer that game's data
        /// or another title / image.</summary>
        public static State Check(int slot, string saved)
        {
            if (!Decode(saved, out string identity, out string path)) return State.NotSaved;
            bool there;
            try { there = File.Exists(path) || Directory.Exists(path); } catch (Exception) { there = false; }
            if (!there) return State.Missing;
            string usable = Usable(slot, path);
            return usable != null && Identity(slot, usable) == identity ? State.Matches : State.Changed;
        }

        internal static bool BeginUpdate() => PcSettingsIni.Replace(Array.Empty<string>(), null,
            FailedKey + "=" + PcConvert.NatDexImport.OutputVersion.ToString(CultureInfo.InvariantCulture));

        internal static bool TrySpecies(string list, out HashSet<int> selected)
        {
            selected = null;
            if (list == null) return true;
            var ids = new HashSet<int>();
            foreach (var token in list.Split(','))
            {
                if (!int.TryParse(token, out int id) || id is < 1 or > 1025) return false;
                ids.Add(id);
            }
            selected = ids;
            return true;
        }

        /// <summary>The installed National Dex layer: its data file, or a mod folder with one in it.</summary>
        internal static string InstalledLayer() =>
            PcConvert.DataPlaces.ModRoots().FirstOrDefault(d => File.Exists(Path.Combine(d, "NatDex", "natdex.json")));

        public enum Action { Nothing, Rebuild, Ask, Notice }

        public sealed class Plan
        {
            public Action What;
            /// <summary>Rebuild: every slot's path (null where nothing is saved). Ask: the saved paths that still match.</summary>
            public string[] Paths = new string[Titles.Length];
            /// <summary>Ask: the slots whose saved folder is missing or changed, and Scarlet / Violet when the curl-noise table
            /// needs a dump that is not saved (Assess, curlFromDump).</summary>
            public List<int> Asked = new List<int>();
            public int Installed;
            /// <summary>Only files of Scarlet/Violet are missing: they are added, and no other game is needed (NatDexImport.OnlyAdds).</summary>
            public bool Adds;
            /// <summary>What an import would make better, one by one (NatDexImport.ChangesSince).</summary>
            public List<string> Changes = new List<string>();
            /// <summary>Ask / Notice: what to tell the user (names no path).</summary>
            public string Message;
            /// <summary>For the log: per saved slot "present, matches" / "missing" / "changed" - never a path.</summary>
            public List<string> Log = new List<string>();
        }

        /// <summary>A start that shows no start menu (start_menu=0, "Start automatically", --game): the plan's ask / notice goes on
        /// the pre-game screen instead of only the log - once per output version (shown = the NoticeKey setting), and not after
        /// the start menu's own relaunch into a game (relaunched: the menu showed it already).</summary>
        public static bool NoticeBeforeGame(Plan plan, int current, bool menuShows, bool relaunched, string shown) =>
            plan != null && (plan.What == Action.Ask || plan.What == Action.Notice) && !menuShows && !relaunched &&
            shown != current.ToString(CultureInfo.InvariantCulture);

        /// <summary>What a start does about the National Dex layer: installed = NatDexImport.LayerVersion, current =
        /// NatDexImport.OutputVersion, stale = NatDexImport.StaleSince(installed), setting = a settings.ini lookup.
        /// Nothing: no layer, or it is current. Rebuild: remembering is on, the Luminescent folder and every other saved folder
        /// still match (and an automatic update did not already fail for this version). Ask: a saved folder is missing or
        /// changed. Notice: nothing (usable) is saved, remembering is off, or the automatic update failed.
        /// curlFromDump: the layer has Scarlet/Violet effects but no curl-noise table yet (NatDexImport.NeedsCurlTable), which
        /// only the Scarlet/Violet or Legends Z-A executable gives. With neither saved and matching, a rebuild would stamp the
        /// layer current without it, so the plan asks for the Scarlet / Violet dump instead, and every message names it.
        /// luminescent: Luminescent(...); with it nothing saved for slot 0 is looked at or asked for.
        /// adds: NatDexImport.OnlyAdds; then only Scarlet/Violet's folder counts, and it is asked for when it is not saved.</summary>
        public static Plan Assess(int installed, int current, string stale, Func<string, string> setting, bool automatic = true,
            bool curlFromDump = false, string luminescent = null, bool adds = false)
        {
            var plan = new Plan { Installed = installed, Adds = adds };
            if (installed <= 0 || installed >= current) return plan;
            string what = stale ?? "parts of it";
            string notice = "National Dex: " + what + " are from an older version; import it again (Mods, National Dex) to update.";
            bool remember = setting(RememberKey) != "0";
            int saved = 0;
            plan.Paths[0] = luminescent;
            for (int i = luminescent == null ? 0 : 1; i < Titles.Length; i++)
            {
                string value = remember ? setting(SettingKey(i)) : null;
                var state = Check(i, value);
                if (state == State.NotSaved) continue;
                saved++;
                plan.Log.Add(Titles[i] + ": " + (state == State.Matches ? "saved folder present, matches" : state == State.Missing
                    ? "saved folder missing" : "saved folder no longer matches"));
                if (state == State.Matches) { Decode(value, out _, out plan.Paths[i]); }
                else plan.Asked.Add(i);
            }
            const int violet = 1, legendsZa = 4;
            if (adds)
            {
                bool there = plan.Paths[violet] != null, failed = setting(FailedKey) == current.ToString(CultureInfo.InvariantCulture);
                plan.Asked.Clear();
                if (!there) plan.Asked.Add(violet);
                plan.What = !there ? Action.Ask : automatic && !failed ? Action.Rebuild : Action.Notice;
                plan.Message = "National Dex: " + (!there ? what + " can be added; select your " + Titles[violet] + " dump (Mods, National Dex). Nothing else is imported again."
                    : plan.What == Action.Rebuild ? "adding " + what + " from your saved " + Titles[violet] + " folder."
                    : what + (failed ? " could not be added by itself" : " can be added") + "; open Mods, National Dex to add it.");
                return plan;
            }
            bool HasMain(int slot) => plan.Paths[slot] is string root && File.Exists(Path.Combine(root, "exefs", "main"));
            bool curlMissing = curlFromDump && !HasMain(violet) && !HasMain(legendsZa);
            const string curlNote = " The curl-noise particle table is read from the Scarlet / Violet (or Legends Z-A) game executable; " +
                                    "until then moves with curl-noise particles play without that motion.";
            bool unsaved = false;
            // (Nothing usable saved or remembering off: the notice names it instead.)
            if (curlMissing && !plan.Asked.Contains(violet) && !plan.Asked.Contains(legendsZa) &&
                (plan.Asked.Count > 0 || saved > 0 && plan.Paths[0] != null))
            {
                unsaved = true;
                plan.Asked.Add(violet);
                plan.Asked.Sort();
                plan.Log.Add(Titles[violet] + ": needed for the curl-noise particle table, no saved folder matches");
            }
            if (plan.Asked.Count > 0)
            {
                plan.What = Action.Ask;
                var names = plan.Asked.Select(i => Titles[i]).ToList();
                string list = names.Count == 1 ? names[0] : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[names.Count - 1];
                plan.Message = "National Dex: " + what + " are from an older version; select your " + list +
                               (names.Count == 1 ? " dump" : " dumps") + " to update (" +
                               (unsaved && names.Count == 1 ? "no saved folder" : "the saved folder is missing or has changed") + ")." +
                               (curlMissing ? curlNote : "");
                return plan;
            }
            if (!remember || saved == 0 || plan.Paths[0] == null || plan.Paths.Skip(1).All(p => p == null))
            {
                plan.What = Action.Notice;
                plan.Message = notice + (curlMissing ? curlNote : "");
                return plan;
            }
            if (!automatic || setting(FailedKey) == current.ToString(CultureInfo.InvariantCulture))
            {
                plan.What = Action.Notice;
                plan.Message = "National Dex: " + what + " are from an older version, and the automatic update did not finish; " +
                               "import it again (Mods, National Dex) to update." + (curlMissing ? curlNote : "");
                return plan;
            }
            plan.What = Action.Rebuild;
            plan.Message = "National Dex: updating " + what + " from your saved dump folders.";
            return plan;
        }
    }
}
