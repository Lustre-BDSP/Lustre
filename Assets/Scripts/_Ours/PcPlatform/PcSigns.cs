#if !SWITCH
// Small signs and numbers on the game's own screens, each an option and off by default:
// - in battle, behind the name on the HP plate: the game's shiny sign and the Alpha sign (m263, BUIStatusWindow.Apply);
// - in the Boxes, on the icon: the Alpha sign at the top right; a shiny one's icon has its own sparkle at the top left (BoxItem.Setup, PokemonIcon.Copy);
// - on the summary's page of the stats: IV and EV as numbers in its second view (X), where the game shows the two charts without any.
using Dpr.Battle.View;
using Dpr.Battle.View.UI;
using Dpr.UI;
using Pml.PokePara;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PcPlatform
{
    public static class PcSigns
    {
        public const string BattleKey = "signs.battle", BoxKey = "signs.box", StatsKey = "eviv.summary";
        const string ShinyName = "LustreShinySign", AlphaName = "LustreAlphaSign", NumbersName = "LustreIvEv";

        static Sprite Shiny() => UIManager.Instance?.GetAtlasSprite(SpriteAtlasID.SHAREDUI, "box_icon_shiny_01");

        // ---- battle ----------------------------------------------------------------------------------------------------------------

        /// <summary>BUIStatusWindow.Apply (exit): the plate shows this Pokemon now. What is shown is who it looks like: a disguised one (Illusion) has the
        /// signs of the one whose name and model it has.</summary>
        public static void Plate(BUIStatusWindow w, Dpr.Battle.Logic.BTL_POKEPARAM param)
        {
            var sex = w._sexImage;
            if (sex == null || w._nameText == null) return;
            var line = sex.transform.parent as RectTransform;
            bool shiny = false, alpha = false;
            if (param != null && PcGameOptions.On(BattleKey))
            {
                var all = BattleViewCore.Instance?.ViewSystem?.GetBattleContainer();
                var seen = (all?.GetViewSrcPokeParam(param.GetID()) ?? param).GetSrcData();
                shiny = seen != null && seen.IsRare();
                alpha = PcAlphas.Shown(seen);
            }
            var first = Sign(line, ShinyName, shiny ? Shiny() : null, shiny);
            var second = Sign(line, AlphaName, alpha ? PcAlphas.Icon() : null, alpha);
            int n = (first != null ? 1 : 0) + (second != null ? 1 : 0);
            if (n == 0) { Tab(line, false, 0f, 0f, 0f, 0f); return; }

            // behind the name and the sex, in front of the level; the line is as wide as the name
            LayoutRebuilder.ForceRebuildLayoutImmediate(line);
            var own = sex.rectTransform;
            float from = own.anchoredPosition.x + (sex.gameObject.activeSelf ? 1f - own.pivot.x : -own.pivot.x) * own.rect.width + 2f;
            float height = own.anchoredPosition.y + (.5f - own.pivot.y) * own.rect.height;
            float room = Mathf.Min(LevelLeft(w, line), BadgeLeft(w, line)) - line.rect.xMax - from - 2f;
            float size = Mathf.Min(PlateSize, room / n - 1f);
            bool column = size < PlateSmallest && n == 2 && room >= PlateSmallest, above = size < PlateSmallest && !column;
            if (column) size = Mathf.Min(room, PlateStacked);       // (one over the other)
            if (above)      // (a name so long that the level follows at once: on a tab on the plate's upper edge, over the start of the name)
            {
                size = PlateSize * .8f;
                from = -line.rect.width;
                var window = w._windowImage.rectTransform;
                float edge = line.InverseTransformPoint(window.TransformPoint(new Vector3(0f, window.rect.yMax))).y - line.rect.center.y;
                height = edge + size * .5f - 5f;       // (the picture of the plate has an empty edge)
            }
            Tab(line, above, from - 3f, height, n * (size + 2f) + 5f, size + 3f);
            foreach (var at in new[] { first, second })
            {
                if (at == null) continue;
                at.SetAsLastSibling();
                at.anchorMin = at.anchorMax = new Vector2(1f, .5f);
                at.pivot = new Vector2(0f, .5f);
                // (the sparkle has empty edges, the medal has none)
                float drawn = at == second ? size * .86f : size;
                at.sizeDelta = new Vector2(drawn, drawn);
                at.anchoredPosition = new Vector2(from + (size - drawn) * .5f, height + (!column ? 0f : at == first ? size * .5f : -size * .5f));
                // (the sprite is white: red, as on the summary, on the light plates of Brilliant Diamond and Shining Pearl)
                if (at == first) at.GetComponent<Image>().color = !above && w._nameText.color.grayscale < .5f ? new Color(.93f, .2f, .25f) : Color.white;
                if (!column) from += size + (above ? 2f : 1f);
            }
            PcTest.Probe(above ? "sign_plate_above" : column ? "sign_plate_column" : "sign_plate_row");
            if (shiny) PcTest.Probe("sign_plate_shiny");
            if (alpha) PcTest.Probe("sign_plate_alpha");
        }

        const float PlateSize = 24f, PlateSmallest = 15f, PlateStacked = 18f;
        const string TabName = "LustreSignTab";

        static void Tab(RectTransform line, bool show, float x, float y, float width, float height)
        {
            var at = line.Find(TabName) as RectTransform;
            if (at == null)
            {
                if (!show) return;
                var go = new GameObject(TabName, typeof(RectTransform)) { layer = line.gameObject.layer };
                at = (RectTransform)go.transform;
                at.SetParent(line, false);
                go.AddComponent<LayoutElement>().ignoreLayout = true;
                var made = go.AddComponent<Image>();
                made.color = new Color(.13f, .14f, .15f, .85f);
                made.raycastTarget = false;
            }
            at.gameObject.SetActive(show);
            at.anchorMin = at.anchorMax = new Vector2(1f, .5f);
            at.pivot = new Vector2(0f, .5f);
            at.sizeDelta = new Vector2(width, height);
            at.anchoredPosition = new Vector2(x, y);
        }

        /// <summary>Where the sign of a status begins, which comes and goes over the level. Its place counts all the time: the signs stay where they are.</summary>
        static float BadgeLeft(BUIStatusWindow w, RectTransform line)
        {
            var badge = w._condPanel != null && w._condPanel._image != null ? w._condPanel._image.rectTransform : null;
            return badge == null ? float.MaxValue : line.InverseTransformPoint(badge.TransformPoint(new Vector3(badge.rect.xMin, 0f))).x;
        }

        /// <summary>Where the level's first letter begins, in the line's own coordinates.</summary>
        static float LevelLeft(BUIStatusWindow w, RectTransform line)
        {
            var text = w._lvText;
            if (text == null || !text.isActiveAndEnabled) text = w._lvValueText;
            if (text == null || !text.isActiveAndEnabled) return float.MaxValue;
            var box = text.rectTransform;
            float width = Mathf.Min(text.preferredWidth, box.rect.width);
            float x = text.horizontalAlignment == HorizontalAlignmentOptions.Right ? box.rect.xMax - width
                : text.horizontalAlignment == HorizontalAlignmentOptions.Center ? box.rect.center.x - width * .5f : box.rect.xMin;
            return line.InverseTransformPoint(box.TransformPoint(new Vector3(x, 0f))).x;
        }

        // ---- the Boxes --------------------------------------------------------------------------------------------------------------

        /// <summary>BoxItem.Setup (end): a place of a Box, of the party beside it or of a battle team.</summary>
        public static void Box(BoxItem item)
        {
            if (item._root == null) return;
            var p = item.pokemonParam;
            Boxed(item._root, p != null && PcGameOptions.On(BoxKey) && PcAlphas.Shown(p) && !p.IsEgg(EggCheckType.BOTH_EGG));
        }

        /// <summary>PokemonIcon.Copy (exit): the icons the hand carries are copies.</summary>
        public static void Copied(PokemonIcon icon, PokemonIcon from)
        {
            var sign = from?.monsIcon != null ? from.monsIcon.transform.Find(AlphaName) : null;
            Boxed(icon, sign != null && sign.gameObject.activeSelf);
        }

        static void Boxed(PokemonIcon icon, bool alpha)
        {
            if (icon.monsIcon == null) return;
            var at = Sign(icon.monsIcon.rectTransform, AlphaName, alpha ? PcAlphas.Icon() : null, alpha);
            if (at == null) return;
            at.anchorMin = at.anchorMax = at.pivot = Vector2.one;
            float size = icon.monsIcon.rectTransform.rect.height * .28f;
            at.sizeDelta = new Vector2(size, size);
            at.anchoredPosition = new Vector2(-2f, -4f);
            if (!at.TryGetComponent<Fades>(out var fades)) fades = at.gameObject.AddComponent<Fades>();
            fades.With = icon.monsIcon;
            PcTest.Probe("sign_box_alpha");
        }

        /// <summary>The game fades an icon that is held, or that a search passed over; the sign on it does the same.</summary>
        sealed class Fades : MonoBehaviour
        {
            internal Image With;
            Image own;
            void LateUpdate()
            {
                if (With == null) return;
                if (own == null) own = GetComponent<Image>();
                if (own.color.a != With.color.a) own.color = new Color(1f, 1f, 1f, With.color.a);
            }
        }

        // ---- the summary's stats ----------------------------------------------------------------------------------------------------

        /// <summary>PokemonStatusPanelAbility.SelectRaderChartIndex (exit): another view, or another Pokemon. Written as the Box does with "IVs and EVs in the
        /// Box": "HT" for a stat with Hyper Training.</summary>
        public static void Stats(PokemonStatusPanelAbility panel)
        {
            var p = panel._pokemonParam;
            bool show = panel._selectRaderChartIndex == 1 && p != null && PcGameOptions.On(StatsKey);
            var items = panel._chartItems;
            for (int i = 0; i < items.Length && i < (int)PowerID.NUM; i++)
            {
                var text = Text(items[i].text, show);
                if (!show || text == null) continue;
                var power = panel._powerIdMap[i];
                text.text = (p.IsTrainingDone(power) ? "HT" : p.GetTalentPower(power).ToString()) + " / " + p.GetEffortPower(power);
            }
            // what the two numbers are: at the top, over the stat at the left
            var legend = Text(items[0].name, show);
            if (!show || legend == null) return;
            legend.text = PcStartMenuWords.W("IV / EV");
            var top = items[0].name.transform;
            var left = top;
            foreach (var item in items) if (item.name.transform.position.x < left.position.x) left = item.name.transform;
            legend.transform.position = new Vector3(left.position.x, top.position.y, top.position.z);
            PcTest.Probe("stats_ivev");
        }

        /// <summary>A text like that one, in its place and of its look, with our own words.</summary>
        static UIText Text(UIText like, bool make)
        {
            if (like == null) return null;
            string name = NumbersName + like.name;
            var at = like.transform.parent.Find(name);
            if (at == null)
            {
                if (!make) return null;
                var made = Object.Instantiate(like, like.transform.parent);
                made.name = name;
                made.useMessage = false;
                for (int i = made.transform.childCount - 1; i >= 0; i--)        // (a stat's number hangs under its name)
                {
                    made.transform.GetChild(i).gameObject.SetActive(false);
                    Object.Destroy(made.transform.GetChild(i).gameObject);
                }
                at = made.transform;
            }
            at.gameObject.SetActive(make);
            return at.GetComponent<UIText>();
        }

        // ---- shared -----------------------------------------------------------------------------------------------------------------

        /// <summary>The sign of that name under this one, made when it is first needed; null while it does not show.</summary>
        static RectTransform Sign(RectTransform under, string name, Sprite picture, bool show)
        {
            var at = under.Find(name) as RectTransform;
            if (!show || picture == null)
            {
                if (at != null) at.gameObject.SetActive(false);
                return null;
            }
            if (at == null)
            {
                var go = new GameObject(name, typeof(RectTransform)) { layer = under.gameObject.layer };
                at = (RectTransform)go.transform;
                at.SetParent(under, false);
                go.AddComponent<LayoutElement>().ignoreLayout = true;
                var made = go.AddComponent<Image>();
                made.raycastTarget = false;
                made.preserveAspect = true;
            }
            at.GetComponent<Image>().sprite = picture;
            at.gameObject.SetActive(true);
            return at;
        }
    }
}
#endif
