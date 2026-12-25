// Lustre: the Wwise package of a data file or a mod folder. Owned code. A data file is one itself (WwiseTable in PackFile.cs). A mod is an
// ordinary folder, and Wwise looks into every package before it looks at loose files: its sounds go into a package among the working files.
using System;
using System.IO;
using System.Linq;

namespace PcConvert
{
    public static class SoundPackage
    {
        const string Folder = "sounds";

        /// <summary>The package file with the sounds of a data file or mod folder; null: it has none.</summary>
        public static string For(string source)
        {
            string package = Package(source);
            HeldFiles.Opened(package, "Wwise");                    // (asked for by the one that gives it to Wwise)
            return package;
        }

        static string Package(string source)
        {
            if (PackFiles.Split(source, out _, out _))
            {
                var pack = PackFiles.Mount(source);
                if (PackFiles.Loose == null || !PackFolders.Exists(source + "/Audio")) return pack != null && pack.Entries.Any(e => WwiseTable.IsSound(e.Path)) ? pack.FilePath : null;
                // (loose files over it, tests: all of its sounds as they are now)
            }
            if (!PackFolders.Exists(Path.Combine(source, "Audio"))) return null;
            var sounds = PackFolders.GetFiles(Path.Combine(source, "Audio"), "*", SearchOption.AllDirectories)
                .Select(f => (file: f, rel: f.Substring(source.Length + 1).Replace('\\', '/'))).Where(f => WwiseTable.IsSound(f.rel)).ToList();
            if (sounds.Count == 0) return null;
            // made again when a sound came, went or changed
            string mark = string.Join("\n", sounds.Select(f => f.rel + "\t" + PackFiles.Length(f.file) + "\t" + PackFiles.GetLastWriteTimeUtc(f.file).Ticks));
            // (or the mod was imported again: its manifest tells one import from the next, also when the files kept their times)
            string manifest = Path.Combine(source, "Lustre", "mod.json");
            if (PackFiles.Exists(manifest)) mark += "\n" + PackFiles.ReadAllText(manifest);
            string name = Path.GetFileName(source.TrimEnd('/', '\\')), folder = DataPlaces.Work(Folder);
            string stamp = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(mark)));
            // (another one gets another name: the one before it can still be open in another window)
            string to = Path.Combine(folder, name + " " + stamp.Substring(0, 8).ToLowerInvariant() + PackFile.Extension);
            foreach (var old in Directory.GetFiles(folder, "*" + PackFile.Extension))
                if (old != to && Path.GetFileName(old).StartsWith(name + " ", StringComparison.Ordinal) && Path.GetFileName(old).Length == Path.GetFileName(to).Length && HeldFiles.Holder(old) == null)
                    try { File.Delete(old); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            if (Is(to, stamp)) return to;
            // made under a name of its own: another window can be making the same one
            foreach (var left in Directory.GetFiles(folder, "*" + Coming))
                if (File.GetLastWriteTimeUtc(left) < DateTime.UtcNow.AddHours(-1)) try { File.Delete(left); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            string part = to + "." + Guid.NewGuid().ToString("N") + Coming;
            try
            {
                using (var pack2 = PackFile.Write(part))
                {
                    foreach (var (file, rel) in sounds) pack2.Put(rel, PackFiles.ReadAllBytes(file));
                    pack2.SetFact("made of", stamp);
                    pack2.Commit();
                }
                try { HeldFiles.Changing(to); File.Move(part, to, true); }
                catch (Exception x) when ((x is IOException || x is UnauthorizedAccessException) && Is(to, stamp)) { }      // (the other window was first, and Wwise has it open there)
                return to;
            }
            finally { if (File.Exists(part)) File.Delete(part); }
        }

        const string Coming = ".part";

        static bool Is(string package, string stamp)
        {
            try { using var had = File.Exists(package) ? PackFile.Read(package) : null; return had?.Fact("made of") == stamp; }
            catch (InvalidDataException) { return false; }
        }
    }
}
