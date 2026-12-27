#if !SWITCH
// Mega Evolution and Z-Moves (Luminescent mode): their options (PcGameOptions "mega", "zmoves"). Our own (2026-12-12).
// They default to the original game: off. While both are off nothing in the battle code changes.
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

        /// <summary>One of the two is on: what they share (the held items, the forms' models, the scenes).</summary>
        public static bool On => Mega || Z;

        /// <summary>Z-Moves and Ultra Burst are on. The session's rule in multiplayer, as Mega.</summary>
        public static bool Z => PcPlatform.PcGameOptions.On(PcPlatform.PcGameOptions.ZMovesKey) && MegaTable.Present;

        /// <summary>The change of this row is on: Ultra Burst belongs to the Z-Power Ring, every other one to Mega Evolution.</summary>
        public static bool Allows(MegaTable.Kind kind) => kind == MegaTable.Kind.Ultra ? Z : Mega;

        /// <summary>This held item makes its Pokemon use one of the two (a Z-Crystal, or a Mega Stone or orb).</summary>
        public static bool Uses(int item) => MegaTable.IsGimmickItem(item) && (MegaTable.IsCrystal(item) ? Z : Mega);

        /// <summary>Mega Evolution, Primal Reversion and Battle Bond are on: Luminescent mode, the option, and the importer's table.
        /// In a multiplayer session it is the session's rule (a Match option: PcGameOptions.On reads EffectiveIndex), never the
        /// option as it is now: the row is locked while hosting or joined, and a value changed some other way cannot make the two
        /// sides differ.</summary>
        public static bool Mega => PcPlatform.PcGameOptions.On("mega") && MegaTable.Present;

        /// <summary>Lustre extension (PcGameOptions "mega.znew", off by default): a damaging move Ultra Sun has no Z-Move row for (Galar,
        /// Hisui, Paldea, Z-A) becomes its type's Z-Move, with the Z power Ultra Sun's own steps give (UltraZMove.ZPower). A Match
        /// option like "mega": the host's value on both sides of a link battle.</summary>
        public static bool NewMoveZ => Z && PcPlatform.PcGameOptions.On("mega.znew");

        /// <summary>Lustre extension: one Pokemon may use more than one of Mega Evolution, Z-Moves and Terastallization.
        /// Off (default): one per Pokemon. Each stays once per battle per trainer either way. A Match option, like "mega".</summary>
        public static bool MultiGimmick => PcPlatform.PcGameOptions.On("mega.multigimmick");
    }
}
#endif
