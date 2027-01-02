#if !SWITCH
// National Dex mod: a Pokemon of the save whose species or form the installed import does not have - the import came from an older copy of
// a game, from fewer games, or was taken out. The game reads the tables of another Pokemon in its place, and anything worked out
// from those and written back would stay in the save. So such a Pokemon is kept as it is: the edit layer (m258) turns every change to what
// it is into nothing, and with the species imported again it goes on where it was. What its player and a battle do to any Pokemon stays:
// HP, status, PP, the held item, its name, marks and ribbons, the order of its moves.
using GameData;
using Pml;
using Pml.Personal;
using Pml.PokePara;

namespace NatDex
{
    public static class Missing
    {
        /// <summary>The import has neither the species nor, for a form, a row of the form. A form counts only when the tables and the models both lack
        /// it: the original has forms that share one row.</summary>
        public static bool Is(int species, int form)
        {
            var rows = PersonalSystem.m_alldata?.Personal;
            if (rows == null || species <= 0) return false;
            if (TestLacks != null && System.Array.IndexOf(TestLacks, species) >= 0) return true;
            // (a number past the last species of the tables answers with row 0, which counts as valid)
            if (species >= rows.Length || rows[species].monsno != species || !rows[species].valid_flag) return true;
            if (form <= 0) return false;
            // (GetDataID answers a form past the last one with the species' first form: CheckPokeExist alone says yes to it)
            var row = PersonalSystem.GetPersonalData((MonsNo)species, 0);
            if (form < row.form_max && PersonalSystem.CheckPokeExist((MonsNo)species, (ushort)form)) return false;
            if (DataManager.PokemonInfo == null) return true;
            for (int sex = 0; sex < (int)Sex.NUM; sex++)
                if (DataManager.GetPokemonCatalog((MonsNo)species, form, (Sex)sex, false, false) != null) return false;
            return true;
        }

        /// <summary>(PcTest) As if the import did not have these species.</summary>
        internal static int[] TestLacks;

        /// <summary>The name of a species, an Ability or a move without a text here (m267).</summary>
        public const string NoName = "???";
        public static bool Named(string name) => !string.IsNullOrEmpty(name) && name != NoName;

        /// <summary>A Pokemon to keep as it is. (One the game has just made of a species it lacks is a bad egg from the start: not one of these.)</summary>
        public static bool Keeps(CoreParam p) =>
            p != null && !p.IsNull() && Is((int)p.GetMonsNo(), p.GetFormNo()) && !p.IsEgg(EggCheckType.ONLY_ILLEGAL_EGG);

        /// <summary>This player's party has one.</summary>
        public static bool InParty()
        {
            var party = PlayerWork.playerParty;
            for (uint i = 0; i < party.GetMemberCount(); i++) if (Keeps(party.GetMemberPointerConst(i))) return true;
            return false;
        }

        /// <summary>Its level and stats are in the save: nothing to work out. (Data without them, as a trade sends it, gets some.)</summary>
        public static bool KeepsStats(CoreParam p) =>
            Keeps(p) && p.GetAccessor().HaveCalcData() && p.GetAccessor().GetLevel() != 0 && p.GetAccessor().GetMaxHp() != 0;

        // ---- it does not fight ----
        // Wherever the game picks, counts or offers battlers it is passed over, as an Egg is. But when nobody else in the party can fight it does, as
        // before: no battle of the story, no wild encounter and no save may get stuck.

        static bool Ordinary(CoreParam p) => p != null && !p.IsNull() && !p.IsEgg(EggCheckType.BOTH_EGG) && !p.IsHpZero() && !Keeps(p);

        /// <summary>A Pokemon of the party that can fight and is not one the import lacks.</summary>
        static bool AnyOrdinary(PokeParty party)
        {
            for (uint i = 0; party != null && i < party.GetMemberCount(); i++) if (Ordinary(party.GetMemberPointer(i))) return true;
            return false;
        }

        /// <summary>It is passed over beside this party. (`p` need not be of the party: one of a Box beside the player's party.)</summary>
        public static bool SitsOut(CoreParam p, PokeParty party) => Keeps(p) && AnyOrdinary(party);

        // In a battle this is settled once, when its parties are made: with the last ordinary one fainted the battle is lost, as with Eggs left.
        // (Only the player's own party can have one: a link battle refuses a team with one, and what the game makes itself is a bad egg.)
        static bool s_sitOut;
        internal static void BattleParty(PokeParty party)
        {
            for (uint i = 0; i < party.GetMemberCount(); i++)
                if (Keeps(party.GetMemberPointer(i))) { s_sitOut = AnyOrdinary(party); return; }
        }
        /// <summary>In the battle that is running.</summary>
        public static bool SitsOutOfBattle(CoreParam p) => s_sitOut && Keeps(p);
        /// <summary>Fainted for good, and not only sitting out (which BTL_POKEPARAM.IsDead says yes to as well).</summary>
        public static bool HasNoHp(Dpr.Battle.Logic.BTL_POKEPARAM poke) => poke.GetValue(Dpr.Battle.Logic.BTL_POKEPARAM.ValueID.BPP_HP) == 0;
        public static string BattleRefusal => W("This Pokémon is not in your National Dex import. It cannot fight until it is imported again.");

        static string W(string s) => PcPlatform.PcStartMenuWords.W(s);

        /// <summary>Why this item of the Bag cannot be used on it; null: it can. Medicine works.</summary>
        public static string ItemRefusal(CoreParam p, Dpr.Item.ItemInfo item)
        {
            if (item == null || !Keeps(p)) return null;
            bool medicine = item.IsRecoveryHp || item.IsRecoveryPp || item.IsRecoveryPpAll || item.IsRecoveryDead || item.IsRecoveryAllDead ||
                item.IsRecoveryPoison || item.IsRecoveryBurn || item.IsRecoveryIce || item.IsRecoveryParalyze || item.IsRecoverySleep || item.IsRecoveryPanic;
            bool changes = item.IsLevelUp || item.IsPpUp || item.IsPp3Up || item.IsHpExp || item.IsAttackExp || item.IsDeffenceExp || item.IsSpAttackExp ||
                item.IsSpDeffenceExp || item.IsAgilityExp;
            return medicine && !changes ? null : ServiceRefusal;
        }
        /// <summary>For the services that would take an item or a fee and change nothing: moves, Hyper Training, a Poffin.</summary>
        static string ServiceRefusal => W("This Pokémon is not in your National Dex import. Only medicine works on it until it is imported again.");
        /// <summary>True: not for this one; the text says so, `closed` runs after it.</summary>
        public static bool RefusesService(CoreParam p, System.Action closed)
        {
            if (!Keeps(p)) return false;
            Nuzlocke.NzText.Show(ServiceRefusal, closed, null, true);
            return true;
        }
        public static string TradeRefusal => W("This Pokémon is not in your National Dex import. It cannot be traded until it is imported again.");
        public static string LinkRefusal => W("A Pokémon of your team is not in your National Dex import. Choose another team.");
    }
}
#endif
