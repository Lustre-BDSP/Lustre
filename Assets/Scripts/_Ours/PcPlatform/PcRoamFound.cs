#if !SWITCH
using Dpr.Field.Walking;
using UnityEngine;

namespace PcPlatform
{
    /// <summary>A wild Pokemon that has noticed the player and runs at them. The battle on touch is started by PcRoaming.</summary>
    public class PcRoamFound : PcRoamState
    {
        private const float ChaseTurnSpeed = 3f;
        private const float LongestStep = 10f;

        public PcRoamFound(AIModel model) : base(model)
        {
        }

        public override void Enter()
        {
            base.Enter();

            var roam = Roam;
            roam.after = true;
            roam.noticed?.Invoke();
            if (roam.life != null)
                roam.life.Drop();

            var controller = model.charaModel.controller;
            if (controller != null && controller.emoticon != null)
            {
                controller.emoticon.Show(0, false);
                controller.emoticon.PlaySeDirect(AK.EVENTS.UI_EMOTIONAL_EXCLAMATION3);
            }
        }

        protected override void Act()
        {
            var reach = HomeRadius + Roam.chaseReach;
            if (!Prey(out var prey) || Forbidden(prey, reach))
            {
                GiveUp();
                return;
            }

            var walk = model.walkData;
            walk.isNeedRun = true;
            walk.LookAtTarget(prey, deltaTime, ChaseTurnSpeed);
            walk.Move(deltaTime, WalkAccel, WalkSpeed, LongestStep);
            CheckStep(reach, Roam.rounds);
        }

        /// <summary>Where the one it runs after stands. False: they are gone.</summary>
        private bool Prey(out Vector3 place)
        {
            if (Roam.prey >= 0)
                return PcRoaming.Prey((byte)Roam.prey, out place);
            place = player != null ? player.position : default;
            return player != null;
        }

        private void GiveUp()
        {
            Roam.after = false;
            HideBalloon();
            Stand();
            model.walkData.isNeedRun = false;
            model.AI.ChangeState(typeof(PcRoamWander));
        }
    }
}
#endif
