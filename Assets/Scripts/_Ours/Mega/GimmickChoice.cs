#if !SWITCH
// The move list's choice between Mega Evolution, Ultra Burst, Z-Moves and Terastallization, without the game's types, so that it can be
// tested by itself (tools/tests/GimmickChoiceChecks.cs). Our own (2026-12-25). MegaUi shows and changes it, MegaBattle reads it on the host.
using System.Collections.Generic;

namespace Mega
{
    public enum Gimmick { None, Mega, Ultra, Z, Tera }

    public static class GimmickChoice
    {
        /// <summary>What the list offers, in the order R goes through it. Without "Mixed gimmicks" a Pokemon has one thing it may do: the
        /// first of Terastallization, Z-Move and transformation its item and form allow.</summary>
        public static void Offer(List<Gimmick> into, bool mixed, Gimmick transformation, bool z, bool tera)
        {
            into.Clear();
            if (mixed)
            {
                if (transformation != Gimmick.None) into.Add(transformation);
                if (z) into.Add(Gimmick.Z);
                if (tera) into.Add(Gimmick.Tera);
                return;
            }
            var one = tera ? Gimmick.Tera : z ? Gimmick.Z : transformation;
            if (one != Gimmick.None) into.Add(one);
        }

        /// <summary>One press of R: the first option, the next one, after the last none.</summary>
        public static Gimmick Next(IReadOnlyList<Gimmick> offered, Gimmick now)
        {
            int at = -1;
            for (int i = 0; i < offered.Count; i++)
                if (offered[i] == now) at = i;
            return at + 1 < offered.Count ? offered[at + 1] : Gimmick.None;
        }

        /// <summary>A click on an option's symbol: that one, or none when it was chosen.</summary>
        public static Gimmick Pick(IReadOnlyList<Gimmick> offered, Gimmick now, int index) =>
            index < 0 || index >= offered.Count ? now : offered[index] == now ? Gimmick.None : offered[index];

        // How a choice goes with a FIGHT action. The game has three bits there for Dynamax and Ultra Burst, which it never uses:
        //   burst               a transformation before the move (Mega Evolution, Ultra Burst)
        //   burst + forbid      Terastallization
        //   forbid + force      the move as a Z-Move

        /// <summary>The bits of a choice. All three are written each time: a selection made again may still hold the ones of the last.</summary>
        public static void Write(Gimmick choice, out bool burst, out bool forbid, out bool force)
        {
            burst = choice is Gimmick.Mega or Gimmick.Ultra or Gimmick.Tera;
            forbid = choice is Gimmick.Z or Gimmick.Tera;
            force = choice == Gimmick.Z;
        }

        /// <summary>The choice behind the bits; Mega stands for either transformation (the held item says which).</summary>
        public static Gimmick Read(bool burst, bool forbid, bool force) =>
            burst ? force ? Gimmick.None : forbid ? Gimmick.Tera : Gimmick.Mega
                  : forbid && force ? Gimmick.Z : Gimmick.None;
    }
}
#endif
