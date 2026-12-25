#if !SWITCH
// Multiplayer stage 3: the other players on the Town Map.
//
// Every player sends its Town Map cell (MpWorld TCell: the cell the game itself marks this player at - Townmap's
// GetMapDataByPlayer: the zone + position, or indoors the saved town-map location), the host relays it to everyone. The
// map shows each other player with a copy of the game's own player icon in that player's outfit and colour (the dress's
// map_ico_player sprite; MpWardrobe.DressOf), its name under it - inert text (docs/MULTIPLAYER_SECURITY.md rule 6: cleaned
// by the session, rich text off). Players on one cell are fanned out a little; this player's own icon stays on top.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Udpr.Multiplayer
{
    public static class MpTownmap
    {
        const float RefreshEvery = 0.5f;

        sealed class Mark { public GameObject Go; public Dpr.UI.TownmapPlayerIcon Icon; public int Gen; public byte X = 0xFE, Y = 0xFE; }

        static Dpr.UI.Townmap map;
        static Dpr.UI.TownmapPlayerIcon own;
        static readonly Dictionary<byte, Mark> marks = new Dictionary<byte, Mark>();
        static float nextRefresh;

        static void Log(string s) { UnityEngine.Debug.Log("[MpTownmap] " + s); }

        /// <summary>How many other players the open map shows (PcTest).</summary>
        public static int Shown
        {
            get
            {
                int n = 0;
                if (map != null) foreach (var m in marks.Values) if (m.Go != null && m.Go.activeSelf) n++;
                return n;
            }
        }

        // ------------------------------------------------------------------ this player's cell

        /// <summary>The Town Map cell the game marks this player at (as Townmap.GetMapDataByPlayer + Setup find it).</summary>
        public static bool MyCell(out byte x, out byte y)
        {
            x = y = MpWorld.NoCell;
            var fm = FieldManager.Instance;
            var table = Dpr.UI.UIManager.Instance != null ? Dpr.UI.UIManager.Instance.townMapTable : null;
            if (fm == null || table == null || table.Data == null || EntityManager.activeFieldPlayer == null) return false;
            for (int pass = 0; pass < 2; pass++)
            {
                fm.GetTownMapPos(out var zone, out var pos, pass == 1);
                var grid = FieldObjectEntity.PositionToGrid(pos);
                var data = Find(table.Data, zone, grid);
                if (data == null) continue;
                int cx = (int)data.NowPosXZ.x, cy = (int)data.NowPosXZ.y;
                if (cx < 0 || cy < 0 || cx >= MpWorld.MapCellsX || cy >= MpWorld.MapCellsY) return false;
                x = (byte)cx; y = (byte)cy;
                return true;
            }
            return false;
        }

        // (Townmap.GetData: the row whose Index1, else Index2, else Index3 is the 32-unit block the position is in)
        static XLSXContent.TownMapTable.SheetData Find(XLSXContent.TownMapTable.SheetData[] rows, ZoneID zone, Vector2Int grid)
        {
            for (int pass = 0; pass < 3; pass++)
                foreach (var d in rows)
                {
                    if (d == null || d.zoneID != zone) continue;
                    int index = d.Width * (grid.y / 32) + grid.x / 32;
                    int want = pass == 0 ? d.Index1 : pass == 1 ? d.Index2 : d.Index3;
                    if (want == index) return d;
                }
            return null;
        }

        // ------------------------------------------------------------------ the open map

        /// <summary>(Townmap.Setup, the field map) The map opened: other players are drawn from now on.</summary>
        public static void Open(Dpr.UI.Townmap townmap, Dpr.UI.TownmapPlayerIcon player)
        {
            Clear();
            if (MpSession.Current == null || townmap == null || player == null) return;
            map = townmap; own = player;
            nextRefresh = 0f;
            Tick(townmap);
        }

        static void Clear()
        {
            foreach (var m in marks.Values) if (m.Go != null) UnityEngine.Object.Destroy(m.Go);
            marks.Clear();
            map = null; own = null;
        }

        /// <summary>(Townmap.OnUpdate) Twice a second: marks added, moved, re-dressed or removed.</summary>
        public static void Tick(Dpr.UI.Townmap townmap)
        {
            if (map == null || townmap != map) return;
            if (own == null || MpSession.Current == null) { Clear(); return; }
            float now = Time.unscaledTime;
            if (now < nextRefresh) return;
            nextRefresh = now + RefreshEvery;
            try { Refresh(); } catch (Exception e) { Log("refresh: " + e.GetType().Name + " " + e.Message); }
        }

        static void Refresh()
        {
            var gone = new List<byte>();
            foreach (var id in marks.Keys) if (!MpWorld.Peers.TryGetValue(id, out var p) || !Wanted(p)) gone.Add(id);
            foreach (var id in gone) { if (marks[id].Go != null) UnityEngine.Object.Destroy(marks[id].Go); marks.Remove(id); }

            // (players on one cell - this one included - are fanned out by their order on it)
            var onCell = new Dictionary<int, int>();
            if (MyCell(out var mx, out var my)) onCell[mx * 256 + my] = 1;
            foreach (var kv in MpWorld.Peers)
            {
                var p = kv.Value;
                if (!Wanted(p)) continue;
                if (!marks.TryGetValue(kv.Key, out var m) || m.Go == null || m.Gen != p.ProfileGen)
                {
                    if (m != null && m.Go != null) UnityEngine.Object.Destroy(m.Go);
                    m = Make(kv.Key, p);
                    if (m == null) continue;
                    marks[kv.Key] = m;
                }
                int key = p.CellX * 256 + p.CellY;
                onCell.TryGetValue(key, out int order);
                onCell[key] = order + 1;
                var pos = map.ToCellIconPos(new Vector2(p.CellX, p.CellY));
                float unit = map.PcUnit;
                pos += new Vector3(order * 7f * unit, order * -3f * unit, 0f);
                m.Go.transform.position = pos;
                m.X = p.CellX; m.Y = p.CellY;
            }
            // this player's own icon in front of the others
            own.transform.SetAsLastSibling();
        }

        static bool Wanted(MpWorld.Peer p) => p.HasProfile && p.CellX != MpWorld.NoCell && MpWorld.NameOf(p.Id) != null;

        static Mark Make(byte id, MpWorld.Peer p)
        {
            var go = UnityEngine.Object.Instantiate(own.gameObject, own.transform.parent);
            go.name = "MpTownmap " + id;
            var icon = go.GetComponent<Dpr.UI.TownmapPlayerIcon>();
            if (icon == null) { UnityEngine.Object.Destroy(go); return null; }
            int dress = MpWardrobe.DressOf(MpWardrobe.At(p.Profile.Look));
            if (dress < 0 || !icon.PcSetLook(dress, p.Profile.Color)) icon.PcSetLook(0, 0);
            AddName(go, MpWorld.NameOf(id) ?? "");
            go.SetActive(true);
            return new Mark { Go = go, Icon = icon, Gen = p.ProfileGen };
        }

        static void AddName(GameObject icon, string cleanedName)
        {
            // the font of the map window's own texts (a UIText: the game's font - a plain TMP text there may use TextMeshPro's
            // fallback); the label itself is a plain TextMeshPro text (not UIText: no message lookup), rich text off
            Dpr.UI.UIText like = null;
            var canvas = map.GetComponentInParent<Canvas>();
            if (canvas != null)
                foreach (var u in canvas.GetComponentsInChildren<Dpr.UI.UIText>(true))
                    if (u.font != null) { like = u; break; }
            // under the icon's picture (the icon object itself is stretched over the whole map)
            var image = icon.GetComponentInChildren<UnityEngine.UI.Image>(true);
            var under = image != null ? image.transform : icon.transform;
            // a dark plate behind the name (the map is bright; the game's font material has no outline to turn on)
            var plate = new GameObject("name plate", typeof(RectTransform));
            var pr = (RectTransform)plate.transform;
            pr.SetParent(under, false);
            pr.anchorMin = pr.anchorMax = new Vector2(0.5f, 0f);
            pr.pivot = new Vector2(0.5f, 1f);
            pr.anchoredPosition = new Vector2(0f, 9f);         // (the picture has empty space under the face)
            var bg = plate.AddComponent<UnityEngine.UI.Image>();
            bg.color = new Color(0f, 0f, 0f, 0.6f);
            bg.raycastTarget = false;
            var go = new GameObject("name", typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(pr, false);
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            var t = go.AddComponent<TMPro.TextMeshProUGUI>();
            if (like != null) { t.font = like.font; t.fontSharedMaterial = like.fontSharedMaterial; }
            t.richText = false;
            t.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
            t.overflowMode = TMPro.TextOverflowModes.Overflow;
            t.alignment = TMPro.TextAlignmentOptions.Center;
            t.fontSize = 13f;
            t.color = Color.white;
            t.raycastTarget = false;
            t.text = cleanedName;
            pr.sizeDelta = new Vector2(Mathf.Min(t.GetPreferredValues(cleanedName).x, 160f) + 8f, 16f);
        }
    }
}
#endif
