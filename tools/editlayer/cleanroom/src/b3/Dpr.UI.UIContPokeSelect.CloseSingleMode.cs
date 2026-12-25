// Clean-room implementation of Dpr.UI.UIContPokeSelect.CloseSingleMode(), written only from
// the clean-room batch 3 spec and its interface.

namespace Dpr.UI
{
    public partial class UIContPokeSelect
    {
        /// <summary>Ends the single-contest Pokemon selection with the stored result.</summary>
        private void CloseSingleMode()
        {
            // ContestMenuEventID.Decide = 0.
            if (_resultEventID == 0)
            {
                global::SmartPoint.AssetAssistant.Sequencer.Start(TransitionSelectContestWazaMenu());
                return;
            }

            global::FlagWork.SetWork(_resultWorkIndex, (int)_resultEventID);
            global::SmartPoint.AssetAssistant.Sequencer.Start(OpClose());
        }
    }
}
