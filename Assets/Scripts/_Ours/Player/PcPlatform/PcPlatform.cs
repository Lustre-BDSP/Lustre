#if !SWITCH
// PC platform layer: The shipped game calls the Switch SDK
// through `extern` declarations in nn/, Dpr/NX/, RestartUtility, PlayReportEvent, SwitchNativeUtils ...; on PC each of those
// declarations is `#if SWITCH extern ... #else { PC body } #endif` and the PC bodies call into this folder.
// Game files are not edited.
using System;
using System.IO;
using UnityEngine;

namespace PcPlatform
{
    // The emulated console: one user account, the Ryujinx default profile, so a save written here is the save Ryujinx reads
    // (the same game state on both sides).
    public static class PcConfig
    {
        // Ryujinx AccountManager.DefaultUserId = new UserId("00000000000000010000000000000000") = High 1, Low 0 (reference tree 475615f,
        // Ryujinx.HLE/HOS/Services/Account/Acc/AccountManager.cs l.17); UserId.Write puts High first, so the guest's
        // nn::account::Uid is {_data[0] = 1, _data[1] = 0}. Name "RyuPlayer".
        public static ulong UserId0 = 0x0000000000000001UL;
        public static ulong UserId1 = 0x0000000000000000UL;
        public static string Nickname = "RyuPlayer";

        // The console time zone = the host's (the game reads System.DateTime.Now directly, which Mono answers in the Windows zone):
        // the tz database name + abbreviation of the Windows zone "SE Asia Standard Time". The reference emulator MUST run with
        // --system-timezone <TimeZoneLocation> (tools/ryubing_run.py does), or the two in-game clocks differ by the zone offset.
        public static string TimeZoneLocation = "Asia/Bangkok";
        public static string TimeZoneAbbreviation = "+07";

        // the edition's title id (Brilliant Diamond 0100000011D90000, Shining Pearl 010018E011D92000); the save directory is keyed by it
        public static ulong ApplicationId => IsShiningPearl ? 0x010018E011D92000UL : 0x0100000011D90000UL;

        /// <summary>This run plays Shining Pearl (PcEdition).</summary>
        public static bool IsShiningPearl => PcEdition.ShiningPearl;
        /// <summary>PlayerWork.cassetVersion of the edition: 48 Brilliant Diamond (GRP_OPT_VER_DPR_B), 49 Shining Pearl.</summary>
        public static int CassetVersion => IsShiningPearl ? 49 : 48;
        /// <summary>The save's MYSTATUS.rom_code the edition writes: 0 Brilliant Diamond, 1 Shining Pearl.</summary>
        public static byte RomCode => (byte)(IsShiningPearl ? 1 : 0);

        static string _root;

        // the save folder of the game played (saves/<game>: PcMods)
        public static string Root
        {
            get
            {
                if (_root == null)
                {
                    string root = PcMods.SaveRoot;                       // a game mod keeps its own
                    Directory.CreateDirectory(root);
                    _root = root;                                        // (only once it exists: a failure is tried again)
                }
                return _root;
            }
        }

        public static void Log(string message)
        {
            UnityEngine.Debug.Log("[PcPlatform] " + message);
        }
    }

    // nn::Abort ends the process on the console; in the editor it becomes an exception the play log records with its stack.
    public class NnAbortException : Exception
    {
        public NnAbortException(string message) : base("nn::Abort: " + message) { }
    }

    // A Switch SDK entry point the PC layer does not implement (never reached on the play-test route so far). Loud on purpose.
    public static class Unsupported
    {
        public static Exception Api(string api)
        {
            return new NotSupportedException("[PcPlatform] Switch API not available on PC: " + api);
        }
    }
}
#endif
