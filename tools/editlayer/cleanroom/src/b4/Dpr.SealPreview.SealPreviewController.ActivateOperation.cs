// Clean-room implementation of the coroutine Dpr.SealPreview.SealPreviewController.ActivateOperation(Transform), written only
// from the clean-room batch 4 spec and
// its interface.
// A C# iterator that never yields a value: all work runs on the first MoveNext, which returns false (replaces <ActivateOperation>d__23).

namespace Dpr.SealPreview
{
    public sealed partial class SealPreviewController
    {
        /// <summary>Stores the cluster, builds the preview setup parameters and prepares a wild-battle setup.</summary>
        [global::SmartPoint.AssetAssistant.SceneBeforeActivateOperationMethod]
        private System.Collections.IEnumerator ActivateOperation(UnityEngine.Transform cluster)
        {
            _cluster = cluster;

            // Fresh default value, then filled in place.
            _setupParam = default(SealPreviewSetupParam);
            _setupParam.arenaData = GameManager.arenaInfo[(int)ARENA_ID];

            _setupParam.trainerParams = new System.Nullable<global::DPData.MYSTATUS>[7];
            _setupParam.trainerParams[0] = new System.Nullable<global::DPData.MYSTATUS>(PlayerWork.playerStatus);

            _setupParam.pokemonParams = new global::Pml.PokePara.PokemonParam[7];
            _setupParam.pokemonParams[0] = PreviewCapsuleInfo.PreviewPokemonParam;
            _setupParam.pokemonParams[2] = PreviewSubCapsuleInfo is not null ? PreviewSubCapsuleInfo.PreviewPokemonParam : null;

            // Slot 2 falls back to the MAIN capsule's seals (asymmetry with pokemonParams[2], kept).
            _setupParam.affixSealDatas = new global::Dpr.BallDeco.AffixSealData[7][];
            _setupParam.affixSealDatas[0] = PreviewCapsuleInfo.Data.AffixSealDatas;
            _setupParam.affixSealDatas[2] = PreviewSubCapsuleInfo is not null
                ? PreviewSubCapsuleInfo.Data.AffixSealDatas
                : PreviewCapsuleInfo.Data.AffixSealDatas;

            _setupParam.btlRule = global::Dpr.Battle.Logic.BtlRule.BTL_RULE_SINGLE;

            // Every optional parameter at its default.
            EncountTools.SetupBattleWild(PlayerWork.battleSetupParam, new global::Pml.PokeParty(), ARENA_ID,
                global::AttributeData.MapAttributeEx.MATTREX_JIMEN_01, SYS_WEATHER.SUNNY);

            BattleConnector.PrepareOperationStatic();

            yield break;
        }
    }
}
