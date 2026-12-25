#if !SWITCH
// National Dex mod (2026-11-28, tools/cries.py): the cries Luminescent's sound bank lacks - #1011..1025 and Bloodmoon Ursaluna
// from the player's Violet dump, and events for forms without their own (Scatterbug / Spewpa patterns, Arceus 18, the new
// species' forms) - are in the mod's own Wwise bank, NatDexVoice.bnk (Audio/GeneratedSoundBanks/<platform>/, a mod bank
// folder PcDataWwise already gives Wwise). Its events carry the game's own names (PLAY_PV_1011_00_00 ...), so every
// place that plays a cry finds them once the bank is loaded; this loads it next to the game's main bank, with the mod there.
public static class NatDexCries
{
	public const string Bank = "NatDexVoice";

	/// <summary>Called by AudioManager.Start after it asked for the main bank (Delphis_Main).</summary>
	public static void Load(global::Audio.AudioManager manager)
	{
		if (manager == null || !NatDexFossils.On)
			return;
		string rel = "Audio/GeneratedSoundBanks/" + global::PcPlatform.PcData.WwiseBankFolder + "/" + Bank + ".bnk";
		if (global::PcPlatform.PcMods.ModFilePath(rel) == null)
		{
			UnityEngine.Debug.Log("[NatDexCries] the National Dex mod has no " + Bank + ".bnk - #1011..1025 stay silent");
			return;
		}
		var p = default(global::Audio.AudioManager.LoadParam);
		p.bankName = Bank;
		manager.Load(p, d => UnityEngine.Debug.Log("[NatDexCries] " + Bank + " loaded (bank id " + (d != null ? d._bankId : 0) + ")"));
	}
}
#endif
