// Clean-room implementation of UnionRoomManager.SetMatchingParam(MatchingParam), written only from
// the clean-room batch 3 spec and its interface.

public partial class UnionRoomManager
{
    /// <summary>Stores the matching parameters (struct copy) into the inherited field. No base call.</summary>
    public override void SetMatchingParam(global::Dpr.SubContents.MatchingParam matchingParam)
    {
        this.matchingParam = matchingParam;
    }
}
