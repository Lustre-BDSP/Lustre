// Clean-room implementation of TransformExtensions.TransformBounds(Matrix4x4, Bounds) and
// TransformExtensions.InverseTransformBounds(Transform, Bounds), written only from
// the clean-room batch 9 spec and
// its interface.

namespace SmartPoint.AssetAssistant.UnityExtensions
{
    public static partial class TransformExtensions
    {
        /// <summary>Axis-aligned box enclosing the matrix-transformed centre and eight corners of the box.</summary>
        public static global::UnityEngine.Bounds TransformBounds(this global::UnityEngine.Matrix4x4 self, global::UnityEngine.Bounds bounds)
        {
            global::UnityEngine.Vector3 center = self.MultiplyPoint(bounds.center);
            global::System.Collections.Generic.List<global::UnityEngine.Vector3> corners = GetCorners(bounds, true);

            global::UnityEngine.Bounds result = new global::UnityEngine.Bounds(center, global::UnityEngine.Vector3.zero);
            foreach (global::UnityEngine.Vector3 corner in corners)
            {
                result.Encapsulate(self.MultiplyPoint(corner));
            }

            return result;
        }

        /// <summary>Local-space axis-aligned box enclosing the inverse-transformed centre and eight corners of a world box.</summary>
        public static global::UnityEngine.Bounds InverseTransformBounds(this global::UnityEngine.Transform self, global::UnityEngine.Bounds bounds)
        {
            global::UnityEngine.Vector3 center = self.InverseTransformPoint(bounds.center);
            global::System.Collections.Generic.List<global::UnityEngine.Vector3> corners = GetCorners(bounds, true);

            global::UnityEngine.Bounds result = new global::UnityEngine.Bounds(center, global::UnityEngine.Vector3.zero);
            foreach (global::UnityEngine.Vector3 corner in corners)
            {
                result.Encapsulate(self.InverseTransformPoint(corner));
            }

            return result;
        }
    }
}
