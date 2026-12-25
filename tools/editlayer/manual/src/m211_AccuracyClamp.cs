namespace Dpr.Battle.Logic
{
    internal static class patch_calc_m211
    {
        // A move's chance to hit in percent at an accuracy stage, at most 100: the move's own accuracy and its place in the stage
        // table, where the middle one changes nothing and higher is better.
        public static byte HitPer__m211(byte defPer, byte rank)
        {
            var table = global::Dpr.Battle.Logic.calc.HitPerTable;
            if (rank >= table.Length)
                return defPer;

            var stage = table[rank];
            if (stage.denom == 0)
                return 0;

            // Limit the full number before it becomes a byte: 266 % cut to a byte would be 10 %.
            int percent = defPer * stage.num / stage.denom;
            return (byte)global::System.Math.Min(percent, 100);
        }
    }
}
