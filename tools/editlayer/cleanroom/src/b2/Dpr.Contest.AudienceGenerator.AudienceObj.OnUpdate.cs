namespace Dpr.Contest
{
    public sealed partial class AudienceGenerator
    {
        private partial struct AudienceObj
        {
            // Draws all spectators of this kind, each making the movement of the hidden animated object.
            public void OnUpdate()
            {
                if (targetTransform == null)
                {
                    return;
                }

                var movement = global::UnityEngine.Matrix4x4.TRS(
                    targetTransform.localPosition,
                    targetTransform.localRotation,
                    global::UnityEngine.Vector3.one);

                for (int i = 0; i < meshMatrixArray.Length; i++)
                {
                    calcMeshMatrixArray[i] = meshMatrixArray[i] * movement;
                }

                global::UnityEngine.Graphics.DrawMeshInstanced(
                    targetMesh,
                    0,
                    mat,
                    calcMeshMatrixArray,
                    calcMeshMatrixArray.Length,
                    null,
                    global::UnityEngine.Rendering.ShadowCastingMode.Off,
                    false,
                    0,
                    cameraPtr);
            }
        }
    }
}
