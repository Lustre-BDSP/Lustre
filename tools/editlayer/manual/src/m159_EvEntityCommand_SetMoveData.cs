// CARRIES: EvEntityCommand::SetMoveData()
// MANUAL (edit layer, ours - Dechibified Platinum mod: a model whose walk slot holds a run cycle turns in place instead of
// walking): EvEntityCommand.SetMoveData - a character other than the player whose walk animation is a run cycle (Pc_WalkIsRun,
// our added member) does not play the walk while it turns. IL2CPP inlined GetIsDirPlayWalking, which decides that, into
// SetMoveData: the generated body has ONE shared copy of its test for a turn of 30 degrees or more (all turn commands branch to
// it), followed by the third of the body's six SetAnimation calls. A condition hook there also asks our rule; with no mod model
// it is the original.
internal static class patch_EvEntityCommand_m159
{
	public static bool Walk__m159(global::EvEntityCommand self, bool __cond)
	{
		return __cond && !(self._playerEntity == null && self._charEntity != null
			&& self._charEntity.Pc_WalkIsRun(self._charEntity.GetWalkAnimationIndex()));
	}
}
