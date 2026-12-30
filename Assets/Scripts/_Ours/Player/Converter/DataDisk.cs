// Whether a disk can take a data file (docs/DATA_FILES.md): one game is one file of about 8 GB, the National Dex one of up to about 14 GB.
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

        /// <summary>What a phone needs beside that while it converts: the textures it has encoded, for their copies in other bundles (1.5 GB, gone at the
        /// end). Measured with a game folder and with a .nup file: at most 6.65 GB on the disk at once; this and GameAstc are a tenth more.</summary>
        public const long PhoneWork = 1_000_000_000;

        // What each game gives a National Dex of all Pokémon, in MB, by slot (PcNatDexSources): alone (measured, one import each), and beside Scarlet/Violet or
        // Sword/Shield, which have most of the others' Pokémon already (the files of both, those with the same name counted once).
        static readonly int[] Alone = { 0, 8690, 6680, 720, 2780, 240, 1320, 970, 660, 660 },
            BesideViolet = { 0, 0, 3910, 320, 790, 40, 640, 300, 180, 180 }, BesideShield = { 0, 0, 0, 370, 1320, 50, 580, 260, 190, 190 };

        /// <summary>What a National Dex import from these sources writes: its one file, which is the finished one in the end; nothing else of size lies beside it on the
        /// way. The parts the games share are counted low, and 3 % are added. An earlier import stays until the new one is in place.</summary>
        public static long NationalDex(string[] sources)
        {
            bool Has(int slot) => slot < sources.Length && !string.IsNullOrEmpty(sources[slot]);
            int most = Has(1) ? 1 : Has(2) ? 2 : 0;
            long mb = 0;
            for (int i = 1; i < Alone.Length; i++) if (Has(i)) mb += i == most || most == 0 ? Alone[i] : (most == 1 ? BesideViolet : BesideShield)[i];
            return mb * 1_030_000;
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

        /// <summary>What is free where `folder` is or will be; -1 when the disk does not tell.</summary>
        public static long Free(string folder)
        {
            try
            {
                folder = Path.GetFullPath(folder);
                while (!Directory.Exists(folder)) folder = Path.GetDirectoryName(folder);
                return new DriveInfo(Path.DirectorySeparatorChar == '\\' ? Path.GetPathRoot(folder) : folder).AvailableFreeSpace;
            }
            catch (Exception) { return -1; }
        }

        /// <summary>A file system without files over 4 GB, by the name the system gives it (Linux and macOS: msdos, vfat; Windows: FAT, FAT32).</summary>
        internal static bool Small(string format) =>
            format != null && (format.Equals("msdos", StringComparison.OrdinalIgnoreCase) || format.Equals("vfat", StringComparison.OrdinalIgnoreCase) ||
                               format.StartsWith("FAT", StringComparison.OrdinalIgnoreCase));

        static string Gb(long bytes) => (bytes / 1e9).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " GB";
    }
}
