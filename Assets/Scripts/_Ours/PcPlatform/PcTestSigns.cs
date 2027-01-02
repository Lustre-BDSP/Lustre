#if !SWITCH
// -pcinput commands for the signs and numbers of PcSigns.
//   signs box <place 0..29> <species> [shiny] [alpha]       that Pokemon stands in the first Box
//   signs name <party slot> <words...>                      a party member's nickname
//   signs make <party slot> [shiny] [alpha]                 a party member is that from now on
using Pml;
using Pml.PokePara;

namespace PcPlatform
{
    public static partial class PcTest
    {
        static bool SignsStep(string[] a)
        {
            bool shiny = System.Array.IndexOf(a, "shiny") > 0, alpha = System.Array.IndexOf(a, "alpha") > 0;
            PokemonParam p;
            switch (a[1])
            {
                case "box":
                    p = new PokemonParam((MonsNo)I(a[3]), 50, (ulong)UnityEngine.Random.Range(1, int.MaxValue));
                    global::poketool.poke_memo.poketool_poke_memo.SetFromCapture(p, PlayerWork.playerStatus, PlayerWork.zoneID);
                    if (shiny) p.SetRare();
                    if (alpha) p.SetRibbon(AlphaRules.MarkRibbon);
                    global::Dpr.Box.BoxPokemonWork.UpdatePokemon(p, 0, I(a[2]));
                    p = global::Dpr.Box.BoxPokemonWork.GetPokemon(0, I(a[2]));
                    break;
                case "name":
                    p = PlayerWork.playerParty.GetMemberPointer((uint)I(a[2]) - 1);
                    p.SetNickName(string.Join(" ", a, 3, a.Length - 3));
                    Log("signs name: " + p.GetNickName());
                    return true;
                case "make":
                    p = PlayerWork.playerParty.GetMemberPointer((uint)I(a[2]) - 1);
                    if (shiny) p.SetRare();
                    if (alpha) p.SetRibbon(AlphaRules.MarkRibbon);
                    break;
                default:
                    Check(false, "signs " + a[1] + ": unknown");
                    return true;
            }
            Check(p != null && p.IsRare() == shiny && PcAlphas.Marked(p) == alpha, string.Join(" ", a));
            return true;
        }
    }
}
#endif
