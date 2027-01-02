// MANUAL (edit layer, ours - PC multiplayer hardening): Battle.Net Client.OnReceivePacket_BattleCommandCS - a client id outside
// m_uPtrClientCommand is refused: log, NotifyNetworkError(Inconsistent), return; the game would throw. The generated body tests
// the array bounds before a later anchor could run, so the hook goes before the FromStationIndex call (after ReceivePacket filled
// the data it reads) and makes that call itself when it refuses. An id in range: the original.
namespace Dpr.Battle.Logic.Net {
internal static class patch_Client_m150
{
	public static bool Refuse__m150(global::Dpr.Battle.Logic.Net.Client self, global::INL1.PacketReader pr)
	{
		byte clientId = self.netData_BattleCommandCS.data.clientId;
		if (clientId < self.m_uPtrClientCommand.Length) return global::Udpr.Multiplayer.MpTeamBattle.Foreign(self, clientId, pr.FromStationIndex());   // (a team battle: only for oneself)
		pr.FromStationIndex();
		global::UnityEngine.Debug.Log("[Battle.Net] refused a command for client " + clientId);
		self.NotifyNetworkError(global::Dpr.Battle.Logic.Net.Client.ErrorKind.Inconsistent);
		return true;
	}
}
}
