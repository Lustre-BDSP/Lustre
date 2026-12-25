#if !SWITCH
// -pcinput commands for the distortion rifts (NatDex.Rifts).
//   rift champion                       the player is Champion
//   rift at <dx> <dz> <species> [form] [ivs] [open]    one tear, that many cells from the player, in place of the day's set
//   rift here <species> [form] [ivs] [open]    the same at the first listed place of this zone, the player in front of it
//   rift day <n>                        today is day n (0: the clock's day again)
//   rift list                           the places of the list again (after `rift at`)
//   rift state                          the set, what is shown, the visit
//   rift goto <n>                       the player in front of the n-th tear shown
//   rift spots [n]                      looks for places for tears in this zone and logs them (for RiftSpots.cs)
//   rift item <0|1>                     takes the key item away, or gives it
//   rift language <1-10> [kanji]        the game's texts in that language (MsgLangId; wait a few seconds after it)
//   rift words                          every text of ours in the language of now: has the font every letter, does each line fit, how many windows
//   rift floor <0|1>                    from the next visit on: 0 as if the player's data had no arena, 1 as it is
//   rift sky <0-3> [strong twist wide blue]   the sky of the next visit (RiftTable.Sky), how the place outside is woven into it (RiftSky.Weave)
//   rift later <s>                      the sky of the next visit as it is after so many seconds
//   rift simple <0|1>                   the sky of weak cards and phones, or the full one
//   rift shaders <file>                 a bundle with the sky's shader, for a player built before it
//   rift outside <name>                 the place outside as the sky has it, as an EXR in the folder of the shots
//   rift parts                          what stands in the room: renderers, colliders, lights, effects and sounds with their places
//   rift say <n>                        shows the n-th widest of them (1 first; closes with A)
//   assert rift tears|shown|open|visit|item|over|model|legend|species|given|table|allowed|partner|talk <value>
//                                       table: how many of the key item; allowed: the map table lets a partner into the room; partner: it is
//                                       out, near the player and on free ground; talk: the partner is being talked to
//   rift side <x> <y>                  the partner to that place beside the player, in cells;  rift point: the mouse onto it
//   rift note | rift same               the state of everything that outlives a zone change: kept, and compared after a visit (FAIL per difference)
using System;
using System.Collections.Generic;
using System.Linq;
using Dpr.Message;
using NatDex;
using Nuzlocke;
using UnityEngine;

