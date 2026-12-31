#if !SWITCH
using Dpr.Field.Walking;
using UnityEngine;
using MoveTypeResult = Dpr.SubContents.Utils.MoveTypeResult;
using Utils = Dpr.SubContents.Utils;

namespace PcPlatform
{
    /// <summary>What strolling and chasing share: standing still, the "lively" part, and which steps are allowed.</summary>
    public abstract class PcRoamState : AIStateBase
    {
        /// <summary>How far from its home a Pokemon strolls, in metres.</summary>
        protected const float HomeRadius = 8f;
        /// <summary>No Pokemon comes nearer to a door than this, in metres.</summary>
        protected const float DoorRadius = 5f;
        protected const float WalkSpeed = 2f;
        protected const float WalkAccel = 10f;

        /// <summary>One that is outside by less than this has only slipped over the edge of its area, in metres.</summary>
        private const float EdgeWidth = 0.1f;
        /// <summary>For how long an Alpha stays on the side on which it found a way round something.</summary>
        private const float SideSeconds = 2f;
        private static readonly float[] Detours = { 35f, 60f, 85f, 110f };

        private bool froze;

        protected PcRoamState(AIModel model) : base(model)
        {
        }

        protected PcRoamModel Roam => (PcRoamModel)model;

        protected Vector3 Here => model.walkData.entity.transform.position;

        /// <summary>One frame of the state, for a Pokemon that is switched on and free to move.</summary>
        protected abstract void Act();

        protected override void StateUpdate()
        {
            var entity = model.walkData.entity;
            if (entity == null || !entity.gameObject.activeInHierarchy)
                return;

            if (Roam.frozen)
            {
                Stand();
                if (!froze)
                    HideBalloon();
                froze = true;
                return;
            }
            froze = false;

            RenewLife();
            Act();
        }

        /// <summary>Makes the "lively" part anew after the option has been switched.</summary>
        private void RenewLife()
        {
            var roam = Roam;
            if (roam.lifeOf == PcLivelyField.Switched)
                return;

            if (roam.life != null)
                roam.life.Remove();
            roam.life = roam.newLife?.Invoke();
            roam.lifeOf = PcLivelyField.Switched;
        }

        protected void Stand()
        {
            model.walkData.nowSpeed = 0f;
            model.walkData.entity.moveVector = Vector3.zero;
        }

        protected void HideBalloon()
        {
            var controller = model.charaModel.controller;
            if (controller != null && controller.emoticon != null)
                controller.emoticon.Delete();
        }

        /// <summary>True for a place the Pokemon has no business in: near a door, too far from home, or the wrong kind of surface.</summary>
        protected bool Forbidden(Vector3 place, float reach)
        {
            return OutOfArea(place, reach) || WrongSurface(place);
        }

        private bool OutOfArea(Vector3 place, float reach)
        {
            return DepthOutside(place, reach) > 0f;
        }

        /// <summary>How many metres a place lies outside the area it may be in. Not above 0 for a place inside.</summary>
        private float DepthOutside(Vector3 place, float reach)
        {
            // Height does not count for the home area, or a slope would make it smaller.
            var depth = Flat(place - Roam.InitPos).magnitude - reach;

            var doors = Roam.entrancePosition;
            if (doors == null)
                return depth;
            foreach (var door in doors)
            {
                // An empty entry is no door at the origin of the map.
                if (door != Vector3.zero)
                    depth = Mathf.Max(depth, DoorRadius - Vector3.Distance(place, door));
            }
            return depth;
        }

        private bool WrongSurface(Vector3 place)
        {
            var answer = Utils.isEnterbleAttribute(place, Roam.moveType);
            return answer == MoveTypeResult.CantMoveType || answer == MoveTypeResult.CantEnter;
        }

        /// <summary>
        /// Whether it may go from one place to another. One that already stands where it should not be may cross more of the
        /// area that is out of bounds, otherwise it could never come back. Walls and the kind of surface always hold.
        /// </summary>
        /// <param name="height">The height at which the ground is expected at the new place.</param>
        protected bool MayGo(Vector3 from, Vector3 to, float reach, float height)
        {
            var after = DepthOutside(to, reach);
            if (after > 0f)
            {
                var before = DepthOutside(from, reach);
                if (before <= 0f && !WrongSurface(from))
                    return false;
                // A push can move it just over the edge. That is no leave to walk on outwards.
                if (before > 0f && before < EdgeWidth && after > before)
                    return false;
            }
            return !WrongSurface(to) && PcRoaming.Clear(to, Roam.water, height);
        }

        private bool MayStep(Vector3 here, Vector3 step, float reach)
        {
            var next = here + step;
            // On a slope the step ends higher or lower, which counts for the distance to a door.
            next.y = PcRoaming.GroundAt(next, Roam.water, here.y);
            return MayGo(here, next, reach, here.y) && !PcRoaming.IntoAnother(model.walkData.entity, here, next);
        }

        /// <summary>Checks the step that the walk data asks for in this frame. It stands when the step is not allowed.</summary>
        protected void CheckStep(float reach, bool detours)
        {
            var entity = model.walkData.entity;
            var step = entity.moveVector;
            if (step.sqrMagnitude <= 0f)
                return;

            var here = Here;
            if (MayStep(here, step, reach))
                return;

            if (detours && FindDetour(here, step, reach, out var turned))
                entity.moveVector = turned;
            else
                Stand();
        }

        /// <summary>Looks for a way round an obstacle: ever wider turns to one side, then to the other.</summary>
        private bool FindDetour(Vector3 here, Vector3 step, float reach, out Vector3 turned)
        {
            var roam = Roam;
            var now = Time.unscaledTime;

            // The side that worked goes first for a while, or it would sway left and right in front of a wall.
            var first = roam.side < 0 ? -1 : 1;
            if (now >= roam.sideUntil)
                first = UnityEngine.Random.value < 0.5f ? -1 : 1;

            for (var pass = 0; pass < 2; pass++)
            {
                var side = pass == 0 ? first : -first;
                foreach (var angle in Detours)
                {
                    turned = Quaternion.Euler(0f, angle * side, 0f) * step;
                    if (!MayStep(here, turned, reach))
                        continue;
                    roam.side = side;
                    roam.sideUntil = now + SideSeconds;
                    return true;
                }
            }

            turned = Vector3.zero;
            return false;
        }

        protected static Vector3 Flat(Vector3 v)
        {
            return new Vector3(v.x, 0f, v.z);
        }

        /// <summary>Degrees between where it looks and a point, seen from above.</summary>
        protected float AngleTo(Vector3 point)
        {
            return Vector3.Angle(Flat(model.walkData.entity.transform.forward), Flat(point - Here));
        }
    }
}
#endif
