// Clean-room implementation of Dpr.SealPreview.SealPreviewViewSystem.Initialize() and StartGround(), written only from
// the clean-room batch 4 spec,StartGround}.spec.md and
// its interface.

namespace Dpr.SealPreview
{
    public sealed partial class SealPreviewViewSystem
    {
        /// <summary>Polled each frame until true: builds the subsystems, loads models, waits, then starts the ground.</summary>
        public bool Initialize()
        {
            switch (_initializeSequenceState)
            {
                case global::Dpr.Battle.View.Systems.BattleViewSystem.InitializeSequenceStateType.Unregistered:
                case global::Dpr.Battle.View.Systems.BattleViewSystem.InitializeSequenceStateType.InitSystem:
                {
                    // Target-typed new: each object is created with the declared type of its existing field.
                    m_iPtrSequenceSystem = new(this);
                    m_iPtrCameraSystem = new(this, _sealPreviewController.GetSequenceCameraObject().GetComponent<global::Dpr.Battle.View.Objects.BOCamera>());
                    m_battleDataTable = global::Dpr.Battle.Logic.BattleDataTableManager.Instance.BattleDataTable;
                    m_defaultPlacementData = global::Dpr.Battle.Logic.BattleDataTableManager.Instance.BattleDefaultPlacementData;
                    m_uPtrModelHash = new(global::Dpr.Battle.View.BattleViewDefine.DEFAULT_HASH_MODEL_MAX);
                    m_uPtrSoundPlayingIDHash = new(global::Dpr.Battle.View.BattleViewDefine.DEFAULT_HASH_SOUND_PLAYING_ID_MAX);
                    m_uPtrParticleVectorHash = new(global::Dpr.Battle.View.BattleViewDefine.DEFAULT_HASH_MODEL_MAX);
                    m_iPtrTaskManager = new(104);
                    m_iPtrTaskManagerLate = new(24);
                    m_iPtrTaskManagerAlways = new(24);

                    _initializeSequenceState = global::Dpr.Battle.View.Systems.BattleViewSystem.InitializeSequenceStateType.WaitLoadData;
                    return false;
                }

                case global::Dpr.Battle.View.Systems.BattleViewSystem.InitializeSequenceStateType.WaitLoadData:
                {
                    SealPreviewSetupParam setupParam = GetSetupParam();
                    System.Nullable<global::DPData.MYSTATUS>[] trainerParams = setupParam.trainerParams;
                    global::Pml.PokePara.PokemonParam[] pokemonParams = setupParam.pokemonParams;

                    var battleViewUISystem = global::Dpr.Battle.View.Systems.BattleViewUISystem.Instance;
                    if (battleViewUISystem != null)
                    {
                        ExtensionMethods.SetActive(battleViewUISystem, false);
                    }

                    for (int i = 0; i < trainerParams.Length; i++)
                    {
                        if (trainerParams[i].HasValue)
                        {
                            LoadTrainerModel(trainerParams[i].Value, (global::Dpr.Battle.Logic.BtlvPos)i);
                        }
                    }

                    for (int i = 0; i < pokemonParams.Length; i++)
                    {
                        if (pokemonParams[i] is not null)
                        {
                            LoadPokemonModel(pokemonParams[i], (global::Dpr.Battle.Logic.BtlvPos)i);
                        }
                    }

                    _initializeSequenceState = global::Dpr.Battle.View.Systems.BattleViewSystem.InitializeSequenceStateType.WaitLoadGraphic;
                    return false;
                }

                case global::Dpr.Battle.View.Systems.BattleViewSystem.InitializeSequenceStateType.WaitLoadGraphic:
                {
                    if (_loadObjectCnt > 0)
                    {
                        return false;
                    }

                    // State first, then the camera.
                    _initializeSequenceState = global::Dpr.Battle.View.Systems.BattleViewSystem.InitializeSequenceStateType.SetupData;
                    if (m_iPtrCameraSystem is not null)
                    {
                        var camera = m_iPtrCameraSystem.GetBattleCamera(global::Dpr.SequenceEditor.SequenceCameraSystem.CameraStateType.Main);
                        if (camera != null)
                        {
                            camera.IsEnabled = true;
                        }
                    }

                    return false;
                }

                case global::Dpr.Battle.View.Systems.BattleViewSystem.InitializeSequenceStateType.SetupData:
                    _initializeSequenceState = global::Dpr.Battle.View.Systems.BattleViewSystem.InitializeSequenceStateType.Finish;
                    StartGround();
                    ResetAll();
                    return true;

                case global::Dpr.Battle.View.Systems.BattleViewSystem.InitializeSequenceStateType.Finish:
                    return true;

                default:
                    return false;
            }
        }

        /// <summary>Applies the arena's reflection settings and tells the battle field whether to hide skirt occluders.</summary>
        private void StartGround()
        {
            var connector = GameManager.connector;
            if (connector == null)
            {
                return;
            }

            SealPreviewSetupParam setupParam = GetSetupParam();
            var arenaData = setupParam.arenaData;
            System.Nullable<global::DPData.MYSTATUS>[] trainerParams = setupParam.trainerParams;

            if (connector.reflectionCamera != null)
            {
                bool on = arenaData.ReflectionResolution > 0;
                ExtensionMethods.SetActive(connector.reflectionCamera, on);
                connector.reflectionCamera.enabled = on;
                connector.reflectionCamera.cullingMask = on ? Layer.Everything : Layer.Nothing;
            }

            // One MyStatus, reused.
            global::Dpr.Battle.Logic.MyStatus myStatus = new global::Dpr.Battle.Logic.MyStatus();
            bool isSkirt = false;
            for (int i = 0; i < trainerParams.Length; i++)
            {
                if (!trainerParams[i].HasValue)
                {
                    continue;
                }

                myStatus.Deserialize(trainerParams[i].Value);
                if (TrainerSystem.GetSkirtGraphicsChara(myStatus.GetModelID()) != null)
                {
                    isSkirt = true;
                    break;
                }
            }

            var battleFieldObject = BattleConnector.BattleFieldObject;
            if (battleFieldObject != null)
            {
                battleFieldObject.SetSkirtHideObjectActive(isSkirt, true, false, true);
            }
        }
    }
}
