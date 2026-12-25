// Clean-room implementation of Dpr.Contest.ContestUtils.CreateTrainerSimpleParam(TrainerType, int), written only from
// the clean-room batch 2 spec and its interface.

namespace Dpr.Contest
{
    public static partial class ContestUtils
    {
        /// <summary>Minimal trainer description (type, colour, age, eye blinking); every other field default.</summary>
        public static global::Dpr.Battle.View.TrainerSimpleParam CreateTrainerSimpleParam(global::Dpr.Trainer.TrainerType trainerType, int colorID)
        {
            // A null row throws NullReferenceException here.
            global::XLSXContent.TrainerTable.SheetTrainerType trainerRow = global::TrainerSystem.GetTrainerType(trainerType);
            global::Dpr.Trainer.TrainerAge age = trainerRow.Age;

            // The extension method, called in its static form.
            global::XLSXContent.BattleDataTable.SheetAgeEyeBlink blinkRow = global::Dpr.Battle.View.Extensions.GetAgeEyeBlinkData(
                global::Dpr.Battle.Logic.BattleDataTableManager.Instance.BattleDataTable, age);

            // Not TrainerSimpleParam.Factory - all-default struct, then the six fields.
            global::Dpr.Battle.View.TrainerSimpleParam result = default;
            result.trainerType = trainerType;
            result.colorID = colorID;
            result.trainerAge = age;
            result.blinkIntervalMin = blinkRow.min;
            result.blinkIntervalMax = blinkRow.max;
            result.blinkTwiceRate = blinkRow.twiceRate;
            return result;
        }
    }
}
