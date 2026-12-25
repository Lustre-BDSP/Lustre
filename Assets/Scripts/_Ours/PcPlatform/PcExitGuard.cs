#if !SWITCH
// PC platform layer: the Switch's "exit request handling section" for a PC player.
//
// Shipped, SaveSystem.SaveAsync enters UnityEngine.Switch.Notification.EnterExitRequestHandlingSection() and OnPostSave leaves it: a
// system exit request (HOME -> close) is held back while the save file is written. A PC player closes through its window (X, Alt+F4)
// or Application.Quit; this holds that close back the same way (Application.wantsToQuit returns false while a save is in progress)
// and carries it out as soon as the save is done, so a quit never cuts a save file in half. SaveSystem's thread is a background
// thread on PC (an idle save loop must never keep the process alive - IL2CPP joins foreground threads at shutdown).
using System.Threading;
using UnityEngine;

namespace PcPlatform
{
    public static class PcExitGuard
    {
        static int depth;
        static bool quitRequested;
        /// <summary>The window is closing as soon as the save is written.</summary>
        internal static bool Waits => quitRequested;

        // True once the player is shutting down (Application.quitting, before the objects' OnDisable/OnDestroy). Unity 2022 unloads
        // assets before some OnDestroy handlers run; releases that would touch them check this (nothing to free, the process ends).
        public static bool Quitting { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            Application.wantsToQuit += WantsToQuit;
            Application.quitting += Closing;
        }

        // closing for good: from here on nothing calls it off
        static void Closing()
        {
            if (Quitting) return;
            Quitting = true;
            PcClosing.Begin();
        }

        // (nothing else of ours answers wantsToQuit: a yes here is final)
        static bool WantsToQuit()
        {
            if (!MayQuit()) return false;
            Closing();
            return true;
        }

        static bool MayQuit()
        {
            if (depth <= 0)
                return true;
            // the save cannot be written, the player has read so (PcSaveNotice) and closes the window again
            if (quitRequested && PcSaveNotice.Shown)
            {
                PcConfig.Log("exit: closing without the save that could not be written");
                return true;
            }
            if (!quitRequested)
                PcConfig.Log("exit: a save is being written - the game closes as soon as it is done");
            quitRequested = true;
            return false;
        }

        // SaveSystem.SaveAsync (main thread)
        public static void Enter()
        {
            depth++;
            if (Interlocked.Exchange(ref asked, 1) == 0) PcClosing.Hold();
        }

        // a save asked for and not begun yet: PcClosing waits for it too (the save thread; PcSaveWriter holds it while it writes)
        static int asked;
        internal static void Tried()
        {
            if (Interlocked.Exchange(ref asked, 0) == 1) PcClosing.Release();
        }

        // SaveSystem.OnPostSave (posted back to the main thread)
        public static void Leave()
        {
            if (depth > 0)
                depth--;
            if (depth == 0 && quitRequested)
            {
                quitRequested = false;
                PcConfig.Log("exit: save written - closing");
                Application.Quit();
            }
        }
    }
}
#endif
