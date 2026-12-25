// Clean-room implementation of the coroutine Dpr.Field.Walking.SanpoPairEngi.DoAction(AIModel), written only from
// the clean-room batch 6 spec and its interface.
// A C# iterator method; replaces the compiler state machine <DoAction>d__1.

namespace Dpr.Field.Walking
{
    public partial class SanpoPairEngi
    {
        /// <summary>"Engi" pair action: both Pokemon play one random animation each, overlapping, via SanpoPairActionCommon.</summary>
        public override System.Collections.IEnumerator DoAction(AIModel model)
        {
            // Hard cast.
            AIFureaiModel fureaiModel = (AIFureaiModel)model;

            // Master first, then slave.
            int masterAnim = fureaiModel.sanpoModel.PairModel.masterPoke.GetAnimRandom();
            int slaveAnim = fureaiModel.sanpoModel.PairModel.slavePoke.GetAnimRandom();

            CorSystem sub = model.corSys.AddSub("");

            SanpoPairActionCommon action = new SanpoPairActionCommon(masterAnim, slaveAnim, true);
            yield return sub.Play(action.DoAction(model));
        }
    }
}
