#if !SWITCH
// National Dex: what the later games' form items do in battle. As Pokemon Violet: the Adamant Crystal and
// the Lustrous Globe act as the Orb of the same Pokemon; Ogerpon's masks strengthen every move of the Ogerpon that
// wears that mask (its form, Terastallized or not) by the item's own value.
using Dpr.Battle.Logic;
using Pml.Item;
using I = Dpr.Battle.Logic.Handler.Item;

namespace NatDex
{
    public static class FormItemsBattle
    {
        const int OGERPON = 1017;
        static EventFactor.EventHandlerTable[] s_mask;

        internal static EventFactor.EventHandlerTable[] Handlers(int item)
        {
            if (!global::ZukanFormEx.Active) return null;
            return item switch
            {
                1777 => I.ADD_Kongoudama(),
                1778 => I.ADD_Siratama(),
                >= 2406 and <= 2408 => s_mask ??= new[] { new EventFactor.EventHandlerTable(EventID.WAZA_POWER, Mask) },
                _ => null
            };
        }

        static void Mask(in EventFactor.EventHandlerArgs args, byte pokeID)
        {
            if (!I.isPOKEID_ATK(args, pokeID)) return;
            var wearer = Common.GetPokeParam(args, pokeID);
            if ((int)wearer.GetMonsNo() != OGERPON) return;            // (Held names a form for the other species of its list too)
            ushort form = 0;
            if (!FormChanges.Held(wearer.GetMonsNo(), args.pMyFactor.GetSubID(), ref form) || wearer.GetFormNo() % 4 != form) return;
            Common.MulEventVar(args, EventVar.Label.WAZA_POWER_RATIO, I.item_AttackValue_to_Ratio(args.pMyFactor));
        }
    }
}
#endif
