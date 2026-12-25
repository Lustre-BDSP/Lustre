// Clean-room implementation of Dpr.FureaiHiroba.FureaiPokeController.PlayerNear(), written only from
// the clean-room batch 6 spec and
// its interface.

namespace Dpr.FureaiHiroba
{
    public sealed partial class FureaiPokeController
    {
        /// <summary>Raises OnPlayerNear with this controller's model (no null check on the delegate - shipped).</summary>
        public void PlayerNear()
        {
            // Delegate field read first, then the model property; no subscribers -> NullReferenceException (shipped).
            OnPlayerNear(model);
        }
    }
}
