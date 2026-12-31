#if !SWITCH
// Nuzlocke mode: the menu side - nickname forcing in the Pokedex register screen, field item refusals, Rare Candy under the level
// cap, shop filtering, box withdraw refusals, deposit/release bookkeeping, hiding the battle-style option.
// Backported from uDPRE 0.5.15 (NzUi of its player: ForceNickname, BeginRegister, OnRegister,
// FieldItemRefusal, NextBossName, RareCandyRemain, KeepItem, GiveRefusal,
// NoRevive, FilterShop (+ <>c.<FilterShop>b__11_0), WithdrawRefusal,
// CanReviveFromBox, OnDeposit, OnRelease, HideBattleStyle),
// reproduced as read from that build.
using System;
using System.Collections.Generic;
using Dpr.Item;
using Dpr.UI;
using Pml.PokePara;

namespace Nuzlocke
{
    public static class NzUi
    {
        // the Pokemon the register screen last reported, and the message OnObtain gave for it
        static PokemonParam _registered;
        static string _registeredWhy;

        // the register screen must ask for a nickname (rule Always; not for an egg)
        public static bool ForceNickname(PokemonParam pp)
        {
            if (!NzRun.Active)
                return false;
            if (NzConfig.Nickname != NicknameRule.Always || pp == null)
                return false;
            return !pp.IsEgg(EggCheckType.BOTH_EGG);
        }

        public static void BeginRegister()
        {
            _registered = null;
            _registeredWhy = null;
        }

        // the register screen added pp: record the obtain once (a capture, a hatch, or the pending gift kind) and return its
        // message (none for a hatch or when the Pokemon is not added)
        public static string OnRegister(PokemonParam pp, bool hatch, bool notAddMember)
        {
            if (pp == _registered)
                return hatch ? null : _registeredWhy;    // (a repeat call for a hatch gives no message either)
            _registered = pp;
            _registeredWhy = null;
            if (notAddMember)
                return null;
            ObtainKind kind = ObtainKind.Capture;
            if (hatch)
                kind = ObtainKind.Hatch;
            else if (pp != PlayerWork.capturedPokemon)
                kind = NzField.TakePendingKind();
            _registeredWhy = NzField.OnObtain(pp, kind);
            if (!hatch)
                return _registeredWhy;
            return null;
        }

        // why `item` cannot be used on pp from the bag (null = allowed)
        public static string FieldItemRefusal(PokemonParam pp, ItemInfo item)
        {
            string missing = global::NatDex.Missing.ItemRefusal(pp, item);      // (with or without a run)
            if (missing != null)
                return missing;
            if (!NzRun.Active || pp == null || item == null)
                return null;
            if ((item.IsRecoveryDead || item.IsRecoveryAllDead) && (pp.IsHpZero() || NzMark.IsDead(pp)))
                return "Nuzlocke: a Pokémon that faints is dead - it cannot be revived.";
            if (item.Category == ItemInfo.CategoryType.WazaMachine && NzConfig.TmsBanned)
                return "Nuzlocke: TMs are banned - your Pokémon use the moves they learn by level.";
            if (item.IsLevelUp)
            {
                int cap = NzRules.Cap();
                if (cap > 0 && (long)cap <= (long)pp.GetLevel())
                    return "Level cap Lv " + cap + ": " + NzRules.SpeciesNick(pp) + " cannot level up until you beat " + NextBossName() + ".";
            }
            return null;
        }

        public static string NextBossName()
        {
            int ace = 0, teamSize = 0;
            return NzRules.BossName(NzRules.NextBoss(ref ace, ref teamSize));
        }

        // Rare Candies that may still be used on pp: no more than the levels left under the cap
        public static int RareCandyRemain(PokemonParam pp, int remain)
        {
            int cap = NzRules.Cap();
            if (cap < 1 || pp == null)
                return remain;
            return Math.Max(0, Math.Min(remain, cap - (int)pp.GetLevel()));
        }

        // a TM is not used up (rule TmReusable)
        public static bool KeepItem(ItemInfo item)
        {
            if (!NzRun.Active)
                return false;
            if (!NzConfig.TmReusable || item == null)
                return false;
            return item.Category == ItemInfo.CategoryType.WazaMachine;
        }

        public static string GiveRefusal()
        {
            if (NzRun.Active && NzConfig.HeldItemsBanned)
                return "Nuzlocke: held items are banned.";
            return null;
        }

        public static bool NoRevive()
        {
            return NzRun.Active;
        }

        // healing items leave the shop list unless ShopHealing
        public static void FilterShop(List<ShopBuyItemItem.Param> items)
        {
            if (!NzRun.Active)
                return;
            if (!NzConfig.ShopHealing && items != null)
                items.RemoveAll(x => NzBattle.IsHealing((ushort)x.itemId));
        }

        // why boxMon cannot be taken into the party, replacing party slot `replacing` (null = allowed)
        public static string WithdrawRefusal(PokemonParam boxMon, int replacing)
        {
            int tray = 0, pos = 0;
            if (!NzRun.Active || boxMon == null)
                return null;
            if (boxMon.IsNull())
                return null;
            if (NzMark.IsDead(boxMon))
                return NzRules.SpeciesNick(boxMon) + " is dead and stays in the box.";
            if (NzConfig.EncounterOrder && !boxMon.IsEgg(EggCheckType.BOTH_EGG) && !NzMark.IsMarked(boxMon))
            {
                PokemonParam next = NzField.NextInBox(ref tray, ref pos, false);
                if (next != null && (next.GetPersonalRnd() != boxMon.GetPersonalRnd() || next.GetID() != boxMon.GetID()))
                    return "Encounter order: " + NzRules.SpeciesNick(next) + " is next in line.";
            }
            string why = NzRules.PartyRefusal(boxMon, replacing);
            if (why == null)
                return null;
            return NzRules.SpeciesNick(boxMon) + " cannot join your party: " + why + ".";
        }

        // a dead Pokemon in a box can be revived from there while revives are left
        public static bool CanReviveFromBox(PokemonParam boxMon)
        {
            if (!NzRun.Active || boxMon == null || boxMon.IsNull())
                return false;
            if (!NzMark.IsDead(boxMon))
                return false;
            return NzRun.RevivesLeft > 0;
        }

        // a living Pokemon put in a box is retired (rule BoxRetire)
        public static void OnDeposit(PokemonParam copy)
        {
            if (!NzRun.Active)
                return;
            if (!NzConfig.BoxRetire || copy == null || copy.IsNull() || copy.IsEgg(EggCheckType.BOTH_EGG))
                return;
            if (NzMark.IsMarked(copy))
                return;
            NzMark.Set(copy, MarkReason.Retired);
        }

        // every Sacrifice-th release of an unmarked Pokemon earns a revive
        public static void OnRelease(PokemonParam released)
        {
            if (!NzRun.Active)
                return;
            if (NzConfig.Sacrifice <= 0 || released == null || released.IsNull() || released.IsEgg(EggCheckType.BOTH_EGG))
                return;
            if (NzMark.IsMarked(released))
                return;
            NzRun.Sacrificed++;
            if (NzRun.Sacrificed % NzConfig.Sacrifice == 0)
            {
                NzRun.RevivesEarned++;
                NzRun.Say("Sacrifice: you earned a revive (" + NzRun.RevivesLeft + " left). Use it on a dead Pokémon in your boxes.");
            }
        }

        public static bool HideBattleStyle()
        {
            return NzBattle.ForceSet();
        }
    }
}
#endif
