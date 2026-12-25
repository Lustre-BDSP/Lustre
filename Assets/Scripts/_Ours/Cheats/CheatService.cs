#if !SWITCH
// PC platform layer: cheats.
//
// Ported from MatheusAugustoGarcia/uDPR commit 8def419990 "Cheats menu introduction" (MIT License, Copyright (c) 2026 pkdec):
// its CheatService and TrainerCaptureCheat and its hooks in the game's classes (FieldEncount.MapEncountCheck, FieldManager
// .CheckEncount, Capture.isMustCapureSuccess, Section_UseItem(_Core), Section_CheckPokeDead, BattleViewSystem, BattleProc). Its
// F1 window (Unity's IMGUI, Portuguese) is not ported: the switches are rows of the game's Options window, Extras page, Cheats
// (PcPlatform.PcGameOptions, for this run only as there).
namespace Udpr.Cheats
{
    public static class CheatService
    {
        static bool On(string key) => PcPlatform.PcGameOptions.Get(key) == "1";

        /// <summary>No random encounters from walking (FieldEncount.MapEncountCheck); scripted, radar, fishing ones unchanged.</summary>
        public static bool RandomEncountersDisabled => On("cheat.noencounters");

        /// <summary>Every ball catches (Capture.isMustCapureSuccess, as a Master Ball: 3 shakes, not critical); the ball is used.</summary>
        public static bool GuaranteedCatch => On("cheat.catch");

        /// <summary>Wild Pokemon met by walking are shiny (FieldManager.CheckEncount, before the battle is set up).</summary>
        public static bool GuaranteedShiny => On("cheat.shiny");

        /// <summary>Balls work in trainer battles (TrainerCaptureCheat).</summary>
        public static bool TrainerCaptureEnabled => On("cheat.trainercatch");

        // Called only for newly generated movement encounters, before battle setup.
        public static void ApplyShinyToRandomEncounter(Pml.PokeParty party)
        {
            if (!GuaranteedShiny || party == null) return;
            for (uint i = 0; i < party.GetMemberCount(); i++)
            {
                var pokemon = party.GetMemberPointer(i);
                if (pokemon != null) pokemon.SetRare();
            }
        }

        /// <summary>Adds money (MoneyWork.Add, up to MoneyWork.MAX_MOENY), not in a battle or while a save is written.</summary>
        public static void AddMoney(int amount)
        {
            if (PlayerWork.isBattling || Dpr.NX.SaveSystem.IsBusy())
            {
                UnityEngine.Debug.LogWarning("[Cheats] money: not now (a battle or a save)");
                return;
            }
            int before = PlayerWork.GetMoney();
            int add = System.Math.Min(amount, MoneyWork.MAX_MOENY - before);
            if (add > 0) MoneyWork.Add(add);
            UnityEngine.Debug.Log("[Cheats] money: " + before + " + " + add + " = " + PlayerWork.GetMoney());
        }
    }
}
#endif
