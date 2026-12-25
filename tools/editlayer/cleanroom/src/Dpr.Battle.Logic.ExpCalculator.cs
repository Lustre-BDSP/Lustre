// Clean-room implementation (pilot 2). Written from specs/Dpr.Battle.Logic.ExpCalculator.calcExp_Poke.spec.md and
// interface/Dpr.Battle.Logic.ExpCalculator.interface.md only.
// Round 2: Exp is Dpr.Battle.Logic.Exp (interface correction; same edit the verifier made mechanically).
using Pml.PokePara;

namespace Dpr.Battle.Logic
{
    public static partial class ExpCalculator
    {
        private static void calcExp_Poke(ExpCalculator.CalcExpWork result, MyStatus myStatus, in MainModule mainModule,
                                         in BTL_POKEPARAM bpp, in BTL_POKEPARAM deadPoke)
        {
            if (!bpp.IsFightEnable())
                return;

            PokemonParam src = bpp.GetSrcDataConst();

            global::Dpr.Battle.Logic.Exp.CalcParam calcParam = new global::Dpr.Battle.Logic.Exp.CalcParam();
            calcParam.competitor = mainModule.GetCompetitor();
            calcParam.playerLanguageId = (uint)myStatus.lang;
            calcParam.levelCap = mainModule.GetExpLevelCap();
            calcParam.deadPokeExp = getPokeGiveExp(in deadPoke);
            calcParam.deadPokeLevel = (uint)deadPoke.GetValue(BTL_POKEPARAM.ValueID.BPP_LEVEL);
            calcParam.getPokeLevel = (uint)bpp.GetValue(BTL_POKEPARAM.ValueID.BPP_LEVEL);
            calcParam.getPokeFriendship = mainModule.GetPokeFriendship(bpp);
            calcParam.getPokeLanguageId = src.GetLangId();
            if (global::Lumi.LumiMode.On)
                calcParam.isMatch = global::Lumi.Moves.CONFRONT_REC_IsMatch(deadPoke, bpp.GetID(), bpp);
            else
                calcParam.isMatch = deadPoke.CONFRONT_REC_IsMatch(bpp.GetID());
            calcParam.isGakusyusoutiOn = mainModule.HasPlayerGakusyuSouti();
            calcParam.haveSiawasetamago = bpp.GetItem() == (int)global::Pml.ItemNo.SIAWASETAMAGO;
            calcParam.isEvoCanceledPoke = isEvoCanceledPoke(in bpp);
            calcParam.isMyPoke = myStatus.IsMyPokemon(src);

            global::Dpr.Battle.Logic.Exp.CalcResult calcResult = new global::Dpr.Battle.Logic.Exp.CalcResult();
            global::Dpr.Battle.Logic.Exp.CalcExp(in calcParam, calcResult);

            result.exp = global::Nuzlocke.NzBattle.ClampExp(mainModule, bpp, calcResult.exp);
            result.bGakusyuSouti = calcResult.byGakusyusouti;
            result.fBonus = calcResult.isContainBonus;
        }
    }
}
