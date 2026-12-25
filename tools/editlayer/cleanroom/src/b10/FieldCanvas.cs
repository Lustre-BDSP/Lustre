// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of FieldCanvas._deleteBalloon(Balloon, bool) with its local function and fade-completion lambda,
// written only from the clean-room batch 10 spec and its interface.

public partial class FieldCanvas
{
    /// <summary>
    /// Hides the balloon stored at <paramref name=balloon/>'s Index (at once, or after a 0.1 s fade), or every balloon at
    /// once when <paramref name=balloon/> is null.
    /// </summary>
    private void _deleteBalloon(global::Balloon balloon, bool isDirect = false)
    {
        if (balloon != null)
        {
            // The array's balloon at that Index is the one reset (not necessarily the object passed in).
            global::Balloon bln = _balloonArray[balloon.Index];
            if (isDirect)
            {
                ClearBalloon(bln);
            }
            else
            {
                global::DG.Tweening.Tweener tweener = bln.Fade(0f, 0.1f);
                global::DG.Tweening.TweenSettingsExtensions.OnComplete(
                    tweener, new global::DG.Tweening.TweenCallback(() => ClearBalloon(bln)));
            }
        }
        else
        {
            // The array field is read again for every step.
            for (int i = 0; i < _balloonArray.Length; i++)
            {
                ClearBalloon(_balloonArray[i]);
            }
        }

        void ClearBalloon(global::Balloon balloon_)
        {
            balloon_.Target = null;
            balloon_.isBusy = false;
            balloon_.parent.SetActive(false);
            balloon_.Time = 0f;
            balloon_.MyRectTra.anchoredPosition = (global::UnityEngine.Vector2)global::UnityEngine.Vector3.zero;
            balloon_.StopHostEmoAnimation();
        }
    }
}
