using UnityEngine;

public sealed class AndroidHostSmokeMarker : MonoBehaviour
{
    private void Start()
    {
        Debug.Log("LUSTRE_ANDROID_HOST_SMOKE_READY");
    }

    private void OnGUI()
    {
        GUI.Label(new Rect(24, 24, 300, 30), "Lustre Android host smoke test");
    }
}
