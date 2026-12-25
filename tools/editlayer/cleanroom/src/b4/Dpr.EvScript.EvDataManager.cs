// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.

namespace Dpr.EvScript
{
    public partial class EvDataManager
    {
        /// <summary>Forces the current door's animation `index` to its end (selected door first, else the warp door).</summary>
        private bool EvCmd_DOOR_FORCE_ANIME_END()
        {
            // Read first, before any entity check.
            int index = GetArgInt(_evArg[1]);

            if (_selectDoorObject != null)
            {
                _selectDoorObject.ForceAnimeEnd(index);
            }
            else if (_worpEventData.Entity != null)
            {
                _worpEventData.Entity.ForceAnimeEnd(index);
            }

            return true;
        }

        /// <summary>Colosseum entrance: creates the room manager, fills the matching parameters, changes map to UNION03.</summary>
        private bool EvCmdColosseumMapChangeIn()
        {
            // Arguments in order.
            int netType = GetArgInt(_evArg[1]);
            int rule = GetArgInt(_evArg[2]);
            int matchType = GetArgInt(_evArg[3]);

            // Default (all-zero) parameters.
            global::Dpr.SubContents.MatchingParam param = default(global::Dpr.SubContents.MatchingParam);

            // Manager object.
            global::ColiseumRoomManager manager =
                new UnityEngine.GameObject(global::PcPlatform.PcGameText.Lit(12917)).AddComponent<global::ColiseumRoomManager>();

            // Zone data, read in this order.
            ZoneID zoneID = PlayerWork.zoneID;
            int locatorIndex = PlayerWork.locatorIndex;
            UnityEngine.Vector2Int grid = PlayerWork.grid;
            manager.SetZoneData(zoneID, locatorIndex, grid);

            // Matching type and password.
            global::Dpr.NetworkUtils.MatchingType matchingType;
            if (matchType == 1)
            {
                param.password = PlayerWork.RandomGroup.group[1].group_name;
                matchingType = global::Dpr.NetworkUtils.MatchingType.Group;
            }
            else
            {
                matchingType = matchingPassword.Length > 0
                    ? global::Dpr.NetworkUtils.MatchingType.Password
                    : global::Dpr.NetworkUtils.MatchingType.Random;
                param.password = matchingPassword.ToString();
            }

            FlagWork.SetWork(EvWork.WORK_INDEX.UNION_TEMP0, (int)zoneID);

            param.SessionMaxPlayerCount = (rule == 0 || rule == 1)
                ? UnionWork.COLISEUM_MAX_PLAYER_NUM_NOT_MULTI
                : UnionWork.COLISEUM_MAX_PLAYER_NUM_MULTI;

            // Battle mode.
            global::Dpr.NetworkUtils.BattleModeID battleMode;
            if (rule == 2)
            {
                battleMode = global::Dpr.NetworkUtils.BattleModeID.Multi;
            }
            else if (rule == 1)
            {
                battleMode = global::Dpr.NetworkUtils.BattleModeID.Double;
            }
            else
            {
                battleMode = global::Dpr.NetworkUtils.BattleModeID.Single;
            }

            manager.SetBattleRule(battleMode);

            // Connection.
            global::INL1.IlcaNetSessionNetworkType connectionType = netType != 0
                ? global::INL1.IlcaNetSessionNetworkType.Internet
                : global::INL1.IlcaNetSessionNetworkType.Local;
            param.startMode = global::INL1.IlcaNetSessionGamingStartMode.Natural;
            param.GameModeID = global::Dpr.NetworkUtils.NetworkHelper.CreateBattleGameMode(matchingType, battleMode, connectionType);
            param.netType = connectionType;

            // 10.-12.
            manager.SetMatchingParam(param);
            PlayerWork.SetTransitionZone(ZoneID.UNION03, 0);
            matchingPassword.Clear();

            return true;
        }

        /// <summary>Script command: makes the Union Room's manager and sends the player to the room.</summary>
        private bool EvCmdUnionProc()
        {
            bool isLocal = GetArgInt(_evArg[1]) == 0;
            bool meetsOwnGroup = GetArgInt(_evArg[2]) == 1;

            var matchingParam = MakeUnionMatchingParam(isLocal, meetsOwnGroup);
            matchingPassword.Clear();

            // The transition replaces the player's place, so the way back is stored first.
            var presentZone = global::PlayerWork.zoneID;
            var manager = new global::UnityEngine.GameObject(global::PcPlatform.PcGameText.Lit(5315))
                .AddComponent<global::UnionRoomManager>();
            manager.SetZoneData(presentZone, global::PlayerWork.locatorIndex, global::PlayerWork.playerStatus.grid);
            manager.SetMatchingParam(matchingParam);
            global::FlagWork.SetWork(global::Dpr.EvScript.EvWork.WORK_INDEX.UNION_TEMP0, (int)presentZone);

            global::PlayerWork.SetTransitionZone(isLocal ? global::ZoneID.UNION01 : global::ZoneID.UNION02, 0);
            return true;
        }

        /// <summary>Says how the Union Room looks for other players.</summary>
        private global::Dpr.SubContents.MatchingParam MakeUnionMatchingParam(bool isLocal, bool meetsOwnGroup)
        {
            var netType = isLocal
                ? global::INL1.IlcaNetSessionNetworkType.Local
                : global::INL1.IlcaNetSessionNetworkType.Internet;
            var matchingType = ChooseUnionMatching(meetsOwnGroup, out string password);

            return new global::Dpr.SubContents.MatchingParam
            {
                netType = netType,
                startMode = global::INL1.IlcaNetSessionGamingStartMode.Natural,
                GameModeID = global::Dpr.NetworkUtils.NetworkHelper.CreateUnionGameMode(matchingType, netType),
                SessionMaxPlayerCount = isLocal
                    ? global::UnionWork.COMMUNITY_MAX_PLAYER_NUM
                    : global::UnionWork.GLOBAL_MAX_PLAYER_NUM,
                password = password,
            };
        }

        /// <summary>Chooses who can be met, and the text all of them have in common.</summary>
        private global::Dpr.NetworkUtils.MatchingType ChooseUnionMatching(bool meetsOwnGroup, out string password)
        {
            if (meetsOwnGroup)
            {
                int groupInUse = (int)global::DPData.RANDOMGROUP.RANDOMGROUP_MYUSE;
                password = global::PlayerWork.RandomGroup.group[groupInUse].group_name;
                return global::Dpr.NetworkUtils.MatchingType.Group;
            }

            password = matchingPassword.ToString();
            return password.Length > 0
                ? global::Dpr.NetworkUtils.MatchingType.Password
                : global::Dpr.NetworkUtils.MatchingType.Random;
        }

        /// <summary>Script command: shows the photo kept from a contest category, if there is one.</summary>
        private bool EvCmdImageClipPreviewConProc()
        {
            if (_isOpenSubContentsMenu)
            {
                return true;
            }

            int category = GetArgInt(_evArg[1]);
            var photo = global::PlayerWork.GetPhotoDataByCategoryID((global::Dpr.Contest.CategoryID)category);
            if (!photo.hasData)
            {
                return true;
            }

            var photoExtra = global::PlayerWork.contestPhotoExtData[category - 1];

            // Closing the window resets the flag, so it is set before the window can exist.
            _isOpenSubContentsMenu = true;
            global::SmartPoint.AssetAssistant.Sequencer.Start(
                OpOpenSubContentsWindow<global::Dpr.UI.UIContestPhoto>(
                    global::UIWindowID.CONTEST_PHOTO,
                    window => window.Open(category, photo, photoExtra)));
            return true;
        }
    }
}
