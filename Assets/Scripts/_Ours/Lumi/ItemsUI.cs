#if !SWITCH
// Luminescent Platinum support: item behaviour and the bag / box / shop / Underground item screens.
// Source: Luminescent Platinum 2.2F (github.com/SaltContainer/Luminescent a8b0bf44, MIT, = the 2.2F release; checked function by function 2026-11-17):
//   src/patches/dualslot_incense.cpp, everlasting_candies.cpp, infinitetms.cpp, item_changes.cpp, ev_iv_ui.cpp, form_add_pokemon.cpp, form_change.cpp, frisk.cpp, gender_neutral_boutique.cpp, pickup.cpp, ug_forms.cpp + the matching patches/*.slpatch.
// Where this file departs from that source, the comment at the spot says so.
// Backported from uDPRE's Luminescent pack 1.3.13 (Lumi.ItemsUI of its player: CtorCharPtr, CreateString,
// getFormChangeOnSelectedMethodInfo, onSelected, UIManager_UseDSPlayerItem, isValidRareCandy
// ItemWork_SubItem, SkipTMBreak, Dpr_UI_UIMsgWindowController_CloseMsgWindow,
// AbilityPatchUsability, get_defaultPokeNo, get_rivalPokeNo, get_supportPokeNo,
// get_rivalPokeType, displayPower1, displayPower2, displaySummaryPower,
// Dpr_UI_BoxStatusPanel_GetJudgeTextCode, FormAdd_InitialSpec_ctor, DecideFormNoFromHoldItem,
// CheckUnbreakablePokeItem, getRnd1, AddList_ShopBoutiqueItemItem_Param,
// Dpr_UI_ShopBoutiqueChange_SetupBoutiqueItemParams, GetPickupItem, GetEnablePokes_b0,
// Dpr_UnderGround_UgPokeLottery_GetEnablePokes, Dpr_UnderGround_UgPokeLottery_LotteryPoke), a port of
// Luminescent Platinum 2.2F's Switch code by Team Luminescent (source: MIT, see above); first reproduced as read from that build.
using System;
using System.Collections.Generic;
using Dpr.EvScript;
using Dpr.Item;
using Dpr.UI;
using Dpr.UnderGround;
using Pml;
using Pml.PokePara;

namespace Lumi
{
    public static class ItemsUI
    {
        public const int DisplayPower1Id = 1;
        public const int DisplayPower2Id = 2;

        // item numbers of the Luminescent items handled here
        const int InfiniteRareCandyItemNo = 0x721;
        const int RareCandyItemNo = 50;
        const int DualSlotIncenseItemNo = 0x729;
        const int InfiniteRepelItemNo = 0x72b;

        static UIBag s_uiBag;
        static Action s_endUseAction;
        static Action<UIBag, int> s_formChangeOnSelected;

        public static string CtorCharPtr(char[] value)
        {
            return new string(value);
        }

        public static string CreateString(string value)
        {
            return value ?? string.Empty;
        }

        public static void getFormChangeOnSelectedMethodInfo()
        {
            if (s_formChangeOnSelected == null)
                s_formChangeOnSelected = onSelected;
        }

        // The dual-slot incense menu (Lumi.Encounters.UseDualSlotIncense): menu 0x72 clears the choice, 0x73-0x77 pick slot 1-5
        // (work 0x1ef). The bag passed in is ignored: the one UIManager_UseDSPlayerItem kept is used.
        public static void onSelected(UIBag uiBag, int contextMenuId)
        {
            s_uiBag.Lumi_msgWindowController.CloseMsgWindow();
            string label;
            switch (contextMenuId)
            {
                case 0x72:
                    PlayerWork.SetInt((EvWork.WORK_INDEX)0x1ef, 0);
                    label = "SS_bag_369";
                    break;
                case 0x73:
                    PlayerWork.SetInt((EvWork.WORK_INDEX)0x1ef, 1);
                    label = "SS_bag_370";
                    break;
                case 0x74:
                    PlayerWork.SetInt((EvWork.WORK_INDEX)0x1ef, 2);
                    label = "SS_bag_370";
                    break;
                case 0x75:
                    PlayerWork.SetInt((EvWork.WORK_INDEX)0x1ef, 3);
                    label = "SS_bag_370";
                    break;
                case 0x76:
                    PlayerWork.SetInt((EvWork.WORK_INDEX)0x1ef, 4);
                    label = "SS_bag_370";
                    break;
                case 0x77:
                    PlayerWork.SetInt((EvWork.WORK_INDEX)0x1ef, 5);
                    label = "SS_bag_370";
                    break;
                default:
                    return;
            }
            s_uiBag.Lumi_msgWindowController.OpenMsgWindow(UIMsgWindowController.MessageFileType.Bag, label, true, false, null, s_endUseAction);
        }

