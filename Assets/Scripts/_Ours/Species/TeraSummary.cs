#if !SWITCH
// National Dex: a Pokemon's own Tera type on the first page of its summary, as the games' symbol of it at the end of the row with its types (m278). Only while
// Terastallization stands on "Each Pokemon's own".
using Dpr.UI;
using PcPlatform;
using Pml.PokePara;
using UnityEngine;
using UnityEngine.UI;

namespace NatDex
{
    public static class TeraSummary
    {
        const string Mark = "LustreTeraType";

        /// <summary>PokemonStatusPanelBasicInfo.Setup, after it: the same panel shows one Pokemon after the other.</summary>
        public static void Show(TypePanel[] types, PokemonParam p)
        {
            if (types == null || types.Length < 2 || types[1] == null) return;
            var plate = (RectTransform)types[1].transform;
            var mark = plate.parent.Find(Mark) as RectTransform;
            var picture = Picture(p);
            if (picture == null) { if (mark != null) mark.gameObject.SetActive(false); return; }
            if (mark == null)
            {
                var go = new GameObject(Mark, typeof(RectTransform)) { layer = plate.gameObject.layer };
                mark = (RectTransform)go.transform;
                mark.SetParent(plate.parent, false);
                go.AddComponent<LayoutElement>().ignoreLayout = true;
                var image = go.AddComponent<Image>();
                image.raycastTarget = false;
                image.preserveAspect = true;
            }
            float size = plate.rect.height * 1.35f;
            mark.anchorMin = mark.anchorMax = plate.anchorMin;
            mark.pivot = new Vector2(.5f, .5f);
            mark.sizeDelta = new Vector2(size, size);
            // (behind the place of the second plate, whether there is one or not)
            var first = (RectTransform)types[0].transform;
            float step = Mathf.Abs(plate.localPosition.x - first.localPosition.x);
            if (step < 1f) step = plate.rect.width * 1.08f;
            mark.localPosition = new Vector3(first.localPosition.x + first.rect.xMax + step + size * .62f, first.localPosition.y + first.rect.center.y, first.localPosition.z);
            mark.GetComponent<Image>().sprite = picture;
            mark.gameObject.SetActive(true);
            PcTest.Probe("tera_summary_" + TeraTypes.Of(p));
        }

        static Sprite Picture(PokemonParam p)
        {
            int type = TeraTypes.On ? TeraTypes.Of(p) : -1;
            return type < 0 ? null : NatDexIcons.Get("gimmick_tera_type_" + (type == TeraBattle.Stellar ? 18 : type).ToString("00"));
        }
    }
}
#endif
