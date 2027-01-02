// MANUAL (edit layer, OURS): somebody leaves a raid with several players and it goes on (MpRaidLeave); and in a team battle nobody speaks for another one.
// Every hook does nothing outside a team battle.
using Udpr.Multiplayer;

namespace Dpr.Battle.Logic
{
    internal static class patch_RaidLeave_m273
    {
        public static bool Left__m273(Net.Client self, global::Dpr.NetworkUtils.SessionEventData result) => MpTeamBattle.Left(self, result);
        public static bool Signal__m273(Net.Client self, in Net.Data.Signal data, int stationIndex) => MpTeamBattle.Signal(self, data.param, stationIndex);
        // (the battle's commands and its numbers come from the machine that works it out: client 0)
        public static bool Param__m273(Net.Client self, in Net.Data.ServerParam data, int stationIndex) => MpTeamBattle.Foreign(self, 0, stationIndex);
        public static bool Command__m273(Net.Client self, global::INL1.PacketReader pr) => MpTeamBattle.Foreign(self, 0, pr.FromStationIndex());
        public static void Watch__m273(MainModule self) => MpTeamBattle.WatchClients(self);
    }
}
