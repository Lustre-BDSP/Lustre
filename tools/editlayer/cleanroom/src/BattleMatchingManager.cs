// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation (pilot 2, batch 2). Written from specs/BattleMatchingManager.ReceiveSelectPokemonData.spec.md,
// specs/BattleMatchingManager.GoBattle.spec.md (batch 4) and
// interface/BattleMatchingManager.interface.md only.
// Round 2: readiness logged as .NET writes a bool (True / False); usings for Dpr.BattleMatching / Dpr.BallDeco.
using Pml.PokePara;
using Dpr.BattleMatching;
using Dpr.BallDeco;

public partial class BattleMatchingManager
{
    private void ReceiveSelectPokemonData(Dpr.NetworkUtils.NetDataBattleMatchingSelectPokemon data)
    {
        int stationIndex = data.FromStationIndex;
        var entry = data.data;

        // Ours: validate the entry; a bad one ends the matching for both, a Pokemon this game does not have sends its owner back to the
        // team choice.
        PokemonParam pokemon;
        string why;
        global::Udpr.Multiplayer.MpLack lack;
        bool sound = global::Udpr.Multiplayer.MpPeerData.BattleTeamEntry(entry, out pokemon, out why, out lack);
        if (sound && lack != global::Udpr.Multiplayer.MpLack.None && _currentState == BattleMatchingManager.MatchingState.SelectBattleTeam)
        {
            global::Udpr.Multiplayer.MpTeamCheck.Lacking(stationIndex, entry.index, pokemon, lack);
            return;
        }
        if (!sound || lack != global::Udpr.Multiplayer.MpLack.None)
        {
            global::Udpr.Multiplayer.MpPeerData.Refuse("battle team entry", why);
            return;
        }

        var players = BattleMatchingWork.playerDataList;
        BattleMatchingPlayerData player = null;
        for (int i = 0; i < players.Length; i++)
        {
            if (players[i] != null && players[i].stationIndex == stationIndex)
            {
                player = players[i];
                break;
            }
        }
        if (player == null)
            return;

        int slot = entry.index;
        switch (_currentState)
        {
            case BattleMatchingManager.MatchingState.SelectPokemon:
            {
                if (player.battlePokemon == null)
                    player.battlePokemon = new PokemonParam[6];
                if (player.capsule == null)
                    player.capsule = new CapsuleData[6];

                player.battlePokemon[slot] = pokemon;
                player.battlePokemonNum = entry.num;

                var seals = new AffixSealData[global::Dpr.BallDeco.BallDecoWork.AffixSealMaxCount];
                for (int s = 0; s < seals.Length; s++)
                {
                    seals[s].SealId = entry.sealData[s].sealID;
                    seals[s].PositionX = entry.sealData[s].sealPosX;
                    seals[s].PositionY = entry.sealData[s].sealPosY;
                    seals[s].PositionZ = entry.sealData[s].sealPosZ;
                }
                player.capsule[slot].AffixSealDatas = seals;
                player.capsule[slot].Is3DEditMode = entry.is3DEditMode == 1;
                player.capsule[slot].IsAppliedTemplate = entry.isAppliedTemplate == 1;
                player.capsule[slot].AffixSealCount = entry.affixSealCount;
                player.capsule[slot].AttachPokemonId = entry.attachPokemonId;
                player.capsule[slot].AttachPersonalRnd = entry.attachPersonalRnd;

                UnityEngine.Debug.Log("[BattleMatching] stored pokemon " + slot + "/" + entry.num + " of station " + stationIndex
                                      + "; all ready " + BattleMatchingWork.GetReadyAllBattlePokemons().ToString());
                _selectPokemon.SetPreparationIconReady(stationIndex);
                break;
            }
            case BattleMatchingManager.MatchingState.SelectBattleTeam:
            {
                if (player.battleTeam == null)
                    player.battleTeam = new PokemonParam[6];
                player.battleTeam[slot] = pokemon;
                player.battleTeamNum = entry.num;
                _selectBattleTeam.SetPreparationIconReady(stationIndex);
                break;
            }
            default:
                break;
        }
    }

