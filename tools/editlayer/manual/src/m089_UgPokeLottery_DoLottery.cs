// MANUAL (edit layer, ours - the wild randomizer (option, off by default)): UgPokeLottery.DoLottery - each hideaway Pokemon's
// replacement, made the game's way (CreatePokemonParam_by_Tokusei with the lottery's rare-try count); only species the
// Underground has data for. An exit hook on the slots the method returns. The rare-try count is 2 while the Kouseki bonus time
// runs, else 1, as in the method.
namespace Dpr.UnderGround {
internal partial class patch_UgPokeLottery : global::Dpr.UnderGround.UgPokeLottery
{
	public global::System.Collections.Generic.List<global::Dpr.UnderGround.UgPokeLottery.PokeSlot> DoLottery__m089(int randMarkID, global::System.Collections.Generic.List<global::Dpr.UnderGround.UgPokeLottery.PokeSlot> slots)
	{
		if (!global::PcRandomizer.On || slots == null) return slots;
		byte rareTryCount = global::Dpr.UnderGround.UgFieldManager.Instance.KousekiBonusTime > 0f ? (byte)2 : (byte)1;
		int zone = (int)global::PlayerWork.zoneID;
		foreach (var slot in slots)
		{
			if (slot.param == null) continue;
			int sp = (int)slot.param.GetMonsNo();
			int to = global::PcRandomizer.Underground(sp, zone, x => global::UgResManager.GetUgPokeData((global::Pml.MonsNo)x) != null);
			if (to != sp) slot.param = CreatePokemonParam_by_Tokusei((global::Pml.MonsNo)to, rareTryCount);
		}
		return slots;
	}
}
}
