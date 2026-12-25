// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of Balloon.PlayAnimation(int, SpriteAtlas), written only from
// the clean-room batch 13 spec and its interface (Balloon and the types it calls).
// Whole-method replacement. Ours: the icon lookup goes through PcPlatform.PcAtlas (#if !SWITCH).

public partial class Balloon
{
    /// <summary>Shows emote <paramref name=type/>: icon, frame, fade-in and the emote's own animation.</summary>
    public void PlayAnimation(int type, global::UnityEngine.U2D.SpriteAtlas atlas)
    {
        // Set first; an out-of-range type throws IndexOutOfRangeException on the next line (shipped, not caught).
        this.type = type;
        string iconName = IconName[type];

        // Icon sprite under its plain name, else multiple-sprite frame 0.
#if !SWITCH
        global::UnityEngine.Sprite sprite = global::PcPlatform.PcAtlas.GetSprite(atlas, iconName); // OURS
#else
        global::UnityEngine.Sprite sprite = atlas.GetSprite(iconName);
#endif
        if (sprite == null)
        {
            sprite = GetMultipleSprite(atlas, 0);
        }

        // Stop running emote tweens (not completed), then drop the list.
        if (tweens != null)
        {
            foreach (global::DG.Tweening.Tween tween in tweens)
            {
                if (tween != null)
                {
                    global::DG.Tweening.TweenExtensions.Kill(tween, false);
                }
            }
            tweens = null;
        }

        // Frame on, mark reset.
        BlnImg.enabled = true;
        MarkImg.sprite = sprite;
        MarkImg.SetNativeSize();
        MarkImg.color = global::UnityEngine.Color.white;
        MarkImg.rectTransform.localScale = global::UnityEngine.Vector3.one;
        MarkImg.rectTransform.anchoredPosition = new global::UnityEngine.Vector2(0f, 5f);

        // Fade-in of frame then mark (tweens not kept).
        global::Dpr.SubContents.GraphicExtensions.SetAlpha(BlnImg, 0f);
        global::DG.Tweening.DOTweenModuleUI.DOFade(BlnImg, 1f, 0.1f);
        global::Dpr.SubContents.GraphicExtensions.SetAlpha(MarkImg, 0f);
        global::DG.Tweening.DOTweenModuleUI.DOFade(MarkImg, 1f, 0.1f);

        // Balloon frame.
        switch (type)
        {
            case 0:
            case 1:
            case 7:
            case 15:
            case 16:
            case 17:
            case 18:
            case 21:
                SetFukidashiImg(atlas, 1);
                break;
            case 9:
                SetFukidashiImg(atlas, global::PlayerWork.zoneID == global::ZoneID.UNION01 ? 2 : 3);
                break;
            case 12:
                SetFukidashiImg(atlas, 3);
                break;
            default:
                if (type < 15)
                {
                    SetFukidashiImg(atlas, 2);
                }
                else
                {
                    SetFukidashiImg(atlas, 4);
                    MarkImg.rectTransform.anchoredPosition = new global::UnityEngine.Vector2(0f, 8f);
                }
                break;
        }

        // Emote animation (returned tweens ignored); 15 to 29 have none.
        switch (type)
        {
            case 0: Exclamation(); break;
            case 1: ExclamationDouble(); break;
            case 2: Heart(); break;
            case 3: MusicalNote(); break;
            case 4: MusicalNoteDouble(); break;
            case 5: Notice(); break;
            case 6: Panic(); break;
            case 7: Question(); break;
            case 8: Sad(); break;
            case 9: Silent(atlas); break;
            case 10: Sleepy(atlas); break;
            case 11: Sparkle(atlas); break;
            case 12: Stress(atlas); break;
            case 13:
            case 14:
                Kutibue(atlas);
                break;
        }
    }
}
