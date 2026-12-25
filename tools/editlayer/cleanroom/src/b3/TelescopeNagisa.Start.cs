// Clean-room implementation of TelescopeNagisa.Start(Vector2Int), written only from the clean-room batch 3 spec
// and its interface.

public partial class TelescopeNagisa
{
    /// <summary>Starts the Sunyshore telescope sequence: remembers the spot, arranges the warp and fades out.</summary>
    public void Start(UnityEngine.Vector2Int eventPos)
    {
        EventPos = eventPos;

        global::PlayerWork.Telescope = true;

        // C10 = 167 (Sunyshore City).
        global::PlayerWork.SetTransitionZone(global::ZoneID.C10, 0);

        // A value (the property is Nullable<LOCATION_WORK>).
        global::DPData.LOCATION_WORK location = new global::DPData.LOCATION_WORK();
        location.zoneID = (int)global::ZoneID.C10;
        location.posX = 846f;
        location.posY = 22f;
        location.posZ = 602f;
        location.dir = 0;
        global::PlayerWork.transitionLocation = location;

        global::Dpr.EvScript.EvDataManager.Instanse.SetNagisaScopeEvent();

        // Default arguments.
        global::SmartPoint.Components.Fader.FadeOut();

        Phase = global::TelescopeNagisa.ScopePhase.Start;
    }
}
