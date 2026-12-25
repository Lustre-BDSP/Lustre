// LUSTRE RESTATED (no line of uDPR's source verbatim; same behaviour) - of the harness file sha256 14bb42f9dd78b0dad5e669f8e5031147bf446e08f09c472a8c009ea327681265
// MANUAL (edit layer, ours - multiplayer (MpHeal: nothing without a session)): EvDataManager.EvCmdPokecenPutBall - after the
// nurse puts a ball on the machine, the others in this Pokemon Center are told (MpHeal.TellPut with the ball's place, the ball
// and the Pokemon or null). The PutBall call is wrapped; place and ball are its arguments. The Pokemon is the party member the
// place stands for, not counting eggs, found again here; the party is only read.
namespace Dpr.EvScript {
internal static class patch_EvDataManager_m092
{
	public static void PokecenPutBall__m092(global::FieldPokemonCenterEntity __recv, int index, global::Pml.BallId ballId)
	{
		__recv.PutBall(index, ballId);
		var party = global::PlayerWork.playerParty;
		// the ball slot counts the party without its eggs: find the party member the index-th slot stands for
		uint members = party.GetMemberCount();
		int pokemonIndex = index, seen = 0;
		for (uint slot = 0; slot < members; slot++)
		{
			if (party.GetMemberPointer(slot).IsEgg(global::Pml.PokePara.EggCheckType.BOTH_EGG)) continue;
			if (seen++ == index) { pokemonIndex = (int)slot; break; }
		}
		global::Udpr.Multiplayer.MpHeal.TellPut(index, (int)ballId, pokemonIndex < members ? party.GetMemberPointer((uint)pokemonIndex) : null);
	}
}
}
