#if !SWITCH
// National Dex: form changes outside battle that the game does not know. The rules are Pokemon Violet's (which
// item, which Pokemon, there and back), Zygarde's Pokemon Shield's: neither game puts a condition on the time of day, the HP or
// the status.
//   from the Bag   Prison Bottle: Hoopa. Reveal Glass: Tornadus, Thundurus, Landorus, Enamorus. Zygarde Cube: Zygarde's form or
//                  its Ability. Nectars: Oricorio, used up.
//   held           Adamant Crystal: Dialga. Lustrous Globe: Palkia. Drives: Genesect. Memories: Silvally. Masks: Ogerpon.
//   by a move      Secret Sword: Keldeo.
// The items the game knows (Gracidea, Rotom Catalog, Plates) stay as they are, and so does Giratina with its Griseous Orb: there is
// no Griseous Core. The Adamant and Lustrous Orbs strengthen moves only.
using Pml;
using Pml.PokePara;

namespace NatDex
{
    public static class FormChanges
    {
        const int KELDEO = 647, HOOPA = 720, ZYGARDE = 718, ORICORIO = 741;
        const int PRISON_BOTTLE = 765, REVEAL_GLASS = 638, ZYGARDE_CUBE = 847, RED_NECTAR = 853, SECRET_SWORD = 548;

        public static bool IsBagItem(int item) => item is PRISON_BOTTLE or REVEAL_GLASS or ZYGARDE_CUBE or (>= RED_NECTAR and < RED_NECTAR + 4);
        public static bool IsZygardeCube(int item) => item == ZYGARDE_CUBE;
        public static bool IsUsedUp(int item) => item is >= RED_NECTAR and < RED_NECTAR + 4;

        /// <summary>The form this item gives this Pokemon, or -1: no effect.</summary>
        public static int ByItem(CoreParam pp, int item)
        {
            int species = (int)pp.GetMonsNo(), form = pp.GetFormNo(), next = form;
            switch (item)
            {
                case PRISON_BOTTLE when species == HOOPA:
                case REVEAL_GLASS when species is 641 or 642 or 645 or 905:
                    next = form == 0 ? 1 : 0;
                    break;
                case ZYGARDE_CUBE when species == ZYGARDE && form < 4:       // 50% and 10%, each with its Ability
                    next = form ^ 1;
                    break;
                case >= RED_NECTAR and < RED_NECTAR + 4 when species == ORICORIO:
                    next = item - RED_NECTAR;
                    break;
            }
            return next != form && Exists(species, next) ? next : -1;
        }

        /// <summary>Zygarde's forms are 0 = 50%, 1 = 10% (Aura Break), 2 = 10%, 3 = 50% (Power Construct): the same shape with the
        /// other Ability.</summary>
        public static int ZygardeOtherAbility(CoreParam pp) =>
            (int)pp.GetMonsNo() == ZYGARDE && pp.GetFormNo() < 4 && Exists(ZYGARDE, 3 - pp.GetFormNo()) ? 3 - pp.GetFormNo() : -1;

        static bool Exists(int species, int form) => global::Pml.Personal.PersonalSystem.CheckPokeExist((MonsNo)species, (ushort)form) && !Missing.Is(species, form);

        /// <summary>(CalcTool.DecideFormNoFromHoldItem) The form a held item gives; false = not a species of this list.</summary>
        public static bool Held(int species, int item, ref ushort form)
        {
            int next;
            switch (species)
            {
                case 483: next = item == 1777 ? 1 : 0; break;
                case 484: next = item == 1778 ? 1 : 0; break;
                case 649: next = item is >= 116 and <= 119 ? item - 115 : 0; break;
                case 773: next = item is >= 904 and <= 920 ? item - 903 : 0; break;
                case 1017: next = item switch { 2407 => 1, 2408 => 2, 2406 => 3, _ => 0 }; break;
                default: return false;
            }
            form = (ushort)(Exists(species, next) ? next : 0);
            return true;
        }

        /// <summary>The item makes this species' form, so in battle nothing takes it away (FormAbilities.BoundItem has the older ones).</summary>
        internal static bool Bound(int species, int item)
        {
            ushort form = 0;
            return Held(species, item, ref form) && form != 0;
        }

        /// <summary>Another player's Pokemon: a form its item or its move does not give, or one that exists only in battle. Null =
        /// possible.</summary>
        public static string Impossible(CoreParam pp)
        {
            int species = (int)pp.GetMonsNo(), form = pp.GetFormNo();
            ushort made = 0;
            if (Held(species, pp.GetItem(), ref made) && made != form) return "form " + form + " with item " + pp.GetItem();
            if (species == ZYGARDE && form > 3) return "a form that exists only in battle";
            if (species == KELDEO && form != (pp.GetWazaIndex((WazaNo)SECRET_SWORD) < 4 ? 1 : 0)) return "form " + form + " for its moves";
            return null;
        }

        /// <summary>The move that goes, and the one offered, when this Pokemon takes this form (0: none).</summary>
        public static (int gone, int offered) Moves(int species, int form) => species == HOOPA ? (form == 0 ? (621, 593) : (593, 621)) : (0, 0);

        /// <summary>(CoreParam.SetWaza, RemoveWaza) Keldeo is in its Resolute Form while it knows Secret Sword.</summary>
        internal static void MovesChanged(CoreParam pp)
        {
            if ((int)pp.GetMonsNo() != KELDEO || !global::ZukanFormEx.Active) return;
            int next = pp.GetWazaIndex((WazaNo)SECRET_SWORD) < 4 ? 1 : 0;
            if (pp.GetFormNo() == next || !Exists(KELDEO, next)) return;
            pp.ChangeFormNo((ushort)next, null);
        }
    }
}
#endif
