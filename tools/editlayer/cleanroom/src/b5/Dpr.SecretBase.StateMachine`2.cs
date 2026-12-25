// Clean-room implementation of Dpr.SecretBase.StateMachine<T, Owner>.AddState(StateBase<T, Owner>), written only from
// the clean-room batch 5 spec and its interface.

namespace Dpr.SecretBase
{
    public partial class StateMachine<T, Owner>
    {
        /// <summary>Registers a state under its own id (Dictionary.Add: a duplicate id throws; the state is not entered).</summary>
        public void AddState(StateBase<T, Owner> state)
        {
            states.Add(state.Type, state);
        }
    }
}