namespace PcPlatform
{
    public static partial class PcTest
    {
        static bool RiftStep(string[] a)
        {
            switch (a[1])
            {
                case "champion":
                    PlayerWork.SetSytemFlag(global::Dpr.EvScript.EvWork.SYSFLAG_INDEX.SYS_FLAG_GAME_CLEAR, true);
                    return true;
                case "day": Rifts.TestDay = I(a[2]); return true;
                case "list": Rifts.TestSpots = null; Rifts.Set.Rifts.Clear(); Rifts.Set.Day = 0; return true;
                case "item":
                    if (a[2] == "1") Check(RiftItem.Give(), "rift item given");
                    else { ItemWork.SubItem(RiftTable.KeyItem, 1); Check(RiftItem.Missing, "rift item taken"); }
                    return true;
                case "here":
                {
                    foreach (var s in RiftSpots.All)
                    {
                        if (s.Zone != (int)PlayerWork.zoneID) continue;
                        Player.gridPositionDirect = new Vector2Int(s.X, s.Y + 1);
                        var rest = new List<string> { "rift", "at", "0", "-1" };
                        for (int i = 2; i < a.Length; i++) rest.Add(a[i]);
                        RiftStep(rest.ToArray());
                        Rifts.TestSpots = null;
                        return true;
                    }
                    Check(false, "rift here: no place in " + PlayerWork.zoneID);
                    return true;
                }
                case "at":
                {
                    Vector2Int cell = Player.gridPosition + new Vector2Int(I(a[2]), I(a[3]));
                    int species = I(a[4]), form = a.Length > 5 ? I(a[5]) : 0;
                    var rift = new Rift { Zone = (int)PlayerWork.zoneID, X = cell.x, Y = cell.y, Species = species, Form = form, Legend = RiftRules.Legend(species) != null,
                        IVs = a.Length > 6 ? I(a[6]) : RiftTable.LegendIVs, Open = a.Length > 7 && a[7] == "open" };
                    Rifts.TestSpots = new[] { new RiftSpot(rift.Zone, rift.X, rift.Y) };
                    Rifts.Set.Rifts.Clear();
                    Rifts.Set.Rifts.Add(rift);
                    Rifts.Set.Day = Rifts.TestDay != 0 ? Rifts.TestDay : (int)(GameManager.nowTime.Date.Ticks / TimeSpan.TicksPerDay);
                    Log("rift at " + cell + ": " + species + "/" + form);
                    return true;
                }
                case "state":
                    foreach (var r in Rifts.Mine())
                        Log("rift: " + (ZoneID)r.Zone + " " + r.X + "," + r.Y + " " + r.Species + "/" + r.Form + (r.Legend ? " legend " : RiftRules.Paradox(r.Species) ? " paradox " : " strong ") + r.IVs + (r.Open ? " open" : " closed")
                            + (Rifts.TearOf(r) != null ? ", shown" : "") + " - " + RiftRules.Hint(r));
                    Log("rift: active " + Rifts.Active + ", item " + !RiftItem.Missing + ", visit " + RiftRoom.Visiting + (RiftRoom.Ready ? ", the Pokemon is there" : "") + (RiftRoom.Over ? ", over" : "") + ", the sky's clock " + RiftSky.Clock.ToString("F2"));
                    return true;
                case "goto":
                {
                    int n = a.Length > 2 ? I(a[2]) : 0;
                    foreach (var r in Rifts.Mine())
                        if (Rifts.TearOf(r) != null && n-- == 0)
                        {
                            Player.SetPositionDirect(Rifts.TearOf(r).Ground + new Vector3(0f, 0f, -1f));
                            Player.SetYawAngleDirect(0f);
                            return true;
                        }
                    Check(false, "rift goto: no such tear");
                    return true;
                }
                case "language":
                {
                    var lang = (MessageEnumData.MsgLangId)I(a[2]);
                    PlayerWork.msgLangID = lang;
                    FontManager.Instance.LoadFontAssetByLangId(lang);
                    MessageManager.Instance.ReloadAllMsbtFile(lang, () => { MessageManager.Instance.SetJPNKanjiFlag(a.Length > 3); Log("rift language " + lang + (a.Length > 3 ? " kanji" : "") + " is there"); });
                    return true;
                }
                case "floor": RiftFloor.TestArena = a[2] == "0" ? "bg/arenas/ground/none" : null; return true;
                case "sky":
                    RiftSky.Look = I(a[2]);
                    if (a.Length > 6) RiftSky.Weave = new Vector4(F(a[3]), F(a[4]), F(a[5]), F(a[6]));
                    return true;
                case "later": RiftSky.laterTest = F(a[2]); return true;
                case "simple": RiftSky.simpleTest = a[2] == "1"; return true;
                case "shaders":
                {
                    var bundle = AssetBundle.LoadFromFile(a[2]);
                    if (bundle != null) RiftSky.shader = bundle.LoadAllAssets<Shader>()[0];
                    Check(RiftSky.shader != null, "rift shaders " + a[2]);
                    return true;
                }
                case "outside": RiftOutside.Write(System.IO.Path.Combine(PcInput.ShotFolder, a[2])); return true;
                case "parts":
                    foreach (var c in UnityEngine.Object.FindObjectsByType<Component>())
                        if ((c is Renderer || c is Collider || c is Light || c is ParticleSystem || c is AudioSource) && c.gameObject.activeInHierarchy)
                        {
                            var box = c is Renderer r ? r.bounds : c is Collider k ? k.bounds : new Bounds(c.transform.position, Vector3.zero);
                            Log("part " + c.GetType().Name + " " + (c.transform.parent != null ? c.transform.parent.name + "/" : "") + c.name + " layer " + c.gameObject.layer + " at " + box.center.ToString("F1") + " size " + box.size.ToString("F1"));
                        }
                    return true;
                case "words": RiftTexts(true); return true;
                case "say": Rifts.Run(Rifts.Say(RiftTexts(false)[I(a[2]) - 1])); return true;
                case "note": noted = Noted(out keptObjects); return true;
                case "same": Same(); return true;
                case "side":
                {
                    // (the partner to that place beside the player, in cells)
                    var partner = RiftRoom.Partner;
                    partner.SetPositionDirect(Player.worldPosition + new Vector3(-F(a[2]), 0f, F(a[3])));
                    return true;
                }
                case "point":
                {
                    // (the mouse onto the partner)
                    Vector3 on = GameManager.fieldCamera.GetCamera().WorldToScreenPoint(RiftRoom.Partner.worldPosition + Vector3.up * .4f);
                    PcMouseUi.ScriptMove(on.x, Screen.height - 1 - on.y);
                    return true;
                }
                case "ball": FieldManager.fwMng.DeleteTurearuki(); return true;       // (the partner goes into its ball)
                case "spots": FindSpots(a.Length > 2 ? I(a[2]) : 3); return true;
            }
            Check(false, "rift: what is " + a[1]);
            return true;
        }

