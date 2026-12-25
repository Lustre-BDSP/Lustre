// MANUAL (edit layer, ours - the PC Multiplayer item of the X menu; an added ItemType value, 21): XMenuTop.OpenItem has
// GetWindowId inlined, so that method's own hook (PcMultiplayer opens the Options window) never ran there: the inlined copy
// indexed past _windowIds and threw before the menu closed. The entry skip takes the added value only: it closes the menu with
// the window from GetWindowId, and the callback opens the Options window in its multiplayer mode. For every item of the game the
// generated body runs unchanged.
namespace Dpr.UI {
internal static class patch_XMenuTop_m163
{
	public static bool OpenItem__m163(global::Dpr.UI.XMenuTop self, global::Dpr.UI.XMenuTop.ItemType itemType)
	{
		if (itemType != global::Dpr.UI.XMenuTop.ItemType.PcMultiplayer) return false;
		self.Close(__ =>
		{
			self._saveOnClosed = self.onClosed;
			global::PcPlatform.PcMultiplayerOptions.Opening = true;
			global::PcPlatform.PcXMenuQuit.ReturnToMultiplayer = true;
			global::Dpr.UI.SettingWindow window = global::Dpr.UI.UIManager.Instance.CreateUIWindow<global::Dpr.UI.SettingWindow>(global::UIWindowID.SETTING);
			window.onClosed = self.OnItemClosed;
			window.Open(self.instance.windowId);
		}, false, self.GetWindowId(itemType));
		return true;
	}
}
}
