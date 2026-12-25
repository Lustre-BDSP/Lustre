// Clean-room implementation (pilot 5, batch 1). Spec: specs/CameraSortTragroups.OnPreCull.spec.md
// The camera message OnPreCull no longer exists; the work runs in a URP beginCameraRendering handler.
using UnityEngine;
using UnityEngine.Rendering;

public partial class CameraSortTragroups : MonoBehaviour
{
    private void OnEnable()
    {
        RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
    }

    private void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
    }

    private void OnBeginCameraRendering(ScriptableRenderContext context, Camera camera)
    {
        if (camera != _camera)
        {
            return;
        }

        if (_camera == null)
        {
            return;
        }

        Vector3 p = _camera.transform.position;

        // Farthest first.
#if !SWITCH
        // Ours: equal distances compare as 0. Shipped never answered 0 (not even for an element against
        // itself), an inconsistent comparison the sort may reject with an exception; ties keep no particular order either way.
        _traGroupAndTransforms.Sort((a, b) =>
            (b.Item2.position - p).sqrMagnitude.CompareTo((a.Item2.position - p).sqrMagnitude));
#else
        _traGroupAndTransforms.Sort((a, b) =>
            (a.Item2.position - p).sqrMagnitude > (b.Item2.position - p).sqrMagnitude ? -1 : 1);
#endif

        int value = 2900;
        for (int i = 0; i < _traGroupAndTransforms.Count; i++)
        {
            value = _traGroupAndTransforms[i].Item1.SetBaseRenderQueue(value, _camera);
        }
    }
}
