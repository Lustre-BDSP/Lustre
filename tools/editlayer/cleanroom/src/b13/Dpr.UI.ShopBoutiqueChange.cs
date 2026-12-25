// Clean-room implementation of Dpr.UI.ShopBoutiqueChange.SetupBoutiqueItemParams(List<ShopBoutiqueItemItem.Param>), written
// only from the clean-room batch 13 spec and its interface.
// Whole-method replacement. Ours: the Luminescent branch first (#if !SWITCH).

namespace Dpr.UI
{
    public partial class ShopBoutiqueChange
    {
        /// <summary>Fills <paramref name="itemParams"/> with the outfits the player may change into; returns the worn one's index (or 0).</summary>
        public static int SetupBoutiqueItemParams(global::System.Collections.Generic.List<global::Dpr.UI.ShopBoutiqueItemItem.Param> itemParams)
        {
#if !SWITCH
            // OURS: Luminescent's own outfit list (no clearing, no table walk).
            if (global::Lumi.LumiMode.On)
            {
                return global::Lumi.ItemsUI.Dpr_UI_ShopBoutiqueChange_SetupBoutiqueItemParams(itemParams);
            }
#endif
            itemParams.Clear();

            global::XLSXContent.CharacterDressData.SheetData[] dresses = global::GameData.DataManager.CharacterDressData.Data;
            bool playerSex = global::PlayerWork.playerSex;
            int selectedIndex = 0;

            // No null guard on the table or its entries (shipped).
            foreach (global::XLSXContent.CharacterDressData.SheetData dress in dresses)
            {
                int dressId = dress.Index;
                if (IsMaleDress(dressId) != playerSex)
                {
                    continue;
                }

                bool offered;
                switch ((DressType)(dressId % 100)) // C# remainder: negative ids give negative kinds -> default case
                {
                    case DressType.Default:
                        offered = true;
                        break;
                    case DressType.Contest:
                    case DressType.Bicycle:
                        offered = false;
                        break;
                    case DressType.Platinum:
                        offered = global::FlagWork.GetFlag(global::Dpr.EvScript.EvWork.FLAG_INDEX.FE_STAYLE_003);
                        break;
                    case DressType.Summer:
                        offered = global::PlayerWork.playerData.mystatus.dp_clear;
                        break;
                    default:
                        {
                            global::XLSXContent.ShopTable.SheetBoutiqueShop shopRow = global::GameData.DataManager.GetBoutiqueShopData(dressId);
                            offered = shopRow == null || global::FlagWork.GetFlag(shopRow.DressGet);
                        }
                        break;
                }

                if (!offered)
                {
                    continue;
                }

                global::Dpr.UI.ShopBoutiqueItemItem.Param param = new global::Dpr.UI.ShopBoutiqueItemItem.Param();
                param.dressData = dress;
                itemParams.Add(param);

                // Last matching entry wins (shipped).
                if (global::PlayerWork.playerFashion == dress.Index)
                {
                    selectedIndex = itemParams.Count - 1;
                }
            }

            return selectedIndex;
        }
    }
}
