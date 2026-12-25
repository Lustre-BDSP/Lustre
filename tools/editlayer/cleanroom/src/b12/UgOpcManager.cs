// Clean-room implementation of UgOpcManager.CreateCharacter(INetData), written only from
// the clean-room batch 12 spec and its interface.
// Ours parts (Lustre multiplayer "real outfits" through Udpr.Multiplayer.MpLooks) are compiled only without SWITCH (#if !SWITCH);
// with SWITCH defined the method is the game's. Source lambdas are written inline; the compiler generates their closure type.

public partial class UgOpcManager
{
    /// <summary>Builds the field character of another Underground player from that player's join data.</summary>
    public override void CreateCharacter(global::Dpr.NetworkUtils.INetData joinData)
    {
        int stationIndex = joinData.FromStationIndex;

        // Duplicate checks run before the cast: a duplicate join packet of any type returns quietly.
        if (GetOpc(stationIndex) != null)
        {
            return;
        }
        if (CreatingOpcList.Exists(index => index == stationIndex))
        {
            return;
        }

        global::Dpr.NetworkUtils.ANetData<global::Dpr.NetworkUtils.UgJoinData> ugJoinData =
            (global::Dpr.NetworkUtils.ANetData<global::Dpr.NetworkUtils.UgJoinData>)joinData;
        global::UnityEngine.Vector3 startPos = ugJoinData.data.InitPos;
        global::UnityEngine.Vector3 startAngles = global::UnityEngine.Vector3.up * (float)ugJoinData.data.InitRotY;
        byte colorId = ugJoinData.data.colorId;
        byte avatarId = ugJoinData.data.avatarId;
        global::ZoneID zoneId = (global::ZoneID)ugJoinData.data.zoneID;

        // Another Underground area: nothing (and the station is not put on the creating list).
        if (zoneId != global::PlayerWork.zoneID)
        {
            return;
        }

        string assetName = global::GameData.DataManager.GetCharacterDressData(avatarId).FieldGraphic;

#if !SWITCH
        // Ours: the other player's own look (character, colour, story parts) when one is known for the station.
        bool hasLook = global::Udpr.Multiplayer.MpLooks.OfStation(stationIndex, out global::Udpr.Multiplayer.MpLooks.Look look);
        if (hasLook)
        {
            assetName = look.Prefab;
            colorId = unchecked((byte)look.Color);
        }
#endif

        CreatingOpcList.Add(stationIndex);

        global::OpcManager.CharaData charaData = new global::OpcManager.CharaData();
        charaData.stationIndex = stationIndex;
        charaData.assetName = assetName;
        charaData.colorId = colorId;
        charaData.avatarId = avatarId;
        charaData.sexId = avatarId / 100;
        // cassetVersion stays 0 (shipped).

        global::System.Action<global::UnityEngine.Object> onLoaded = asset =>
        {
            // Bail-out checks, in this order. A bail-out before the RemoveAll below leaves the station on the creating list
            // (shipped: later CreateCharacter calls for that station are then refused).
            if (asset.name != assetName)
            {
                return;
            }
            if (!global::Dpr.NetworkUtils.NetworkManager.IsConnect)
            {
                return;
            }
            if (!global::SmartPoint.AssetAssistant.SingletonMonoBehaviour<global::UgNetworkManager>.isInstantiated)
            {
                return;
            }
            // An index past the list's end throws (shipped).
            if (global::SmartPoint.AssetAssistant.SingletonMonoBehaviour<global::UgNetworkManager>.Instance
                .ugOnlinePlayerDatas[stationIndex].isNull)
            {
                return;
            }
            if (zoneId != global::PlayerWork.zoneID)
            {
                return;
            }
            if (!CreatingOpcList.Exists(index => index == stationIndex))
            {
                return;
            }
            if (GetOpc(stationIndex) != null)
            {
                return;
            }

            global::UnityEngine.GameObject gameObj =
                global::UnityEngine.Object.Instantiate(asset) as global::UnityEngine.GameObject;
            gameObj.transform.position = startPos;
            gameObj.transform.eulerAngles = startAngles;

            global::UgOpcController controller = gameObj.AddComponent<global::UgOpcController>();

            global::FieldObjectEntity entity = gameObj.GetComponent<global::FieldObjectEntity>();
            entity.IsIgnorePlayerCollision = true;

            if (gameObj.TryGetComponent<global::ColorVariation>(out global::ColorVariation colorVariation))
            {
                colorVariation.ColorIndex = colorId;
            }

#if !SWITCH
            // Ours: cap / shoes / watch of the look (no-op on non-protagonist models).
            if (hasLook)
            {
                global::Udpr.Multiplayer.MpLooks.ApplyParts(gameObj, look.Parts);
            }
#endif

            controller.SetCharaData(charaData);
            AddOpc(controller);
            allOpcControllers.Add(controller);

            global::UgOpcManager.ObjParam objParam = new global::UgOpcManager.ObjParam();
            objParam.stationIndex = stationIndex;
            objParam.entity = entity;
            objParam.gameObj = gameObj;
            _objParams.Add(objParam);

            characterCreateCount++;
            CreatingOpcList.RemoveAll(index => index == stationIndex);

            controller.OnStartFinished = () =>
            {
                // OnCreateOpc is read when the controller has finished starting.
                global::System.Action<int> onCreateOpc = OnCreateOpc;
                if (onCreateOpc != null)
                {
                    onCreateOpc(stationIndex);
                }
            };
        };

#if !SWITCH
        // Ours: a pack character (no slot of this game holds it) is loaded from its pack instead of the game's bundle.
        // The station is already on the creating list and the CharaData is prepared. A null prefab (the pack failed to load) takes
        // the station off the creating list again, so a later CreateCharacter for it is not refused.
        if (hasLook && look.Pack != null)
        {
            global::SmartPoint.AssetAssistant.Sequencer.Start(global::Udpr.Multiplayer.MpLooks.LoadPack(look.Pack, prefab =>
            {
                if (prefab != null)
                {
                    onLoaded(prefab);
                }
                else
                {
                    CreatingOpcList.RemoveAll(index => index == stationIndex);
                }
            }));
            return;
        }
#endif

        global::SmartPoint.AssetAssistant.Sequencer.Start(
            global::Dpr.SubContents.Utils.LoadAsset(ASSET_PASS_FIELD + assetName, onLoaded, false, false, 0));
    }
}
