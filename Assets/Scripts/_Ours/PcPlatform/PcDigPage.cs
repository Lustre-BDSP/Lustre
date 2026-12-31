#if !SWITCH
// PC platform layer: the Underground's wall-digging page (DigFossilController) by mouse and touch and on a screen wider than 16:9.
//
// The page takes a tap on the wall, on the hammer and on the pickaxe itself, but compares the screen's pixels with places in its 1280x720
// picture: above 720p, or with bands beside the picture, a tap met another place or none. Point gives the tap's place in that picture.
// Its wall and timbers are pictures that end at the Switch's screen edge: their outermost part goes on from there, mirrored piece by piece.
// Called by DigFossilController.OnUpdate (tools/editlayer/cleanroom/src/b4), every frame of the page.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PcPlatform
{
    public static class PcDigPage
    {
        static Component page;
        static RectTransform root;                  // 1280x720, its origin at the upper left
        static Camera eye;
        static readonly List<RawImage> pieces = new List<RawImage>();
        static int count;                           // pieces to each side now
        static (int, int) drawnFor;

        const float Piece = 96f;                    // of the frame's pictures (the bare stones beside the timbers)

        /// <summary>The digging page is open: the pointer is its own, not the field's.</summary>
        public static bool Open => page != null && page.gameObject.activeInHierarchy;

        /// <summary>The left button or the pointer finger went down in this frame (not a finger on one of the touch controls' buttons).</summary>
        public static bool Pressed => PcMouseTouch.touchCount > 0 && PcMouseTouch.GetTouch(0).phase == TouchPhase.Began;

        /// <summary>A screen point in the page's units, from the upper left corner of its picture, y down negative.</summary>
        public static Vector2 Point(Vector2 screen)
        {
            if (Open && root != null && eye != null && RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screen, eye, out var at))
                return at;
            return new Vector2(screen.x, screen.y - Screen.height);
        }

        public static void Keep(Component controller)
        {
            if (page != controller)
            {
                page = controller;
                pieces.Clear();
                count = 0;
                root = controller.transform.Find("UIRoot/UICanvas/Root") as RectTransform;
                var camera = controller.transform.Find("CameraRoot/Main Camera");
                eye = camera != null ? camera.GetComponent<Camera>() : null;
                // (the fade to black covers the sides too)
                var fade = controller.transform.Find("Fade/OverUIFade/Image");
                if (fade != null)
                    fade.localScale = new Vector3(4f, fade.localScale.y, 1f);
            }
            if (root == null || eye == null)
                return;
            // the page's units beside its picture
            Vector3 left = eye.WorldToScreenPoint(root.TransformPoint(Vector3.zero)), right = eye.WorldToScreenPoint(root.TransformPoint(new Vector3(1280f, 0f, 0f)));
            float unit = (right.x - left.x) / 1280f, side = unit > 0f ? Mathf.Max(left.x, Screen.width - right.x) / unit : 0f;
            int want = side < 1f ? 0 : Mathf.Min(16, Mathf.CeilToInt((side + 32f) / Piece));     // (32: the page shakes)
            // (never fewer on the same screen: the page shakes at every hit)
            if (want == count || want < count && drawnFor == (Screen.width, Screen.height))
                return;
            drawnFor = (Screen.width, Screen.height);
            count = want;
            foreach (var piece in pieces)
                if (piece != null)
                    Object.Destroy(piece.gameObject);
            pieces.Clear();
            GoOn("UIRoot/FrameCanvas/Root/left", true, false);
            GoOn("UIRoot/FrameCanvas/Root/right", false, true);
            GoOn("UIRoot/FrameCanvas/Root/top", true, true);
            GoOn("ResultBg", true, true, 72f);            // (a wider part would show the tip of its hammer again)
            GoOn("ResultBg/ResultStones", true, true, 72f);
        }

        // the outermost part of a picture again and again beside it, every second one mirrored back
        static void GoOn(string path, bool left, bool right, float size = Piece)
        {
            var part = page.transform.Find(path);
            var image = part != null ? part.GetComponent<Image>() : null;
            var sprite = image != null ? image.overrideSprite : null;
            if (sprite == null || image.type != Image.Type.Simple)
                return;
            Vector4 uv = UnityEngine.Sprites.DataUtility.GetOuterUV(sprite);
            float width = image.rectTransform.rect.width, share = (uv.z - uv.x) * size / width;
            for (int side = 0; side < 2; side++)
                for (int i = 0; i * size < count * Piece && (side == 0 ? left : right); i++)
                {
                    var go = new GameObject("PcGoesOn", typeof(RectTransform));
                    go.layer = part.gameObject.layer;
                    var piece = go.AddComponent<RawImage>();
                    piece.raycastTarget = piece.maskable = false;
                    piece.texture = sprite.texture;
                    piece.material = image.material;
                    piece.color = image.color;
                    // (from the picture's edge outwards: mirrored, as it is, mirrored ...)
                    bool mirrored = i % 2 == 0;
                    float edge = side == 0 ? uv.x : uv.z, inner = side == 0 ? uv.x + share : uv.z - share;
                    bool edgeLeft = side == 0 ? !mirrored : mirrored;
                    piece.uvRect = edgeLeft ? new Rect(edge, uv.y, inner - edge, uv.w - uv.y) : new Rect(inner, uv.y, edge - inner, uv.w - uv.y);
                    var rt = piece.rectTransform;
                    rt.SetParent(part, false);
                    rt.SetSiblingIndex(0);
                    rt.anchorMin = new Vector2(side, 0f);
                    rt.anchorMax = new Vector2(side, 1f);
                    rt.pivot = new Vector2(1 - side, 0.5f);
                    rt.sizeDelta = new Vector2(size, 0f);
                    rt.anchoredPosition = new Vector2(side == 0 ? -i * size : i * size, 0f);
                    pieces.Add(piece);
                }
        }
    }
}
#endif