        // UIBag ShowItemContextMenu, a field item of the DS_PLAYER function type: the dual-slot incense, the infinite repel, or
        // the shipped Poketch DS player toggle.
        public static void UIManager_UseDSPlayerItem(UIManager uiManager, UIBag uiBag, ItemInfo item, Action endUseAction)
        {
            Audio.AudioManager audio = Audio.AudioManager.Instance;
            s_endUseAction = endUseAction;
            s_uiBag = uiBag;
            int itemId = item.Id;
            string label;
            if (itemId == DualSlotIncenseItemNo)
            {
                Encounters.UseDualSlotIncense(uiManager, s_uiBag);
                return;
            }
            if (itemId == InfiniteRepelItemNo)
            {
                if (Encounters.UseInfiniteRepelItem())
                {
                    label = "SS_bag_371";
                    audio.PlaySe(AK.EVENTS.UI_BAG_ITEM_INSECT_REPELLENT, null);
                }
                else
                {
                    label = "SS_bag_372";
                }
            }
            else
            {
                uiManager.UseDSPlayerItem();
                label = ItemWork.IsDsPlayer() ? "SS_bag_353" : "SS_bag_354";
            }
            uiBag.Lumi_msgWindowController.OpenMsgWindow(UIMsgWindowController.MessageFileType.Bag, label, true, false, null, endUseAction);
        }

        // UIBag.OnPokemonPartyClickedToUseItem, Rare Candy: the levels it may still give. The infinite candy (0x721) stops at the
        // level cap reached (badges plus four story flags) while flag 0x895 is set and flag 0x9ea is not; otherwise 100 - level.
        public static int isValidRareCandy(uint level, UIBag uiBag)
        {
            if (!LumiMode.On)                       // the unmodded game's level cap option: every Rare Candy stops at the cap
                return Toggles.LevelCap ? System.Math.Max(0, Toggles.MaxLevel - (int)level) : 100 - (int)level;
            if (!PlayerWork.GetBool((EvWork.FLAG_INDEX)0x9ea) && PlayerWork.GetBool((EvWork.FLAG_INDEX)0x895))
            {
                ItemInfo item = uiBag.Lumi_bagItemPanel.SelectedItemButton.GetInfo();
                if (item.Id == InfiniteRareCandyItemNo)
                {
                    int index = LevelCap.GetBadgeCount();
                    if (PlayerWork.GetBool((EvWork.FLAG_INDEX)0xad2))
                        index++;
                    if (PlayerWork.GetSytemFlag((EvWork.SYSFLAG_INDEX)5))
                        index++;
                    if ((uint)PlayerWork.GetInt((EvWork.WORK_INDEX)0x47) >= 2)
                        index++;
                    if (PlayerWork.GetInt((EvWork.WORK_INDEX)0x36) != 0)
                        index++;
                    uint cap = (uint)LevelCap.GetMaxLevelOfCapIndex((uint)index);
                    return level < cap ? (int)(cap - level) : 0;
                }
            }
            return 100 - (int)level;
        }

        // UIBag.EndUseItemAction and the revive-all closure: the infinite Rare Candy is never used up.
        public static int ItemWork_SubItem(int itemno, int num)
        {
            if (itemno == InfiniteRareCandyItemNo && LumiMode.On)
                return 0;
            if (itemno == RareCandyItemNo && Toggles.Vanilla("candy"))
                return 0;                           // (the unmodded game's option: Rare Candies are not used up)
            return ItemWork.SubItem(itemno, num);
        }

        // UIBag.UseWazaMachine: the "the TM will break" questions are skipped, the yes/no callback runs as "yes".
        public static void SkipTMBreak(Action<int> useWazaMachine_b__3)
        {
            useWazaMachine_b__3(0);
        }

        // The pack's stub is empty (its address is the shared `ret`): the message window is not closed here.
        public static void Dpr_UI_UIMsgWindowController_CloseMsgWindow(UIMsgWindowController controller)
        {
        }

