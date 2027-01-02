#if !SWITCH
// Multiplayer team battles: what each player keeps. (MpTeamBattle: how the battle works.)
//
// On a machine that only shows the battle the server's records are the state from before it. What happened stands in the records of this
// player's battle client, which the battle's commands keep up to date: at the end the game's own "apply the result" reads those instead.
// After that the player's own party goes where the field looks for it (party 0), and the game's own after-battle work runs as always.
using Dpr.Battle.Logic;
using Pml;
using Pml.PokePara;

namespace Udpr.Multiplayer
{
    public static partial class MpTeamBattle
    {
        static BattleEnv serverRecords;
        internal static string Outcome { get; private set; } = "";

        /// <summary>This machine shows a team battle that another one works out.</summary>
        public static bool OnlyShows => step == Step.Battle && fight != null && !fight.Leader;

        /// <summary>BTL_CLIENT.setSubProc: the leader's game ends the battle and says how. A machine that only shows it has no server to ask, so it is noted here;
        /// anything that cannot be the end of a team battle counts as a lost link.</summary>
        internal static unsafe void Ending(BTL_CLIENT client, ServerRequest request)
        {
            if (!OnlyShows || request < ServerRequest.EXIT_WILD_WIN || request > ServerRequest.EXIT_BATTLE_SPOT_TRAINER) return;
            void* data = null;
            uint size = client.m_adapter.GetRecvData(&data);
            var result = BtlResult.BTL_RESULT_COMM_ERROR; var cause = ResultCause.RESULT_CAUSE_OTHER;
            if (data != null && size >= sizeof(BTL_RESULT_CONTEXT))
            {
                var said = *(BTL_RESULT_CONTEXT*)data;
                if (said.resultCode <= (ushort)BtlResult.BTL_RESULT_RUN_ENEMY || said.resultCode == (ushort)BtlResult.BTL_RESULT_FORCE_QUIT)
                { result = (BtlResult)said.resultCode; if (System.Enum.IsDefined(typeof(ResultCause), said.resultCause)) cause = said.resultCause; }
            }
            client.m_mainModule.NotifyBattleResult(result, cause, false);
        }

        /// <summary>MainModule.storeBattleResult, before.</summary>
        internal static void Storing(MainModule main)
        {
            if (!OnlyShows) return;
            WonAlready(main);
            if (main.m_serverResult == BtlResult.BTL_RESULT_MAX) main.m_serverResult = BtlResult.BTL_RESULT_COMM_ERROR;      // (the end was never told; the game would call it a win)
            Doubles(main, main.m_battleEnvForClient);
            Remember(main);
            if (IsRaid && main.m_serverResult == BtlResult.BTL_RESULT_CAPTURE) OwnCopy(main);
            serverRecords = main.m_battleEnvForServer;
            main.m_battleEnvForServer = main.m_battleEnvForClient;
        }

        // The game writes the ball on the caught boss where the battle is worked out, that machine's player's; here it is this player's own.
        static void OwnCopy(MainModule main)
        {
            var boss = main.m_battleEnvForClient.GetPokeCon().GetPartyData((uint)BTL_CLIENT_ID.BTL_CLIENT_RAID_BOSS).GetMemberData(0).GetSrcData();
            var ball = Pml.Item.ItemData.GetBallID(raidBall);
            if (ball == BallId.NULL) ball = BallId.MONSUTAABOORU;
            boss.SetMemories(Pml.PokePara.Memories.CAPTURED_BALL, (uint)ball);
            if (ball == BallId.HURENDOBOORU) boss.SetFriendship(Capture.FRIENDBALL_FRIENDSHIP);
        }

        // What the game notes where the battle is worked out, for that machine's player only: a Pokemon of one's own that fainted likes its Trainer less,
        // the foes were seen (and beaten).
        static void Remember(MainModule main)
        {
            var before = main.m_battleEnvForServer.GetPokeCon(); var now = main.m_battleEnvForClient.GetPokeCon();
            var own = now.GetPartyData((uint)ClientOf(Me));
            for (byte i = 0; i < own.GetMemberCount(); i++)
            {
                var p = own.GetMemberData(i);
                if (p.IsDead() && !before.GetPokeParamConst(p.GetID()).IsDead()) main.ReflectNatsukiDead(p, false);
            }
            foreach (int c in IsRaid ? new[] { (int)BTL_CLIENT_ID.BTL_CLIENT_RAID_BOSS } : new[] { 1, 3 })
            {
                var foes = now.GetPartyData((uint)c);
                for (byte i = 0; foes != null && i < foes.GetMemberCount(); i++)
                {
                    var p = foes.GetMemberData(i);
                    if (!p.IsDead() && main.PokeIDtoPokePos(now, p.GetID()) == BtlPokePos.POS_NULL) continue;
                    main.RegisterZukanSeeFlag(p);
                    if (!p.IsDead()) continue;
                    main.IncrementZukanBattleCount(p, false);
                    main.RECORDDATA_Inc(DPData.RECORD_ID.RECID_BEAT_DOWN_POKE);
                }
            }
        }

