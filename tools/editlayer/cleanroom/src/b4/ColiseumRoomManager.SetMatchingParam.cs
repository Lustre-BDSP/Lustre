// Clean-room implementation of ColiseumRoomManager.SetMatchingParam(MatchingParam), written only from
// the clean-room batch 4 spec and its interface.

public partial class ColiseumRoomManager
{
    /// <summary>Stores the matching parameters (struct copy) in the inherited field; nothing else.</summary>
    public override void SetMatchingParam(global::Dpr.SubContents.MatchingParam matchingParam)
    {
        this.matchingParam = matchingParam;
    }
}