        // UIBag.UseApplicationItem, the Ability Patch: species with two abilities (pattern AAB / ABC of form 0) toggle between the
        // hidden ability (index 2) and the first one.
        public static bool AbilityPatchUsability(PokemonParam displayClassPokeParam, PokemonParam pp)
        {
            MonsNo monsNo = displayClassPokeParam.GetMonsNo();
            var party = PlayerWork.playerParty;   // read and discarded by the pack
            Pml.Personal.PersonalSystem.LoadPersonalData(monsNo, 0);
            int pattern = (int)Pml.Personal.PersonalSystem.GetTokuseiPattern();
            if ((uint)(pattern - 1) > 1)
                return false;
            pp.SetTokuseiIndex((byte)(pp.GetTokuseiIndex() == 2 ? 0 : 2));
            return true;
        }

        public static int get_defaultPokeNo()
        {
            return PlayerWork.GetInt((EvWork.WORK_INDEX)499);
        }

        public static int get_rivalPokeNo()
        {
            int defaultPokeNo = PlayerWork.GetInt((EvWork.WORK_INDEX)499);
            if (defaultPokeNo == 0x183)
                return 0x186;
            return defaultPokeNo != 0x186 ? 0x183 : 0x189;
        }

        public static int get_supportPokeNo()
        {
            int defaultPokeNo = PlayerWork.GetInt((EvWork.WORK_INDEX)499);
            if (defaultPokeNo == 0x183)
                return 0x189;
            return defaultPokeNo != 0x186 ? 0x186 : 0x183;
        }

        public static byte get_rivalPokeType()
        {
            int defaultPokeNo = PlayerWork.GetInt((EvWork.WORK_INDEX)499);
            if (defaultPokeNo == 0x183)
                return 9;
            return (byte)((defaultPokeNo != 0x186 ? 1 : 0) + 10);
        }

        public static void displayPower1(CoreParam closurePokemonParam)
        {
            Dpr.Message.MessageWordSetHelper.SetDigitWord(0, (int)closurePokemonParam.GetPower((PowerID)DisplayPower1Id));
        }

        public static void displayPower2(CoreParam closurePokemonParam)
        {
            Dpr.Message.MessageWordSetHelper.SetDigitWord(0, (int)closurePokemonParam.GetPower((PowerID)DisplayPower2Id));
        }

        public static void displaySummaryPower(CoreParam outerPokemonParam, int[] powerIds, int index)
        {
            Dpr.Message.MessageWordSetHelper.SetDigitWord(0, (int)outerPokemonParam.GetPower((PowerID)powerIds[index]));
        }

        // BoxStatusPanel.GetJudgeTextCode: one message per IV value (SS_box_590 + IV), SS_box_577 once hyper trained.
        public static string Dpr_UI_BoxStatusPanel_GetJudgeTextCode(BoxStatusPanel panel, CoreParam pokemonParam, int powerId)
        {
            int msgNo = 0x241;
            if (!pokemonParam.IsTrainingDone((PowerID)powerId))
                msgNo = (int)pokemonParam.GetTalentPower((PowerID)powerId) + 0x24e;
            return "SS_box_" + msgNo;
        }

        // EvDataManager.EvCmdAddPokemonUI: a seventh script argument gives the form.
        public static InitialSpec FormAdd_InitialSpec_ctor(EvData.Aregment[] args)
        {
            InitialSpec spec = new InitialSpec();
            if (args.Length > 6)
            {
                EvData.Aregment arg = args[6];
                ushort formno;
                if (arg.argType == EvData.ArgType.Work)
                    formno = (ushort)PlayerWork.GetInt((EvWork.WORK_INDEX)arg.data);
                else if (arg.argType == EvData.ArgType.Float)
                    formno = (ushort)(int)BitConverter.ToSingle(BitConverter.GetBytes(arg.data), 0);
                else
                    return spec;
                spec.formno = formno;
            }
            return spec;
        }

        // CalcTool.DecideFormNoFromHoldItem (the same rule as shipped: Giratina's Griseous Orb, Arceus' plates).
        public static bool DecideFormNoFromHoldItem(int monsno, uint holdItemno, ref ushort formno)
        {
            // (National Dex: the later games' held items)
            if (global::ZukanFormEx.Active && global::NatDex.FormChanges.Held(monsno, (int)holdItemno, ref formno)) return true;
            if (monsno == 0x1e7)
            {
                formno = (ushort)(holdItemno == 0x70 ? 1 : 0);
                return true;
            }
            if (monsno == 0x1ed)
            {
                formno = (ushort)CalcTool.GetAruseusuType(holdItemno);
                return true;
            }
            formno = 0;
            return false;
        }

        // The battle item-lock checks: the pack forwards to the shipped rule unchanged.
        public static bool CheckUnbreakablePokeItem(ushort monsno, ushort itemID)
        {
            return Dpr.Battle.Logic.Common.CheckUnbreakablePokeItem(monsno, itemID);
        }

