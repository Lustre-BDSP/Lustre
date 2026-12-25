// MANUAL (edit layer, ours): PlayerWork.CustomLoadOperation
// - option LumiMode: Luminescent's save load and import replace the load (entry skip);
// - uDPRE 0.5.15 species limit / Nuzlocke: right after the save bytes are read into _saveData (LoadBytes), the Pokedex entries
//   past the save's arrays and the Nuzlocke run come back from the save's side files (ignored unless they pair with this save).
internal partial class patch_PlayerWork : global::PlayerWork
{
	public bool CustomLoadOperation__m056_lumi(out bool __result)
	{
		__result = default;
		if (global::Lumi.LumiMode.On)
		{
			__result = global::Lumi.SaveDex.PlayerWork_CustomLoadOperation(this);
			return true;
		}
		return false;
	}
	public void CustomLoadOperation__m056_sidefiles()
	{
		global::ZukanWorkEx.ApplyLoaded(global::Dpr.NX.SaveSystem.GetLoadedDexEx(), global::Dpr.NX.SaveSystem.GetLoadedSaveHash());
		global::Nuzlocke.NzRun.ApplyLoaded(global::Dpr.NX.SaveSystem.GetLoadedNuzlocke(), global::Dpr.NX.SaveSystem.GetLoadedCrc(), global::Dpr.NX.SaveSystem.GetLoadedLength());
	}
}
