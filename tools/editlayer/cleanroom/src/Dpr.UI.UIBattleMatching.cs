// Clean-room implementation (pilot 2, batch 4). Written from specs/Dpr.UI.UIBattleMatching.LoadCharacterModel.spec.md and
// interface/Dpr.UI.UIBattleMatching.interface.md only.
using System;
using UnityEngine;

namespace Dpr.UI
{
    public partial class UIBattleMatching
    {
        public void LoadCharacterModel(int index, Action<GameObject> onComplete)
        {
            var player = global::Dpr.BattleMatching.BattleMatchingWork.playerDataList[index];
            int avatar = player.avatarId;
            int colour = player.colorId;
            int sex = player.sexId;
            // Ours: each player in their own real look (multiplayer); unchanged when the look is unknown.
            global::Udpr.Multiplayer.MpLooks.ForBattle(player.stationIndex, ref avatar, ref colour, ref sex);

            string modelPath = global::Dpr.Contest.ContestUtils.CreateTrainerModelPath(avatar);
            global::Dpr.Trainer.TrainerType trainerType = sex != 0 ? global::Dpr.Trainer.TrainerType.HEROINE : global::Dpr.Trainer.TrainerType.HERO;
            global::Dpr.BattleMatching.BattleMatchingWork.EmitLog("Load CharacterModel [" + index + "] : [" + modelPath + "]");
            LoadCharacterModel(index, trainerType, colour, modelPath, onComplete);
        }
    }
}
