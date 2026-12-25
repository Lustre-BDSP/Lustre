// Clean-room implementation of ColiseumOpcManager.CreateCharacter(INetData), written only from
// the clean-room batch 12 spec and its interface.
// Ours parts (Lustre multiplayer "real outfits" through Udpr.Multiplayer.MpLooks) are compiled only without SWITCH (#if !SWITCH);
// with SWITCH defined the method is the game's. Source lambdas are written inline; the compiler generates their closure type.

public partial class ColiseumOpcManager
{
    /// <summary>Builds the field character of another player who joined the Colosseum, from that player's join data.</summary>
    public override void CreateCharacter(global::Dpr.NetworkUtils.INetData joinData)
    {
        // Hard cast: another non-null type throws InvalidCastException; null fails on the first data read.
        global::Dpr.NetworkUtils.ANetData<global::Dpr.NetworkUtils.JoinData> netJoinData =
            (global::Dpr.NetworkUtils.ANetData<global::Dpr.NetworkUtils.JoinData>)joinData;

        // Every value is read up front, before the load starts.
        global::XLSXContent.CharacterDressData.SheetData dressData =
            global::GameData.DataManager.GetCharacterDressData(netJoinData.data.avatarId);
        string assetName = dressData.FieldGraphic;
        int stationIndex = netJoinData.FromStationIndex;
        byte avatarId = netJoinData.data.avatarId;
        byte colorId = netJoinData.data.colorId;
        byte cassetVersion = netJoinData.data.cassetVersion;
        int sexId = avatarId / 100; // dress ids of 100 and up are the female dresses
        global::UnityEngine.Vector3 startPos = netJoinData.data.InitPos;
        global::UnityEngine.Vector3 startAngles = global::UnityEngine.Vector3.up * (float)netJoinData.data.InitRotY;

#if !SWITCH
        // Ours: the other player's own look (character, colour, story parts) when one is known for the station.
        bool hasLook = global::Udpr.Multiplayer.MpLooks.OfStation(stationIndex, out global::Udpr.Multiplayer.MpLooks.Look look);
        if (hasLook)
        {
            assetName = look.Prefab;
            colorId = unchecked((byte)look.Color);
        }
#endif

        global::System.Action<global::UnityEngine.Object> onLoaded = asset =>
        {
            // A stale callback for another asset is ignored.
            if (asset.name != assetName)
            {
                return;
            }

            global::UnityEngine.GameObject gameObj =
                global::UnityEngine.Object.Instantiate(asset) as global::UnityEngine.GameObject;
            gameObj.transform.position = startPos;
            gameObj.transform.eulerAngles = startAngles;

            // Shipped quirk, kept: the Colosseum uses the Union Room's controller type.
            global::UnionOpcController controller = gameObj.AddComponent<global::UnionOpcController>();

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

            gameObj.transform.parent = global::SmartPoint.AssetAssistant.SingletonMonoBehaviour<global::ColiseumRoomManager>
                .Instance.gameObject.transform.parent;

            global::OpcManager.CharaData charaData = new global::OpcManager.CharaData();
            charaData.stationIndex = stationIndex;
            charaData.assetName = assetName;
            charaData.colorId = colorId;
            charaData.avatarId = avatarId;
            charaData.sexId = sexId;
            charaData.cassetVersion = cassetVersion;
            controller.SetCharaData(charaData);

            controller.moveThreshold = 0.0001f;
            AddOpc(controller);
            characterCreateCount++;

            // The local player walks through other players.
            gameObj.GetComponent<global::FieldObjectEntity>().IsIgnorePlayerCollision = true;
        };

#if !SWITCH
        // Ours: a pack character (no slot of this game holds it) is loaded from its pack instead of the game's bundle.
        if (hasLook && look.Pack != null)
        {
            global::SmartPoint.AssetAssistant.Sequencer.Start(global::Udpr.Multiplayer.MpLooks.LoadPack(look.Pack, prefab =>
            {
                if (prefab != null)
                {
                    onLoaded(prefab);
                }
            }));
            return;
        }
#endif

        global::SmartPoint.AssetAssistant.Sequencer.Start(
            global::Dpr.SubContents.Utils.LoadAsset(ASSET_PASS_FIELD + assetName, onLoaded, false, true, 0));
    }
}
