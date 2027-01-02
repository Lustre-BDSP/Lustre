// LUSTRE RESTATED (no line of uDPR's source verbatim; same behaviour) - of the harness file sha256 41cf79ca3301fa6a09ce1243afab4020ca15120f210656b18ddea111dcb302cc
// MANUAL (edit layer, ours - PC multiplayer hardening): Battle.Net Client.OnReceivePacket_ServerVersion - a peer position outside
// this client's tables is refused: log, the battle's own NotifyNetworkError(Inconsistent), return. An entry skip; what the method
// reads before that point has no side effects. A consistent peer (every position inside the table) passes: the original.
namespace Dpr.Battle.Logic.Net {
internal static class patch_Client_m149
{
	public static bool Refuse__m149(global::Dpr.Battle.Logic.Net.Client self, in global::Dpr.Battle.Logic.Net.Data.ServerVersion data, int stationIndex)
	{
		byte pos = data.commPos;                       // the sender's slot: it must index the request table (4 slots at most)
		if (pos < self.sendServerVersionReq.Length && pos < 4) return global::Udpr.Multiplayer.MpTeamBattle.Foreign(self, pos, stationIndex);   // (a team battle: only for oneself)
		global::UnityEngine.Debug.Log("[Battle.Net] refused a server version for position " + pos);
		self.NotifyNetworkError(global::Dpr.Battle.Logic.Net.Client.ErrorKind.Inconsistent);
		return true;
	}
}
}
