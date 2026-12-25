// Clean-room implementation (pilot 2, batch 4). Written from specs/Dpr.UI.UICard.SetupCardImage.spec.md and
// interface/Dpr.UI.UICard.interface.md only.
using UnityEngine;

namespace Dpr.UI
{
    public partial class UICard
    {
        private void SetupCardImage(int rank)
        {
            int cardRank = rank + 1;

            // The title takes a TEXT argument, so the format's number padding does not apply.
            Sprite title = UIManager.Instance.GetAtlasSprite(SpriteAtlasID.COMMON_LANG,
                string.Format(TitleImageSpriteNameFormat, rank == 5 ? "02" : "01"));
            // Ours: the card sprites through our atlas helper.
            Sprite front = global::PcPlatform.PcAtlas.GetSprite(cardSpriteAtlas, string.Format(CardImageSpriteNameFormat, cardRank, "01"));
            Sprite cover1 = global::PcPlatform.PcAtlas.GetSprite(cardSpriteAtlas, string.Format(FrontCover1ImageSpriteNameFormat, cardRank));
            Sprite cover2 = global::PcPlatform.PcAtlas.GetSprite(cardSpriteAtlas, string.Format(FrontCover2ImageSpriteNameFormat, cardRank));
            cardFrontView.SetCardImageSprite(front, title, cover1, cover2);

            Sprite back = global::PcPlatform.PcAtlas.GetSprite(cardSpriteAtlas, string.Format(CardImageSpriteNameFormat, cardRank, "02"));
            cardBackView.SetCardImageSprite(back, title);
        }
    }
}
