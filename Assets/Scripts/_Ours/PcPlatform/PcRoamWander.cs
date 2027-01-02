#if !SWITCH
using Dpr.Field.Walking;
using UnityEngine;
using Utils = Dpr.SubContents.Utils;

namespace PcPlatform
{
    /// <summary>A wild Pokemon that strolls around its home and keeps an eye open for the player.</summary>
    public class PcRoamWander : PcRoamState
    {
        /// <summary>After a chase it does not notice the player for this long, in seconds.</summary>
        private const float RestSeconds = 2f;
        private const float ArrivedWithin = 0.4f;
        /// <summary>A goal it has not reached after this many seconds is given up.</summary>
        private const float GoalSeconds = 10f;
        /// <summary>In the last seconds of a pause it already turns to where it goes next.</summary>
        private const float TurnAheadSeconds = 4f;

        private float rest;
        private float pause;

        private bool hasGoal;
        private Vector3 goal;
        private float goalTime;
        private bool backingOff;
        private Vector3 goalTakenAt;
        /// <summary>How many goals in a row it gave up without getting anywhere.</summary>
        private int stuck;

        private float turnSpeed;
        private float turnSpeedTime;

        private int bumpsSeen;

        public PcRoamWander(AIModel model) : base(model)
        {
        }

        /// <summary>
        /// Runs only when a chase is over: the state a Pokemon starts with is never entered. So this is where the rest begins.
        /// </summary>
        public override void Enter()
        {
            base.Enter();
            rest = RestSeconds;
            pause = 0f;
            hasGoal = false;
            stuck = 0;
            bumpsSeen = model.charaModel.CollidedCount;
            model.walkData.isNeedRun = false;
        }

        protected override void Act()
        {
            rest = Mathf.Max(0f, rest - deltaTime);

            if (Notices())
            {
                Stand();
                HideBalloon();
                PcTest.Probe("roam_noticed");
                model.AI.ChangeState(typeof(PcRoamFound));
                return;
            }

            if (!Busy())
                Stroll();
        }

        private bool Notices()
        {
            var roam = Roam;
            if (!roam.chases || roam.Asleep || rest > 0f)
                return false;

            roam.prey = -1;
            if (Time.unscaledTime >= roam.noticeAfter && player != null && Sees(player.position))
                return true;
            if (!PcRoaming.Sharing)
                return false;
            foreach (var slot in Udpr.Multiplayer.MpWorld.Peers.Keys)
            {
                if (!PcRoaming.Prey(slot, out var there) || !Sees(there))
                    continue;
                roam.prey = slot;
                return true;
            }
            return false;
        }

        private bool Sees(Vector3 place)
        {
            var roam = Roam;
            return Utils.IsInDistance(Here, place, roam.sight)
                && AngleTo(place) <= roam.sightAngle
                && !Forbidden(place, HomeRadius);
        }

        /// <summary>Gives the "lively" part its turn. True when it is occupied with that and does not stroll.</summary>
        private bool Busy()
        {
            var life = Roam.life;
            if (life == null)
                return false;

            // (It reads the present speed to tell whether the Pokemon walks, and stops it when it is busy.)
            if (!life.Live(Roam, deltaTime))
                return false;
            bumpsSeen = model.charaModel.CollidedCount;
            return true;
        }

        private void Stroll()
        {
            DrawTurnSpeed();

            if (pause > 0f)
            {
                Rest();
                return;
            }

            if (WasPushed())
            {
                BackOff();
                return;
            }

            if (hasGoal && goalTime >= GoalSeconds)
                GiveUpGoal();
            if (!hasGoal && !FindGoal())
            {
                Stand();
                return;
            }

            var away = Flat(goal - Here).magnitude;
            if (away < ArrivedWithin)
            {
                hasGoal = false;
                stuck = 0;
                Pause();
                return;
            }

            goalTime += deltaTime;
            TurnToGoal();

            // Away from an obstacle it turns on the spot first. It only walks forwards and would push against it again.
            if (backingOff && AngleTo(goal) > 90f)
            {
                Stand();
                return;
            }

            model.walkData.isNeedRun = false;
            model.walkData.Move(deltaTime, WalkAccel, WalkSpeed, away);
            CheckStep(HomeRadius, false);
        }

        /// <summary>One frame of a pause.</summary>
        private void Rest()
        {
            Stand();
            bumpsSeen = model.charaModel.CollidedCount;
            pause -= deltaTime;
            if (pause <= TurnAheadSeconds && (hasGoal || FindGoal()))
                TurnToGoal();
        }

        private void Pause()
        {
            Stand();
            pause = UnityEngine.Random.Range(1f, 8f);
        }

        /// <summary>
        /// Whether it has pushed against something more than once since it began to walk. The game only counts up, so what
        /// has been dealt with already is remembered here.
        /// </summary>
        private bool WasPushed()
        {
            var count = model.charaModel.CollidedCount;
            if (count < bumpsSeen)
                bumpsSeen = count;
            return count - bumpsSeen > 1;
        }

        /// <summary>Stops in front of an obstacle; after the pause it goes back a little.</summary>
        private void BackOff()
        {
            bumpsSeen = model.charaModel.CollidedCount;
            var back = Flat(model.walkData.entity.transform.forward).normalized;
            TakeGoal(Here - back);
            backingOff = hasGoal;
            Pause();
        }

        private void GiveUpGoal()
        {
            hasGoal = false;
            stuck = Flat(Here - goalTakenAt).magnitude < ArrivedWithin ? stuck + 1 : 0;
        }

        /// <summary>Draws one goal around its home. When it is of no use, the next frame draws another.</summary>
        private bool FindGoal()
        {
            // A chase can end behind a wall that lies between it and every goal around its home. It would stand there for
            // good, so after two goals without getting anywhere it also tries places close by.
            var aside = stuck >= 2 && UnityEngine.Random.value < 0.5f;
            var centre = aside ? Here : Roam.InitPos;
            var distance = UnityEngine.Random.Range(1, aside ? 4 : 8);
            var direction = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f) * Vector3.forward;
            backingOff = false;
            return TakeGoal(centre + direction * distance);
        }

        private bool TakeGoal(Vector3 place)
        {
            place.y = PcRoaming.GroundAt(place, Roam.water, place.y);
            // A place where it stands already would only be a second pause.
            hasGoal = Flat(place - Here).magnitude >= ArrivedWithin && MayGo(Here, place, HomeRadius, place.y);
            goal = place;
            goalTakenAt = Here;
            goalTime = 0f;
            return hasGoal;
        }

        private void TurnToGoal()
        {
            model.walkData.LookAtTarget(goal, deltaTime, turnSpeed);
        }

        /// <summary>Turns now faster, now slower, so that they do not all move alike.</summary>
        private void DrawTurnSpeed()
        {
            turnSpeedTime -= deltaTime;
            if (turnSpeedTime > 0f)
                return;
            turnSpeed = UnityEngine.Random.Range(0.5f, 2f);
            turnSpeedTime = UnityEngine.Random.Range(1f, 4f);
        }
    }
}
#endif
