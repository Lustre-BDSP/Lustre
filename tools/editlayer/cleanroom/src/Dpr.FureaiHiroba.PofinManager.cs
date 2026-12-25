// Clean-room implementation (pilot 2). Written from specs/Dpr.FureaiHiroba.PofinManager.OnUpdate.spec.md and
// interface/Dpr.FureaiHiroba.PofinManager.interface.md only.
using UnityEngine;

namespace Dpr.FureaiHiroba
{
    public partial class PofinManager
    {
        protected override void OnUpdate(float deltaTime)
        {
            if (PofinUI == null || calc.isGameEnd)
                return;

            // Ours: hold the game at normal speed while cooking (also while updates are disabled).
            global::PcPlatform.PcGameSpeed.RequireNormalSpeed();

            if (!isEnableUpdate)
                return;

            BatterUpdate(deltaTime);
            LED_Update(deltaTime);
            calc.Update(deltaTime);

            // Stirring input (ours: a held pointer stands in for the left stick when both sticks rest).
            Vector2 stickL = GameController.analogStickL;
            Vector2 stickR = GameController.analogStickR;
            if (stickL.sqrMagnitude == 0f && stickR.sqrMagnitude == 0f)
            {
                Vector2 pointerStick;
                if (global::PcPlatform.PcMouseUi.Stir(PofinKiji.position, out pointerStick))
                    stickL = pointerStick;
            }

            float angleR = calc.Vector2ToAngle(stickR);
            float angleL = calc.Vector2ToAngle(stickL);
            float rot = calc.CalcRot(angleR, angleL, deltaTime);
            PofinKiji.localEulerAngles = PofinKiji.localEulerAngles + new Vector3(0f, rot, 0f);

            KakimazeSE_Interval -= deltaTime;

            // Stirring sound.
            float speed = Mathf.Clamp(Mathf.Abs(calc.accel) / 24f, 0f, 100f);
            if (kakimazeSE != null)
            {
                if (calc.CookPhase > 1)
                {
                    kakimazeSE.SetSwitch(0xF0E6F463u, 0x64F9DBDEu);
                    kakimazeSE.SetRTPCValue(0x2A40ACF1u, speed);
                }
                else
                {
                    kakimazeSE.SetSwitch(0xF0E6F463u, 0xA208094Bu);
                    kakimazeSE.SetRTPCValue(0x72874992u, speed);
                }
            }
            if (!isSEPlaying)
            {
                isSEPlaying = true;
                kakimazeSE.Play(finished =>
                {
                    if (kakimazeSE == finished)
                        kakimazeSE = null;
                });
            }

            // Dough height and size.
            float rate = Mathf.Abs(Mathf.Clamp(calc.accel / calc.MAX_ROTATE_SPEED, -1f, 1f));
            PofinKiji.localPosition = new Vector3(0f, PofinHeightMin + (PofinHeightMax - PofinHeightMin) * rate, 0f);
            float scale = (PofinScaleMax - PofinScaleMin) * rate + 0.9f; // 0.9 as the shipped game
            PofinKiji.localScale = new Vector3(scale, scale, scale);

            // Arrows (the direction-change check runs every frame).
            bool needChange = calc.CheckNeedChangeRotateDirection(deltaTime);
            if (needChange || !calc.IsCorrect(rot))
            {
                if (calc.isRotRight)
                    PofinUI.RightArrow();
                else
                    PofinUI.LeftArrow();
            }

            if (calc.isGameEnd)
                EndCooking();
        }
    }
}
