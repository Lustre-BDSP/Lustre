// Clean-room implementation of Dpr.SubContents.NetUseManager<T>.OnDestroy(), written only from
// the clean-room batch 4 spec and its interface.

namespace Dpr.SubContents
{
    public abstract partial class NetUseManager<T>
    {
        /// <summary>Unhooks the callbacks, destroys the opcode manager / session / own player and drops the references.</summary>
        protected virtual void OnDestroy()
        {
            // 1.-2. Delegate removal (MyUpdate dispatches virtually to the subclass override).
            global::SmartPoint.AssetAssistant.Sequencer.update -= new global::SmartPoint.AssetAssistant.Sequencer.TickCallback(MyUpdate);
            FieldManager.Instance.OnZoneChangeEvent -= new System.Action(OnZoneChange);

            FieldCanvas.useLateUpdate = false;

            // 4.-5.
            _OpcManager.Destroy();
            _OpcManager = null;
            netDatas.Clear();
            netDatas = null;

            // 6.-8.
            sessionManager.Destroy();
            global::Dpr.NetworkUtils.NetworkManager.FinishSession();
            UnityEngine.Object.Destroy(myPlayer);

            // No base OnDestroy call.
            sessionManager = null;
            myPlayer = null;
            netRequestData = null;
            enableZones = null;
        }
    }
}
