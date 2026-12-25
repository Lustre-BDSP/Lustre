// Clean-room implementation of the Effect.ParticleToCanvas static initialiser, written only from
// the clean-room batch 2 spec and its interface.
// The field is declared here with its initialiser (the interface's "static constructor / initialiser of" the field);
// the host keeps no second declaration of it.

namespace Effect
{
    public partial class ParticleToCanvas
    {
        // Flattens Z to 1e-05, X and Y unchanged.
        private static readonly UnityEngine.Matrix4x4 s_scaleZ = UnityEngine.Matrix4x4.Scale(new UnityEngine.Vector3(1f, 1f, 1e-05f));
    }
}