        // Ours in the language of now, the widest first (the share of a window's line its longest line takes, then how many windows).
        static List<string> RiftTexts(bool check)
        {
            var file = MessageManager.Instance.GetMsgFile(RiftTable.TextFile);
            var style = Array.Find(file.GetAllLabelDataArray(), l => l != null && l.labelName == RiftTable.TextLabel).styleInfo;
            var measure = new NzText.Measure(style);
            var font = FontManager.Instance.GetFontAsset();
            string missing = "";
            var all = new List<(float wide, string text)>();
            int most = 0;
            foreach (string english in RiftWords.All.Keys)
            {
                string text = Rifts.Word(english).Replace("{0}", Rifts.Word(RiftTable.ItemName));
                foreach (char c in text) if (c != '\n' && !font.HasCharacter(c, true, true) && missing.IndexOf(c) < 0) missing += c;
                float wide = 0f;
                int lines = 0;
                foreach (string line in text.Split('\n'))
                    foreach (string part in NzText.Wrap(line, measure)) { lines++; wide = Mathf.Max(wide, measure.Width(part) / measure.Limit); }
                int windows = (lines + 1) / 2;
                most = Mathf.Max(most, windows);
                if (check && (text.IndexOf('\n') >= 0 && lines != text.Split('\n').Length || windows > 2 || text.IndexOf('{') >= 0)) Check(false, "rift text " + lines + " lines: " + text.Replace('\n', '/'));
                if (english != RiftTable.ItemInfo) all.Add((windows * 10f + wide, text));
            }
            all.Sort((x, y) => y.wide.CompareTo(x.wide));
            if (check)
            {
                Check(missing.Length == 0, "rift words: letters the font does not have: '" + missing + "'");
                Log("rift words " + MessageManager.Instance.UserLanguageID + ": " + all.Count + " texts, at most " + most + " windows; widest line " + all.Max(t => t.wide % 10f).ToString("P0") + "; "
                    + Rifts.Word("{giratina} / {orb}") + " / " + ItemWork.GetItemInfo(RiftTable.KeyItem).Name);
            }
            return all.ConvertAll(t => t.text);
        }

        // What a visit could leave behind: the flags and works, the map table, the camera, the player, the music, the light; and of all objects
        // that are still there afterwards whether they are on. (Left out: values that run by themselves, the time stamp of scripts, and what every
        // battle leaves: its number of turns (work 449), the volume of voices still to be set.)
        static Dictionary<string, string> noted;
        static Dictionary<Transform, (string path, string state)> keptObjects;
        static readonly string[] Running = { "time", "frame", "motion", "anim", "savedposition", "oldposition", "lerp", "delta", "blink", "timer", "count", "neck", "duration", "_start_", "configvoice" };

