// Clean-room implementation of LayoutWatchObserver.IsReady(), written only from
// the clean-room batch 10 spec and its interface.

public partial class LayoutWatchObserver
{
    /// <summary>A cell can be measured once its RectTransform has a non-zero size and the text's font face is set up.</summary>
    public override bool IsReady()
    {
        // No null guards on the RectTransform, _contentText or its font (shipped).
        global::UnityEngine.RectTransform rectTransform = GetComponent<global::UnityEngine.RectTransform>();
        global::UnityEngine.Vector2 size = rectTransform.sizeDelta;
        if (size.x == 0f || size.y == 0f)
        {
            return false;
        }

        // faceInfo is a struct copy; only its scale is read.
        if (_contentText.font.faceInfo.scale == 0f)
        {
            // Setting a text makes TextMeshPro initialise the font; not ready yet in this call.
            _contentText.text = " ";
            return false;
        }

        return true;
    }
}
