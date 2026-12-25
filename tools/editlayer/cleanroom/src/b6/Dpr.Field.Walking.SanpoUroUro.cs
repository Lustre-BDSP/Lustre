// Clean-room implementation of the per-frame action lambda of Dpr.Field.Walking.SanpoUroUro.DoAction (shipped:
// <>c__DisplayClass1_0.<DoAction>b__1), written only from
// the clean-room batch 6 spec and
// its interface.
// DoAction_b__1 is the named form of that lambda; the closure state it reads / writes (m, elapsedTime, RotY; duration is
// only used by the EndCheck lambda b__0) is passed explicitly, elapsedTime by reference. The existing DoAction uses it as
// m.Loop(() => elapsedTime < duration, () => DoAction_b__1(m, ref elapsedTime, RotY)).
// Round 2: static (it reads no SanpoUroUro state), so the generated closure, which holds no SanpoUroUro instance, can call it.

namespace Dpr.Field.Walking
{
    public partial class SanpoUroUro
    {
        /// <summary>One wander frame: walk forward (not run); for an exact AIFureaiModel also turn by RotY plus homing to the anchor.</summary>
        private static void DoAction_b__1(AIModel m, ref float elapsedTime, UnityEngine.Vector3 RotY)
        {
            // Frame time read once.
            float dt = global::SmartPoint.AssetAssistant.Sequencer.elapsedTime;

            // Walking.
            m.walkData.isNeedRun = false;
            m.walkData.Move(dt, 10f, 2.5f, 0f);
            elapsedTime += dt;

            // Turning: exact runtime type only.
            if (m.GetType() == typeof(AIFureaiModel))
            {
                global::Dpr.FureaiHiroba.PokeSanpoModel sanpo = ((AIFureaiModel)m).sanpoModel;
                float angle = m.walkData.GetAngle(sanpo.InitPos + sanpo.RandomOffsetPos);
                UnityEngine.Vector3 homing = UnityEngine.Vector3.up * (angle * sanpo.CollidedRotValue);
                UnityEngine.Vector3 turnRate = RotY + homing;
                m.transform.eulerAngles = m.transform.eulerAngles + turnRate * dt;
            }
        }
    }
}
