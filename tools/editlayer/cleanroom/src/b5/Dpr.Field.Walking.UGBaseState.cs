// Clean-room implementation of Dpr.Field.Walking.UGBaseState.isDontEnterArea(Vector3, float), written only from
// the clean-room batch 5 spec and its interface.

namespace Dpr.Field.Walking
{
    public partial class UGBaseState
    {
        /// <summary>True when the underground Pokemon may NOT step onto <paramref name="NextPos"/> (door, leash, terrain).</summary>
        protected bool isDontEnterArea(UnityEngine.Vector3 NextPos, float addRange = 0f)
        {
            // Door / entrance keep-out; Vector3.zero entries are unused.
            System.Collections.Generic.List<UnityEngine.Vector3> entrances = model.entrancePosition;
            for (int i = 0; i < entrances.Count; i++)
            {
                UnityEngine.Vector3 entrance = entrances[i];
                if (entrance == UnityEngine.Vector3.zero)
                {
                    continue;
                }

                if (global::Dpr.SubContents.Utils.IsInDistance(entrance, NextPos, DOOR_DONT_MOVE_RANGE))
                {
                    return true;
                }
            }

            // Home-area leash.
            if (!global::Dpr.SubContents.Utils.IsInDistance(model.InitPos, NextPos, addRange + MOVE_AREA_RANGE))
            {
                return true;
            }

            // Terrain.
            global::Dpr.SubContents.Utils.MoveTypeResult result = global::Dpr.SubContents.Utils.isEnterbleAttribute(NextPos, model.moveType, false);
            return result == global::Dpr.SubContents.Utils.MoveTypeResult.CantMoveType
                || result == global::Dpr.SubContents.Utils.MoveTypeResult.CantEnter;
        }
    }
}