        static Dictionary<string, string> Noted(out Dictionary<Transform, (string path, string state)> objects)
        {
            var all = new Dictionary<string, string>();
            for (int i = 0; i < 4000; i++) all["flag " + i] = PlayerWork.GetBool((global::Dpr.EvScript.EvWork.FLAG_INDEX)i).ToString();
            for (int i = 0; i < 1000; i++) all["system flag " + i] = PlayerWork.GetSytemFlag((global::Dpr.EvScript.EvWork.SYSFLAG_INDEX)i).ToString();
            for (int i = 0; i < 500; i++) if (i != (int)global::Dpr.EvScript.EvWork.WORK_INDEX.USE_COMMAND_TIME && i != 449) all["work " + i] = PlayerWork.GetInt((global::Dpr.EvScript.EvWork.WORK_INDEX)i).ToString();
            var maps = GameManager.mapInfo;
            for (int i = 0; i < maps.ZoneData.Length; i++) Fields(all, "map " + i, maps.ZoneData[i]);
            for (int i = 0; i < maps.Camera.Length; i++) Fields(all, "map camera " + i, maps.Camera[i]);
            Fields(all, "camera", GameManager.fieldCamera);
            var camera = GameManager.fieldCamera.GetCamera();
            all["camera lens"] = camera.fieldOfView + " " + camera.nearClipPlane + " " + camera.farClipPlane + " " + camera.cullingMask + " " + camera.clearFlags + " " + camera.enabled;
            all["camera place"] = ((camera.transform.position - Player.worldPosition).ToString("F1") + camera.transform.eulerAngles.ToString("F1")).Replace("-0.0", "0.0");
            Fields(all, "player", Player);
            all["player place"] = Player.gridPosition + " " + Player.worldPosition.ToString("F1") + " turned " + Mathf.Round(Player.yawAngle);
            all["player may walk"] = PlayerWork.isPlayerInputActive.ToString();
            Fields(all, "sound", global::Audio.AudioManager.Instance);
            all["light"] = RenderSettings.fog + " " + RenderSettings.fogColor + " " + RenderSettings.fogStartDistance + " " + RenderSettings.fogEndDistance + " " + RenderSettings.ambientMode + " " + RenderSettings.ambientLight
                + " " + (RenderSettings.skybox != null ? RenderSettings.skybox.name : "-") + " " + (RenderSettings.sun != null ? RenderSettings.sun.name : "-") + " " + Time.timeScale;
            objects = new Dictionary<Transform, (string path, string state)>();
            foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
            {
                string path = t.name;
                for (var up = t.parent; up != null; up = up.parent) path = up.name + "/" + path;
                if (path.Contains("AudioManager/") || path.Contains("/Battle Objects/")) continue;       // (its voices, taken and given back with every sound; what the last battle showed)
                var r = t.GetComponent<Renderer>();
                var c = t.GetComponent<Collider>();
                objects[t] = (path, (t.gameObject.activeSelf ? "on" : "off") + (r != null && !r.enabled ? ", not drawn" : "") + (c != null && !c.enabled ? ", no collider" : "") + ", layer " + t.gameObject.layer);
            }
            return all;
        }

        static void Fields(Dictionary<string, string> into, string of, object thing)
        {
            for (var type = thing.GetType(); type != null && type != typeof(MonoBehaviour) && type != typeof(object); type = type.BaseType)
                foreach (var f in type.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly))
                {
                    string low = f.Name.ToLowerInvariant();
                    if (Array.Exists(Running, w => low.Contains(w))) continue;
                    var v = f.GetValue(thing);
                    var u = v as UnityEngine.Object;
                    if (u != null) into[of + "." + f.Name] = u.name + " " + u.GetEntityId();
                    else if (v is string || v is Vector2 || v is Vector3 || v is Vector2Int || v is Color || v != null && (v.GetType().IsPrimitive || v.GetType().IsEnum)) into[of + "." + f.Name] = v is Vector3 p ? p.ToString("F1") : v.ToString();
                }
        }

        static void Same()
        {
            if (noted == null) { Check(false, "rift same: nothing noted"); return; }
            var now = Noted(out var objects);
            int values = 0, there = 0, other = 0;
            foreach (var n in noted)
            {
                now.TryGetValue(n.Key, out string is_);
                if (is_ == n.Value) { values++; continue; }
                other++;
                Log("rift same: " + n.Key + " was " + n.Value + ", is " + (is_ ?? "gone"));
            }
            foreach (var o in keptObjects)
            {
                if (o.Key == null || !objects.TryGetValue(o.Key, out var is_)) continue;        // (went with its zone)
                there++;
                if (is_.state == o.Value.state) continue;
                other++;
                Log("rift same: object " + o.Value.path + " was " + o.Value.state + ", is " + is_.state);
            }
            Check(other == 0, "rift same: " + other + " differences in " + values + " values and " + there + " objects that stayed");
        }

