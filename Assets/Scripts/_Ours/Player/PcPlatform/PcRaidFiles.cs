#if !SWITCH
// PC platform layer: whether raids can be played with a game's National Dex: the ten scenes of a Tera Raid from Scarlet or Violet (PcConvert.RaidScenes) are in
// it and can be used. The one place that decides it. Everything asks here: the option (PcGameOptions), the tear, joining somebody's raid.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PcConvert;
using File = PcConvert.PackFiles;

namespace PcPlatform
{
    public static class PcRaidFiles
    {
        /// <summary>What the option says without them (PcStartMenuWords).</summary>
        public const string Missing = "Needs the raid scenes of Pokémon Scarlet or Violet. Add one of them to the National Dex.";

        static readonly Dictionary<string, bool> known = new Dictionary<string, bool>();        // by the National Dex's folder

        /// <summary>For the game being played.</summary>
        public static bool Ready => For(PcMods.Game);

        /// <summary>For a game of the start menu.</summary>
        public static bool For(string game)
        {
            var mods = PcMods.DataModsOf(game);
            foreach (var m in mods)
                if (m.Dir != null && Whole(m.Dir)) return true;
            // (the editor has no imported mods, only layers)
            return mods.Count == 0 && game == PcMods.Game && PcMods.ModFilePath("NatDex/natdex.json") is string marker && Whole(Path.GetDirectoryName(Path.GetDirectoryName(marker)));
        }

        /// <summary>The installed mods changed (PcMods.Rescan): looks again.</summary>
        internal static void Forget() { lock (known) known.Clear(); }

        static bool Whole(string dir)
        {
            lock (known)
            {
                if (known.TryGetValue(dir, out bool whole)) return whole;
                string wrong = null;
                if (!File.Exists(Path.Combine(dir, "NatDex", "natdex.json"))) return known[dir] = false;
                for (int scene = RaidScenes.First; scene <= RaidScenes.Last && wrong == null; scene++)
                    try { if (Fault(Path.Combine(dir, "NatDex", "Moves", scene.ToString(System.Globalization.CultureInfo.InvariantCulture)), scene) is string fault) wrong = scene + " " + fault; }
                    catch (Exception e) { wrong = scene + ": " + e.Message; }
                UnityEngine.Debug.Log(wrong == null ? "[Raid] the scenes of Scarlet/Violet are there" : "[Raid] no raids: scene " + wrong);
                return known[dir] = wrong == null;
            }
        }

        static string At(string folder, string resource, string ending) => Path.Combine(folder, TrinityArchive.Hash(resource).ToString("x16") + "." + ending);

        // Null, or why a scene could not be played.
        static string Fault(string folder, int scene)
        {
            string timeline = At(folder, RaidScenes.Timeline(scene), "trtml"), shaders = Path.Combine(folder, "particles.bundle");
            if (!File.Exists(timeline) || !File.Exists(shaders)) return "is not there";
            if (new TrinityTimeline(File.ReadAllBytes(timeline), RaidScenes.Condition).Events.Count == 0) return "has an empty timeline";
            if (!WholeBundle(shaders)) return "has damaged shaders";
            if (Banks(folder).Count == 0) return "has no effects";
            if (scene == RaidScenes.ShieldUp && !File.Exists(At(folder, RaidScenes.LoopBank, "ptcl"))) return "lacks the lasting shield";
            return null;
        }

        /// <summary>The effects of a scene's folder that are there, by the names its timeline uses.</summary>
        internal static HashSet<string> Banks(string folder)
        {
            var found = new HashSet<string>(StringComparer.Ordinal);
            foreach (string scene in PackFolders.GetFiles(folder, "*.bindings"))
            {
                using var r = new BinaryReader(File.OpenRead(scene));
                int count = r.ReadInt32();
                if ((uint)count > 4096) throw new InvalidDataException("Invalid scene bindings");
                for (int i = 0; i < count; i++)
                {
                    string name = r.ReadString(), path = r.ReadString();
                    ulong id = r.ReadUInt64();
                    if (path.EndsWith(".ptcl", StringComparison.Ordinal) && File.Exists(Path.Combine(folder, id.ToString("x16") + ".ptcl"))) found.Add(name);
                }
            }
            return found;
        }

        // A Unity bundle names its own length after three texts: one that was cut short does not have it.
        static bool WholeBundle(string path)
        {
            using var r = new BinaryReader(File.OpenRead(path));
            string Text()
            {
                var s = new System.Text.StringBuilder();
                for (byte b; s.Length < 64 && (b = r.ReadByte()) != 0;) s.Append((char)b);
                return s.ToString();
            }
            if (Text() != "UnityFS") return false;
            r.ReadInt32();
            Text(); Text();
            long length = System.Buffers.Binary.BinaryPrimitives.ReadInt64BigEndian(r.ReadBytes(8));
            return length > 0 && length == File.Length(path);
        }
    }
}
#endif
