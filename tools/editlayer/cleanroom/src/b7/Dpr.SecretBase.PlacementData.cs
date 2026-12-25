// Clean-room implementation of Dpr.SecretBase.PlacementData.UpdateGraphic(bool), written only from
// the clean-room batch 7 spec and its interface.

namespace Dpr.SecretBase
{
    public partial class PlacementData
    {
        /// <summary>Re-applies cursor node position / yaw, statue height above the pedestal and the pedestal set-up.</summary>
        public void UpdateGraphic(bool pickup = false)
        {
            // Direction read once (footprint and yaw).
            int dir = data.dir;

            // Footprint as floats; odd direction (also negative odd) swaps width and height.
            global::UnityEngine.Vector3 nodePos;
            if (dir % 2 != 0)
            {
                nodePos = global::Dpr.SecretBase.StatuePlacementUtility.CalcGridLocalPosition(statue.height, statue.width);
            }
            else
            {
                nodePos = global::Dpr.SecretBase.StatuePlacementUtility.CalcGridLocalPosition(statue.width, statue.height);
            }
            if (pickup)
            {
                nodePos = nodePos + global::UnityEngine.Vector3.up * 0.3f;
            }
            cursor.Node.localPosition = nodePos;

            // Yaw after the position: integer product, then float.
            cursor.Node.localEulerAngles = new global::UnityEngine.Vector3(0f, (float)(dir * 90), 0f);

            // Pedestal height (also without a pedestal model).
            float pedestalHeight = 0f;
            if (data.pedestalId >= 0 && pedestal != null)
            {
                pedestalHeight = pedestal.Offset;
            }

            // Statue model (Unity null semantics).
            if (statueModel != null)
            {
                statueModel.localPosition = statue.offset + global::UnityEngine.Vector3.up * pedestalHeight;
                statueModel.localEulerAngles = global::UnityEngine.Vector3.zero;
            }

            // Pedestal handling.
            if (pedestalModel == null)
            {
                cursor.StatueRoot.localEulerAngles = global::UnityEngine.Vector3.zero;
                return;
            }

            if (pedestal == null || pedestal.RotateSpeed == 0f)
            {
                cursor.StatueRoot.localEulerAngles = global::UnityEngine.Vector3.zero;
            }
            else
            {
                // Reuse an existing RotatePedestal (no duplicates); add one when missing (Unity null).
                global::Dpr.SecretBase.RotatePedestal rotate = pedestalModel.GetComponent<global::Dpr.SecretBase.RotatePedestal>();
                if (rotate == null)
                {
                    rotate = pedestalModel.gameObject.AddComponent<global::Dpr.SecretBase.RotatePedestal>();
                }
                rotate.SetSpeed(pedestal.RotateSpeed);
                rotate.SetRotateNode(cursor.StatueRoot);
                // StatueRoot angles NOT reset here (shipped).
            }

            pedestalModel.localPosition = global::UnityEngine.Vector3.zero;
            pedestalModel.localEulerAngles = global::UnityEngine.Vector3.zero;
        }
    }
}
