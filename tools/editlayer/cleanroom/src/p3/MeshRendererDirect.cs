// Clean-room implementation (pilot 3, batch 3) - written from pilot3/interface + pilot3/specs only.

public partial class MeshRendererDirect
{
    // Spec: MeshRendererDirect.OnEnable
    // The host's LateUpdate draws the packets while `drawing` is true; no BatchRendererGroup is used.
    private void OnEnable()
    {
        drawing = renderPackets != null && renderPackets.Length > 0;
    }
}
