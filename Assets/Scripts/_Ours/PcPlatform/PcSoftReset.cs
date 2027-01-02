#if !SWITCH
// PC platform layer: soft reset + fast boot (Options > Game > Soft reset, PcQolOptions).
// L + R + Minus + Plus held together on a controller - or Ctrl + R on
// the keyboard, or by touch the row of the ☰ menu (PcTouchControls: tapped twice) - starts the player again (PcProgram.Relaunch, as the start menu does for another game) with --softreset: the
// same game straight into its save, without the start menu, the logos and the title screen (Title.Initialize -> IntoSave
// -> the title's own Continue path); a missing or damaged save gets the normal opening and title. For shiny hunting and resets before a battle; nothing is saved first.
// Never during a multiplayer session or a local-wireless link (the others would see a player vanish mid-trade / battle), never
// while the game writes its save (the reset waits for the write to end). Only where the player can start itself again (Linux,
// macOS, Windows, Android): the row is hidden on an iPhone, where no app can.
using System;
using UnityEngine;

namespace PcPlatform
{
    public class PcSoftReset : MonoBehaviour
    {
        // GameController's button bits (nn::hid::NpadButton): L, R, Plus, Minus
        const int Combo = 0x40 | 0x80 | 0x400 | 0x800;
        public const string Flag = "--softreset";

        static bool wasHeld, pending, resetting;

        /// <summary>The player can start itself again here (the Soft reset row is shown).</summary>
        public static bool Supported
        {
            get
            {
                var p = Application.platform;
                return p == RuntimePlatform.LinuxPlayer || p == RuntimePlatform.Android || p == RuntimePlatform.WindowsPlayer || p == RuntimePlatform.OSXPlayer
                    || p == RuntimePlatform.LinuxEditor || p == RuntimePlatform.WindowsEditor || p == RuntimePlatform.OSXEditor;
            }
        }

        /// <summary>This run was started by a soft reset.</summary>
        public static bool FastBoot => PcArgs.Has(Flag);

        static bool titleSeen;

        /// <summary>The title is left at once for the save (Title.Initialize): once, on the first title of a run that a soft reset started - a title
        /// the game comes back to later, after its ending, is shown - and only with a save that could be read.</summary>
        public static bool IntoSave()
        {
            if (!FastBoot || titleSeen)
                return false;
            titleSeen = true;
            var read = PlayerWork.GetLoadResult();
            bool ok = read == PlayerWork.LoadResult.SUCCESS;
            if (ok)
                PcTest.Probe("soft_reset_into_save");
            UnityEngine.Debug.Log("[PcPlatform] soft reset: " + (ok ? "into the save, no title" : "the save cannot be loaded (" + read + "): the normal opening"));
            return ok;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            if (!Supported)
                return;
            var go = new GameObject("PcSoftReset");
            go.hideFlags = HideFlags.HideInHierarchy;
            DontDestroyOnLoad(go);
            go.AddComponent<PcSoftReset>();
            if (FastBoot)
                PcConfig.Log("soft reset: this run was started by one");
        }

        static bool requested;

        /// <summary>As the buttons do it (the touch controls' row).</summary>
        public static void Request() => requested = true;

        void Update()
        {
            if (resetting)
                return;
            bool held = (GameController.on & Combo) == Combo;
            bool pressed = held && !wasHeld;
            wasHeld = held;
            if (!pressed && Input.GetKeyDown(KeyCode.R) && (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)))
                pressed = true;
            pressed |= requested;
            requested = false;
            if (pressed && PcQolOptions.SoftReset)
            {
                string why = Blocked();
                if (why != null)
                {
                    UnityEngine.Debug.Log("[PcPlatform] soft reset: not now (" + why + ")");
                    return;
                }
                pending = true;
            }
            if (!pending)
                return;
            if (Saving())
                return;          // (the save being written ends first)
            pending = false;
            resetting = true;
            StartCoroutine(Reset());
        }

        // why a soft reset cannot happen now, null = it can
        static string Blocked()
        {
            try
            {
                if (Udpr.Multiplayer.MpSession.Current != null)
                    return "a multiplayer session";
                if (global::Dpr.NetworkUtils.NetworkManager.IsConnect)
                    return "a link";
            }
            catch (Exception)
            {
            }
            return null;
        }

        static bool Saving()
        {
            try
            {
                return PlayerWork.IsSaveSystemBusy() || PlayerWork.IsAutoSaveSystemBusy();
            }
            catch (Exception)
            {
                return false;
            }
        }

        System.Collections.IEnumerator Reset()
        {
            UnityEngine.Debug.Log("[PcPlatform] soft reset: starting " + PcMods.Game + " again into its save");
            try
            {
                SmartPoint.Components.Fader.fadeMode = SmartPoint.Components.Fader.FadeMode.Color;
                SmartPoint.Components.Fader.fillColor = Color.black;
                SmartPoint.Components.Fader.FadeOut(0.2f);
            }
            catch (Exception)
            {
            }
            yield return new WaitForSecondsRealtime(0.25f);
            PcProgram.Relaunch(PcProgram.ArgsFor(new[] { "--mods", "--start-menu", "--last-game", "--relaunched", Flag }, new[] { "--game", "--mod", "--mod-for" },
                "--game", PcMods.Game, "--relaunched", Flag));
            // (only reached when the relaunch failed)
            UnityEngine.Debug.LogWarning("[PcPlatform] soft reset: the relaunch failed - playing on");
            try { SmartPoint.Components.Fader.FadeIn(0.2f); } catch (Exception) { }
            resetting = false;
        }
    }
}
#endif
