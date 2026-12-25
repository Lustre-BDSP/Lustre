// The move list's choice between Mega Evolution, Z-Moves and Terastallization: what is offered, what R and a click do, and the bits of the
// request (Assets/Scripts/_Ours/Mega/GimmickChoice.cs).
using System;
using System.Collections.Generic;
using Mega;

internal static class GimmickChoiceChecks
{
    static void Same(object got, object want, string what)
    {
        if (!Equals(got, want)) throw new Exception(what + ": " + got + ", not " + want);
    }

    internal static void Run()
    {
        var list = new List<Gimmick>();
        string Offer(bool mixed, Gimmick turns, bool z, bool tera)
        {
            GimmickChoice.Offer(list, mixed, turns, z, tera);
            return string.Join("+", list);
        }
        Same(Offer(false, Gimmick.None, false, false), "", "Nothing to offer");
        Same(Offer(false, Gimmick.Mega, false, false), "Mega", "One option");
        Same(Offer(false, Gimmick.Ultra, true, false), "Z", "One a Pokemon without mixed gimmicks");
        Same(Offer(false, Gimmick.Mega, true, true), "Tera", "One a Pokemon without mixed gimmicks");
        Same(Offer(true, Gimmick.None, true, true), "Z+Tera", "Mixed: a crystal");
        Same(Offer(true, Gimmick.Mega, false, true), "Mega+Tera", "Mixed: a stone");
        Same(Offer(true, Gimmick.None, false, true), "Tera", "Mixed: the other is used up");
        Same(Offer(true, Gimmick.Mega, true, true), "Mega+Z+Tera", "Mixed: all");

        // R: the first, the next, after the last none
        var seen = new List<Gimmick>();
        var now = Gimmick.None;
        for (int i = 0; i < 5; i++) seen.Add(now = GimmickChoice.Next(list, now));
        Same(string.Join("+", seen), "Mega+Z+Tera+None+Mega", "R goes through the options");
        Offer(false, Gimmick.Mega, false, false);
        Same(GimmickChoice.Next(list, Gimmick.None), Gimmick.Mega, "One option: on");
        Same(GimmickChoice.Next(list, Gimmick.Mega), Gimmick.None, "One option: off");
        Same(GimmickChoice.Next(new List<Gimmick>(), Gimmick.None), Gimmick.None, "No option");
        Same(GimmickChoice.Next(list, Gimmick.Z), Gimmick.Mega, "A choice that is no longer offered");

        // a click on a symbol: that one, or none when it was chosen
        Offer(true, Gimmick.Mega, true, true);
        Same(GimmickChoice.Pick(list, Gimmick.None, 2), Gimmick.Tera, "A symbol");
        Same(GimmickChoice.Pick(list, Gimmick.Tera, 0), Gimmick.Mega, "Another symbol");
        Same(GimmickChoice.Pick(list, Gimmick.Mega, 0), Gimmick.None, "The chosen symbol");
        Same(GimmickChoice.Pick(list, Gimmick.Z, 3), Gimmick.Z, "Beside the symbols");

        // the request: each choice writes all three bits, so nothing of the last one stays, and the host reads the same one back
        foreach (Gimmick choice in Enum.GetValues<Gimmick>())
        {
            GimmickChoice.Write(choice, out bool burst, out bool forbid, out bool force);
            Same(GimmickChoice.Read(burst, forbid, force), choice == Gimmick.Ultra ? Gimmick.Mega : choice, "The request of " + choice);
            // UltraZMove.Resolve makes a Z-Move of forbid + force: only of a Z-Move's request
            Same(forbid && force, choice == Gimmick.Z, "A Z-Move by the request of " + choice);
        }
        Same(GimmickChoice.Read(true, true, true), Gimmick.None, "All bits at once ask for nothing");
        Same(GimmickChoice.Read(false, true, false), Gimmick.None, "The game's own forbid bit asks for nothing");
    }
}
