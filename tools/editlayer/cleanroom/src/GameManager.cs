// Clean-room implementation (pilot 2, batch 3). Written from specs/GameManager.OnUpdate.spec.md,
// specs/GameManager.UpdateTargetScene.spec.md (batch 4) and
// interface/GameManager.interface.md only.
public partial class GameManager
{
    private void OnUpdate(float deltaTime)
    {
        // Edition check (ours: the edition being played; the game compared with 48).
        if (connector != null && connector.sceneID != SceneID.Title)
        {
            if (PlayerWork.cassetVersion != global::PcPlatform.PcConfig.CassetVersion)
            {
                RestartUtility.RestartProgram();
                return;
            }
        }

        if (_switchingNow || global::SmartPoint.AssetAssistant.SceneBrowser.isRequested)
            return;

        if (global::SmartPoint.AssetAssistant.SceneBrowser.currentScene != null && connector != null)
        {
            // Ours: the wall clock, or the frozen test clock when one is set.
            nowTime = global::PcPlatform.PcTime.Now;

            if (PlayerWork.isBattling)
            {
                if (global::Dpr.Battle.Logic.BattleProc.isEnd)
                {
                    PlayerWork.SetTransitionZone(PlayerWork.zoneID, -1);
                    PlayerWork.isBattling = false;
                    PlayerWork.isEncount = false;
                    ItemWork.ResetItemListMemory(global::Dpr.UI.UIBag.BootType.Battle);
                }
            }
            else if (connector.sceneID == SceneID.Field)
            {
                if (PlayerWork.isEncount)
                {
                    global::Dpr.Battle.Logic.BattleProc.SetParam(PlayerWork.battleSetupParam);
                    var player = EntityManager.activeFieldPlayer; // a UnityEngine.Object: == null is Unity's test
                    if (!ZoneWork.IsUnionRoom(PlayerWork.zoneID) && player != null)
                        PlayerWork.SetPlayerPosData(player);
                    PlayerWork.isBattling = true;
                }
                else if (PlayerWork.isSealPreview)
                {
                    var player = EntityManager.activeFieldPlayer; // a UnityEngine.Object: == null is Unity's test
                    if (connector.sceneID != SceneID.SealPreview && !ZoneWork.IsUnionRoom(PlayerWork.zoneID) && player != null)
                        PlayerWork.SetPlayerPosData(player);
                }
            }
            else if (connector.sceneID == SceneID.DigFossil)
            {
                global::SmartPoint.Components.Fader.valid = true;
                global::SmartPoint.Components.Fader.FadeIn();
            }
        }
        else
        {
            if (!string.IsNullOrEmpty(global::SmartPoint.AssetAssistant.StartupSettings.startupScenePath))
                return;
        }

        _switchingNow = true;
    }

    // Batch 4: specs/GameManager.UpdateTargetScene.spec.md (the shipped order of tests)
    private void UpdateTargetScene()
    {
        if (PlayerWork.GetLoadResult() == PlayerWork.LoadResult.CORRUPTED)
        {
            _targetSceneID = SceneID.Title;
            return;
        }

        if (!afterStarting && PlayerWork.GetInt(global::Dpr.EvScript.EvWork.WORK_INDEX.WK_SCENE_GAME_START) == 0)
        {
            afterStarting = true;
            _targetSceneID = SceneID.Opening;
            return;
        }

        if (afterStarting && !playEnding)
        {
            if (PlayerWork.transitionZoneID != ZoneID.UNKNOWN)
            {
                if (FieldManager.Instance == null)
                    new FieldManager();
                _targetSceneID = SceneID.Field;
                return;
            }
            if (PlayerWork.isContest) { _targetSceneID = SceneID.Contest; return; }
            if (PlayerWork.isSealPreview) { _targetSceneID = SceneID.SealPreview; return; }
            if (PlayerWork.isEvolveDemo) return; // no change
            if (PlayerWork.isHatchDemo) { _targetSceneID = SceneID.HatchDemo; return; }
            if (PlayerWork.isDigFossil) { _targetSceneID = SceneID.DigFossil; return; }
            if (PlayerWork.isGMS) { _targetSceneID = SceneID.GMS; return; }
            if (PlayerWork.isBattling) { _targetSceneID = SceneID.Battle; return; }

            var player = EntityManager.activeFieldPlayer; // a UnityEngine.Object: == null is Unity's test
            if (player == null)
            {
                _targetSceneID = SceneID.Field;
                return;
            }

            // In the field: follow the zone grid.
            ZoneID currentZone = PlayerWork.zoneID;
            var zoneData = mapInfo[(int)currentZone];
            UnityEngine.Vector2Int cell = player.gridPositionDirect;
            var grid = zoneData.ZoneGrid;
            if (!PlayerWork.GetBool(global::Dpr.EvScript.EvWork.FLAG_INDEX.FLAG_STOP_ZONE_PROGRAM) && grid != null)
            {
                int index = (cell.y / 32) * grid.Width + (cell.x / 32);
                if (index >= 0 && index < grid.Length)
                {
                    ZoneID gridZone = grid[index];
                    if (gridZone != ZoneID.UNKNOWN && gridZone != currentZone)
                    {
                        PlayerWork.zoneID = gridZone;
                        FieldManager.Instance.OnZoneChange(true);
                    }
                }
            }
            _targetSceneID = SceneID.Field;

            var requests = PlayerWork.evolveRequets;
            if (requests.Count > 0)
            {
                PlayerWork.isPlayerInputActive = false;
                int last = requests.Count - 1;
                for (int i = 0; i < requests.Count; i++)
                {
                    if (i == last)
                    {
                        // Round 4: neither action keeps state; each use reads PlayerWork.capturedPokemon afresh.
                        global::System.Action onEnd = () =>
                        {
                            if (PlayerWork.capturedPokemon == null)
                            {
                                PlayerWork.isPlayerInputActive = true;
                                global::SmartPoint.Components.Fader.FadeIn();
                                return;
                            }
                            global::poketool.poke_memo.poketool_poke_memo.SetFromCapture(PlayerWork.capturedPokemon, PlayerWork.playerStatus, PlayerWork.zoneID);
                            global::SmartPoint.AssetAssistant.Sequencer.Start(EvolveDemoTools.RegisterZukanCoroutine(PlayerWork.capturedPokemon, () =>
                            {
                                PlayerWork.isPlayerInputActive = true;
                                global::Dpr.EncountTools.OnPostRegisterZukan(PlayerWork.capturedPokemon, PlayerWork.capturedBallCountTvTopic);
                                PlayerWork.capturedPokemon = null;
                                PlayerWork.capturedBallCountTvTopic = 0;
                            }));
                        };
                        EvolveDemoTools.DoEvolve(requests[i], null, null, (global::Pml.ItemNo)0, onEnd, false);
                    }
                    else
                    {
                        EvolveDemoTools.DoEvolve(requests[i], null, null, (global::Pml.ItemNo)0, null, true);
                    }
                }
                requests.Clear();
            }
            return;
        }

        // Playing the ending, or not started with the start work set.
        uint bgm = ItemWork.IsDsPlayer() ? 0xB9B61BB3u : 0x14ADA707u;
        global::Audio.AudioManager.Instance.SetBgmEvent(bgm, false);
        _targetSceneID = SceneID.Title;
    }
}
