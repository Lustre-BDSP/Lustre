#if !SWITCH
// PC platform layer: furniture heights for full-size character models.
//
// The maps were built for the chibi models (about 1.45 tall, the waist near 0.5): counters stand at 0.56-0.75 and tables at 0.6.
// Full-size models (Dechibified Platinum, about 1.68 tall, the waist near 0.85) stand at them up to their thighs. As a map's objects load (FieldConnector), work surfaces lower than a
// full-size person's are raised to that height - their legs and sides lengthen, their tops keep their thickness - and the
// separate objects standing on them (registers, trays, plants, the healing machine) and story items placed on them rise with
// them. Only the height changes: walking and collision come from the tile data, so footprints stay as they are (a wider
// object would overlap tiles the characters walk on).
//
// Some tall things are a little short beside a full-size person too: the fridge, the TV centre, the Pokemon
// Center's PC (Tall below) are lengthened; the stairs' rails rise at their foot (Rails) - the treads stay, the characters walk on them.
//
// Doorways outside: the buildings' doors are 1.80 tall (some 1.56), made for the chibi models - a full-size character's head
// nearly reaches the lintel. Each building with doors has its ground storey stretched so that its door openings reach 2.0: the
// wall from half a metre above the door's floor up to the door's top lengthens, everything above (the lintel, awning, sign,
// upper floors, roof) moves up unchanged, and the door panels lengthen the same way. The doors' floors, steps and footprints
// stay as they are.
//
// settings.ini furniture_height / doorway_height = auto (default: on while a mod with full-size characters is used -
// Dechibified Platinum) | off | on | <strength 0 .. 1.5> (how far toward the target heights; a number applies with any models).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcPlatform
{
    public static class PcFurniture
    {
        // kind (a word of the mesh name) -> the height its top should reach for a full-size character
        static readonly (string kind, float target, float maxHeight)[] Kinds =
        {
            ("Counter", 0.86f, 1.0f), ("Sink", 0.86f, 1.2f), ("Desk", 0.76f, 1.0f), ("Table", 0.72f, 0.7f), ("Showcase", 0.86f, 0.8f),
        };
        // meshes whose work surface is below their top (a tap on a sink): the surface's height
        static readonly Dictionary<string, float> Surface = new Dictionary<string, float> { { "SM_C_001_Sink_01", 0.65f } };
        // tall things a little short beside a full-size person: the band (above the floor) that lengthens, by how much
        static readonly (string mesh, float low, float high, float rise)[] Tall =
        {
            ("SM_C_001_Refrigerator_01", 0f, 1.617f, 0.23f),       // the fridge: 1.62 -> 1.85, evenly (taller than the people)
            ("SM_C_001_Machine_02", 0.05f, 0.57f, 0.15f),          // the TV centre: its cabinet 0.57 -> 0.72, the TV on it as it is
            ("SM_RO_005_Machine_03", 0.05f, 0.66f, 0.15f),         // the Pokemon Center PC (animated: stretched whole, 1.77 -> 1.92)
        };
        const float RailRise = 0.25f;       // a stair's rail at its foot (the newel post 0.72 -> 0.97), back to as it was at the top

        static float strength = -1f, doorStrength = -1f;
        static int logged, doorLogged;

        static float Strength(string key)
        {
            string v = (PcSettingsIni.Get(key) ?? "auto").Trim().ToLowerInvariant();
            if (v == "off" || v == "0") return 0f;
            if (v == "on") return 1f;
            if (float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out float f)) return Mathf.Clamp(f, 0f, 1.5f);
            return PcCharacters.FullSize ? 1f : 0f;                           // auto
        }

        // ---- seated people (NPCs on chairs) -------------------------------------------------------
        // A full-size person sitting where a small one sits reaches into the table in front (Jubilife TV's C01R0201_MIDDLEMAN2 at
        // the round table): longer thighs, a bigger body. While a sitting clip plays ("10_sit_f_m_mt", the player's "sit_f") the
        // model - never the entity: its grid cell, talking and collision stay - sits back by SeatBack, onto the seat; any other
        // clip puts it where it was. With the furniture heights on (furniture_height, auto: full-size characters).
        const float SeatBack = 0.15f;
        // people whose seat is further back than most (Jubilife TV's round table: his stool sits a little away from it)
        static readonly Dictionary<string, float> SeatBackFor = new Dictionary<string, float> { { "C01R0201_MIDDLEMAN2", 0.3f } };

        // the offset, applied after the animation each frame: the sitting clip may move the model's root bone itself (Origin, the
        // NPCs whose Animator is on the entity), which would undo a one-off move; a model that no animation moves takes it once
        sealed class SeatOffset : MonoBehaviour
        {
            public readonly List<(Transform t, Vector3 offset, Vector3 last, bool wrote)> targets = new List<(Transform, Vector3, Vector3, bool)>();

            void LateUpdate()
            {
                for (int i = 0; i < targets.Count; i++)
                {
                    var x = targets[i];
                    if (x.t == null || (x.wrote && x.t.localPosition == x.last)) continue;   // (gone / not animated: offset already)
                    x.t.localPosition += x.offset;
                    targets[i] = (x.t, x.offset, x.t.localPosition, true);
                }
            }

            public void Undo()
            {
                foreach (var x in targets)
                    if (x.t != null && x.wrote && x.t.localPosition == x.last) x.t.localPosition -= x.offset;
                targets.Clear();
                Destroy(this);
            }
        }

        /// <summary>AnimationPlayer.Play: the clip a character's model starts.</summary>
        public static void Clip(Animator animator, AnimationClip clip)
        {
            if (animator == null || clip == null) return;
            if (strength < 0f) strength = Strength("furniture_height");
            bool sit = strength > 0f && clip.name.IndexOf("sit", StringComparison.OrdinalIgnoreCase) >= 0;
            var have = animator.GetComponent<SeatOffset>();
            if (!sit)
            {
                if (have != null) have.Undo();
                return;
            }
            if (have != null) return;
            // (the model: the Animator's object, or its children when that is the entity itself - never the entity)
            Transform t = animator.transform;
            var so = animator.gameObject.AddComponent<SeatOffset>();
            var models = new List<Transform>();
            if (t.GetComponent<FieldObjectEntity>() != null) { foreach (Transform c in t) models.Add(c); }
            else models.Add(t);
            float by = SeatBackFor.TryGetValue(t.name, out float own) ? own : SeatBack;
            foreach (var m in models)
            {
                Vector3 back = m.parent != null ? -m.parent.InverseTransformDirection(t.forward) : -t.forward;
                so.targets.Add((m, new Vector3(back.x, 0f, back.z).normalized * by, Vector3.zero, false));
            }
            if (logged++ < 12) UnityEngine.Debug.Log($"[PcFurniture] {t.root.name}/{t.name} sits back {by} ({clip.name}, {models.Count} part(s))");
        }

        /// <summary>FieldConnector: a map's objects were created (under Connector/BG Objects) from the bundle uri.</summary>
        public static void Loaded(GameObject map, string uri = null)
        {
            if (map == null) return;
            if (strength < 0f)
            {
                strength = Strength("furniture_height");
                doorStrength = Strength("doorway_height");
                UnityEngine.Debug.Log($"[PcFurniture] furniture heights x{strength:F2}, doorways x{doorStrength:F2} toward a full-size character's (settings.ini furniture_height, doorway_height)");
            }
            if (strength <= 0f && doorStrength <= 0f) return;
            try { Stretch(map, uri); }
            catch (Exception ex) { UnityEngine.Debug.LogWarning("[PcFurniture] " + map.name + ": " + ex.Message); }
        }

        sealed class Piece { public Renderer r; public Bounds b; public bool furniture; }

        // a raised work surface: its footprint, its old top, how far it rose (story items placed later rise with it)
        sealed class Raised { public GameObject map; public Bounds foot; public float oldTop, rise; }
        static readonly List<Raised> raised = new List<Raised>();
        static readonly HashSet<FieldObjectEntity> liftedEntities = new HashSet<FieldObjectEntity>();
        // the rebuilt copies, by their source mesh (two bundles' meshes may share name, size and bounds) and the change made; a
        // copy whose source has gone with its map is destroyed (PruneCopies) - the source's id, not a reference, so the cache does
        // not keep the map's meshes loaded
        static readonly Dictionary<(EntityId src, string change), Mesh> stretchedMeshes = new Dictionary<(EntityId, string), Mesh>();
        static readonly List<(EntityId, string)> goneCopies = new List<(EntityId, string)>();

        static void PruneCopies()
        {
            goneCopies.Clear();
            foreach (var kv in stretchedMeshes)
                if (Resources.EntityIdToObject(kv.Key.src) == null)
                    goneCopies.Add(kv.Key);
            foreach (var k in goneCopies)
            {
                if (stretchedMeshes[k] != null) UnityEngine.Object.Destroy(stretchedMeshes[k]);
                stretchedMeshes.Remove(k);
            }
            goneCopies.Clear();
        }
        const float Slab = 0.12f;           // the top this deep stays as it is (the slab, a rim, a tap above a sink's basin)
        static int unreadable, traced;

        static void Stretch(GameObject map, string uri)
        {
            PruneCopies();
            raised.RemoveAll(x => x.map == null);
            liftedEntities.RemoveWhere(x => x == null);
            var pieces = new List<Piece>();
            foreach (var r in map.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                var mesh = r is SkinnedMeshRenderer sk ? sk.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
                if (mesh == null || mesh.name.IndexOf("RootShadow", StringComparison.Ordinal) >= 0) continue;
                pieces.Add(new Piece { r = r, b = r.bounds });
            }
            int n = 0, lifted = 0, reshaped = 0;
            var moved = new List<Transform>();
            // the doors outside and the buildings they are in
            var doors = new Dictionary<MeshFilter, List<Piece>>();
            if (doorStrength > 0f && uri != null && uri.IndexOf("fields/", StringComparison.OrdinalIgnoreCase) >= 0)
                foreach (var p in pieces)
                {
                    var mf = p.r.GetComponent<MeshFilter>();
                    if (mf == null || !(Word(mf.sharedMesh.name, "DoorOuter") || Word(mf.sharedMesh.name, "Door"))) continue;
                    var building = Building(p.r.transform);
                    if (building == null) continue;
                    if (!doors.TryGetValue(building, out var list)) doors[building] = list = new List<Piece>();
                    list.Add(p);
                }
            var wanted = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in pieces)
            {
                string nm = p.r is SkinnedMeshRenderer sk ? sk.sharedMesh.name : p.r.GetComponent<MeshFilter>().sharedMesh.name;
                if (IsKind(nm) || TallOf(nm) >= 0 || IsRailed(nm)) wanted.Add(nm);
            }
            foreach (var kv in doors)
            {
                wanted.Add(kv.Key.sharedMesh.name);
                foreach (var d in kv.Value) wanted.Add(d.r.GetComponent<MeshFilter>().sharedMesh.name);
            }
            Dictionary<string, RawMesh> source = null;                      // (read from the map's bundle when first needed)
            Func<string, RawMesh> raw = name =>
            {
                if (source == null) source = ReadBundle(BundlePath(map.name, uri), wanted);
                return source.TryGetValue(name, out var m) ? m : null;
            };
            if (doors.Count > 0) Doorways(map, doors, pieces, raw);
            if (strength > 0f)
            foreach (var p in pieces)
            {
                var mf = p.r.GetComponent<MeshFilter>();
                var mesh = p.r is SkinnedMeshRenderer sk ? sk.sharedMesh : mf.sharedMesh;
                string name = mesh.name;
                float floor = p.b.min.y, height = p.b.size.y;
                if (height < 0.2f || Mathf.Abs(floor - Mathf.Round(floor)) > 0.06f) continue;   // (standing on a floor level)
                int tall = TallOf(name);
                if (tall >= 0)
                {
                    var tl = Tall[tall];
                    float up = tl.rise * strength;
                    if (up < 0.01f) continue;
                    if (mf == null)
                    {
                        // an animated one (a skinned mesh: the Pokemon Center PC): its object stretched upright from the floor as a whole
                        var root = p.r.transform;
                        while (root.parent != null && root.parent != map.transform) root = root.parent;
                        float f = (height + up) / height;
                        var ls = root.localScale;
                        root.localScale = new Vector3(ls.x, ls.y * f, ls.z);
                        root.position -= new Vector3(0f, (floor - root.position.y) * (f - 1f), 0f);   // (its foot stays on the floor)
                        moved.Add(root);
                    }
                    else if (!Reshape(mf, raw, floor + tl.low, floor + tl.high, up)) continue;
                    p.furniture = true;
                    float top0 = floor + height;
                    raised.Add(new Raised { map = map, foot = p.b, oldTop = top0, rise = up });
                    int on = 0;
                    foreach (var q in pieces)
                    {
                        if (q == p || q.furniture || !On(q.b, p.b, top0)) continue;
                        var qt = q.r.transform;
                        if (Under(qt, moved)) continue;
                        qt.position += new Vector3(0f, up, 0f);
                        q.b.center += new Vector3(0f, up, 0f);
                        q.furniture = true;
                        moved.Add(qt);
                        on++;
                    }
                    n++; lifted += on; reshaped++;
                    if (logged++ < 40)
                        UnityEngine.Debug.Log($"[PcFurniture] {map.name}: {p.r.transform.name} ({name}) {height:F2} -> {height + up:F2} tall ({on} object(s) on it lifted)");
                    continue;
                }
                if (IsRailed(name) && mf != null)
                {
                    float up = RailRise * strength;
                    if (up >= 0.01f && Rails(mf, raw, up))
                    {
                        p.furniture = true;
                        n++; reshaped++;
                        if (logged++ < 40) UnityEngine.Debug.Log($"[PcFurniture] {map.name}: {p.r.transform.name} ({name}) rail {up:F2} higher at its foot");
                    }
                    continue;
                }
                float target = 0f;
                foreach (var k in Kinds)
                    if (Word(name, k.kind) && height <= k.maxHeight) { target = k.target; break; }
                if (target <= 0f) continue;
                float surface = Surface.TryGetValue(name, out var s) ? s : height;
                float want = surface + (target - surface) * strength;
                if (want <= surface + 0.01f) continue;
                float rise = want - surface;
                float oldTop = floor + surface;
                var t = p.r.transform;

                // the legs / sides get longer, the top keeps its thickness; when the model cannot be reshaped: stretched whole
                bool kept = mf != null && Reshape(mf, raw, floor, oldTop - Slab, rise);
                if (kept) reshaped++;
                else
                {
                    float f = want / surface;
                    var ls = t.localScale;
                    t.localScale = new Vector3(ls.x, ls.y * f, ls.z);
                    float drop = p.r.bounds.min.y - floor;
                    t.position -= new Vector3(0f, drop, 0f);
                    moved.Add(t);                                           // (its children were stretched along)
                }
                p.furniture = true;
                n++;
                if (logged++ < 40)
                    UnityEngine.Debug.Log($"[PcFurniture] {map.name}: {t.name} ({name}) surface {surface:F2} -> {want:F2} " +
                                          (kept ? "(top kept)" : $"(stretched x{want / surface:F2})"));
                raised.Add(new Raised { map = map, foot = p.b, oldTop = oldTop, rise = rise });

                // what stands on it rises with it
                foreach (var q in pieces)
                {
                    if (q == p || q.furniture) continue;
                    var qt = q.r.transform;
                    if (Under(qt, moved)) continue;
                    if (!On(q.b, p.b, oldTop)) continue;
                    qt.position += new Vector3(0f, rise, 0f);
                    q.b.center += new Vector3(0f, rise, 0f);
                    q.furniture = true;                                     // (moved once)
                    moved.Add(qt);
                    lifted++;
                }
            }
            if (n > 0)
            {
                UnityEngine.Debug.Log($"[PcFurniture] {map.name}: {n} work surface(s) raised ({reshaped} with the top kept), {lifted} object(s) on them lifted");
                foreach (var e in UnityEngine.Object.FindObjectsByType<FieldObjectEntity>(FindObjectsInactive.Include))
                    Placed(e);                                              // story items placed before the map
            }
        }

        const float DoorTarget = 2.0f;      // a door opening's height for a full-size character (1.68 tall: 30 cm above the head)
        const float DoorBand = 0.5f;        // the wall this high above a door's floor stays (steps, the plinth, the door's foot)

        // the building a door is in: the nearest object above it with a mesh
        static MeshFilter Building(Transform t)
        {
            for (var a = t.parent; a != null; a = a.parent)
            {
                var mf = a.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null && a.GetComponent<MeshRenderer>() != null) return mf;
            }
            return null;
        }

        static void Doorways(GameObject map, Dictionary<MeshFilter, List<Piece>> doors, List<Piece> pieces, Func<string, RawMesh> raw)
        {
            int buildings = 0, panels = 0, others = 0;
            var lifted = new Dictionary<Transform, float>();               // (what each moved attachment was raised by: its children came along)
            foreach (var kv in doors)
            {
                var building = kv.Key;
                var list = kv.Value;
                float floor = float.MaxValue, top = float.MinValue;
                foreach (var d in list) { floor = Mathf.Min(floor, d.b.min.y); top = Mathf.Max(top, d.b.max.y); }
                bool level = true;                                          // (doors on one floor: one band fits them all)
                foreach (var d in list)
                    if (Mathf.Abs(d.b.min.y - floor) > 0.1f || Mathf.Abs(d.b.max.y - top) > 0.1f) level = false;
                float height = top - floor;
                string bname = building.sharedMesh.name;
                if (!level || height < 1.2f || height > 2.4f)
                {
                    if (doorLogged++ < 30) UnityEngine.Debug.Log($"[PcFurniture] {map.name}: {building.name} ({bname}) doors kept - " + (level ? $"{height:F2} tall" : "on more than one floor"));
                    continue;
                }
                float rise = (DoorTarget - height) * doorStrength;
                if (rise < 0.02f) continue;
                float band = floor + DoorBand;
                var bb = building.GetComponent<Renderer>().bounds;
                if (!Reshape(building, raw, band, top, rise))
                {
                    if (doorLogged++ < 30) UnityEngine.Debug.Log($"[PcFurniture] {map.name}: {building.name} ({bname}) doors kept - its model could not be rebuilt");
                    continue;
                }
                buildings++;
                foreach (var d in list)
                {
                    d.furniture = true;
                    var mf = d.r.GetComponent<MeshFilter>();
                    // the panel lengthens where it is plain (empty stretches of its glass or boards): below the handle a little
                    // (the handle, knob and windows keep their size and rise just a little), above it the rest
                    if (PanelBands(mf, raw, floor, height, rise) is float[] bands ? ReshapeBands(mf, raw, bands) : Reshape(mf, raw, band, top, rise))
                    { panels++; continue; }
                    var t = d.r.transform;                                  // (stretched whole from its foot)
                    float f = (height + rise) / height;
                    var ls = t.localScale;
                    t.localScale = new Vector3(ls.x, ls.y * f, ls.z);
                    t.position -= new Vector3(0f, d.r.bounds.min.y - d.b.min.y, 0f);
                    panels++;
                }
                // what is part of the building or on its walls above the band follows the wall: above the doors' top up by rise
                var bt = building.transform;
                foreach (var q in pieces)
                {
                    if (q.furniture || q.r.transform == bt) continue;
                    var qt = q.r.transform;
                    bool part = qt.IsChildOf(bt);
                    var c = q.b.center;
                    bool over = c.x >= bb.min.x - 0.3f && c.x <= bb.max.x + 0.3f && c.z >= bb.min.z - 0.3f && c.z <= bb.max.z + 0.3f;
                    if (!part && !(over && q.b.min.y >= top - 0.05f && q.b.min.y <= bb.max.y)) continue;
                    if (q.b.min.y < band - 0.02f) continue;                 // (from the ground up: stays)
                    float up = q.b.min.y >= top ? rise : (q.b.min.y - band) * rise / (top - band);
                    if (up < 0.005f) continue;
                    // a moved parent (a sign) took this one (its trim) along already: only the rest of its own rise
                    float inherited = 0f;
                    for (var p = qt.parent; p != null; p = p.parent)
                        if (lifted.TryGetValue(p, out float by)) inherited += by;
                    lifted[qt] = up - inherited;
                    qt.position += new Vector3(0f, up - inherited, 0f);
                    q.b.center += new Vector3(0f, up, 0f);
                    q.furniture = true;
                    others++;
                    if (!part && doorLogged++ < 30) UnityEngine.Debug.Log($"[PcFurniture] {map.name}: {qt.name} above {building.name}'s doors raised {up:F2}");
                }
                if (doorLogged++ < 30)
                    UnityEngine.Debug.Log($"[PcFurniture] {map.name}: {building.name} ({bname}) doorways {height:F2} -> {height + rise:F2} ({list.Count} door panel(s))");
            }
            UnityEngine.Debug.Log($"[PcFurniture] {map.name}: {buildings} building(s) with taller doorways, {panels} door panel(s), {others} object(s) on them raised");
        }

        const float HandleRise = 0.1f;      // a door's handle rises this much at most (of the door's rise: 40 %)

        // a door panel's bands (world heights: from, to, rise): the longest vertex-free stretch of its lower part lengthens by the
        // handle's rise, the longest one above that by the rest; null when the panel has no such stretches
        static float[] PanelBands(MeshFilter mf, Func<string, RawMesh> raw, float floor, float height, float rise)
        {
            var data = raw(mf.sharedMesh.name);
            if (data == null || data.vertexCount != mf.sharedMesh.vertexCount) return null;
            var ys = new List<float>();
            foreach (var v in Positions(data)) ys.Add(mf.transform.TransformPoint(v).y);
            float top = floor + height, hr = Mathf.Min(rise * 0.4f, HandleRise);
            if (!Gap(ys, floor + 0.02f, floor + 0.6f * height, out float a1, out float b1)) return null;
            if (!Gap(ys, b1, top - 0.02f, out float a2, out float b2)) return null;
            return new[] { a1, b1, hr, a2, b2, rise - hr };
        }

        // the longest range in [from, to] with no height of ys inside, at least 0.12 (margins of 5 mm off)
        static bool Gap(List<float> ys, float from, float to, out float a, out float b)
        {
            var h = new List<float> { from, to };
            foreach (var y in ys) if (y > from && y < to) h.Add(y);
            h.Sort();
            a = b = 0f;
            float best = 0f;
            for (int i = 1; i < h.Count; i++)
                if (h[i] - h[i - 1] > best) { best = h[i] - h[i - 1]; a = h[i - 1]; b = h[i]; }
            if (best < 0.12f) return false;
            a += 0.005f; b -= 0.005f;
            return true;
        }

        // the mesh, copied with bands (world heights from, to, rise; in order up): each band stretches by its rise, what is above it
        // moves up by it
        static bool ReshapeBands(MeshFilter mf, Func<string, RawMesh> raw, float[] bands)
        {
            var mesh = mf.sharedMesh;
            var t = mf.transform;
            var d = t.InverseTransformDirection(Vector3.up);
            int axis = Mathf.Abs(d.x) > 0.99f ? 0 : Mathf.Abs(d.y) > 0.99f ? 1 : Mathf.Abs(d.z) > 0.99f ? 2 : -1;
            if (axis < 0) return false;
            var unit = Vector3.zero; unit[axis] = 1f;
            float per = t.TransformVector(unit).y;
            if (Mathf.Abs(per) < 1e-5f) return false;
            float py = t.position.y;
            var local = new float[bands.Length];
            var key = new System.Text.StringBuilder(mesh.name + ":" + mesh.vertexCount + ":" + axis + ":bands");
            for (int i = 0; i < bands.Length; i += 3)
            {
                local[i] = (bands[i] - py) / per; local[i + 1] = (bands[i + 1] - py) / per; local[i + 2] = bands[i + 2] / per;
                for (int j = 0; j < 3; j++) key.Append(':').Append(Mathf.RoundToInt(local[i + j] * 1000));
            }
            var k = (mesh.GetEntityId(), key.ToString());
            if (!stretchedMeshes.TryGetValue(k, out var copy))
            {
                var data = raw(mesh.name);
                if (data == null || data.vertexCount != mesh.vertexCount || data.subs.Count != mesh.subMeshCount) return false;
                copy = Copy(mesh.name, data, axis, v =>
                {
                    float y = v[axis], add = 0f;
                    for (int i = 0; i < local.Length; i += 3)
                        add += Mathf.Clamp01((y - local[i]) / (local[i + 1] - local[i])) * local[i + 2];   // (holds for per < 0 too)
                    return y + add;
                });
                if (copy == null) return false;
                stretchedMeshes[k] = copy;
            }
            mf.sharedMesh = copy;
            return true;
        }

        static bool Under(Transform t, List<Transform> moved)
        {
            foreach (var m in moved)
                if (t.IsChildOf(m)) return true;
            return false;
        }

        // standing on a surface: the centre within its footprint, the bottom at its top
        static bool On(Bounds q, Bounds foot, float top)
        {
            var c = q.center;
            if (c.x < foot.min.x - 0.05f || c.x > foot.max.x + 0.05f || c.z < foot.min.z - 0.05f || c.z > foot.max.z + 0.05f) return false;
            return q.min.y >= top - 0.15f && q.min.y <= top + 0.05f;
        }

        /// <summary>EvDataManager.FieldObjectEntityAdd: a story object was placed. One standing on a raised work surface (an item on
        /// a table) has its model raised with it - not the object itself, whose height the game compares with the player's to talk.</summary>
        public static void Placed(FieldObjectEntity e)
        {
            if (e == null || raised.Count == 0 || e is FieldCharacterEntity) return;
            if (!liftedEntities.Add(e)) return;
            var rs = e.GetComponentsInChildren<Renderer>(true);
            bool any = false;
            var b = new Bounds();
            foreach (var r in rs)
            {
                if (r is ParticleSystemRenderer) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            if (!any) { liftedEntities.Remove(e); return; }
            foreach (var x in raised)
            {
                if (x.map == null || !On(b, x.foot, x.oldTop)) continue;
                if (e.transform.childCount == 0) break;                    // (its model is the object itself)
                foreach (Transform c in e.transform)
                    c.position += new Vector3(0f, x.rise, 0f);
                UnityEngine.Debug.Log($"[PcFurniture] story object {e.name} raised {x.rise:F2} with the surface it stands on");
                return;
            }
            liftedEntities.Remove(e);                      // (not on one yet: a map may still load under it)
        }

        // The mesh, copied: the band from floor to cut (world heights) is stretched so that cut rises by rise, everything above
        // moves up by rise unchanged, everything below floor stays. The map meshes are GPU-only (not readable; Unity refuses to read their buffers back, and
        // flagging converted ones readable crashed the player as it read them): the copy is made from the mesh's data in the
        // map's bundle file, read with the converter's own reader.
        static bool Reshape(MeshFilter mf, Func<string, RawMesh> raw, float floor, float cut, float rise)
        {
            var mesh = mf.sharedMesh;
            var t = mf.transform;
            if (cut <= floor + 0.1f) return false;
            // the mesh axis pointing up in the world
            var d = t.InverseTransformDirection(Vector3.up);
            int axis = Mathf.Abs(d.x) > 0.99f ? 0 : Mathf.Abs(d.y) > 0.99f ? 1 : Mathf.Abs(d.z) > 0.99f ? 2 : -1;
            if (axis < 0) return false;
            var unit = Vector3.zero; unit[axis] = 1f;
            float per = t.TransformVector(unit).y;                         // world height per mesh unit along it (signed)
            if (Mathf.Abs(per) < 1e-5f) return false;
            float py = t.position.y;
            float lf = (floor - py) / per, lc = (cut - py) / per, lr = rise / per;
            var key = (mesh.GetEntityId(), mesh.name + ":" + mesh.vertexCount + ":" + axis + ":" + Mathf.RoundToInt(lf * 1000) + ":" + Mathf.RoundToInt(lc * 1000) + ":" + Mathf.RoundToInt(lr * 1000));
            if (!stretchedMeshes.TryGetValue(key, out var copy))
            {
                var data = raw(mesh.name);
                if (data == null || data.vertexCount != mesh.vertexCount || data.subs.Count != mesh.subMeshCount) return false;
                copy = Copy(mesh.name, data, axis, v => Moved(v[axis], lf, lc, lr));
                if (copy == null) return false;
                stretchedMeshes[key] = copy;
            }
            mf.sharedMesh = copy;
            return true;
        }

        static int TallOf(string name)
        {
            for (int i = 0; i < Tall.Length; i++) if (Tall[i].mesh == name) return i;
            return -1;
        }

        // indoor stairs with a rail (the common and room sets; caves and outdoor steps have none)
        static bool IsRailed(string name) =>
            Word(name, "Stair") && (name.StartsWith("SM_C_001_", StringComparison.Ordinal) || name.StartsWith("SM_RO_", StringComparison.Ordinal));

        // A stair's rail raised: the treads' line is fitted from the middle of the stair's width (only treads there); what stands
        // more than 0.2 above it (the rail, the newel post's top, the side panel's top edge) rises by rise at the stair's foot, less
        // up the flight, nothing at its top (where it meets the floor above); from 0.12 to 0.3 above the floor it eases in (the post
        // lengthens). A stair whose treads do not make a line (a stairwell's rail around an opening) stays as it is.
        static bool Rails(MeshFilter mf, Func<string, RawMesh> raw, float rise)
        {
            var mesh = mf.sharedMesh;
            var t = mf.transform;
            if (t.InverseTransformDirection(Vector3.up).y < 0.99f) return false;      // (upright only)
            float per = t.lossyScale.y;
            if (per < 1e-4f) return false;
            float lr = rise / per;
            var key = (mesh.GetEntityId(), mesh.name + ":" + mesh.vertexCount + ":rail:" + Mathf.RoundToInt(lr * 1000));
            if (!stretchedMeshes.TryGetValue(key, out var copy))
            {
                var data = raw(mesh.name);
                if (data == null || data.vertexCount != mesh.vertexCount || data.subs.Count != mesh.subMeshCount) return false;
                var P = Positions(data);
                // the run: the horizontal axis that goes up with the treads
                int run = Mathf.Abs(Corr(P, 0)) >= Mathf.Abs(Corr(P, 2)) ? 0 : 2, wide = 2 - run;
                float w0 = float.MaxValue, w1 = float.MinValue;
                foreach (var v in P) { w0 = Mathf.Min(w0, v[wide]); w1 = Mathf.Max(w1, v[wide]); }
                double su = 0, sy = 0, suu = 0, suy = 0; int k = 0; float H = 0f;
                foreach (var v in P)
                {
                    if (v[wide] <= w0 + 0.25f * (w1 - w0) || v[wide] >= w1 - 0.25f * (w1 - w0) || v.y <= 0.05f) continue;
                    su += v[run]; sy += v.y; suu += v[run] * v[run]; suy += v[run] * v.y; k++;
                    H = Mathf.Max(H, v.y);
                }
                double den = k * suu - su * su;
                if (k < 8 || Math.Abs(den) < 1e-9) return false;
                float a = (float)((k * suy - su * sy) / den), b = (float)((sy - a * su) / k);
                if (Mathf.Abs(a) < 0.5f || Mathf.Abs(a) > 2f || H < 0.5f)
                {
                    Note(mesh.name + ": no sloped flight to raise a rail along (slope " + a.ToString("F2", CultureInfo.InvariantCulture) + ")");
                    return false;
                }
                copy = Copy(mesh.name, data, 1, v =>
                {
                    float line = a * v[run] + b;
                    if (v.y - line <= 0.2f) return v.y;                                 // (the treads, the floor below them)
                    float along = Mathf.Clamp01(line / H);
                    return v.y + lr * (1f - along) * Mathf.Clamp01((v.y - 0.12f) / 0.18f);
                });
                if (copy == null) return false;
                stretchedMeshes[key] = copy;
            }
            mf.sharedMesh = copy;
            return true;
        }

        static Vector3[] Positions(RawMesh m)
        {
            var P = new Vector3[m.vertexCount];
            var bytes = m.streams[m.posStream];
            int st = m.strides[m.posStream];
            for (int i = 0; i < P.Length; i++)
            {
                int o = i * st + m.posOffset;
                P[i] = new Vector3(BitConverter.ToSingle(bytes, o), BitConverter.ToSingle(bytes, o + 4), BitConverter.ToSingle(bytes, o + 8));
            }
            return P;
        }

        // the correlation of an axis with the height, over what stands above 0.15
        static float Corr(Vector3[] P, int axis)
        {
            double n = 0, sx = 0, sy = 0, sxx = 0, syy = 0, sxy = 0;
            foreach (var v in P)
            {
                if (v.y <= 0.15f) continue;
                n++; sx += v[axis]; sy += v.y; sxx += v[axis] * v[axis]; syy += v.y * v.y; sxy += v[axis] * v.y;
            }
            double cov = n * sxy - sx * sy, vx = n * sxx - sx * sx, vy = n * syy - sy * sy;
            return vx <= 1e-12 || vy <= 1e-12 ? 0f : (float)(cov / Math.Sqrt(vx * vy));
        }

        static float Moved(float v, float lf, float lc, float lr)
        {
            // in mesh units along the up axis (per may be negative: lf > lc then, and the same formula holds)
            if ((lc - lf) * (v - lc) > 0f) return v + lr;                  // above the cut
            if ((lc - lf) * (v - lf) <= 0f) return v;                      // below the stretched band
            return lf + (v - lf) * (lc - lf + lr) / (lc - lf);
        }

        // a mesh's data as its bundle holds it (Unity 2019.4 layout, converted for this platform)
        sealed class RawMesh
        {
            public int vertexCount, posStream, posOffset;
            public VertexAttributeDescriptor[] attrs;
            public byte[][] streams;                    // per stream: its bytes
            public int[] strides;
            public IndexFormat indexFormat;
            public byte[] indices;
            public List<SubMeshDescriptor> subs = new List<SubMeshDescriptor>();
        }

        // the bundle file a map came from: its uri ("fields/area002") under its project's folder (AssetAssistant/Environments),
        // else Environments/prefab_map/<zone> ("T01R0101(Clone)" -> t01r0101); in the top mod layer that has it
        static string BundlePath(string mapName, string uri)
        {
            string aa = Path.Combine(PcData.StreamingAssets, "AssetAssistant");
            if (!string.IsNullOrEmpty(uri))
            {
                var dirs = new List<string> { "Environments" };
                try { foreach (var d in Directory.GetDirectories(aa)) dirs.Add(Path.GetFileName(d)); } catch (Exception) { }
                foreach (var d in dirs)
                {
                    string p = PcMods.Resolve(Path.Combine(aa, d, uri));
                    if (File.Exists(p)) return p;
                }
            }
            string zone = mapName.Replace("(Clone)", "").Trim().ToLowerInvariant();
            return PcMods.Resolve(Path.Combine(aa, "Environments", "prefab_map", zone));
        }

        // the wanted meshes' data in a bundle file
        static Dictionary<string, RawMesh> ReadBundle(string path, HashSet<string> wanted)
        {
            var found = new Dictionary<string, RawMesh>(StringComparer.Ordinal);
            string label = Path.GetFileName(path);
            try
            {
                if (!File.Exists(path)) { Note(label + ": no bundle file " + path); return found; }
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var archive = PcConvert.UnityFs.Read(File.ReadAllBytes(path));
                var entries = new Dictionary<string, byte[]>(StringComparer.Ordinal);
                foreach (var e in archive.Entries) entries[e.Name] = e.Data;
                foreach (var e in archive.Entries)
                {
                    if (e.IsStream) continue;
                    var sf = PcConvert.SerializedFile.Read(e.Data, e.Name);
                    foreach (var o in sf.TableOrder)
                    {
                        if (o.ClassId != 43) continue;
                        string name = PeekName(o);                         // (m_Name comes first: the others are not read)
                        if (name == null || !wanted.Contains(name) || found.ContainsKey(name)) continue;
                        Dictionary<string, object> t;
                        try { t = PcConvert.TypeValue.ReadObject(o); }
                        catch (PcConvert.TrailingBytesException x) { t = x.Value; }
                        var m = Parse(t, entries);
                        if (m != null) found[name] = m;
                        else Note(label + ": " + name + " - a layout this does not read");
                    }
                }
                UnityEngine.Debug.Log($"[PcFurniture] {label}: {found.Count} of {wanted.Count} mesh(es) read from the bundle in {sw.ElapsedMilliseconds} ms");
            }
            catch (Exception ex) { Note(label + ": " + ex.Message); }
            return found;
        }

        static string PeekName(PcConvert.SerializedObject o)
        {
            var d = o.Data;
            if (d == null || d.Length < 4 || o.File.BigEndianData) return null;
            int len = BitConverter.ToInt32(d, 0);
            if (len < 0 || 4 + len > d.Length) return null;
            return System.Text.Encoding.UTF8.GetString(d, 4, len);
        }

        static void Note(string s) { if (unreadable++ < 5) UnityEngine.Debug.Log("[PcFurniture] stretched whole - " + s); }

        static bool IsKind(string name)
        {
            foreach (var k in Kinds) if (Word(name, k.kind)) return true;
            return false;
        }

        static int I(object v) => Convert.ToInt32(v, CultureInfo.InvariantCulture);
        static float Fl(object v) => Convert.ToSingle(v, CultureInfo.InvariantCulture);

        static RawMesh Parse(Dictionary<string, object> t, Dictionary<string, byte[]> entries)
        {
            if (I(t["m_MeshCompression"]) != 0) return null;
            if (t.TryGetValue("m_Shapes", out var sh) && sh is Dictionary<string, object> shd && shd.TryGetValue("vertices", out var sv) && sv is System.Collections.IList svl && svl.Count > 0) return null;
            var vd = (Dictionary<string, object>)t["m_VertexData"];
            var m = new RawMesh { vertexCount = I(vd["m_VertexCount"]) };
            byte[] data = vd["m_DataSize"] as byte[];
            var sd = (Dictionary<string, object>)t["m_StreamData"];
            if (Convert.ToInt64(sd["size"]) > 0)
            {
                string sp = (string)sd["path"];
                if (!entries.TryGetValue(sp.Substring(sp.LastIndexOf('/') + 1), out var res)) return null;
                long off = Convert.ToInt64(sd["offset"]), size = Convert.ToInt64(sd["size"]);
                if (off + size > res.Length) return null;
                data = new byte[size];
                Buffer.BlockCopy(res, (int)off, data, 0, (int)size);
            }
            if (data == null || m.vertexCount == 0) return null;
            // the channels: index = VertexAttribute, format = VertexAttributeFormat (the same numbering since 2019), dimension in
            // the low four bits; in each stream in attribute order, back to back
            var channels = (System.Collections.IList)vd["m_Channels"];
            var attrs = new List<VertexAttributeDescriptor>();
            var strides = new int[4];
            m.posStream = -1;
            for (int i = 0; i < channels.Count && i < 14; i++)
            {
                var c = (Dictionary<string, object>)channels[i];
                int dim = I(c["dimension"]) & 0xF;
                if (dim == 0) continue;
                int stream = I(c["stream"]), offset = I(c["offset"]), fmt = I(c["format"]);
                if (stream > 3 || fmt > 11) return null;
                if (offset != strides[stream]) return null;
                var f = (VertexAttributeFormat)fmt;
                attrs.Add(new VertexAttributeDescriptor((VertexAttribute)i, f, dim, stream));
                if (i == 0)
                {
                    if (f != VertexAttributeFormat.Float32 || dim != 3) return null;
                    m.posStream = stream; m.posOffset = offset;
                }
                strides[stream] += dim * (fmt == 0 || fmt >= 10 ? 4 : fmt == 1 || (fmt >= 4 && fmt <= 5) || (fmt >= 8 && fmt <= 9) ? 2 : 1);
            }
            if (m.posStream < 0) return null;
            m.attrs = attrs.ToArray();
            m.strides = strides;
            m.streams = new byte[4][];
            int at = 0;
            for (int s = 0; s < 4; s++)
            {
                if (strides[s] == 0) continue;
                at = (at + 15) & ~15;                                   // (each stream starts 16-aligned)
                int len = strides[s] * m.vertexCount;
                if (at + len > data.Length) return null;
                m.streams[s] = new byte[len];
                Buffer.BlockCopy(data, at, m.streams[s], 0, len);
                at += len;
            }
            m.indexFormat = I(t["m_IndexFormat"]) == 1 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            m.indices = t["m_IndexBuffer"] as byte[];
            if (m.indices == null) return null;
            int isz = m.indexFormat == IndexFormat.UInt32 ? 4 : 2;
            foreach (Dictionary<string, object> sub in (System.Collections.IList)t["m_SubMeshes"])
            {
                var d = new SubMeshDescriptor(I(sub["firstByte"]) / isz, I(sub["indexCount"]), (MeshTopology)I(sub["topology"]))
                {
                    baseVertex = I(sub["baseVertex"]),
                };
                m.subs.Add(d);
            }
            return m;
        }

        static Mesh Copy(string name, RawMesh raw, int axis, Func<Vector3, float> up)
        {
            Mesh mesh = null;
            try
            {
                bool trace = traced++ < 2;
                mesh = new Mesh { name = name + " (raised)", indexFormat = raw.indexFormat };
                mesh.SetVertexBufferParams(raw.vertexCount, raw.attrs);
                for (int s = 0; s < 4; s++)
                {
                    if (raw.streams[s] == null) continue;
                    var bytes = (byte[])raw.streams[s].Clone();
                    if (s == raw.posStream)
                        for (int i = 0; i < raw.vertexCount; i++)
                        {
                            int o = i * raw.strides[s] + raw.posOffset;
                            var p = new Vector3(BitConverter.ToSingle(bytes, o), BitConverter.ToSingle(bytes, o + 4), BitConverter.ToSingle(bytes, o + 8));
                            Buffer.BlockCopy(BitConverter.GetBytes(up(p)), 0, bytes, o + axis * 4, 4);
                        }
                    mesh.SetVertexBufferData(bytes, 0, 0, bytes.Length, s);
                }
                int ic = raw.indices.Length / (raw.indexFormat == IndexFormat.UInt32 ? 4 : 2);
                mesh.SetIndexBufferParams(ic, raw.indexFormat);
                if (raw.indexFormat == IndexFormat.UInt16)
                {
                    var u = new ushort[ic]; Buffer.BlockCopy(raw.indices, 0, u, 0, ic * 2);
                    mesh.SetIndexBufferData(u, 0, 0, ic);
                }
                else
                {
                    var u = new uint[ic]; Buffer.BlockCopy(raw.indices, 0, u, 0, ic * 4);
                    mesh.SetIndexBufferData(u, 0, 0, ic);
                }
                mesh.subMeshCount = raw.subs.Count;
                for (int i = 0; i < raw.subs.Count; i++) mesh.SetSubMesh(i, raw.subs[i]);
                mesh.RecalculateBounds();
                mesh.UploadMeshData(true);
                if (trace) UnityEngine.Debug.Log($"[PcFurniture] {name}: rebuilt from its bundle ({raw.vertexCount} vertices, {raw.attrs.Length} attributes, {ic} indices)");
                return mesh;
            }
            catch (Exception ex)
            {
                Note(name + ": " + ex.Message);
                if (mesh != null) UnityEngine.Object.Destroy(mesh);   // (the half-built copy: the caller falls back to scaling)
                return null;
            }
        }

        // "SM_RO_005_Counter_01" has the word Counter; "SM_C_001_CounterTop" does not
        static bool Word(string name, string word)
        {
            foreach (var part in name.Split('_'))
                if (string.Equals(part, word, StringComparison.Ordinal)) return true;
            return false;
        }
    }
}
#endif
