#if !SWITCH
// Mega Evolution (Luminescent mode): the option (PcGameOptions "mega"). Our own (2026-12-12).
// It defaults to the original game: Mega Evolution off. While it is off nothing in the battle code changes.
namespace Mega
{
    public static class MegaOptions
    {
        public enum Anim { Full, Short, Off }

        public static Anim Presentation(Dpr.Battle.Logic.MainModule battle)
        {
            if (battle != null && !battle.IsWazaEffectEnable()) return Anim.Off;
            return PcPlatform.PcGameOptions.Get("mega.anim") switch
            {
                "off" => Anim.Off,
                "short" => Anim.Short,
                _ => Anim.Full
            };
        }

        /// <summary>Mega Evolution, Primal Reversion and Battle Bond are on: Luminescent mode, the option, and the importer's table.
        /// In a multiplayer session it is the session's rule (a Match option: PcGameOptions.On reads EffectiveIndex), never the
        /// option as it is now: the row is locked while hosting or joined, and a value changed some other way cannot make the two
        /// sides differ.</summary>
        public static bool On => PcPlatform.PcGameOptions.On("mega") && MegaTable.Present;

        /// <summary>Lustre extension (PcGameOptions "mega.znew", off by default): a damaging move Ultra Sun has no Z-Move row for (Galar,
        /// Hisui, Paldea, Z-A) becomes its type's Z-Move, with the Z power Ultra Sun's own steps give (UltraZMove.ZPower). A Match
        /// option like "mega": the host's value on both sides of a link battle.</summary>
        public static bool NewMoveZ => On && PcPlatform.PcGameOptions.On("mega.znew");

        /// <summary>Lustre extension: one Pokemon may use more than one of Mega Evolution, Z-Moves and Terastallization.
        /// Off (default): one per Pokemon. Each stays once per battle per trainer either way. A Match option, like "mega".</summary>
        public static bool MultiGimmick => PcPlatform.PcGameOptions.On("mega.multigimmick");
    }
}
#endif
