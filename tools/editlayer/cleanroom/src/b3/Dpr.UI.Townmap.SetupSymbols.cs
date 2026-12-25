using System.Collections.Generic;

namespace Dpr.UI
{
    public partial class Townmap
    {
        /// <summary>Makes the pictures of towns and special places look as far as the player has got.</summary>
        protected void SetupSymbols()
        {
            // A town's cells all give the same answers, so any one of them can speak for its symbol.
            var cellBySymbolName = new Dictionary<string, global::Dpr.UI.Townmap.Cell>();
            foreach (var cell in _cells)
            {
                if (cell?.data != null && !string.IsNullOrEmpty(cell.data.SymbolName))
                {
                    cellBySymbolName[cell.data.SymbolName] = cell;
                }
            }

            // Symbols that are switched off are wanted too: they may have become known.
            foreach (var symbol in _symbolRoot.GetComponentsInChildren<global::Dpr.UI.TownmapSymbol>(true))
            {
                // Own materials before any greying, which would change the shared ones for everybody.
                _duplicates.Add(global::Dpr.UI.UIManager.DuplicateImageMaterials(symbol.transform));

                if (cellBySymbolName.TryGetValue(symbol.gameObject.name, out var place))
                {
                    symbol.gameObject.SetActive(place.IsView());
                    global::Dpr.UI.UIManager.Instance.Grayscale(symbol.transform, place.IsArrive() ? 0f : 1f);
                }
            }
        }
    }
}