        /// <summary>... and after.</summary>
        internal static void Stored(MainModule main)
        {
            if (step != Step.Battle) return;
            sharedBeaten = Leader && !IsRaid && MpWild.Now != null && main.m_battleEnvForServer.GetPokeCon().GetPartyData(1)?.GetMemberData(0)?.IsDead() == true;
            if (serverRecords != null) { main.m_battleEnvForServer = serverRecords; serverRecords = null; }
            var bsp = main.m_setupParam;
            Outcome = bsp.result.ToString();
            Log("result " + bsp.result + ", money " + bsp.getMoney);
            scriptAnswer = FlagWork.GetWork(Dpr.EvScript.EvWork.WORK_INDEX.SCWK_ANSWER);
            if (bsp.result == BtlResult.BTL_RESULT_COMM_ERROR)
            {
                // the link was lost: as if the battle had not been, but for what this player caught (uDPRE's rule)
                Dpr.EncountTools.m_isIgnorePokeReflectAfterBattle = true;
                bsp.getMoney = 0;
                return;
            }
            int me = ClientOf(Me);
            if (me == 0) return;
            (bsp.party[0], bsp.party[me]) = (bsp.party[me], bsp.party[0]);
            (bsp.playerStatus[0], bsp.playerStatus[me]) = (bsp.playerStatus[me], bsp.playerStatus[0]);
        }

        static int scriptAnswer;
        static bool sharedBeaten;

        // A wild Pokemon everybody saw (MpWild) is the first foe. This player's own result decides whether it walks on - but beaten or caught by one of the
        // team is gone, also when the battle then ended otherwise (they ran from the second one).
        static void SharedWild(BATTLE_SETUP_PARAM bsp)
        {
            if (!Leader || IsRaid || MpWild.Now == null) return;
            uint id = fight.Spec.Foes[0][0].GetPersonalRnd();
            bool caught = false;
            foreach (var list in catches) foreach (var p in list) caught |= p.GetPersonalRnd() == id;
            if (caught || sharedBeaten && bsp.result != BtlResult.BTL_RESULT_COMM_ERROR) MpWild.PartnerCaught();
        }

        /// <summary>EncountTools.OnPostBattle, where the Nuzlocke run hears of the battle. False: not a team battle.</summary>
        internal static bool AfterBattle(BATTLE_SETUP_PARAM bsp, PokeParty party, ref int evolveChecks)
        {
            if (step != Step.Battle) return false;
            SharedWild(bsp);
            // (only the leader's game runs the script the battle belongs to)
            if (OnlyShows) FlagWork.SetWork(Dpr.EvScript.EvWork.WORK_INDEX.SCWK_ANSWER, scriptAnswer);
            foreach (var p in catches[Me]) MpChat.Tell(MpChat.EventKind.Caught, (int)p.GetMonsNo());
            if (bsp.result == BtlResult.BTL_RESULT_COMM_ERROR)
            {
                if (Leader) FlagWork.SetWork(Dpr.EvScript.EvWork.WORK_INDEX.SCWK_ANSWER, 0);
                PlayerWork.capturedMonsNo = MonsNo.NULL;
                evolveChecks = 0;
                if (!IsRaid) Nuzlocke.NzBattle.OnTeamLinkLost(bsp, party, OwnCatches);
                MpTeamField.LinkLost();
                return true;
            }
            if (IsRaid) return false;                                               // (as a raid alone from here on: the party is untouched, the catch is one of this player's own)
            // The team won or ran, but nobody of this player's own party can go on: they black out as after a lost battle.
            if (bsp.result != BtlResult.BTL_RESULT_LOSE && bsp.result != BtlResult.BTL_RESULT_DRAW && !PlayerWork.IsZenmetuFlag
                && !FlagWork.GetSysFlag(Dpr.EvScript.EvWork.SYSFLAG_INDEX.SYS_ZENMETU_MUSI) && NobodyLeft(party))
            {
                evolveChecks = 0;
                PlayerWork.IsZenmetuFlag = true;
                PlayReportManager.AddZenmetu();
            }
            Nuzlocke.NzBattle.OnTeamPostBattle(bsp, party, OwnCatches, OthersCatches);
            return true;
        }

        /// <summary>Where a Pokemon was met: whoever joins a raid meets it behind the starter's tear, whichever place they came from.</summary>
        internal static ZoneID MetIn(ZoneID here) => step == Step.Battle && IsRaid ? NatDex.RiftRoom.Room : here;

        static bool NobodyLeft(PokeParty party)
        {
            for (uint i = 0; i < party.GetMemberCount(); i++)
            {
                var p = party.GetMemberPointer(i);
                if (!p.IsEgg(EggCheckType.BOTH_EGG) && !p.IsHpZero()) return false;
            }
            return true;
        }

        /// <summary>The one who helped has beaten the Trainers too - but not Team Galactic's people, who stand in the story.</summary>
        internal static bool StoryKeeps(BATTLE_SETUP_PARAM bsp, Dpr.Trainer.TrainerID id)
        {
            if (!OnlyShows) return false;
            foreach (var data in bsp.tr_data)
            {
                if (data == null || data.GetTrainerID() != id) continue;
                int type = (int)data.GetTrainerType();
                if ((type >= 0x4C && type <= 0x4D) || (type >= 0x5B && type <= 0x5E)) return true;
            }
            return false;
        }
    }
}
#endif
