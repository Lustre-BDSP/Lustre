// Clean-room implementation of the two Dpr.Battle.Logic.BTL_SERVER.checkRaidBossCaptureResult overloads () and
// (ref RAIDBOSS_CAPTURE_RESULT, BTL_CLIENT_ID), written only from
// the clean-room batch 5 spec,
// the clean-room batch 5 spec and
// its interface.
// The RAIDBOSS_CAPTURE_RESULT fixed buffers need an unsafe context (the assembly must allow unsafe code).

namespace Dpr.Battle.Logic
{
    public sealed partial class BTL_SERVER
    {
        /// <summary>Judges every raid player's capture, sends the result, and stamps the boss's ball memory if we caught it.</summary>
        private unsafe void checkRaidBossCaptureResult()
        {
            // Keep the shared random sequence in step: (own client id * 5) as a byte, byte-width counting.
            byte drawCount = unchecked((byte)(m_pMainModule.GetPlayerClientID() * 5));
            for (byte i = 0; i < drawCount; i++)
            {
                global::Dpr.Battle.Logic.calc.GetRand(0x10000u);
            }

            // Fresh all-zero result, filled by the one-parameter overload.
            global::Dpr.Battle.Logic.ServerSendData.RAIDBOSS_CAPTURE_RESULT result = default(global::Dpr.Battle.Logic.ServerSendData.RAIDBOSS_CAPTURE_RESULT);
            checkRaidBossCaptureResult(ref result);

            m_serverRequestGenerator.SetSendData_RaidBossCaptureResult(in result);

            // Own id re-read; unchecked fixed-buffer indexing.
            byte ownClientId = m_pMainModule.GetPlayerClientID();
            if (!result.isCaptured[ownClientId])
            {
                return;
            }

            global::Dpr.Battle.Logic.BTL_POKEPARAM boss = m_pBattleEnv.GetPokeCon().GetFrontPokeDataConst(global::Dpr.Battle.Logic.BtlPokePos.POS_RAID_BOSS);

            global::Pml.BallId ballId = global::Pml.Item.ItemData.GetBallID(result.itemno[ownClientId]);
            if (ballId == global::Pml.BallId.NULL)
            {
                ballId = global::Pml.BallId.MONSUTAABOORU;
            }

            global::Pml.PokePara.PokemonParam source = boss.GetSrcData();
            source.SetMemories(global::Pml.PokePara.Memories.CAPTURED_BALL, (uint)ballId);
            if (ballId == global::Pml.BallId.HURENDOBOORU)
            {
                source.SetFriendship(global::Dpr.Battle.Logic.Capture.FRIENDBALL_FRIENDSHIP);
            }
        }

        /// <summary>Judges the capture attempt of one raid client and writes its entry of the result.</summary>
        private unsafe void checkRaidBossCaptureResult(ref global::Dpr.Battle.Logic.ServerSendData.RAIDBOSS_CAPTURE_RESULT pResult, global::Dpr.Battle.Logic.BTL_CLIENT_ID clientID)
        {
            int index = (int)clientID;

            // Out-of-range id / null entry throw (no checks).
            ClientData clientData = m_clientData[index];

            // No ball thrown: item number and shake count keep their previous values.
            if (!clientData.sendData_RaidBallSelect.isThrow)
            {
                pResult.isThrow[index] = false;
                pResult.isCaptured[index] = false;
                return;
            }

            ushort itemId = clientData.sendData_RaidBallSelect.itemID;

            global::Dpr.Battle.Logic.POKECON pokeCon = m_pBattleEnv.GetPokeCon();
            global::Dpr.Battle.Logic.BTL_POKEPARAM boss = pokeCon.GetFrontPokeDataConst(global::Dpr.Battle.Logic.BtlPokePos.POS_RAID_BOSS);
            global::Dpr.Battle.Logic.BTL_POKEPARAM thrower = pokeCon.GetClientPokeDataConst((byte)clientID, 0);

            int captureValueCoef = 4096;
            bool isMustSuccess = false;
            global::Dpr.Battle.Logic.RaidBoss.GetCaptureValueCoef(ref captureValueCoef, ref isMustSuccess, m_pMainModule, boss);

            global::Dpr.Battle.Logic.Capture.JudgeResult judgeResult = new global::Dpr.Battle.Logic.Capture.JudgeResult();
            global::Dpr.Battle.Logic.Capture.JudgeParam judgeParam = new global::Dpr.Battle.Logic.Capture.JudgeParam();
            judgeParam.mainModule = m_pMainModule;
            judgeParam.battleEnv = m_pBattleEnv;
            judgeParam.targetPoke = boss;
            judgeParam.userPoke = thrower;
            judgeParam.itemID = itemId;
            judgeParam.captureValueCoef = captureValueCoef;
            judgeParam.isMustSuccess = isMustSuccess;
            judgeParam.isCriticalEnable = false;
            global::Dpr.Battle.Logic.Capture.JudgeCapture(judgeResult, in judgeParam);

            pResult.isThrow[index] = true;
            pResult.itemno[index] = itemId;
            pResult.isCaptured[index] = judgeResult.isCaptured;
            pResult.yureCount[index] = judgeResult.yureCount;
        }
    }
}
