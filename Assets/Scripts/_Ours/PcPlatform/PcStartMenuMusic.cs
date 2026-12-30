#if !SWITCH
// PC platform layer: the way into the Music menu (PcMusicScreen) from the start menu's Music tab, in its window; and into the Music and Multiplayer menus (PcMultiplayerScreen) in the game, from
// the X menu's items (PcXMenuQuit), in a window of the same kind borrowed for them. NOT shipped code.
using System;
using System.Collections.Generic;
using Dpr.UI;
using SmartPoint.AssetAssistant;

namespace PcPlatform
{
    public sealed partial class PcStartMenu
    {
        UnityEngine.Events.UnityAction<UIWindow> closed;    // in the game: what follows the menu (the X menu)
        UIWindowID cameFrom;
        bool Playing => closed != null;
        PcMusicScreen music;
        bool multiplayer;                                   // in the game: that menu, not Music
        PcMenuScreen over;                                  // the one open in the game
        /// <summary>The Multiplayer menu while it is open (tests).</summary>
        internal static PcMultiplayerScreen Multiplayer { get; private set; }
        /// <summary>The Music menu is open over the running game.</summary>
        internal static bool MusicInGame { get; private set; }

        /// <summary>`then`, once the window this menu borrows can be made: the game lets go of it after the title screen.</summary>
        public static System.Collections.IEnumerator WithWindow(bool there, Action then)
        {
            if (!there) yield return UIManager.Instance.OpLoadWindows(new List<UIWindowID> { UIWindowID.BACKUP_START }, true);
            then();
        }

        public static void OpenMusic(UIWindowID from, UnityEngine.Events.UnityAction<UIWindow> closed)
        {
            var w = UIManager.Instance.CreateUIWindow<BackUpReport>(UIWindowID.BACKUP_START);
            Sequencer.Start(new PcStartMenu(w, null) { closed = closed, cameFrom = from }.Run());
        }

        public static void OpenMultiplayer(UIWindowID from, UnityEngine.Events.UnityAction<UIWindow> closed)
        {
            var w = UIManager.Instance.CreateUIWindow<BackUpReport>(UIWindowID.BACKUP_START);
            Sequencer.Start(new PcStartMenu(w, null) { closed = closed, cameFrom = from, multiplayer = true }.Run());
        }

        // (laid out before it opens: nothing of the borrowed window is seen)
        System.Collections.IEnumerator RunInGame()
        {
            if (multiplayer) over = Multiplayer = new PcMultiplayerScreen(w, ScreenText, LeaveToGame);
            else
            {
                MusicInGame = true;
                over = new PcMusicScreen(w, ScreenText, true, LeaveToGame);
            }
            over.Build(window);
            yield return w.PcOpOpenAsMenu(cameFrom);
            animator = w.GetComponentInChildren<UnityEngine.Animator>(true);
            if (animator != null) animator.enabled = false;
            over.Listen();
            UnityEngine.Debug.Log("[PcStartMenu] " + (multiplayer ? "multiplayer" : "music") + ", in the game");
        }

        void LeaveToGame()
        {
            over.Close();
            MusicInGame = false;
            Multiplayer = null;
            if (animator != null) animator.enabled = true;              // (its close animation)
            w.PcClose(closed);
        }

        /// <summary>From the start menu: at one of its tabs, or (importOf) at a game's import.</summary>
        internal void ShowMusic(int tab, string importOf = null)
        {
            screen.Close();
            screen.Remove();
            music = new PcMusicScreen(w, ScreenText, false, LeaveMusic);
            if (importOf != null) music.OpenImport(importOf);
            else music.OpenAt(tab);
            music.Build(window);
            music.Listen();
        }

        // the start menu again
        void LeaveMusic()
        {
            music.Close();
            music.Remove();
            music = null;
            screen.LookElsewhere();
            screen.Build(window);
            screen.Listen();
        }
    }
}
#endif