        static bool PartnerOut()
        {
            var p = RiftRoom.Partner;
            if (p == null || !p.gameObject.activeInHierarchy) { Log("rift partner: " + (p == null ? "none" : "in its ball")); return false; }
            Vector3 at = p.worldPosition, d = at - Player.worldPosition;
            Log("rift partner: at " + at + ", " + d.magnitude.ToString("F1") + " m from the player, scale " + p.transform.localScale.x.ToString("F2"));
            return d.magnitude < 6f && p.transform.localScale.x > .05f && global::Dpr.SubContents.Utils.CheckAttributeEnterable(at);
        }

        static bool RiftAssert(string[] a)
        {
            if (a[1] != "rift") return false;
            int shown = 0, open = 0;
            foreach (var r in Rifts.Mine()) { if (Rifts.TearOf(r) != null) shown++; if (r.Open) open++; }
            var now = RiftRoom.Now;
            int is_ = a[2] switch
            {
                "tears" => Rifts.Set.Rifts.Count, "shown" => shown, "open" => open, "visit" => RiftRoom.Visiting ? 1 : 0, "item" => RiftItem.Missing ? 0 : 1,
                "over" => RiftRoom.Over ? 1 : 0, "allowed" => RiftRoom.PartnerAllowed ? 1 : 0, "partner" => PartnerOut() ? 1 : 0, "talk" => global::Dpr.EvScript.EvDataManager.Instanse.Pc_ScriptState().Contains("ev_turearuki_poke") ? 1 : 0, "model" => RiftRoom.Ready ? 1 : 0, "given" => Rifts.Set.Given.Count, "table" => ItemWork.GetItemInfo(RiftTable.KeyItem) != null ? ItemWork.GetItemInfo(RiftTable.KeyItem).count : -1, "species" => now != null ? now.Species : 0, "legend" => now != null && now.Legend ? 1 : 0, _ => -99,
            };
            Check(is_ == I(a[3]), "rift " + a[2] + " " + is_ + ", wanted " + a[3]);
            return true;
        }

