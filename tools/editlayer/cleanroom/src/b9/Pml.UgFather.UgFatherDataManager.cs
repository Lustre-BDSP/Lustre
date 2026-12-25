namespace Pml.UgFather
{
    public partial class UgFatherDataManager
    {
        // What the window shows for one kind of pedestal: the sphere the trader pays with,
        // how many of it the player has and how many the trader pays. Empty when he does not take it.
        public global::Pml.UgFather.UgFatherDataManager.SellItemData CreatePedestalSellItemData(int ugItemId)
        {
            var sellItem = new global::Pml.UgFather.UgFatherDataManager.SellItemData();
            foreach (var trade in UGFSalePedestal)
            {
                if (trade.UgItemID != ugItemId)
                {
                    continue;
                }

                var sphere = global::UgItemWork.GetItemInfo(trade.ExchangeItemID);
                bool isDiamond = global::PlayerWork.cassetVersion == global::CassetVersion.DPR_B;
                sellItem.ugItemID = sphere.UgItemId;
                sellItem.haveCount = sphere.count;
                sellItem.price = isDiamond ? trade.DExchangeItem : trade.PExchangeItem;

                // The icon may arrive after the return; the window's object gets it then.
                global::Dpr.Item.UgItemInfo.LoadItemIcon(trade.ExchangeItemID, icon => sellItem.iconSpr = icon);
                break;
            }

            return sellItem;
        }

        // Draws the day's goods of one category and appends them to the window's list.
        private void LotUGFBuyDatasByCategory(in global::XLSXContent.UgFatherShopTable.SheetBuyBase[] datas, global::Pml.UgFather.UgFatherDataManager.UgItemCategory category, int randomSeed, int lotNum, byte priceRate, global::System.Collections.Generic.List<global::Dpr.UI.ShopUgExchangeItemItem.Param> itemList)
        {
            if (datas.Length < lotNum)
            {
                return;
            }

            var goods = DrawGoods(datas, randomSeed, lotNum);

            // Pedestals stay in the order they were drawn. No item is drawn twice, so the sort has no ties.
            if (category != global::Pml.UgFather.UgFatherDataManager.UgItemCategory.Pedestal)
            {
                goods.Sort((a, b) => a.UgItemID.CompareTo(b.UgItemID));
            }

            foreach (var row in goods)
            {
                var entry = CreateShopUgItemParam(row, priceRate);
                if (entry.unit > 1)
                {
                    entry.unitText = MakePiecesText(entry.unit);
                }

                itemList.Add(entry);
            }
        }

        // Weighted draw of up to maxCount different items. The seed alone decides the outcome:
        // the window is filled anew every time it opens and has to show the same goods all day.
        private static global::System.Collections.Generic.List<global::XLSXContent.UgFatherShopTable.SheetBuyBase> DrawGoods(global::XLSXContent.UgFatherShopTable.SheetBuyBase[] rows, int randomSeed, int maxCount)
        {
            // Array.Sort leaves equal weights in an order of its own, and the goods depend on it:
            // another sort, or a tie-break, would change them.
            global::System.Array.Sort(rows, (a, b) => a.lotteryrate.CompareTo(b.lotteryrate));

            var line = new global::System.Collections.Generic.List<global::XLSXContent.UgFatherShopTable.SheetBuyBase>(rows);
            var drawn = new global::System.Collections.Generic.List<global::XLSXContent.UgFatherShopTable.SheetBuyBase>();
            while (drawn.Count < maxCount)
            {
                int total = 0;
                foreach (var row in line)
                {
                    total += row.lotteryrate;
                }

                if (total <= 0)
                {
                    break;
                }

                // The product is meant to wrap around.
                int product = unchecked((drawn.Count + 1) * randomSeed);
                var hit = RowAt(line, global::System.Math.Abs(product % total));
                drawn.Add(hit);
                line.RemoveAll(row => row.UgItemID == hit.UgItemID);
            }

            return drawn;
        }

        // The row on whose stretch of the line the number falls; the number is below the sum of the weights.
        private static global::XLSXContent.UgFatherShopTable.SheetBuyBase RowAt(global::System.Collections.Generic.List<global::XLSXContent.UgFatherShopTable.SheetBuyBase> line, int number)
        {
            int index = 0;
            while (number >= line[index].lotteryrate)
            {
                number -= line[index].lotteryrate;
                index++;
            }

            return line[index];
        }

        // The text for goods sold several at a time.
        private static string MakePiecesText(int pieces)
        {
            // The number goes in first, the text is formatted with the words of the moment.
            global::Dpr.Message.MessageWordSetHelper.SetDigitWord(0, pieces);
            var messages = global::Dpr.Message.MessageManager.Instance.GetMsgFile(UNDER_GROUND_MSBT_NAME);
            return " " + messages.GetFormattedMessage(global::PcPlatform.PcGameText.Lit(18112));
        }
    }
}
