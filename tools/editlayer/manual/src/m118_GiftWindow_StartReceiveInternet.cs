// MANUAL (edit layer, ours - PC Mystery Gift from gift files (PcGiftFiles) in place of the Switch server):
// GiftWindow.StartReceiveInternet - on PC the whole body is ours and never reaches the game's ConnectInternet (Switch network)
// part: without gift files a message says where they go, and once it closes the main menu is back; else the list of the gifts
// opens. An entry skip on the kickoff method returns our own iterator (the compiler builds its state machine in the patch), so
// the generated one is never created.
namespace Dpr.UI {
internal static class patch_GiftWindow_m118
{
	public static bool StartReceiveInternet__m118(global::Dpr.UI.GiftWindow self, out global::System.Collections.IEnumerator __result)
	{
		__result = Ours(self);
		return true;
	}

	static global::System.Collections.IEnumerator Ours(global::Dpr.UI.GiftWindow self)
	{
		if (global::PcPlatform.PcGiftFiles.Read(out int giftFiles) == null)
		{
			bool shown = true;
			global::Nuzlocke.NzText.Show(global::PcPlatform.PcStartMenuWords.W(
				"No Mystery Gift files found. Put gift files (.wb8) in {0}, then choose Get via Internet again.", global::PcPlatform.PcGiftFiles.Folder),
				() => shown = false, null, true);
			while (shown)
				yield return null;
			self.ShowMainMenuWindow();
			yield break;
		}
		yield return self.DownloadList(9999, false);
	}
}
}
