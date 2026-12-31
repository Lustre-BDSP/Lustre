#if !SWITCH
// PC platform layer, phones: the two ways to a game, a mod, the National Dex or music there. Converting it on the phone, or taking the files a computer made
// ("Prepare for a phone"). Both are offered side by side, with the same words everywhere (PcFirstRun, the start menu's pages).
using System.Globalization;

namespace PcPlatform
{
    public static class PcPhoneWays
    {
        /// <summary>This phone can convert by itself: "Convert here" is offered.
        /// (tests: LUSTRE_PHONE_CONVERTS=1)</summary>
        public static bool CanConvert => PcTarget.Phone && (Converter || PcEnvironment.Get("PHONE_CONVERTS") == "1");
        const bool Converter = true;

        /// <summary>The free memory converting the game needs, in bytes: what the app still has to be allowed to take when it begins. Measured 2026-12-27 in the phones' player
        /// (IL2CPP, 3,376 MB, two workers, for the iPhone): from 145 MB on the first page to 2,495 MB while the generated code is written, and 15 % more.
        /// (tests: LUSTRE_PHONE_NEEDS_MB)</summary>
        const long NeededMemory = 2700L << 20;

        public const string Here = "Convert here", FromComputer = "Take files from a computer", Anyway = "Try anyway";

        /// <summary>The room converting the game still needs, and what is free; short: it is not enough.</summary>
        public static string Room(out bool isShort)
        {
            long needed = PcPrepare.StillNeeds, free = PcConvert.DataDisk.Free(PcData.Folder);
            isShort = free >= 0 && free < needed;
            return "It needs about " + Gb(needed) + " GB of free space" + (free < 0 ? "." : ", and " + Gb(free) + " GB are free.") + (isShort ? " Please make room first." : "");
        }

        /// <summary>How the player's copy of the game gets into the app's folder.</summary>
        public static string CopyWords =>
#if UNITY_ANDROID && !UNITY_EDITOR
            "- with a computer and a cable: Android > data > " + UnityEngine.Application.identifier + " > files";
#else
            "- with a computer and the cable: your iPhone > Files, and drag the folder onto Lustre\n- or in the Files app: On My iPhone (or iPad) > Lustre";
#endif

        /// <summary>Why converting on this phone will probably not come to its end, or null.</summary>
        public static string TooLittleMemory(long measured = NeededMemory)
        {
            long needed = long.TryParse(PcEnvironment.Get("PHONE_NEEDS_MB"), NumberStyles.None, CultureInfo.InvariantCulture, out long mb) ? mb << 20 : measured;
            if (needed <= 0) return null;
            long free = PcMemory.Available();
            return free <= 0 || free >= needed ? null : TooLittle;
        }

        /// <summary>The free memory a mod's import needs beside the open menu. (measured in the phone's player with two workers, growth over the start: a characters
        /// pack, archive 0.36 GB: 210 MB; a mod of 1,800 bundles, 0.43 GB: 936 MB; Luminescent Platinum, 1.25 GB: 1,226 MB)</summary>
        public static long ModMemory(string archive)
        {
            long size;
            try { size = new System.IO.FileInfo(archive).Length; }
            catch (System.Exception) { return 0; }                                                  // (a folder, or it is gone: the import says so)
            return (size > 800L << 20 ? 1300L : size > 100L << 20 ? 1000L : 400L) << 20;
        }

        /// <summary>The free memory a National Dex import needs beside the open menu. (measured 2026-12-28 in the phones' kind of player on a computer, 3,376 MB, no swap, four cores: all
        /// nine games from 158 MB at the start to 1,126 MB, two species out of all nine from 151 to 1,163 MB; the larger growth and 15 % more, rounded up)</summary>
        public const long DexMemory = 1200L << 20;

        /// <summary>Before and during a long run.</summary>
        public const string KeepOpen = "Keep Lustre open and in front, and the phone on its charger.";

        /// <summary>Why the phone ended the app during a conversion, as far as its last sign of life tells (PcStageLog).</summary>
        public static string EndedWhy(PcStageLog.Ended e) => e.Away ? "Lustre was not in front then, and the phone may end what is not in front. Please leave Lustre open until it is done."
            : e.OwnFault ? "Lustre ended by an error of its own. If it happens again, please report it with the log."
            : e.ShortOfMemory ? "The phone ended Lustre, most likely for its memory. Close other apps before you try again, or let a computer make the files."
            : "Lustre was closed from outside: by hand, by the phone or because it switched off. Please leave Lustre open until it is done.";

        /// <summary>Why something that needs so many bytes cannot start, in words the menus have in every language; null when there is room.</summary>
        public static string NoRoom(string folder, long needed)
        {
            long free = PcConvert.DataDisk.Free(folder);
            return free >= 0 && free < needed ? PcSaid.Of("This needs about {0} GB of free space, and {1} GB are free.", Gb(needed), Gb(free)) : PcConvert.DataDisk.Problem(folder, 0);
        }
        static string Gb(long bytes) => (bytes / 1e9).ToString("0.0", CultureInfo.InvariantCulture);

        public const string TooLittle = "Too little free memory: this would probably be ended before it is done. Close other apps, or use a computer.";
    }
}
#endif
