// PC platform layer: retain authored camera displacements in the generated player.
using Dpr.SequenceEditor;
using UnityEngine;

namespace Dpr.Battle.View.Systems
{
    internal static class patch_BattleSequenceSystem_m197
    {
        // The generated battle and contest handlers compute each displacement into a
        // temporary without assigning it to the relative query. The two axis-mask
        // calls are the last boundaries before the eye and aim queries. Require
        // exactly those two calls and check the identity of each mask at runtime.
        public static void Eye__m197(ref RELARIVE_POKE_OPTION query, bool[] axes, BattleSequenceSystem self,
            SequenceFile file, ISequenceViewSystem view, CommandParam command) =>
            Apply(ref query, axes, command.Macro, false);

        public static void Aim__m197(ref RELARIVE_POKE_OPTION query, bool[] axes, BattleSequenceSystem self,
            SequenceFile file, ISequenceViewSystem view, CommandParam command) =>
            Apply(ref query, axes, command.Macro, true);

        static void Apply(ref RELARIVE_POKE_OPTION query, bool[] axes, Macro source, bool aim)
        {
            // Preserve the native mask operation, including for an unknown command.
            query.ClearOtherElem(axes);
            Vector3 centimeters;
            if (source is CameraMoveRelativePoke battle &&
                ReferenceEquals(axes, aim ? battle.enableElemTrg : battle.enableElemPos))
                centimeters = aim ? battle.trg : battle.pos;
            else if (source is ContestCameraMoveRelativePoke contest &&
                ReferenceEquals(axes, aim ? contest.enableElemTrg : contest.enableElemPos))
                centimeters = aim ? contest.trg : contest.pos;
            else return;

            // Convert the macro's right-handed centimetres once. Leave facing, flip,
            // interpolation and node targeting to the game's relative query.
            centimeters.x = -centimeters.x;
            query.m_offset = centimeters * .01f;
        }
    }
}
