// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of members of Dpr.UnderGround.UgFieldManager, written only from the clean-room batch 8 spec
// Dpr.UnderGround.UgFieldManager.{Start, CreateTonarihoriGrids, OnZoneChangeAfter, CreateOtherTonariHori.CreateDigPoint,
// CreateReturnPoint, CreateSecretBase, CreateSecretBaseRandom, DebugDrawPokeRate, GetHoleCreatePosition}.spec.md and
// its interface.
// - Start: C# iterator method replacing <Start>d__101 (Ours: the fall-in wait counts PcPlatform.PcFrameClock.Ticks).
// - Lambdas of CreateTonarihoriGrids, CreateReturnPoint, CreateSecretBase, CreateSecretBaseRandom and DebugDrawPokeRate are inline.
// - Hosts that stay generated get NAMED methods with the captured state as parameters: the delayed-call lambda of
//   OnZoneChangeAfter (zoneID) and the local function CreateDigPoint of CreateOtherTonariHori.

using System.Linq;

namespace Dpr.UnderGround
{
    public partial class UgFieldManager
    {
        /// <summary>Start coroutine: data load, scene set-up, fade / fall-in / event waits, then input on.</summary>
        private global::System.Collections.IEnumerator Start()
        {
            dataMng = new global::Dpr.UnderGround.UgFieldDataManager();
            global::FieldCanvas.UgSetUp(true);
            ugDigGroupList.Init(); // in place on the struct field

            if (!global::PlayerWork.ugSaveData.ugRecord.myBase.isNull)
            {
                nowBaseModel = global::PlayerWork.ugSaveData.ugRecord.myBase;
                nowBasePlayerIndex = -1;
                EffectiveBase = global::PlayerWork.ugSaveData.ugRecord.myBase;
            }

            yield return global::SmartPoint.AssetAssistant.Sequencer.Start(dataMng.LoadMD());
            yield return global::SmartPoint.AssetAssistant.Sequencer.Start(dataMng.LoadAsset());

            global::UgResManager.UgEmoticonSet.OnDeside = OnEmoticonDeside;
            while (!global::UgResManager.IsDataLoadEnd)
            {
                yield return null;
            }

            StartSession();
            statueBuff = global::UgResManager.GetUgCanvas().transform.Find(global::PcPlatform.PcGameText.Lit(17571))
                .GetComponent<global::Dpr.UnderGround.StatueBuff>();
            statueBuff.UpdateStatueParam();
            statueBuff.UpdateIcons();
            prevZoneID = global::ZoneID.NOTHING;
            miniMap = global::UnityEngine.Object.FindAnyObjectByType<global::UgMiniMapComponent>(); // unconditional (shipped)

            if (digData == null)
            {
                digData = new global::Dpr.UnderGround.UgFieldManager.DigData(this);
            }
            if (DigPoints == null)
            {
                DigPoints = new global::System.Collections.Generic.List<global::Dpr.UnderGround.UgFieldManager.DigPointModel>();
            }
            if (SecretBases == null)
            {
                SecretBases = new global::System.Collections.Generic.List<global::Dpr.UnderGround.UgFieldManager.SecretBaseModel>();
            }
            OnZoneChange();

            // One frame only; exact float comparison (shipped).
            if (global::SmartPoint.Components.Fader.isBusy || global::SmartPoint.Components.Fader.fadeOutProgress == 1.0f)
            {
                yield return null;
            }

            if (isFallEnter)
            {
                global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.S_UND001_2,
                    (global::UnityEngine.Events.UnityAction<global::Audio.AudioInstance>)null);
                // Ours: count shipped 30 Hz ticks (PcFrameClock.Ticks per resume) instead of rendered frames; Ticks == 1 is shipped.
                for (int i = 0; i < 30; i += global::PcPlatform.PcFrameClock.Ticks)
                {
                    yield return null;
                }
            }

            while (global::Dpr.EvScript.EvDataManager.Instanse.isUpdateDelegate())
            {
                yield return null;
            }
            yield return null; // one more frame in every case

            global::FieldManager.Instance.OnZoneChangeEvent += OnZoneChange;
            _isInitAddUpdate = true;
            AddInputUpdate();
            isEnableInput = true;
            isFallEnter = false;
        }

