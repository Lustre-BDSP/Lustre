namespace Dpr.UI
{
    public partial class TownmapFacility
    {
        /// <summary>Shows what is known about the place under the cursor.</summary>
        public void Setup(global::Dpr.UI.Townmap.Cell cell)
        {
            // A town keeps its description to itself until the player has been there.
            bool showName = global::Dpr.UI.Townmap.Cell.UseData(cell) && cell.IsView();
            bool showInfo = showName && cell.IsArrive();

            _name.gameObject.SetActive(showName);
            _infoRoot.gameObject.SetActive(showInfo);
            _imageEmpty.gameObject.SetActive(!showInfo);

            if (showName)
            {
                _name.SetupMessage(null, cell.data.TownMapName);
            }

            if (showInfo)
            {
                SetupGuideTexts(cell.data);
                SetupFacilityItems(cell.data);
            }
        }

        private void SetupGuideTexts(global::XLSXContent.TownMapTable.SheetData row)
        {
            _infoTexts[0].SetupMessage(null, row.GuideText1);

            bool showSecond = row.GuideText2 != null && IsRowFlagSet(row.AddGuideFlag);
            _infoTexts[1].gameObject.SetActive(showSecond);
            if (showSecond)
            {
                _infoTexts[1].SetupMessage(null, row.GuideText2);
            }
        }

        private void SetupFacilityItems(global::XLSXContent.TownMapTable.SheetData row)
        {
            string[] labels =
            {
                row.Facility00, row.Facility01, row.Facility02, row.Facility03,
                row.Facility04, row.Facility05, row.Facility06,
            };

            // One entry can change with the story. It does not appear where there was none.
            int changed = row.ChangFacilityNo;
            if (changed >= 0 && changed < labels.Length && !string.IsNullOrEmpty(labels[changed]) && IsRowFlagSet(row.ChangFacilityFlag))
            {
                labels[changed] = row.FacilitySP;
            }

            // Items made here stay for the next place. All seven are made at once,
            // so that the position of an item is always the number of its label.
            global::Dpr.UI.TownmapFacilityItem[] items = _facilityContent.GetComponentsInChildren<global::Dpr.UI.TownmapFacilityItem>(true);
            bool anyShown = false;
            for (int i = 0; i < labels.Length; i++)
            {
                global::Dpr.UI.TownmapFacilityItem item = i < items.Length
                    ? items[i]
                    : global::UnityEngine.Object.Instantiate(_facilityItemPrefab, _facilityContent, false);

                bool show = !string.IsNullOrEmpty(labels[i]);
                item.gameObject.SetActive(show);
                if (show)
                {
                    item.Setup(labels[i]);
                    anyShown = true;
                }
            }

            _facilityBg.gameObject.SetActive(anyShown);
        }

        // Rows use SYSFLAG_END and above for "no flag"; those must not be looked up.
        private static bool IsRowFlagSet(global::Dpr.EvScript.EvWork.SYSFLAG_INDEX flag)
        {
            return flag < global::Dpr.EvScript.EvWork.SYSFLAG_INDEX.SYSFLAG_END && global::FlagWork.GetSysFlag(flag);
        }
    }
}
