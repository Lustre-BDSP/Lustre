// MANUAL (edit layer, ours - the PC Multiplayer and Music items of the X menu; added ItemType values, 21 and 22): XMenuTop.OpenItem has
// GetWindowId inlined, so that method's own hook never ran there: the inlined copy indexed past _windowIds and threw before the menu
// closed. The entry skip takes the added values only: it closes the menu and opens the item's page (PcStartMenu.OpenMusic / OpenMultiplayer)
// in the window both borrow, the title screen's backup window - loaded first where the game has let go of it, with this menu still in
// front. For every item of the game the generated body runs unchanged.
namespace Dpr.UI {
internal static class patch_XMenuTop_m163
{
	public static bool OpenItem__m163(global::Dpr.UI.XMenuTop self, global::Dpr.UI.XMenuTop.ItemType itemType)
	{
		bool music = itemType == global::PcPlatform.PcXMenuQuit.MusicType;
		if (!music && itemType != global::Dpr.UI.XMenuTop.ItemType.PcMultiplayer) return false;
		self._input.inputEnabled = false;
		var ui = global::Dpr.UI.UIManager.Instance;
		bool there = ui._objectPool._dict.ContainsKey(global::UIWindowID.BACKUP_START);
		global::SmartPoint.AssetAssistant.Sequencer.Start(global::PcPlatform.PcStartMenu.WithWindow(there, () => self.Close(__ =>
		{
			self._saveOnClosed = self.onClosed;
			global::PcPlatform.PcXMenuQuit.ReturnTo = music ? global::PcPlatform.PcXMenuQuit.MusicName : global::PcPlatform.PcXMenuQuit.MultiplayerName;
			if (music) global::PcPlatform.PcStartMenu.OpenMusic(self.instance.windowId, self.OnItemClosed);
			else global::PcPlatform.PcStartMenu.OpenMultiplayer(self.instance.windowId, self.OnItemClosed);
		}, false, global::UIWindowID.BACKUP_START)));
		return true;
	}
}
}
