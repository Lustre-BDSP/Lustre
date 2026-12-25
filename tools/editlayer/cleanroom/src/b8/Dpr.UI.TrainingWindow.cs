namespace Dpr.UI
{
    public partial class TrainingWindow
    {
        // Opens the Hyper Training window for one Pokemon and one kind of Bottle Cap.
        public global::System.Collections.IEnumerator OpOpen(global::Dpr.UI.TrainingWindow.Param param, global::UIWindowID prevWindowId)
        {
            global::Audio.AudioManager.Instance.SetBgmEvent(global::AK.EVENTS.DUCKON_BGM, false);

            base.OnOpen(prevWindowId);

            _param = param;
            _isDoneTraining = false;

            ShowOwnedItem();
            SetupRows();

            // A Gold Bottle Cap trains everything, so there is nothing left to choose but Start.
            bool isGoldCap = param.itemNo == global::Pml.ItemNo.KINNOOUKAN;
            if (isGoldCap)
            {
                CheckAllEnabledStats();
            }

            SetSelectIndex(isGoldCap ? (int)global::Dpr.UI.TrainingWindow.ItemType.START : 0, true);

            yield return OpPlayOpenWindowAnimation(prevWindowId, null);

            global::SmartPoint.AssetAssistant.Sequencer.update += OnUpdate;
            _input.inputEnabled = true;
        }

        private void ShowOwnedItem()
        {
            var itemNo = _param.itemNo;
            int ownedCount = global::ItemWork.GetItemInfo((int)itemNo).count;

            _itemName.SetFormattedText(() => global::Dpr.Message.MessageWordSetHelper.SetItemWord(0, itemNo, 1), null, null);
            _itemNum.SetFormattedText(() => global::Dpr.Message.MessageWordSetHelper.SetDigitWord(0, ownedCount), null, null);

            // Nothing is ticked yet, so nothing is used up.
            _itemCount = ownedCount;
            _itemRemainCount = ownedCount;
            SetRemainItemNum(ownedCount);
        }

        private void SetupRows()
        {
            const uint BestTalentPower = 31;

            // Replaces the list's content, so rows of an earlier opening do not pile up.
            _contentRoot.GetComponentsInChildren(_items);

            for (int i = 0; i < _items.Count; i++)
            {
                var row = _items[i];
                row.Setup();
                row.index = i;

                if (i < (int)global::Dpr.UI.TrainingWindow.ItemType.START)
                {
                    row.Enable(_param.pokemonParam.GetTalentPower((global::Pml.PokePara.PowerID)i) < BestTalentPower);
                }
            }
        }

        private void CheckAllEnabledStats()
        {
            for (int i = 0; i < (int)global::Dpr.UI.TrainingWindow.ItemType.START; i++)
            {
                if (_items[i].isEnabled)
                {
                    CheckItem(_items[i]);
                }
            }
        }

        /// <summary>Flips one stat row's check, then refreshes the remaining-cap count and the Start row.</summary>
        private void CheckItem(global::Dpr.UI.TrainingItemBase itemBase)
        {
            global::Dpr.UI.TrainingItem item = itemBase as global::Dpr.UI.TrainingItem;
            item.Check(!item.IsCheck());

            int checkedCount = 0;
            for (int i = 0; i < (int)ItemType.START; i++)
            {
                if ((_items[i] as global::Dpr.UI.TrainingItem).IsCheck())
                {
                    checkedCount++;
                }
            }

            // Bottle Cap: one per checked row; any other item (Gold Bottle Cap): always 1 (shipped, even with none checked).
            int cost = _param.itemNo == global::Pml.ItemNo.GINNOOUKAN ? checkedCount : 1;
            _itemRemainCount = _itemCount - cost;
            SetRemainItemNum(_itemRemainCount);
            EnableStart(checkedCount > 0);
        }
    }
}