        /// <summary>Records up to two neighbouring dig positions of mainPoint in UgNetworkManager.tonarihoriList (station -1).</summary>
        private void CreateTonarihoriGrids(global::UnityEngine.Vector2Int mainPoint)
        {
            global::UgAllDigFossilePosData zoneData =
                global::UgResManager.UgAllDigFossilePos.list.Find(x => x.zoneID == global::PlayerWork.zoneID);

            global::UgNetworkManager network = global::SmartPoint.AssetAssistant.SingletonMonoBehaviour<global::UgNetworkManager>.Instance;
            network.ClearTonarihoriList();
            global::System.Collections.Generic.List<global::System.ValueTuple<int, global::UnityEngine.Vector2Int>> list =
                network.tonarihoriList;

            for (int i = 0; i < 4; i++)
            {
                int dir = i; // fresh capture per direction
                if (zoneData.Grids.Exists(g => g == mainPoint + global::Dpr.SubContents.Utils.directList[dir]))
                {
                    global::UnityEngine.Vector2Int neighbour = mainPoint + global::Dpr.SubContents.Utils.directList[dir];
                    // "Free" slot = cell (0, 0) (shipped quirk); a third / fourth match is dropped.
                    if (list[0].Item2 == global::UnityEngine.Vector2Int.zero)
                    {
                        list[0] = new global::System.ValueTuple<int, global::UnityEngine.Vector2Int>(-1, neighbour);
                    }
                    else if (list[1].Item2 == global::UnityEngine.Vector2Int.zero)
                    {
                        list[1] = new global::System.ValueTuple<int, global::UnityEngine.Vector2Int>(-1, neighbour);
                    }
                }
            }
        }

        /// <summary>
        /// Named form of OnZoneChangeAfter's delayed-call lambda (shipped &lt;&gt;c__DisplayClass95_0.&lt;OnZoneChangeAfter&gt;b__0);
        /// zoneID is the captured host parameter.
        /// </summary>
        private void OnZoneChangeAfter_b__0(global::ZoneID zoneID)
        {
            global::EntityManager.BuildFieldEntities();
            if (miniMap == null)
            {
                miniMap = global::UnityEngine.Object.FindAnyObjectByType<global::UgMiniMapComponent>();
            }
            miniMap.UpdateDigPoint(digData);

            global::DPData.UgSecretBase myBase = global::PlayerWork.ugSaveData.ugRecord.myBase;
            if (IsHaveSecretBase())
            {
                if (zoneID == (global::ZoneID)myBase.zoneID)
                {
                    CreateSecretBase_Immidiate(myBase, myStationIndex);
                }
                else
                {
                    int stationIndex = myStationIndex; // read before the model is created (shipped)
                    global::Dpr.UnderGround.UgFieldManager.SecretBaseModel model =
                        new global::Dpr.UnderGround.UgFieldManager.SecretBaseModel(myBase, false, null, stationIndex);
                    model.gridPos = new global::UnityEngine.Vector2Int(myBase.posX, myBase.posY); // set again (shipped)
                    SecretBases.Add(model); // appended on every such zone change (shipped)
                }
            }

            miniMap.UpdateSecretBase(SecretBases);
        }

        /// <summary>
        /// Named form of CreateOtherTonariHori's local function CreateDigPoint (shipped &lt;CreateOtherTonariHori&gt;g__CreateDigPoint|209_0);
        /// adds one friend dig point for the sender station.
        /// </summary>
        private void CreateOtherTonariHori_g__CreateDigPoint(int stationIndex, global::DPData.DigPos p)
        {
            // The constructor ignores its station argument; the read of myStationIndex is kept (shipped).
            global::Dpr.UnderGround.UgFieldManager.DigPointModel model =
                new global::Dpr.UnderGround.UgFieldManager.DigPointModel((int)p.GridX, (int)p.GridY, myStationIndex);
            model.isFriends = true;
            model.StationIndex = stationIndex;
            DigPoints.Add(model);
            CreateDigPointGameObject(model);
            if (!global::PlayerWork.isDigFossil)
            {
                model.KiraKira(0f);
            }
        }

