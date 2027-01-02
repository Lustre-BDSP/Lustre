// Authored battle states only. No player data, Unity or game code.
using System;
using NatDex;

static class TeraBattleChecks
{
    public static void Run()
    {
        void Check(bool condition, string scenario)
        {
            if (!condition) throw new Exception(scenario);
        }
        bool Activate(TeraBattle b, int trainer, int id, int type, bool used = false, bool turtle = false) =>
            b.TryStart(trainer, id, 1, 2, type, used, turtle);

        Check(TeraBattle.PreviewType(9, 2, false, false)==9, "Preview uses primary type");
        Check(TeraBattle.PreviewType(0, 0, false, false)==0, "Normal remains a valid type");
        Check(TeraBattle.PreviewType(9, 2, true, false)<0, "Preserve held gimmick");
        Check(TeraBattle.PreviewType(9, 2, false, true)<0, "Exclude special forms");
        Check(TeraBattle.PreviewType(18, 9, false, false)<0, "No preview for null type");
        Check(TeraBattle.PreviewChoice(8,3,0)==-1 && TeraBattle.PreviewChoice(8,3,1)==8,
            "Off, and the primary type");
        for (int type=0;type<18;type++)
            Check(TeraBattle.PreviewChoice(8,3,type+2)==type && TeraBattle.Number(type+3)==type+2, "Selected ordinary type");
        Check(TeraBattle.PreviewChoice(8,3,20)==TeraBattle.Stellar && TeraBattle.PreviewChoice(8,3,21)==3 && TeraBattle.PreviewChoice(8,-1,21)==-1
            && TeraBattle.PreviewChoice(8,3,22)==-1, "Stellar follows Fairy; each its own; nothing maps to the null type");
        Check(TeraBattle.Number(0)==0 && TeraBattle.Number(1)==TeraBattle.OwnType && TeraBattle.Number(2)==1 && TeraBattle.Number(21)==20,
            "The option's list and the fixed numbers");
        foreach (var (form,type,ability,stat) in new[]{(0,11,301,5),(1,10,303,4),(2,9,302,1),(3,5,304,2)})
        {
            Check(TeraBattle.ActivationForm(1017,form)==form+4 && TeraBattle.ActivationForm(1017,form+4)==-1,
                "Preload the corresponding active mask exactly once");
            Check(TeraBattle.MaskType(form)==type, "Ogerpon type is locked to the original mask");
            Check(TeraBattle.AspectRank(form+4,ability)==stat, "Active mask must raise its own stat");
            Check(TeraBattle.AspectRank(form,ability)==0 && TeraBattle.MaskType(form+4)==-1,
                "Ordinary masks cannot boost, active masks cannot transform again");
            for (int other=301;other<=304;other++)
                if (other!=ability) Check(TeraBattle.AspectRank(form+4,other)==0, "Mismatched mask ability");
        }
        Check(TeraBattle.ActivationForm(1024,0)==2 && TeraBattle.ActivationForm(1024,1)==2 &&
              TeraBattle.ActivationForm(1024,2)==-1 && TeraBattle.ActivationForm(25,0)==-1,
            "Preload Stellar only for non-Stellar Terapagos");
        var battle = new TeraBattle();
        Check(!Activate(battle, 0, 0, 18), "Null is not Stellar");
        Check(!Activate(battle, 0, 0, 3, true), "Trainer already used Mega");
        Check(Activate(battle, 0, 0, 3), "Rejected command spent the trainer's charge");
        var changed = battle.Get(0);
        Check(changed.TakeOpening() && !battle.Get(0).TakeOpening(), "Switch replayed the opening");
        Check(changed.Defense == (3, 3), "New defensive type");
        Check(changed.AttackRatio(1, false) == 6144 && changed.AttackRatio(2, true) == 6144,
            "Original types retain ordinary bonuses");
        Check(changed.AttackRatio(3, true) == 8192 && changed.AttackRatio(4, false) == 4096,
            "Adaptability only boosts new type");
        // The live types at the attack (a Transform, Soak or Burn Up since): Violet.
        Check(changed.AttackRatio(1, false, 12, 12) == 4096 && changed.AttackRatio(12, false, 12, 12) == 6144,
            "Live types decide the ordinary bonus");
        Check(changed.AttackRatio(3, false, 18, 18) == 6144 && changed.AttackRatio(3, false, 3, 7) == 8192,
            "Tera type doubles only when a live type matches");
        Check(changed.Blast(20, 20) == (3, 80, false, false), "Tied stats");
        Check(!Activate(battle, 0, 1, 4), "Switch did not recharge");
        Check(Activate(battle, 1, 6, 2), "Other trainer");
        Check(battle.Get(6).AttackRatio(2, true) == 9216 && battle.Get(6).AttackRatio(2, false) == 8192,
            "Matching original type");
        battle.Faint(0);
        Check(battle.Get(0) == null && !Activate(battle, 0, 0, 3), "Revive did not recharge");

        var next = new TeraBattle();
        Check(Activate(next, 0, 0, TeraBattle.Stellar), "Separate battle");
        var star = next.Get(0);
        Check(star.Defense == (1, 2) && !star.StellarStarstorm(132, 0), "Stellar preserves defense");
        Check(star.Blast(30, 20) == (TeraBattle.Stellar, 100, true, true), "Stellar Blast");
        Check(star.AttackRatio(2, false) == 8192 && star.AttackRatio(2, false) == 8192,
            "Preview and repeated hits do not consume bonuses");
        star.FinishDamagingMove(2);
        Check(star.AttackRatio(2, false) == 6144 && star.AttackRatio(1, false) == 8192,
            "First use tracked separately per type");
        Check(star.AttackRatio(5, false) == 4915, "First off-type hit");
        star.FinishDamagingMove(5);
        Check(star.AttackRatio(5, false) == 4096, "Repeated off-type hit");
        star.FinishDamagingMove(TeraBattle.Stellar);
        Check(star.BlastPower == 100 && changed.BlastPower == 80,
            "Spending the Stellar boost does not change base power");
        Check(Activate(next, 1, 6, TeraBattle.Stellar, turtle:true), "Stellar Terapagos");
        var turtle = next.Get(6);
        turtle.FinishDamagingMove(1);
        Check(turtle.StellarStarstorm(1024, 2) && turtle.AttackRatio(1, false) == 8192,
            "Stellar Terapagos retains bonuses");
        Check(!turtle.StellarStarstorm(1024, 1) && !turtle.StellarStarstorm(1024, 0) &&
              !turtle.StellarStarstorm(132, 2) && !star.StellarStarstorm(1024, 2),
            "Only Stellar Form Terapagos can use the Stellar spread attack");
        Check(star.Blast(20, 20) == (TeraBattle.Stellar, 100, false, true) &&
              star.Blast(19, 20) == (TeraBattle.Stellar, 100, false, true),
            "Stellar Tera Blast only overrides the category on higher Attack");
        Console.Write("ok");
    }
}
