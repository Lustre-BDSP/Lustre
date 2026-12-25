// Clean-room implementation of Dpr.Battle.View.Playables.CameraFilePlayable..ctor(), written only from
// the clean-room batch 2 spec and
// its interface.
// As the interface asks, the two fields are declared here WITH their initialisers (the host keeps no second declaration of
// them); the explicit constructor body stays empty. Initialisers run in this textual order, then the base constructor.

namespace Dpr.Battle.View.Playables
{
    public partial class CameraFilePlayable
    {
        // A fresh CameraData.
        private global::Dpr.Battle.View.Playables.CameraData _cameraData = global::Dpr.Battle.View.Playables.CameraData.Factory();

        // The default shake parameters (Factory's default argument, false).
        private global::Dpr.Battle.View.Playables.ShakeParam _shakeParam = global::Dpr.Battle.View.Playables.ShakeParam.Factory(false);

        public CameraFilePlayable()
        {
        }
    }
}