        /// <summary>Writes the wipe-out return point: own base room nearby, else the jump-position table (fallback 310, 531).</summary>
        public void CreateReturnPoint()
        {
            global::ZoneID returnZone;
            global::UnityEngine.Vector2Int returnPos;

            if (IsHaveSecretBase() && IsSecretBaseSameArea())
            {
                global::DPData.UgSecretBase myBase = global::PlayerWork.UgRecord.myBase;
                returnZone = GetSecretBaseZone((global::ZoneID)myBase.zoneID, (int)myBase.expansionStatus);
                global::UnityEngine.Vector4 locator = global::GameManager.mapInfo[(int)returnZone].Locators[0];
                returnPos = new global::UnityEngine.Vector2Int((int)locator.x, (int)locator.y);
                nowBaseModel = global::PlayerWork.UgRecord.myBase;
                nowBasePlayerIndex = -1;
            }
            else
            {
                global::UnityEngine.Vector2Int returnLocator = global::PlayerWork.ugSaveData.ReturnLocator;
                int jumpId = returnLocator.x / 32 + 30 * (returnLocator.y / 32);
                global::XLSXContent.UgJumpPos.SheetData row =
                    global::System.Array.Find(global::GameData.DataManager.UgJumpPos.Data, x => x.ID == jumpId);
                if (row == null || jumpId == 0)
                {
                    global::UnityEngine.Vector2Int fallback = new global::UnityEngine.Vector2Int(310, 531);
                    jumpId = fallback.x / 32 + 30 * (fallback.y / 32);
                    row = global::System.Array.Find(global::GameData.DataManager.UgJumpPos.Data, x => x.ID == jumpId);
                }
                // Fallback row not null-checked (shipped).
                returnPos = global::UnityEngine.Vector2Int.FloorToInt(row.Locators);
                returnZone = row.ZoneID;
            }

            global::DPData.PLAYER_SAVE_DATA saveData = global::PlayerWork.PlayerSaveData;
            saveData.worpPoint.zenmetu.zoneID = (int)returnZone;
            saveData.worpPoint.zenmetu.posX = (float)returnPos.x;
            saveData.worpPoint.zenmetu.posY = 0f;
            saveData.worpPoint.zenmetu.posZ = (float)returnPos.y;
            saveData.worpPoint.zenmetu.dir = 1;
            global::PlayerWork.PlayerSaveData = saveData;
        }

        /// <summary>Places another player's secret base at its drill spot of the current zone (unless present); mini map refresh.</summary>
        public void CreateSecretBaseRandom(int stationIndex)
        {
            if (SecretBases.FirstOrDefault(x => x.StationIndex == stationIndex) != null)
            {
                return;
            }

            global::UgDrillUsablePosition usable =
                global::UgResManager.UgDrillUsablePositions.list.Find(x => x.zoneID == global::PlayerWork.zoneID);
            int gridX = usable.UseGrids[stationIndex].x;
            int gridY = usable.UseGrids[stationIndex].y;
            global::DIR wallDir = global::Dpr.SubContents.Utils.GetWallDir(usable.UseGrids[stationIndex]);

            // Collision with the local player's own base (16-bit comparison): use the local player's own slot instead.
            if (!global::PlayerWork.ugSaveData.ugRecord.myBase.isNull
                && global::PlayerWork.ugSaveData.ugRecord.myBase.posX == unchecked((short)gridX)
                && global::PlayerWork.ugSaveData.ugRecord.myBase.posY == unchecked((short)gridY))
            {
                gridX = usable.UseGrids[myStationIndex].x;
                gridY = usable.UseGrids[myStationIndex].y;
                wallDir = global::Dpr.SubContents.Utils.GetWallDir(usable.UseGrids[myStationIndex]);
            }

            global::DPData.UgSecretBase secretBase = new global::DPData.UgSecretBase();
            secretBase.zoneID = unchecked((short)global::PlayerWork.zoneID);
            secretBase.posX = unchecked((short)gridX);
            secretBase.posY = unchecked((short)gridY);
            secretBase.direction = unchecked((byte)wallDir);
            CreateSecretBase_Immidiate(secretBase, stationIndex);

            if (OnCreateOtherSecretBase != null)
            {
                OnCreateOtherSecretBase.Invoke();
            }
            miniMap.UpdateSecretBase(SecretBases); // no null check (shipped)
        }

        /// <summary>Spends the Digger Drill, sets the base flags, blocks input, walks to the dig spot if needed, then Anahori.</summary>
        private void CreateSecretBase(global::DPData.UgSecretBase secretBase)
        {
            global::ItemWork.SubItem((int)global::Pml.ItemNo.ANAHORIDORIRU, 1);
            global::FlagWork.SetFlag(global::Dpr.EvScript.EvWork.FLAG_INDEX.FE_DONE_HIMITUKITI, true);
            global::FlagWork.SetSysFlag(global::Dpr.EvScript.EvWork.SYSFLAG_INDEX.SYS_FLAG_UG_BASE, true);
            isEnableInput = false;

            global::UnityEngine.Vector3 holePos = GetHoleCreatePosition(secretBase);
            global::FieldPlayerEntity player = global::EntityManager.activeFieldPlayer;

            if (global::UnityEngine.Vector3.Distance(holePos, player.worldPosition) > 0.2f)
            {
                MoveTargetPos(holePos, GetAngle(holePos, (global::DIR)secretBase.direction), () =>
                {
                    Anahori(secretBase, holePos);
                });
            }
            else
            {
                Anahori(secretBase, holePos);
            }
        }

