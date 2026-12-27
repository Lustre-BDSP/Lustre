#if !SWITCH
// PC platform layer: soft reset + fast boot (Options > Game > Soft reset, PcQolOptions).
// L + R + Minus + Plus held together on a controller - or Ctrl + R on
// the keyboard - starts the player again (PcProgram.Relaunch, as the start menu does for another game) with --softreset: the
// same game straight into its save, without the start menu, the logos and the title screen (Title.Initialize -> PcSoftReset.FastBoot
// -> the title's own Continue path). For shiny hunting and resets before a battle; nothing is saved first.
// Never during a multiplayer session or a local-wireless link (the others would see a player vanish mid-trade / battle), never
// while the game writes its save (the reset waits for the write to end). Only where the player can start itself again (Linux,
// macOS, Windows): the row is hidden elsewhere (iOS never quits itself; Android has no relaunch yet).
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
                return p == RuntimePlatform.LinuxPlayer || p == RuntimePlatform.WindowsPlayer || p == RuntimePlatform.OSXPlayer
                    || p == RuntimePlatform.LinuxEditor || p == RuntimePlatform.WindowsEditor || p == RuntimePlatform.OSXEditor;
            }
        }

        /// <summary>This run was started by a soft reset: the title goes straight to the save (Title.Initialize).</summary>
        public static bool FastBoot => PcArgs.Has(Flag);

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
                PcConfig.Log("soft reset: this run starts straight into the save");
        }

        void Update()
        {
            if (resetting)
                return;
            bool held = (GameController.on & Combo) == Combo;
            bool pressed = held && !wasHeld;
            wasHeld = held;
            if (!pressed && Input.GetKeyDown(KeyCode.R) && (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)))
                pressed = true;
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
            PcProgram.Relaunch(PcProgram.ArgsFor(new[] { "--mods", "--start-menu", "--relaunched", Flag }, new[] { "--game", "--mod", "--mod-for" },
                "--game", PcMods.Game, "--relaunched", Flag));
            // (only reached when the relaunch failed)
            UnityEngine.Debug.LogWarning("[PcPlatform] soft reset: the relaunch failed - playing on");
            try { SmartPoint.Components.Fader.FadeIn(0.2f); } catch (Exception) { }
            resetting = false;
        }
    }
}
#endif
