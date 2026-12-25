// Clean-room implementation of TradeSecurityController.CreateTradeStateModel(int), written only from
// the clean-room batch 9 spec and its interface.

public partial class TradeSecurityController
{
    /// <summary>Creates the parent trade state model, records the penalty first (anti-disconnect), then Init and the target station.</summary>
    private void CreateTradeStateModel(int stationIndex)
    {
        // Shipped always uses the parent model; a previous model is simply replaced.
        global::TradeStateModel model = new global::TradeParentStateModel();
        tradeStateModel = model;

        model.FirstSave(); // penalty counter 30, player save, penalty time - before Init (keep the order)
        model.Init();      // virtual: the TradeParentStateModel override runs
        model.SetTargetTransitionIndex(stationIndex);
    }
}
