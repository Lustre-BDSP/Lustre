// Clean-room implementation of the 8-parameter Dpr.FieldGridCollision.CheckGriCollisionMoveEntity (with its grid sweep as a
// C# local function), written only from the clean-room batch 10 spec and
// its interface.

namespace Dpr
{
    public static partial class FieldGridCollision
    {
        /// <summary>
        /// Tests a circular entity moving over the field grid against blocked cells. On a hit returns the hit cell's attribute,
        /// the hit normal / angle and a velocity slid along the blocking edge (zero when the slid move hits again).
        /// </summary>
        public static global::Dpr.FieldGridCollision.GridCollisionType CheckGriCollisionMoveEntity(
            out global::UnityEngine.Vector3 outVelocity, out global::UnityEngine.Vector3 outHitNormal, out float outHitAngle,
            global::UnityEngine.Vector3 worldPosition, global::UnityEngine.Vector3 worldVelocity, float entityRadius,
            global::Dpr.FieldGridCollision.ICheckGridFunc checkGridFunc,
            global::Dpr.FieldGridCollision.GridCollisionIgnoreDir ignoreDir = GridCollisionIgnoreDir.None)
        {
            // ---- Set-up shared with the sweep ----
            global::UnityEngine.Vector3 nextPosition = worldPosition + worldVelocity;

            // Shipped: corner A takes the LARGER x (with the smaller z), corner B the smaller x (with the larger z).
            global::UnityEngine.Vector3 cornerA = new global::UnityEngine.Vector3(
                global::UnityEngine.Mathf.Max(worldPosition.x, nextPosition.x) + entityRadius,
                0f,
                global::UnityEngine.Mathf.Min(worldPosition.z, nextPosition.z) - entityRadius);
            global::UnityEngine.Vector3 cornerB = new global::UnityEngine.Vector3(
                global::UnityEngine.Mathf.Min(worldPosition.x, nextPosition.x) - entityRadius,
                0f,
                global::UnityEngine.Mathf.Max(worldPosition.z, nextPosition.z) + entityRadius);

            global::UnityEngine.Vector2Int gridMin = global::FieldObjectEntity.PositionToGrid(cornerA);
            global::UnityEngine.Vector2Int gridMaxCell = global::FieldObjectEntity.PositionToGrid(cornerB);
            global::UnityEngine.Vector2Int gridMax = new global::UnityEngine.Vector2Int(gridMaxCell.x + 1, gridMaxCell.y + 1); // exclusive

            global::UnityEngine.Vector2 colOfsOrg = new global::UnityEngine.Vector2(
                worldVelocity.x > 0f ? -0.5f : 0.5f,
                worldVelocity.z > 0f ? -0.5f : 0.5f);
            global::UnityEngine.Vector2 colOfsSide = new global::UnityEngine.Vector2(colOfsOrg.x, -colOfsOrg.y);
            global::UnityEngine.Vector2 colOfsVert = new global::UnityEngine.Vector2(-colOfsOrg.x, colOfsOrg.y);
            global::UnityEngine.Vector2 sideNormal = new global::UnityEngine.Vector2(colOfsSide.x * 2f, 0f);
            global::UnityEngine.Vector2 vertNormal = new global::UnityEngine.Vector2(0f, colOfsVert.y * 2f);

            // ---- First sweep ----
            global::UnityEngine.Vector2 basePos = new global::UnityEngine.Vector2(worldPosition.x, worldPosition.z);
            global::UnityEngine.Vector2 velocity2 = new global::UnityEngine.Vector2(worldVelocity.x, worldVelocity.z);

            if (!CheckHitGrid(basePos, velocity2, out GridCollisionType hitAttr, out float hitTime,
                    out global::UnityEngine.Vector2 hitNormal, out global::UnityEngine.Vector2Int hitGrid))
            {
                outVelocity = global::UnityEngine.Vector3.zero;
                outHitNormal = global::UnityEngine.Vector3.zero;
                outHitAngle = 0f;
                return GridCollisionType.None;
            }

            // Shipped quirk: implicit Vector2 -> Vector3 gives (x, y, 0), not (x, 0, z).
            outHitNormal = hitNormal;
            outHitAngle = global::UnityEngine.Vector2.Dot(-hitNormal.normalized, velocity2.normalized);

            // ---- Slide ----
            float length = velocity2.magnitude;
            float remaining = length - length * hitTime;
            float dot3 = global::UnityEngine.Vector3.Dot(
                (global::UnityEngine.Vector3)velocity2.normalized, (global::UnityEngine.Vector3)hitNormal);
            global::UnityEngine.Vector2 newVelocity = velocity2 - hitNormal * remaining * dot3 * 1.1f;

            if (newVelocity.sqrMagnitude > 9.999999E-11f
                && CheckHitGrid(basePos, newVelocity, out GridCollisionType _, out float _,
                    out global::UnityEngine.Vector2 _, out global::UnityEngine.Vector2Int _))
            {
                outVelocity = global::UnityEngine.Vector3.zero;
            }
            else
            {
                outVelocity = new global::UnityEngine.Vector3(newVelocity.x, 0f, newVelocity.y);
            }

            return hitAttr;

            // ---- The sweep (shipped local function CheckHitGrid; shares the set-up above) ----
            bool CheckHitGrid(global::UnityEngine.Vector2 sweepBase, global::UnityEngine.Vector2 sweepVelocity,
                out GridCollisionType outAttr, out float outTime, out global::UnityEngine.Vector2 outNormal,
                out global::UnityEngine.Vector2Int outGrid)
            {
                outAttr = GridCollisionType.None;
                outTime = -1f;
                outNormal = new global::UnityEngine.Vector2(0f, 0f);
                outGrid = new global::UnityEngine.Vector2Int(0, 0);

                float bestTime = 100f;
                int sideHitCount = 0;
                int vertHitCount = 0;
                bool bestIsVert = false;
                global::UnityEngine.Vector2 hitPoint = new global::UnityEngine.Vector2(0f, 0f);
                global::UnityEngine.Vector2 endPos = sweepBase + sweepVelocity;

                for (int y = gridMin.y; y < gridMax.y; y++)
                {
                    for (int x = gridMin.x; x < gridMax.x; x++)
                    {
                        global::UnityEngine.Vector2Int cell = new global::UnityEngine.Vector2Int(x, y);
                        GridCollisionType attr = checkGridFunc.Check(cell);
                        if (attr == GridCollisionType.None)
                        {
                            continue;
                        }

                        global::UnityEngine.Vector2 center = global::FieldObjectEntity.GridToPosition(cell);

                        // Side edge.
                        if (sweepBase.x != endPos.x && ignoreDir != GridCollisionIgnoreDir.Side)
                        {
                            global::UnityEngine.Vector2Int neighbour = new global::UnityEngine.Vector2Int(
                                colOfsSide.x > 0f ? x - 1 : x + 1, y);
                            if (checkGridFunc.Check(neighbour) == GridCollisionType.None
                                && CheckCircleLineSegment(out float time, sweepBase, entityRadius, sweepVelocity,
                                    center + colOfsOrg, center + colOfsSide))
                            {
                                sideHitCount++;
                                if (time < bestTime)
                                {
                                    bestTime = time;
                                    outAttr = attr;
                                    outTime = time;
                                    outNormal = sideNormal;
                                    hitPoint = new global::UnityEngine.Vector2(center.x + colOfsSide.x, center.y);
                                    outGrid = cell;
                                    bestIsVert = false;
                                }
                            }
                        }

                        // Vertical edge. Shipped: the neighbour direction is decided by colOfsSide.y (not colOfsVert.y).
                        if (sweepBase.y != endPos.y && ignoreDir != GridCollisionIgnoreDir.Vert)
                        {
                            global::UnityEngine.Vector2Int neighbour = new global::UnityEngine.Vector2Int(
                                x, colOfsSide.y > 0f ? y - 1 : y + 1);
                            if (checkGridFunc.Check(neighbour) == GridCollisionType.None
                                && CheckCircleLineSegment(out float time, sweepBase, entityRadius, sweepVelocity,
                                    center + colOfsOrg, center + colOfsVert))
                            {
                                vertHitCount++;
                                if (time < bestTime)
                                {
                                    bestTime = time;
                                    outAttr = attr;
                                    outTime = time;
                                    outNormal = vertNormal;
                                    hitPoint = new global::UnityEngine.Vector2(center.x, center.y + colOfsVert.y);
                                    outGrid = cell;
                                    bestIsVert = true;
                                }
                            }
                        }
                    }
                }

                if (bestTime >= 100f)
                {
                    return false;
                }

                // Corner rounding when at least one edge kind was hit fewer than twice.
                if (vertHitCount < 2 || sideHitCount < 2)
                {
                    global::UnityEngine.Vector2 hitCenter = global::UnityEngine.Vector2.Lerp(sweepBase, endPos, bestTime);
                    global::UnityEngine.Vector2 offset = hitCenter - outNormal * entityRadius - hitPoint;
                    if (offset.sqrMagnitude > 0.25f)
                    {
                        if (vertHitCount <= 1 && bestIsVert)
                        {
                            hitPoint.x += offset.x < 0f ? -0.5f : 0.5f;
                        }
                        else if (sideHitCount <= 1)
                        {
                            hitPoint.y += offset.y < 0f ? -0.5f : 0.5f;
                        }

                        outNormal = (hitCenter - hitPoint).normalized;
                    }
                }

                return true;
            }
        }
    }
}
