// Clean-room implementation of three BattleMatchingManager packet handlers (ReceiveCancelPokemonData,
// ReceiveDecideRuleMemberData, ReceiveLeaveData), written only from
// the clean-room batch 5 spec and its interface.

public partial class BattleMatchingManager
{
    /// <summary>A remote player cancelled their team / pokemon choice: clear it on the first matching player entry.</summary>
    private void ReceiveCancelPokemonData(global::Dpr.NetworkUtils.NetDataBattleMatchingCancelPokemon data)
    {
        int sender = data.FromStationIndex;

        global::Dpr.BattleMatching.BattleMatchingPlayerData[] players = global::Dpr.BattleMatching.BattleMatchingWork.playerDataList;
        for (int i = 0; i < players.Length; i++)
        {
            global::Dpr.BattleMatching.BattleMatchingPlayerData player = players[i];
            if (player == null || player.stationIndex != sender)
            {
                continue;
            }

            // First match only; stop afterwards whatever happened.
            switch (_currentState)
            {
                case MatchingState.SelectPokemon:
                    player.battlePokemonNum = 0;
                    player.battlePokemon = null;
                    player.capsule = null;
                    break;

                case MatchingState.SelectBattleTeam:
                    player.battleTeam = null;
                    player.battleTeamNum = 0;
                    _selectBattleTeam.SetPreparationIconWait(sender);
                    break;
            }

            return;
        }
    }

    /// <summary>The remote rule-deciding member was chosen: wait for that player to pick the rule.</summary>
    private void ReceiveDecideRuleMemberData(global::Dpr.NetworkUtils.NetDataBattleMatchingDecideRuleMember data)
    {
        // No state check, no null check (shipped).
        _selectRule.WaitSelectRule(data.FromStationIndex);
    }

    /// <summary>Another player left the matching group.</summary>
    private void ReceiveLeaveData(global::Dpr.NetworkUtils.NetDataBattleMatchingLeave data)
    {
        LeaveOther(data.FromStationIndex);
    }
}