        // FieldManager.CheckEncount (a roaming Pokemon): the held-item rate is 60 with Compound Eyes, Super Luck or Frisk, else 50.
        public static int getRnd1(int tokusei)
        {
            if (tokusei == 0x69 || tokusei == 0xe || tokusei == 0x77)
                return 0x3c;
            return 0x32;
        }

        public static void AddList_ShopBoutiqueItemItem_Param(List<ShopBoutiqueItemItem.Param> itemParams, int dressId)
        {
            ShopBoutiqueItemItem.Param param = new ShopBoutiqueItemItem.Param();
            param.data = GameData.DataManager.GetBoutiqueShopData(dressId);
            param.dressData = GameData.DataManager.GetCharacterDressData(dressId);
            itemParams.Add(param);
        }

        // ShopBoutiqueChange: every outfit (dress ids 0, 2-12 and 100, 102-112) is offered; the list is not cleared first and the
        // selection starts at 0 (as the pack does).
        public static int Dpr_UI_ShopBoutiqueChange_SetupBoutiqueItemParams(List<ShopBoutiqueItemItem.Param> itemParams)
        {
            for (int i = 0; i != 0xd; i++)
            {
                if (i == 1)
                    i = 2;
                AddList_ShopBoutiqueItemItem_Param(itemParams, i);
                AddList_ShopBoutiqueItemItem_Param(itemParams, i + 100);
            }
            return 0;
        }

        // EncountTools.GetMonohiroiItem (Pickup): the column is the level cap the level falls under (clamped to the table), the
        // roll 1..sum over every row of that column.
        public static ushort GetPickupItem(uint level)
        {
            if (level > 100)
                return 0;
            var monoHiroi = GameData.DataManager.MonohiroiTable.MonoHiroi;
            uint index = 0;
            while (true)
            {
                uint cap = (uint)LevelCap.GetMaxLevelOfCapIndex(index);
                if (level <= cap)
                    break;
                if (cap > 99)
                {
                    index = 0;
                    break;
                }
                index++;
            }

            int columns = monoHiroi[0].Ratios.Length;
            if ((ulong)columns <= index)
                index = (uint)(columns - 1);
            int column = (int)index;

            int total = 0;
            for (int i = 0; i < monoHiroi.Length; i++)
                total += monoHiroi[i].Ratios[column];
            int rnd = UnityEngine.Random.Range(1, total + 1);

            int sum = monoHiroi[0].Ratios[column];
            int selected = 0;
            if (sum < rnd)
            {
                for (selected = 1; ; selected++)
                {
                    if (selected == monoHiroi.Length)
                        return 0;
                    sum += monoHiroi[selected].Ratios[column];
                    if (rnd <= sum)
                        break;
                }
            }
            return (ushort)monoHiroi[selected].ID;
        }

        public static bool GetEnablePokes_b0(object closure, object sheet)
        {
            return true;
        }

        // Unused by the pack's game code: fills the lottery's type / size index, then hands back the whole encounter table.
        public static XLSXContent.UgEncount.Sheettable[] Dpr_UnderGround_UgPokeLottery_GetEnablePokes(UgPokeLottery lottery, int versionNo, int storyNo)
        {
            lottery.Lumi_GetEnablePokes(versionNo, storyNo);
            return lottery.Lumi_monsData.table;
        }

        // UgPokeLottery.LotteryPoke: every slot draws uniformly from the whole list (no type / size filter, no rates); an entry's
        // monsno carries the form in its upper 16 bits. (Lustre's option StatueTypes, off by default: the statues' types weigh.)
        public static void Dpr_UnderGround_UgPokeLottery_LotteryPoke(UgPokeLottery lottery, XLSXContent.UgEncount.Sheettable[] origList, List<UgPokeLottery.PokeSlot> slots, byte rareTryCount)
        {
            var weights = StatueTypes.Weights(lottery, origList);
            for (int i = 0; i < slots.Count; i++)
            {
                uint rnd = Pml.Local.Random.GetValue();
                uint value = (uint)origList[weights == null ? (int)(rnd % (uint)origList.Length) : StatueTypes.Pick(weights, rnd)].monsno;
                PokemonParam param = lottery.Lumi_CreatePokemonParam_by_Tokusei((MonsNo)(value & 0xffff), rareTryCount);
                uint formno = value >> 16;
                if (formno != 0)
                    param.ChangeFormNo((ushort)formno, null);
                slots[i].param = param;
            }
        }
    }
}
#endif