    // Batch 4: specs/BattleMatchingManager.GoBattle.spec.md
    private void GoBattle()
    {
        BattleMatchingWork.EmitLog(global::PcPlatform.PcGameText.Lit(3219));
        UnityEngine.Debug.Log("[BattleMatching] go battle");

        Initialize(_onFinish);

        global::Dpr.EncountTools.CommRule rule;
        switch (BattleMatchingWork.battleModeID)
        {
            case global::Dpr.NetworkUtils.BattleModeID.Double: rule = global::Dpr.EncountTools.CommRule.Double; break;
            case global::Dpr.NetworkUtils.BattleModeID.Mix: rule = global::Dpr.EncountTools.CommRule.Mix; break;
            case global::Dpr.NetworkUtils.BattleModeID.Multi: rule = global::Dpr.EncountTools.CommRule.Multi; break;
            default: rule = global::Dpr.EncountTools.CommRule.Single; break;
        }

        BattleMatchingPlayerData[] players = BattleMatchingWork.playerDataList;
        int n = players.Length;
        var statuses = new MYSTATUS_COMM[n];
        var parties = new global::Pml.PokeParty[n];
        var capsules = new CapsuleData[n][];
        for (int i = 0; i < n; i++)
        {
            BattleMatchingPlayerData player = players[i];

            int avatar = player.avatarId;
            int colour = player.colorId;
            int sex = player.sexId;
            // Ours: each player in their own real look (multiplayer).
            global::Udpr.Multiplayer.MpLooks.ForBattle(player.stationIndex, ref avatar, ref colour, ref sex);

            MYSTATUS_COMM status = default(MYSTATUS_COMM);
            status.name = player.name;
            status.sex = sex == 0;
            status.fashion = (byte)avatar;
            status.id = player.id;
            status.lang = (byte)player.language;
            status.body_type = (byte)colour;
            status.hat = 0;
            status.shoes = 0;
            statuses[i] = status;

            var party = new global::Pml.PokeParty();
            bool other = player.stationIndex != BattleMatchingWork.stationIndex;
            PokemonParam[] team = player.battlePokemon;
            for (int k = 0; k < team.Length; k++)
            {
                PokemonParam pokemon = team[k];
                if (pokemon == null)
                    continue;
                if (other)
                {
                    if (pokemon.HaveNickName())
                        pokemon.SetNickName(global::Dpr.SubContents.Utils.CheckNGPokeName(pokemon));
                    string parentName = pokemon.GetParentName();
                    string filtered = global::Dpr.SubContents.Utils.CheckNGTrainerName(ref parentName,
                        (global::Dpr.Message.MessageEnumData.MsgLangId)pokemon.GetLangId(), (int)pokemon.GetCassetteVersion());
                    pokemon.SetParentName(filtered);
                }
                party.AddMember(pokemon);
            }
            parties[i] = party;
            capsules[i] = player.capsule;
        }

        var regulation = new global::Dpr.Regulation.Data(
            (byte)BattleMatchingWork.GetPokemonNumMin(BattleMatchingWork.pokemonNum),
            (byte)BattleMatchingWork.GetPokemonNumMax(BattleMatchingWork.pokemonNum),
            BattleMatchingWork.pokemonLevel,
            !BattleMatchingWork.isBanLegendPokemon,
            !BattleMatchingWork.isBanSamePokemon,
            !BattleMatchingWork.isBanSameItem);

        int[] order = rule == global::Dpr.EncountTools.CommRule.Multi ? new int[] { 0, 2, 1, 3 } : new int[] { 0, 1 };
        byte position = (byte)order[BattleMatchingWork.GetIndexMine()];
        string winBgm = BattleMatchingWork.isColiseum ? global::PcPlatform.PcGameText.Lit(3220) : null;

        var seatStation = new int[4];
        var seatParty = new global::Pml.PokeParty[4];
        var seatStatus = new MYSTATUS_COMM[4];
        var seatCapsules = new CapsuleData[4][];
        for (int s = 0; s < 4; s++)
        {
            if (n > s)
            {
                int p = order[s];
                seatStation[s] = players[p].stationIndex;
                seatParty[s] = parties[p];
                seatStatus[s] = statuses[p];
                seatCapsules[s] = capsules[p];
            }
            else
            {
                seatStation[s] = -1;
                seatParty[s] = null;
                seatStatus[s] = default(MYSTATUS_COMM);
                seatCapsules[s] = null;
            }
        }

        global::Dpr.EncountTools.SetupBattleComm(PlayerWork.battleSetupParam, BattleMatchingWork.networkType, rule, position, regulation,
            seatStation[0], seatParty[0], seatStatus[0], seatCapsules[0],
            seatStation[1], seatParty[1], seatStatus[1], seatCapsules[1],
            seatStation[2], seatParty[2], seatStatus[2], seatCapsules[2],
            seatStation[3], seatParty[3], seatStatus[3], seatCapsules[3],
            null, winBgm, 1200, 60);

        PlayerWork.isEncount = true;
    }
}
