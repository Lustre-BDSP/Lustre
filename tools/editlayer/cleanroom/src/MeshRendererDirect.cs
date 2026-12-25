// Clean-room implementation (pilot 2, batch 4). Written from specs/MeshRendererDirect.CullingCallback.spec.md and
// interface/MeshRendererDirect.interface.md only.
using Unity.Jobs;
using UnityEngine.Rendering;

public partial class MeshRendererDirect
{
    // Ours: the shipped per-batch visibility filling uses a Unity 2019 API that our Unity lacks; nothing is done.
    private JobHandle CullingCallback(BatchRendererGroup rendererGroup, BatchCullingContext cullingContext)
    {
        return default(JobHandle);
    }
}
