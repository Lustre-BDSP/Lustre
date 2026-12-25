// Clean-room implementation of Dpr.UI.UIManager.ClearAtlasSprites() and .GetDistributionDatas(bool), written only from
// the clean-room batch 8 spec, the clean-room batch 8 spec and
// its interface. The ClearAtlasSprites predicate is an inline lambda (the compiler makes
// <>c__DisplayClass123_0).

using System.Linq;

namespace Dpr.UI
{
    public partial class UIManager
    {
        /// <summary>Removes cached sprites whose atlas id is no longer registered in _spriteAtlasParams.</summary>
        public void ClearAtlasSprites()
        {
            global::Dpr.UI.UIManager.AtlasSpriteKey[] keys = _atlasSpriteDict.Keys.ToArray(); // snapshot before removing
            foreach (global::Dpr.UI.UIManager.AtlasSpriteKey key in keys)
            {
                global::Dpr.UI.UIManager.SpriteAtlasParam registered =
                    _spriteAtlasParams.FirstOrDefault(x => x.spriteAtlasId == key.spriteAtlasId);
                if (registered == null)
                {
                    _atlasSpriteDict.Remove(key);
                }
            }
        }

        /// <summary>One of the four version-specific distribution sheets (Diamond only for DPR_B; the stored array itself).</summary>
        public global::XLSXContent.SheetDistributionTable[] GetDistributionDatas(bool isField = true)
        {
            bool isDiamond = global::PlayerWork.cassetVersion == global::CassetVersion.DPR_B;
            if (isField)
            {
                if (isDiamond)
                {
                    return _mdDistribution.Diamond_FieldTable;
                }
                return _mdDistribution.Pearl_FieldTable;
            }
            if (isDiamond)
            {
                return _mdDistribution.Diamond_DungeonTable;
            }
            return _mdDistribution.Pearl_DungeonTable;
        }
    }
}
