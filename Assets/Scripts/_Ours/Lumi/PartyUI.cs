#if !SWITCH
// Luminescent Platinum support: the party menu's move reminder and name rater entries.
// Source: Luminescent Platinum 2.2F (github.com/SaltContainer/Luminescent a8b0bf44, MIT, = the 2.2F release; checked function by function 2026-11-17):
//   src/patches/pla_context_menu.cpp, src/CoreParam.cpp (CollectRemindableWaza) + patches/pla_context_menu.slpatch.
// Where this file departs from that source, the comment at the spot says so.
// Backported from uDPRE's Luminescent pack 1.3.13 (Lumi.PartyUI of its player: CollectRemindableWaza,
// CoreParam_CollectRemindableWaza, patchContextMenu2, EvCmdCallWazaOshieUi_b__0_getMethodInfo and
// EvCmdCallWazaOmoidashiUi_b__1539_0_getMethodInfo, IsPushButton_Patch, patchContextMenu,
// patchPokemonSwap (+ its closure), DisplayClass772_0_EvCmdNameInPoke_b__1,
// patchFieldWaza), a port of Luminescent Platinum 2.2F's Switch code by Team Luminescent (source: MIT, see above); first
// reproduced as read from that build. nameRater is Lustre's own (PcPlatform.NicknameKeyboard).
using System.Collections.Generic;
using Dpr.UI;
using Pml;
using Pml.PokePara;

namespace Lumi
{
    public static class PartyUI
    {
        public const int MoveReminderMenuId = 0x70;
        public const int NameRaterMenuId = 0x71;

        // Set when the name rater renamed a Pokemon: the party window takes it as one B press (IsPushButton_Patch).
        static bool IsPushButtonFlag;

        // The shipped remindable moves plus every TM the player holds that the Pokemon can learn and does not know.
        public static HashSet<WazaNo> CollectRemindableWaza(CoreParam coreParam)
        {
            HashSet<WazaNo> result = coreParam.CollectRemindableWaza();
            XLSXContent.ItemTable.SheetWazaMachine[] machines = PmlUse.Instance.Lumi_itemPrmTotal.WazaMachine;
            for (int i = 0; i < machines.Length; i++)
            {
                XLSXContent.ItemTable.SheetWazaMachine machine = machines[i];
                ushort itemNo = (ushort)machine.itemNo;
                if (!Dpr.Battle.Logic.ItemData.HaveItem(itemNo))
                    continue;
                if (!coreParam.CheckWazaMachine(Pml.Item.ItemData.GetWazaMashineNo(itemNo)))
                    continue;
                if (machine.wazaNo != (int)coreParam.GetWazaNo(0) && machine.wazaNo != (int)coreParam.GetWazaNo(1)
                    && machine.wazaNo != (int)coreParam.GetWazaNo(2) && machine.wazaNo != (int)coreParam.GetWazaNo(3))
                    result.Add((WazaNo)machine.wazaNo);
            }
            return result;
        }

        // UIWazaManage.SetupPokemonInfo
        public static HashSet<WazaNo> CoreParam_CollectRemindableWaza(CoreParam coreParam)
        {
            return CollectRemindableWaza(coreParam);
        }

        // PokemonWindow.OpenContextMenu, in place of adding RECOVERY: RECOVERY, the move reminder (when a move can be
        // remembered) and the name rater.
        public static void patchContextMenu2(List<ContextMenuItem.Param> list, ContextMenuItem.Param item, PokemonParam pokemonParam)
        {
            list.Add(item);
            // (the unmodded game has no menu entries for them - UIManager.GetContextMenuData lends RECOVERY's - so they carry text)
            bool own = !LumiMode.On;
            if (CollectRemindableWaza(pokemonParam).Count > 0)
                list.Add(new ContextMenuItem.Param { menuId = (ContextMenuID)MoveReminderMenuId, text = own ? PcPlatform.PcStartMenuWords.W("Remember moves") : null });
            list.Add(new ContextMenuItem.Param { menuId = (ContextMenuID)NameRaterMenuId, text = own ? PcPlatform.PcStartMenuWords.W("Rename") : null });
        }

        // Empty in the pack (its address is the shared `ret`).
        public static void EvCmdCallWazaOshieUi_b__0_getMethodInfo()
        {
        }

        // Empty in the pack (its address is the shared `ret`).
        public static void EvCmdCallWazaOmoidashiUi_b__1539_0_getMethodInfo()
        {
        }

