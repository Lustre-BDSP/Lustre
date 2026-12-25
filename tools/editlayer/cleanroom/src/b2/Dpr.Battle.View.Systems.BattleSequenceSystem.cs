// Clean-room implementation of two Dpr.Battle.View.Systems.BattleSequenceSystem sequence commands, written only from
// the clean-room batch 2 spec,
// the clean-room batch 2 spec and
// its interface.
// (BTL_SEQ_FUNC_DEF_ParticleMovePosition is not written in this round - skipped by instruction.)

namespace Dpr.Battle.View.Systems
{
    public sealed partial class BattleSequenceSystem
    {
        /// <summary>Chain attack: jumps to the current hit's start frame and ends the sequence at its end frame.</summary>
        private void BTL_SEQ_FUNC_DEF_SpecialChainAttakDefine(global::Dpr.SequenceEditor.SequenceFile file,
            global::Dpr.SequenceEditor.ISequenceViewSystem pViewSystem, global::Dpr.SequenceEditor.CommandParam param)
        {
            if (!(param.Macro is global::Dpr.SequenceEditor.SpecialChainAttakDefine macro))
            {
                return;
            }

            int[] startFrames = new int[] { macro.start1, macro.start2, macro.start3, macro.start4, macro.start5, macro.start6 };
            int[] endFrames = new int[] { macro.end1, macro.end2, macro.end3, macro.end4, macro.end5, macro.end6 };

            // Struct copy.
            global::Dpr.Battle.View.Systems.BTLV_WAZA_EFF_PARAM wazaParam = pViewSystem.GetWazaParam();
            int index = wazaParam.m_continueCount;

            // An index outside 0..5 throws here, before any skip or write-back.
            int startFrame = startFrames[index];
            if (startFrame != 0)
            {
                SetSkipCommand(true);
                SkipFrame(startFrame, true);
                SetSkipCommand(false);
            }

            // The unchanged copy is written back.
            pViewSystem.SetWazaParam(wazaParam);

            MaxFrame = endFrames[index];
        }

        /// <summary>Chain attack pre-pass: records the hit's start frame and collects the commands before it.</summary>
        private void CheckSpecialChainAttakDefine(global::Dpr.SequenceEditor.SequenceFile file,
            global::Dpr.SequenceEditor.ISequenceViewSystem pViewSystem, global::Dpr.SequenceEditor.CommandParam param)
        {
            if (!(param.Macro is global::Dpr.SequenceEditor.SpecialChainAttakDefine macro))
            {
                return;
            }

            _removeCommands.Clear();

            int[] startFrames = new int[] { macro.start1, macro.start2, macro.start3, macro.start4, macro.start5, macro.start6 };

            // Struct copy; an index outside 0..5 throws at this read, before SetWazaParam.
            global::Dpr.Battle.View.Systems.BTLV_WAZA_EFF_PARAM wazaParam = pViewSystem.GetWazaParam();
            int index = wazaParam.m_continueCount;
            int startFrame = startFrames[index];
            if (startFrame != 0)
            {
                wazaParam.m_startFrame = startFrame;
            }
            pViewSystem.SetWazaParam(wazaParam);

            // List order; chain-define commands are never collected.
            foreach (global::Dpr.SequenceEditor.CommandParam command in Commands)
            {
                if (command.Macro is global::Dpr.SequenceEditor.SpecialChainAttakDefine)
                {
                    continue;
                }
                if (command.StartFrame < startFrame)
                {
                    _removeCommands.Add(command);
                }
            }
        }
    }
}