        // Places for tears in the player's zone: open, level ground on foot from here, without encounters; away from doors, people, signs and the
        // zone's edge; far from each other. And where somebody passing through sees it (found by exploring): beside the ways
        // between the zone's exits and doors, near enough to be in the picture.
        static void FindSpots(int most)
        {
            var zone = GameManager.mapInfo[(int)PlayerWork.zoneID];
            Vector2Int start = Grid(Player.worldPosition);
            var height = new Dictionary<Vector2Int, float> { [start] = Player.worldPosition.y };
            var queue = new Queue<Vector2Int>();
            queue.Enqueue(start);
            bool Mine(Vector2Int c)
            {
                if (zone.ZoneGrid == null) return true;
                uint i = (uint)(c.y / 32 * zone.ZoneGrid.Width + c.x / 32);
                return c.x >= 0 && c.y >= 0 && i < zone.ZoneGrid.Length && zone.ZoneGrid[(int)i] == PlayerWork.zoneID;
            }
            var exits = new List<Vector2Int>();
            while (queue.Count > 0 && height.Count < 12000)
            {
                var c = queue.Dequeue();
                foreach (var d in new[] { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right })
                {
                    var n = c + d;
                    if (height.ContainsKey(n) || CellKind(n) == 0) continue;
                    if (!Mine(n)) { if (!exits.Exists(e => Vector2Int.Distance(e, c) < 8f)) exits.Add(c); continue; }
                    var at = new Vector3(-n.x, height[c], n.y);
                    if (!PcRoaming.Clear(at, false, height[c])) continue;
                    height[n] = PcRoaming.GroundAt(at, false, height[c]);
                    queue.Enqueue(n);
                }
            }
            foreach (var e in EntityManager.fieldDoorObjects)
                if (e != null)
                    foreach (var c in height.Keys)
                        if (Vector2.Distance(new Vector2(-e.transform.position.x, e.transform.position.z), c) < 2f) { exits.Add(c); break; }
            // the shortest ways between them
            var ways = new HashSet<Vector2Int>();
            for (int i = 0; i < exits.Count && i < 8; i++)
            {
                var back = new Dictionary<Vector2Int, Vector2Int> { [exits[i]] = exits[i] };
                queue.Clear();
                queue.Enqueue(exits[i]);
                while (queue.Count > 0)
                {
                    var c = queue.Dequeue();
                    foreach (var d in new[] { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right })
                        if (height.ContainsKey(c + d) && !back.ContainsKey(c + d)) { back[c + d] = c; queue.Enqueue(c + d); }
                }
                for (int k = i + 1; k < exits.Count && k < 8; k++)
                    for (var c = exits[k]; back.ContainsKey(c) && back[c] != c; c = back[c]) ways.Add(c);
            }
            var avoid = new List<(Vector3 at, float far)>();
            foreach (var e in EntityManager.fieldObjects)
                if (e != null && !(e is FieldPlayerEntity) && e != RiftRoom.Partner) avoid.Add((e.worldPosition, e is FieldCharacterEntity ? 4.5f : 3f));
            foreach (var e in EntityManager.fieldDoorObjects) if (e != null) avoid.Add((e.transform.position, 6f));
            foreach (var e in EntityManager.fieldEventObjects) if (e != null) avoid.Add((e.transform.position, 3f));
            var found = new List<(float score, Vector2Int cell)>();
            foreach (var h in height)
            {
                var c = h.Key;
                bool good = Rifts.Ground(c.x, c.y, out var top) && Mathf.Abs(top.y - h.Value) < .3f;        // (nothing above it: no bridge, no roof)
                // (three by three cells free and level, without grass; most of the ring around them too)
                int free = 0;
                for (int x = -2; x <= 2 && good; x++)
                    for (int y = -2; y <= 2 && good; y++)
                    {
                        var n = c + new Vector2Int(x, y);
                        bool near = Mathf.Abs(x) <= 1 && Mathf.Abs(y) <= 1;
                        bool fits = height.TryGetValue(n, out float o) && Mathf.Abs(o - h.Value) < .3f && CellKind(n) == 1;
                        if (near) good = fits;
                        else if (fits) free++;
                    }
                if (!good || free < 6) continue;
                float score = 99f;
                foreach (var (at, far) in avoid)
                {
                    float d = Vector2.Distance(new Vector2(-at.x, at.z), c);
                    if (d < far) { good = false; break; }
                    score = Mathf.Min(score, d);
                }
                foreach (var d in new[] { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right }) if (!Mine(c + d * 3)) good = false;
                // (the picture shows about ten cells to each side, seven up and five down)
                float way = 99f;
                foreach (var w in ways) if (Mathf.Abs(w.x - c.x) <= 6 && w.y - c.y <= 5 && c.y - w.y <= 3) way = Mathf.Min(way, Vector2Int.Distance(w, c));
                if (ways.Count > 0 && way > 7f) good = false;
                if (good) found.Add((Mathf.Min(score, 12f) + free * .3f - (way < 1.5f ? 3f : 0f), c));
            }
            found.Sort((p, q) => q.score.CompareTo(p.score));
            var taken = new List<Vector2Int>();
            foreach (var (score, c) in found)
            {
                if (taken.Count >= most) break;
                if (taken.Exists(t => Vector2Int.Distance(t, c) < 14f)) continue;
                taken.Add(c);
                Log("RIFTSPOT " + PlayerWork.zoneID + " " + (int)PlayerWork.zoneID + " " + c.x + " " + c.y + " score " + score.ToString("F0"));
            }
            Log("rift spots: " + PlayerWork.zoneID + " " + taken.Count + " of " + found.Count + " cells, " + height.Count + " reached from " + start + ", " + exits.Count + " exits, " + ways.Count + " cells of ways");
        }
    }
}
#endif
