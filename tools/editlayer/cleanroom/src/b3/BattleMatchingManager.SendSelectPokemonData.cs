// Clean-room implementation of BattleMatchingManager.SendSelectPokemonData(), written only from
// the clean-room batch 3 spec and its interface.

public partial class BattleMatchingManager
{
    /// <summary>Sends the chosen Pokemon (and in SelectPokemon their capsule decoration) to every other station.</summary>
    public void SendSelectPokemonData()
    {
        global::Pml.PokePara.PokemonParam[] pokemons = null;
        global::Dpr.BallDeco.CapsuleData[] capsules = null;
        int count = 0;

        if (_currentState == global::BattleMatchingManager.MatchingState.SelectPokemon)
        {
            pokemons = new global::Pml.PokePara.PokemonParam[6];
            capsules = new global::Dpr.BallDeco.CapsuleData[6];

            count = global::Dpr.BattleMatching.BattleMatchingWork.orderIndexList.Length;
            for (int i = 0; i < count; i++)
            {
                int orderIndex = global::Dpr.BattleMatching.BattleMatchingWork.orderIndexList[i];
                pokemons[i] = global::Dpr.BattleMatching.BattleMatchingWork.pokemonParams[orderIndex];

                global::CAPSULEDATA_COMM comm = new global::CAPSULEDATA_COMM();
                if (global::Dpr.BattleMatching.BattleMatchingWork.battleTeamIndex < 0)
                {
                    comm.SetupFromPlayerWork(orderIndex);
                }
                else
                {
                    int team = global::Dpr.BattleMatching.BattleMatchingWork.battleTeamIndex;
                    comm.SetupFromPlayerWork(global::Dpr.Box.BoxWork.GetTeamPokeBoxTray(team, orderIndex),
                        global::Dpr.Box.BoxWork.GetTeamPokeBoxPos(team, orderIndex));
                }

                capsules[i] = comm.capsule;
            }
        }
        else if (_currentState == global::BattleMatchingManager.MatchingState.SelectBattleTeam)
        {
            pokemons = global::Dpr.BattleMatching.BattleMatchingWork.pokemonParams;
            for (int i = 0; i < pokemons.Length; i++)
            {
                if (pokemons[i] != null)
                {
                    count++;
                }
            }
        }

        // Read once.
        int[] stations = global::Dpr.BattleMatching.BattleMatchingWork.GetOtherStationIndex();

        // Any other state: pokemons is null and this throws NullReferenceException, as shipped.
        for (int i = 0; i < pokemons.Length; i++)
        {
            global::Pml.PokePara.PokemonParam pp = pokemons[i];
            if (pp == null)
            {
                continue;
            }

            global::Dpr.NetworkUtils.NetDataBattleMatchingSelectPokemon packet = new global::Dpr.NetworkUtils.NetDataBattleMatchingSelectPokemon();
            packet.data.index = (byte)i;
            packet.data.num = (byte)count;
            packet.data.pokeData = pp.GetCoreData();

            if (capsules != null && i < capsules.Length)
            {
                global::Dpr.BallDeco.CapsuleData capsule = capsules[i];

                // No seal data: this Pokemon is not sent at all.
                if (capsule.AffixSealDatas == null)
                {
                    continue;
                }

                global::Dpr.NetworkUtils.SealParam[] seals = new global::Dpr.NetworkUtils.SealParam[global::Dpr.BallDeco.BallDecoWork.AffixSealMaxCount];
                for (int s = 0; s < seals.Length; s++)
                {
                    seals[s].sealID = (byte)capsule.AffixSealDatas[s].SealId;
                    seals[s].sealPosX = capsule.AffixSealDatas[s].PositionX;
                    seals[s].sealPosY = capsule.AffixSealDatas[s].PositionY;
                    seals[s].sealPosZ = capsule.AffixSealDatas[s].PositionZ;
                }

                packet.data.sealData = seals;

                // INVERTED, as shipped: true -> 0, false -> 1.
                packet.data.is3DEditMode = (byte)(capsule.Is3DEditMode ? 0 : 1);
                packet.data.isAppliedTemplate = (byte)(capsule.IsAppliedTemplate ? 0 : 1);
                packet.data.affixSealCount = capsule.AffixSealCount;
                packet.data.attachPokemonId = capsule.AttachPokemonId;
                packet.data.attachPersonalRnd = capsule.AttachPersonalRnd;
            }

            foreach (int station in stations)
            {
                int result = packet.SendReliableData(station, global::Dpr.NetworkUtils.TransportType.Station);

                // Ours (PC diagnostics, log only).
                UnityEngine.Debug.Log("[BattleMatching] sent pokemon " + i + "/" + count + " in " + _currentState.ToString()
                    + " to station " + station + ": " + result);
            }
        }
    }
}
