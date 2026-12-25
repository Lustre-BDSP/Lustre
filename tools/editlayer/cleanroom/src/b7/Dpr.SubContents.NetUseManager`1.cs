// Clean-room implementation of the coroutine Dpr.SubContents.NetUseManager<T>.Start(), written only from
// the clean-room batch 7 spec and its interface.
// C# iterator method replacing <Start>d__8. Base list (SingletonMonoBehaviour<T>) given by the host part; the constraint is
// repeated as the interface asks.

namespace Dpr.SubContents
{
    public abstract partial class NetUseManager<T> where T : global::SmartPoint.AssetAssistant.SingletonMonoBehaviour<T>
    {
        /// <summary>Loads the subclass assets (nested coroutine), then hooks the tick, initialises and creates the session.</summary>
        protected virtual System.Collections.IEnumerator Start()
        {
            // The only wait.
            yield return LoadAsset();

            // Subscribed exactly once.
            global::SmartPoint.AssetAssistant.Sequencer.update -= new global::SmartPoint.AssetAssistant.Sequencer.TickCallback(MyUpdate);
            global::SmartPoint.AssetAssistant.Sequencer.update += new global::SmartPoint.AssetAssistant.Sequencer.TickCallback(MyUpdate);

            global::FieldCanvas.useLateUpdate = true;

            Init();

            netDatas = new System.Collections.Generic.List<global::Dpr.NetworkUtils.INetData>();
            curSaveCount = 0;

            sessionManager = new global::SessionManager();
            sessionManager.Clear();
            sessionManager.OnReceiveData = new System.Action<global::Dpr.NetworkUtils.INetData>(OnReceiveData);
            sessionManager.OnSessionEventCallback = new System.Action<global::Dpr.NetworkUtils.SessionEventData>(OnSessionEvent);
            sessionManager.Init();

            myPlayer = global::EntityManager.activeFieldPlayer.gameObject.AddComponent<global::OnlinePlayerCharacter>();
        }
    }
}