        // PokemonWindow.OnUpdate, the B button test.
        public static bool IsPushButton_Patch(UIWindow window, int button, bool isForce)
        {
            if (window.Lumi_IsPushButton(button, isForce))
            {
                // departs from the pack: a real B press on the frame of the rename's must not leave the flag set to close the next party window
                IsPushButtonFlag = false;
                return true;
            }
            if (!IsPushButtonFlag)
                return false;
            IsPushButtonFlag = false;
            return true;
        }

        // Not called by the pack's game code.
        public static ContextMenuItem.Param patchContextMenu(List<ContextMenuItem.Param> list)
        {
            list.Add(new ContextMenuItem.Param { menuId = ContextMenuID.RECOVERY });
            list.Add(new ContextMenuItem.Param { menuId = ContextMenuID.PAIR });
            return new ContextMenuItem.Param();
        }

        // The move reminder: UIWazaManage in Remember mode for this Pokemon.
        public static void patchPokemonSwap(PokemonParam pokemonParam)
        {
            Dpr.EvScript.EvDataManager evDataManager = Dpr.EvScript.EvDataManager.Instanse;
            System.Action<WazaNo, WazaNo> resultCallback = (learnWazaNo, unlearnWazaNo) =>
                SaveDex.EvDataManager_EvCmdCallWazaOmoidashiUi_b__1539_0(evDataManager, (int)learnWazaNo, (int)unlearnWazaNo);
            SaveDex.WazaTargetPokemonParam = pokemonParam;
            UIWazaManage window = UIManager.Instance.CreateUIWindow<UIWazaManage>(UIWindowID.WAZA_MANAGE);
            window.Open(new UIWazaManage.Param
            {
                BootType = UIWazaManage.BootType.Remember,
                IsOpenFromFieldScript = true,
                PokemonParam = SaveDex.WazaTargetPokemonParam,
                LearnWazaNo = WazaNo.NULL,
                ResultCallback = resultCallback,
            });
        }

        // The nickname keyboard's result (EvDataManager.EvCmdNameInPoke's callback and the name rater's). Source:
        // pla_context_menu.cpp DisplayClass772_0_EvCmdNameInPoke_b__1 (patches/pla_context_menu.slpatch), which
        // replaces the script command's own callback. Departs from it for the script command (fromScript): the flag that closes the
        // party window is set only for the name rater, else it stays set and closes the next party window opened; Luminescent
        // never meets that because its replaced callback also drops the command's end (EvDataManager keeps it, see there).
        public static void DisplayClass772_0_EvCmdNameInPoke_b__1(PokemonParam pokemonParam, bool isSuccess, string resultText, bool fromScript = false)
        {
            if (!isSuccess || string.IsNullOrEmpty(resultText))
                return;
            if (!fromScript)
                IsPushButtonFlag = true;
            Accessor accessor = pokemonParam.GetAccessor();
            accessor.SetNickName(resultText);
            accessor.SetNickNameFlag(true);
            if (resultText.Equals(Pml.Personal.PersonalSystem.GetMonsName(accessor.GetMonsNo(), (Dpr.Message.MessageEnumData.MsgLangId)accessor.GetLangId())))
                accessor.SetNickNameFlag(false);
        }

        /// <summary>"Nickname" in the party's menu. True when the keyboard was opened.</summary>
        public static bool nameRater(PokemonParam pokemonParam, ContextMenuItem.Param item)
        {
            return PcPlatform.NicknameKeyboard.Ask(pokemonParam,
                (named, text) => DisplayClass772_0_EvCmdNameInPoke_b__1(pokemonParam, named, text));
        }

        // PokemonWindow.OpenContextMenu's click handler, every menu id it does not handle itself: ids below 0x27 run FieldWaza
        // with the item's move (the pack's test has no lower bound, so CANCEL reaches FieldWaza with no move, which does
        // nothing), 0x70 opens the move reminder, 0x71 the name rater.
        public static void patchFieldWaza(PokemonWindow window, int selectIndex, PokemonPartyItem partyItem, PokemonParam pokemonParam, ContextMenuItem.Param item)
        {
            if ((int)item.menuId < 0x27)
                window.Lumi_FieldWaza((WazaNo)item.messageIndex, partyItem, selectIndex);
            if ((int)item.menuId == MoveReminderMenuId)
                patchPokemonSwap(pokemonParam);
            else if ((int)item.menuId == NameRaterMenuId)
                nameRater(pokemonParam, item);
        }
    }
}
#endif
