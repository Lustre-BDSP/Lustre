// LUSTRE RESTATED (no line of uDPR's source verbatim; same behaviour) - of the harness file sha256 251ad23bf10fdd8f22804532afb7ba93e760f6dc4349bb28dec2e766dba56b1d
// MANUAL (edit layer, ours): Dpr.EncountTools.OnPostBattle - our insertions after a battle. The Nuzlocke call's third argument
// says whether the game copied the party back. The game decides that once, in the test that starts its party write-back, so the
// hook takes that decision over instead of testing again: the entry hook clears __lx_OnPostBattle_reflected, and the condition
// hook at the test's last branch records its result.
using DPData;
using Dpr.BallDeco;
using Dpr.Battle.Logic;
using Dpr.NetworkUtils;
using Dpr.Trainer;
using INL1;
using Pml.PokePara;
using Pml;
using static global::Dpr.EncountTools;
namespace Dpr {
internal static partial class patch_EncountTools
{
	// whether the original took its first if (the party copied back): cleared at entry, recorded at that if's deciding branch
	[global::System.ThreadStatic] static bool __lx_OnPostBattle_reflected;
	public static void OnPostBattle__e_1(global::Dpr.Battle.Logic.BATTLE_SETUP_PARAM bsp, global::Pml.PokeParty iPtrPlayerParty, ref int outEvolveCheckTargetIndices, ref global::System.Collections.IEnumerator outDispError)
	{
		__lx_OnPostBattle_reflected = false;
		global::NatDex.RaidBattle.AfterBattle(bsp, iPtrPlayerParty);      // a raid: the caught boss where the game looks for it, the party untouched
		global::NatDex.TeraWildBattle.AfterBattle(bsp);                 // a wild Terastallized Pokemon: its shards
	}
	public static bool OnPostBattle__h0_1(global::Dpr.Battle.Logic.BATTLE_SETUP_PARAM bsp, global::Pml.PokeParty iPtrPlayerParty, ref int outEvolveCheckTargetIndices, ref global::System.Collections.IEnumerator outDispError, bool __cond)
	{
		__lx_OnPostBattle_reflected = __cond;
		return __cond;
	}
	public static void OnPostBattle__h1_1(global::Dpr.Battle.Logic.BATTLE_SETUP_PARAM bsp, global::Pml.PokeParty iPtrPlayerParty, ref int outEvolveCheckTargetIndices, ref global::System.Collections.IEnumerator outDispError)
	{
                // National Dex mod: a wild Gimmighoul beaten or caught leaves Gimmighoul Coins (Gen9Evolve)
                var outcome = bsp.result;   // a win or a catch
                if (outcome == BtlResult.BTL_RESULT_CAPTURE || outcome == BtlResult.BTL_RESULT_WIN)
                    global::Gen9Evolve.AfterWildBattle(bsp);
	}
	public static void OnPostBattle__h2_1(global::Dpr.Battle.Logic.BATTLE_SETUP_PARAM bsp, global::Pml.PokeParty iPtrPlayerParty, ref int outEvolveCheckTargetIndices, ref global::System.Collections.IEnumerator outDispError, global::Pml.PokePara.PokemonParam capturedPoke)
	{
                    // multiplayer: the other players' feed ("<name> caught <species>!")
                    Udpr.Multiplayer.MpChat.Tell(Udpr.Multiplayer.MpChat.EventKind.Caught, (int)capturedPoke.GetMonsNo());
	}
	public static void OnPostBattle__h3_1(global::Dpr.Battle.Logic.BATTLE_SETUP_PARAM bsp, global::Pml.PokeParty iPtrPlayerParty, ref int outEvolveCheckTargetIndices, ref global::System.Collections.IEnumerator outDispError)
	{
                // uDPRE 0.5.15 Nuzlocke (EncountTools.OnPostBattle): hands the battle result to the Nuzlocke run; the last arg says the party was copied back above
                if (!Udpr.Multiplayer.MpTeamBattle.AfterBattle(bsp, iPtrPlayerParty, ref outEvolveCheckTargetIndices))   // a multiplayer team battle: its own rules
                Nuzlocke.NzBattle.OnPostBattle(bsp, iPtrPlayerParty, __lx_OnPostBattle_reflected);   // ours: the game's decision (see the header)
	}
	public static bool OnPostBattle__h4_1(global::Dpr.Battle.Logic.BATTLE_SETUP_PARAM bsp, global::Pml.PokeParty iPtrPlayerParty, ref int outEvolveCheckTargetIndices, ref global::System.Collections.IEnumerator outDispError, bool __cond)
	{
		// right before the game's Safari test, which calls nothing; ours writes only our own statics
            // uDPRE 0.5.15 roaming (EncountTools.OnPostBattle): notes how the battle ended - a visible wild Pokemon the
            // player ran from stays on the field (PcRoaming.SoloAfterBattle); uDPRE sets PcRoaming's static inline
            global::PcPlatform.PcRoaming.NoteBattleResult(bsp.result);
		return __cond;
	}
}
}
