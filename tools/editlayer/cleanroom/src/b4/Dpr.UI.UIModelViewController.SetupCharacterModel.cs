namespace Dpr.UI
{
    public partial class UIModelViewController
    {
        /// <summary>Places a loaded trainer model in the view, facing the viewer, with skin colour, blinking eyes and light.</summary>
        private void SetupCharacterModel(global::Dpr.Trainer.TrainerType trainerType)
        {
            SetupModelViewCameras(true);
            EnableModelLight(true, _modelViewType);

            _modelRoot.localPosition = global::UnityEngine.Vector3.zero;
            _modelRoot.localRotation = global::UnityEngine.Quaternion.identity;
            _modelRoot.localScale = global::UnityEngine.Vector3.one;

            var model = _modelParam.gameObject;
            model.transform.localRotation = global::UnityEngine.Quaternion.Euler(0f, 180f, 0f);

            // Stands for "no height measured".
            _modelParam.attachPosY = float.NegativeInfinity;

            var battleCharacter = model.GetComponent<global::BattleCharacterEntity>();
            if (battleCharacter != null)
            {
                battleCharacter.Initialize(MakeMenuTrainerParam(trainerType), true);
                return;
            }

            var colorVariation = model.GetComponent<global::ColorVariation>();
            if (colorVariation != null)
            {
                colorVariation.ColorIndex = global::PlayerWork.colorID;
            }
        }

        /// <summary>Collects the skin colour and the blinking that suits the trainer's age.</summary>
        private static global::Dpr.Battle.View.TrainerSimpleParam MakeMenuTrainerParam(global::Dpr.Trainer.TrainerType trainerType)
        {
            // INVALID stands for the player.
            if (trainerType == global::Dpr.Trainer.TrainerType.INVALID)
            {
                trainerType = global::PlayerWork.playerSex
                    ? global::Dpr.Trainer.TrainerType.BOY
                    : global::Dpr.Trainer.TrainerType.GIRL;
            }

            var age = global::TrainerSystem.GetTrainerType(trainerType).Age;
            var blink = global::Dpr.Battle.View.Extensions.GetAgeEyeBlinkData(
                global::Dpr.Battle.Logic.BattleDataTableManager.Instance.BattleDataTable,
                age);

            return new global::Dpr.Battle.View.TrainerSimpleParam
            {
                colorID = global::PlayerWork.colorID,
                trainerAge = age,
                blinkIntervalMin = blink.min,
                blinkIntervalMax = blink.max,
                blinkTwiceRate = blink.twiceRate,
            };
        }
    }
}