        /// <summary>Debug overlay of the area's type rates (base, statue bonus, share, debug slots); empty message when off.</summary>
        private void DebugDrawPokeRate()
        {
            string message = "";
            if (isDebugDraw)
            {
                global::System.Collections.Generic.Dictionary<int, int> addDic = statueBuff.AddTypeKakurituDic;
                int[] baseRates = new int[18];
                int[] addRates = new int[18];
                global::System.ValueTuple<int, int>[] totals = new global::System.ValueTuple<int, int>[18];
                global::System.Collections.Generic.List<int> enabledTypes = new global::System.Collections.Generic.List<int>();

                int landmarkType = global::GameManager.mapInfo[(int)global::PlayerWork.zoneID].LandmarkType;
                if (landmarkType != -1)
                {
                    global::XLSXContent.UgRandMark.Sheettable mark =
                        global::System.Array.Find(global::UgResManager.UgRandMark.table, x => x.id == landmarkType);
                    mark.typerate.CopyTo(baseRates, 0);
                    if (statueBuff.DebugPokeSlots != null)
                    {
                        global::System.Array.ForEach(statueBuff.DebugPokeSlots, slot =>
                        {
                            int slotType = (int)slot.ts.type;
                            if (!enabledTypes.Exists(t => t == slotType))
                            {
                                enabledTypes.Add(slotType);
                            }
                        });
                    }
                }

                foreach (global::System.Collections.Generic.KeyValuePair<int, int> pair in addDic)
                {
                    addRates[pair.Key] = pair.Value;
                }

                if (enabledTypes.Count > 0)
                {
                    for (int i = 0; i < 18; i++)
                    {
                        int typeId = i;
                        if (!enabledTypes.Exists(t => t == typeId))
                        {
                            baseRates[typeId] = 0;
                            addRates[typeId] = 0;
                        }
                    }
                }

                int grandTotal = 0;
                for (int i = 0; i < 18; i++)
                {
                    totals[i] = new global::System.ValueTuple<int, int>(i, addRates[i] + baseRates[i]);
                    grandTotal += totals[i].Item2;
                }

                global::System.Array.Sort(totals, (a, b) => b.Item2 - a.Item2);

                for (int i = 0; i < 18; i++)
                {
                    float share = (float)totals[i].Item2 / (float)grandTotal; // NaN when the total is 0 (shipped)
                    if (share == 0f)
                    {
                        continue;
                    }

                    int typeId = totals[i].Item1;
                    int slotCount = statueBuff.DebugPokeSlots != null
                        ? global::System.Array.FindAll(statueBuff.DebugPokeSlots, slot => (int)slot.ts.type == typeId).Length
                        : 0;
                    message = message + string.Concat(new object[]
                    {
                        (global::Pml.PokeType)typeId, global::PcPlatform.PcGameText.Lit(18134), baseRates[typeId], global::PcPlatform.PcGameText.Lit(18135), addRates[typeId],
                        global::PcPlatform.PcGameText.Lit(18136), global::UnityEngine.Mathf.RoundToInt(share * 100f), "% ", slotCount, global::PcPlatform.PcGameText.Lit(18138),
                    });
                }

                statueBuff.DebugPokeSlots = null;
            }

            global::FieldCanvas.Debug_ShowDisplayMessage(message);
        }

        /// <summary>World spot to dig a base hole: (-posX, 0, posY) pushed 1.5 away from the wall (up / right / left; else none).</summary>
        private global::UnityEngine.Vector3 GetHoleCreatePosition(global::DPData.UgSecretBase secretBase)
        {
            global::UnityEngine.Vector3 basePoint =
                new global::UnityEngine.Vector3(-(float)secretBase.posX, 0f, (float)secretBase.posY);

            global::UnityEngine.Vector3 offset;
            switch ((global::DIR)secretBase.direction)
            {
                case global::DIR.DIR_UP:
                    offset = global::UnityEngine.Vector3.forward;
                    break;
                case global::DIR.DIR_RIGHT:
                    offset = global::UnityEngine.Vector3.right;
                    break;
                case global::DIR.DIR_LEFT:
                    offset = global::UnityEngine.Vector3.left;
                    break;
                default:
                    offset = global::UnityEngine.Vector3.zero;
                    break;
            }

            return basePoint + offset * 1.5f;
        }
    }
}
