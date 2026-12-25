// Clean-room implementation of UnionOpcManager.CreateCharacter(INetData), written only from
// the clean-room batch 12 spec and its interface.
// Ours parts (Lustre multiplayer "real outfits" through Udpr.Multiplayer.MpLooks) are compiled only without SWITCH (#if !SWITCH);
// with SWITCH defined the method is the game's. Source lambdas are written inline; the compiler generates their closure type.

public partial class UnionOpcManager
{
    /// <summary>Builds the field character of another player who entered the Union Room, from that player's join data.</summary>
    public override void CreateCharacter(global::Dpr.NetworkUtils.INetData joinData)
    {
        // Hard cast first: another non-null type throws InvalidCastException; null passes the cast.
        global::Dpr.NetworkUtils.ANetData<global::Dpr.NetworkUtils.JoinData> netJoinData =
            (global::Dpr.NetworkUtils.ANetData<global::Dpr.NetworkUtils.JoinData>)joinData;

        if (_DataTable == null)
        {
            return;
        }

        global::OpcManager.CharaData charaData = CreateCharaData(netJoinData);
        string assetName = charaData.assetName;

#if !SWITCH
        // Ours: the other player's own look replaces the trainer-class avatar (asset name and colour, colour as int).
        bool hasLook = global::Udpr.Multiplayer.MpLooks.OfStation(netJoinData.FromStationIndex,
            out global::Udpr.Multiplayer.MpLooks.Look look);
        if (hasLook)
        {
            assetName = look.Prefab;
            charaData.assetName = look.Prefab;
            charaData.colorId = look.Color;
        }
#endif

        string path = ASSET_PASS_FIELD + assetName;
        int colorId = charaData.colorId;
        global::UnityEngine.Vector3 startPos = netJoinData.data.InitPos;
        global::UnityEngine.Vector3 startAngles = global::UnityEngine.Vector3.up * (float)netJoinData.data.InitRotY;

        global::SmartPoint.AssetAssistant.RequestEventCallback onLoadEvent = (requestEventType, loadedName, content) =>
        {
            if (requestEventType != global::SmartPoint.AssetAssistant.RequestEventType.Activated
                || loadedName != assetName
                || content == null)
            {
                return;
            }

            global::UnityEngine.GameObject gameObj =
                global::UnityEngine.Object.Instantiate(content) as global::UnityEngine.GameObject;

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

            gameObj.transform.parent = global::SmartPoint.AssetAssistant.SingletonMonoBehaviour<global::UnionRoomManager>
                .Instance.gameObject.transform.parent;

            // A start position exactly at the origin means "not sent": the room's start position is used (stored back into
            // the captured position).
            if (startPos == global::UnityEngine.Vector3.zero)
            {
                startPos = global::PlayerWork.zoneID == global::ZoneID.UNION01
                    ? global::UnionWork.startPos
                    : global::UnionWork.startPosGlobal;
            }

            gameObj.transform.position = startPos;
            gameObj.transform.eulerAngles = startAngles;

            global::UnionOpcController controller = gameObj.AddComponent<global::UnionOpcController>();
            controller.SetCharaData(charaData);
            AddOpc(controller);

            gameObj.SetActive(true);
            characterCreateCount++;

            gameObj.GetComponent<global::FieldObjectEntity>().IsIgnorePlayerCollision = true;

            // Ask the others for their character state.
            if (global::SmartPoint.AssetAssistant.SingletonMonoBehaviour<global::Dpr.NetworkUtils.NetworkManager>.Instance
                    .IsJoinOtherPlayer()
                && _RequestNetDataCallback != null)
            {
                _RequestNetDataCallback(global::Dpr.NetworkUtils.NetCharacterStateData.DataID);
            }
        };

#if !SWITCH
        // Ours: a pack character (no slot of this game holds it) is loaded from its pack instead of OpLoadCharacter; the
        // completion feeds the same handler as an Activated event under the look's prefab name.
        if (hasLook && look.Pack != null)
        {
            global::SmartPoint.AssetAssistant.Sequencer.Start(global::Udpr.Multiplayer.MpLooks.LoadPack(look.Pack, prefab =>
            {
                if (prefab != null)
                {
                    onLoadEvent(global::SmartPoint.AssetAssistant.RequestEventType.Activated, assetName, prefab);
                }
            }));
            return;
        }
#endif

        global::SmartPoint.AssetAssistant.Sequencer.Start(OpLoadCharacter(path, onLoadEvent));
    }
}
