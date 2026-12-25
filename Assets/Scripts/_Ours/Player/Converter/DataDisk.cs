// Whether a disk can take a data file (docs/DATA_FILES.md): one game is one file of about 8 GB, the National Dex one of about 13 GB.
using System;
using System.IO;

namespace PcConvert
{
    public static class DataDisk
    {
        /// <summary>What preparing a game writes, with a little to spare (measured: 8.15 GB).</summary>
        public const long Game = 8_500_000_000;

        /// <summary>The same for a Mac or a phone, whose textures stay as they are (measured: 5.6 to 6.0 GB with the small file).</summary>
        public const long GameAstc = 6_300_000_000;

        /// <summary>What a National Dex import from these sources writes, about (measured: 8.7 GB with Scarlet/Violet alone, 14.0 GB with five
        /// more; what those share is taken as equal), and what lies beside it while the import works (measured with Legends Arceus alone:
        /// 2.6 GB at the peak, 0.74 GB at the end). An earlier import stays until the new one is in place.</summary>
        public static long NationalDex(string[] sources)
        {
            long bytes = 1_600_000_000;
            for (int i = 1; i < sources.Length; i++) if (!string.IsNullOrEmpty(sources[i])) bytes += i == 1 ? 8_400_000_000 : 1_060_000_000;
            return bytes;
        }

        /// <summary>What a mod with this many bytes of files becomes, at most (measured: Luminescent Platinum, 1.48 GB of files,
        /// 1.87 GB and 0.07 GB of originals, LumiOriginals).</summary>
        public static long Mod(long files) => files + files * 35 / 100 + 20_000_000;

        /// <summary>Why `folder` cannot take a data file that still needs `needed` bytes (0: not asked), or null. A disk that tells nothing about
        /// itself is taken as fit.</summary>
        public static string Problem(string folder, long needed, string what = "Preparing the game")
        {
            try
            {
                folder = Path.GetFullPath(folder);
                while (!Directory.Exists(folder)) folder = Path.GetDirectoryName(folder);
                var disk = new DriveInfo(Path.DirectorySeparatorChar == '\\' ? Path.GetPathRoot(folder) : folder);
                if (Small(disk.DriveFormat))
                    return folder + " is on a disk formatted as FAT32, and such a disk holds no file over 4 GB. Lustre keeps a game in one file of about " +
                           "8 GB. Move the Lustre folder to another disk, or format this one as exFAT or NTFS.";
                if (needed > 0 && disk.AvailableFreeSpace < needed)
                    return what + " needs about " + Gb(needed) + " more on the disk of " + folder + ", and " + Gb(disk.AvailableFreeSpace) + " are free.";
            }
            catch (Exception) { }
            return null;
        }

        /// <summary>A file system without files over 4 GB, by the name the system gives it (Linux and macOS: msdos, vfat; Windows: FAT, FAT32).</summary>
        internal static bool Small(string format) =>
            format != null && (format.Equals("msdos", StringComparison.OrdinalIgnoreCase) || format.Equals("vfat", StringComparison.OrdinalIgnoreCase) ||
                               format.StartsWith("FAT", StringComparison.OrdinalIgnoreCase));

        static string Gb(long bytes) => (bytes / 1e9).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " GB";
    }
}
