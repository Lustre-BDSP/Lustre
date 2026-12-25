// LUSTRE RESTATED (no line of uDPR's source verbatim; same behaviour) - of the harness file sha256 9d1495eeac41f57df7a3b51817bd42ae37c3db7029f5c07de09492999abb440d
// MANUAL (edit layer, ours: our code around the generated body): XMenuTop.OpClose writes the menu's items back to
// PlayerWork.topMenu: place and "new" mark of each, then the selected type. Our PcXMenuQuit adds two items that are not the
// game's (QUIT GAME, MULTIPLAYER: ItemType.PcQuit / PcMultiplayer, past the end of the saved list). Without this hook the
// write-back ends in an IndexOutOfRangeException and the party menu never opens. On the state machine, the write-back is
// bracketed:
// - before its first call (get_topMenu, #0/1) the PC items leave _activeItems (PcXMenuQuit.Setup appends them last, so the game's
//   items keep their places); the selected index follows its item, and for a selected PC item the item of the saved selection is
//   selected instead, so the saved selection stays as it was;
// - before the menu is stored (set_topMenu, #0/1) the items and the selected index come back.
// Limit: a PC item the player swapped into the middle of the menu shifts the saved places of the game's items after it down by
// one. Their saved order is the same either way.
namespace Dpr.UI {
internal static class patch_XMenuTop_m038
{
    static readonly System.Collections.Generic.List<(int index, XMenuTopItem item)> removed = new();
    static int savedSelect = -1;

    public static void OpClose__m038_strip(global::Dpr.UI.XMenuTop self)
    {
        removed.Clear();
        savedSelect = self._selectIndex;
        var items = self._activeItems;
        XMenuTopItem selected = savedSelect >= 0 && savedSelect < items.Count ? items[savedSelect] : null;
        for (int i = items.Count; i-- > 0;)   // from the end, so removing keeps the indices ahead valid
            if (global::PcPlatform.PcXMenuQuit.IsPc(items[i])) { removed.Insert(0, (i, items[i])); items.RemoveAt(i); }
        if (removed.Count == 0) return;
        int sel = selected != null ? items.IndexOf(selected) : -1;
        if (sel < 0)
        {
            var current = (int)global::PlayerWork.topMenu.selectType;
            sel = items.FindIndex(x => (int)x.itemType == current);
            if (sel < 0) sel = 0;
        }
        self._selectIndex = sel;
    }
    public static void OpClose__m038_restore(global::Dpr.UI.XMenuTop self)
    {
        if (removed.Count == 0) return;
        foreach (var (index, item) in removed) self._activeItems.Insert(System.Math.Min(index, self._activeItems.Count), item);
        removed.Clear();
        self._selectIndex = savedSelect;
    }
}
}
