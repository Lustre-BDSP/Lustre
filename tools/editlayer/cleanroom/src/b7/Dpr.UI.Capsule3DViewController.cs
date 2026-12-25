// Clean-room implementation of Dpr.UI.Capsule3DViewController.Raycast(Vector3, out Seal3DObject), written only from
// the clean-room batch 7 spec and its interface.

namespace Dpr.UI
{
    public partial class Capsule3DViewController
    {
        /// <summary>Screen ray through the model camera; nearest hit is the capsule (point/normal kept) or an active seal (out).</summary>
        public global::UnityEngine.RaycastHit Raycast(global::UnityEngine.Vector3 screenPosition, out global::Dpr.UI.Seal3DObject seal3DObject)
        {
            seal3DObject = null;

            global::UnityEngine.Ray ray = modelCamera.ScreenPointToRay(screenPosition);
            // Shipped quirk: the camera's depth is the ray length.
            int count = global::UnityEngine.Physics.RaycastNonAlloc(ray, raycastHits, modelCamera.depth);
            if (count < 1)
            {
                IsHitCapsule = false;
                return dummyRaycastHit;
            }

            // Nearest; earlier result wins on equal distance.
            global::UnityEngine.RaycastHit hit = raycastHits[0];
            for (int i = 1; i < count; i++)
            {
                if (raycastHits[i].distance < hit.distance)
                {
                    hit = raycastHits[i];
                }
            }

            IsHitCapsule = hit.transform == capsuleTransform;
            if (IsHitCapsule)
            {
                hitCapsulePosition = hit.point;
                hitCapsuleNormal = hit.normal;
            }
            else
            {
                for (int i = 0; i < sealObjects.Count; i++)
                {
                    global::Dpr.UI.Seal3DObject seal = sealObjects[i];
                    if (seal.IsActive && seal.EqualCollider(hit.collider))
                    {
                        seal3DObject = seal;
                        break;
                    }
                }
            }

            return hit;
        }
    }
}
