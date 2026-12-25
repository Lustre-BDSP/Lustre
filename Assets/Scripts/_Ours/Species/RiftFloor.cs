#if !SWITCH
// National Dex, distortion rifts: the wide floor of a visit in place of the room's walkway (a large
// platform). Everything is the game's own, taken from the player's data as the visit begins: the ground, rim rocks and
// light beams of the Distortion World's battle arena, so walking there and fighting there is one place. The room keeps its crystal islands,
// moved outwards. Without that arena in the player's data the visit has the walkway (RiftTable.WideFloor false: always).
// Walking: for the visit the zone has a grid of its own (free inside the rim, blocked outside; the steps sound like rock), one flat ground, a
// ring of walls. They go when the visit ends; the map itself is new each time it loads.
using System;
using System.Collections;
using System.Collections.Generic;
using PcPlatform;
using SmartPoint.AssetAssistant;
using UnityEngine;
using XLSXContent;

namespace NatDex
{
    public static class RiftFloor
    {
        const string Arena = "bg/arenas/ground/g045", Disc = "SM_Battle_045_01", FarBoards = "SM_B_045_IslandBoard", Beams = "SM_B_045_EffWater";
        internal static string TestArena;                        // tests: another name (one that is not there)
        internal const float Radius = 19f, Walk = 10.8f;         // metres, one cell each: four trainers with their Pokemon around a boss; the rocks of the rim
        const float Height = 2f, Wait = 10f;
        const int Rock = 67;                                     // the step sound of rock (MapAttributeExTable)
        // where the player comes in, looking north; the Pokemon; a tiny one, near the player; the tear back
        internal static readonly Vector2Int Edge = new Vector2Int(16, 24), Middle = new Vector2Int(16, 15), Near = new Vector2Int(14, 20), Tear = new Vector2Int(19, 21);
        internal static readonly Vector3 Centre = new Vector3(-16f, Height, 15f);

        static string bundle;
        static GameObject prefab, root;
        static MapInfo.SheetZoneData sheet;
        static AttributeMatrix grid, sounds, before, soundsBefore;
        static bool loading;

        internal static bool Ready { get { return prefab != null; } }
        internal static bool Built { get { return root != null; } }

        /// <summary>The arena's ground, through the game's own asset layer. Ready afterwards, or not: then the visit has the walkway.</summary>
        internal static IEnumerator Load()
        {
            if (!RiftTable.WideFloor || prefab != null) yield break;
            if (loading) { while (loading) yield return null; yield break; }
            string name = TestArena ?? Arena;
            if (!AssetManager.IsExistAssetBundle(name)) { PcConfig.Log("RIFT: no " + name + ", the walkway stays"); yield break; }
            loading = true;
            bundle = name;
            var ask = AssetManager.AppendAssetBundleRequest(name, true, null, null);
            AssetManager.DispatchRequests(null);
            float until = Time.unscaledTime + Wait;
            while (ask.assetBundleRequest != null && ask.assetBundleRequest.status < RequestStatus.Complete && Time.unscaledTime < until) yield return null;
            loading = false;
            if (bundle == null) { AssetManager.UnloadAssetBundle(name); yield break; }        // (given up meanwhile)
            var assets = ask.assetBundleRequest?.cache?.loadedAssets;
            if (assets != null)
                foreach (var a in assets)
                    if (a is GameObject g && Array.Exists(g.GetComponentsInChildren<Renderer>(true), r => r.name == Disc)) { prefab = g; break; }
            if (prefab != null) yield break;
            PcConfig.Log("RIFT: " + name + " did not load, the walkway stays");
            AssetManager.UnloadAssetBundle(name);
            bundle = null;
        }

        /// <summary>As soon as the room is there (again, after a battle).</summary>
        internal static void Build(ZoneID zone)
        {
            root = new GameObject("RiftFloor");
            var arena = UnityEngine.Object.Instantiate(prefab, root.transform);
            arena.SetActive(true);
            Bounds disc = default;
            foreach (var r in arena.GetComponentsInChildren<Renderer>(true))
            {
                r.gameObject.layer = 0;
                if (r.name.StartsWith(FarBoards, StringComparison.Ordinal)) r.enabled = false;     // (flat pictures of far rocks, for the battle's low camera)
                if (r.name == Disc) disc = r.bounds;
            }
            float scale = Radius * 2f / Mathf.Min(disc.size.x, disc.size.z);
            Vector3 middle = (disc.center - arena.transform.position) * scale + Vector3.up * .5f * disc.size.y * scale;
            arena.transform.localScale *= scale;
            arena.transform.position = Centre - middle;
            Mounds(arena);
            Room();
            Ground();
            Grid(zone);
            Frame();
            GameManager.fieldCamera.FixedPosition();
            PcTest.Probe("rift_floor");
        }

        // The arena's mounds cover holes in its ground, so they stay where they are, and nobody can walk into one (Grid, Ground). Those on the
        // camera's side are pressed down, so that they never hide the player.
        static readonly List<Rect> mounds = new List<Rect>();
        static void Mounds(GameObject arena)
        {
            const float Flat = .22f, Low = .6f, Share = .95f;
            mounds.Clear();
            var middle = new Vector2(Centre.x, Centre.z);
            foreach (var r in arena.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!r.enabled || r.name == Disc || r.name.StartsWith(Beams, StringComparison.Ordinal)) continue;
                Bounds b = r.bounds;
                float high = b.max.y - Height;
                if (high < Flat || b.min.y > Height + 2f) continue;
                Vector2 size = new Vector2(b.size.x, b.size.z) * Share;
                var ground = new Rect(new Vector2(b.center.x, b.center.z) - size * .5f, size);
                if (Vector2.Distance(Vector2.Max(ground.min, Vector2.Min(ground.max, middle)), middle) < Walk + 1f) mounds.Add(ground);
                Vector3 way = b.center - Centre;
                way.y = 0f;
                if (way.z < .6f * way.magnitude || high < Low) continue;
                var pivot = new GameObject("Low").transform;
                pivot.SetParent(arena.transform, false);
                pivot.position = new Vector3(b.center.x, Height, b.center.z);
                pivot.rotation = Quaternion.identity;
                r.transform.SetParent(pivot, true);
                pivot.localScale = Vector3.Scale(pivot.localScale, new Vector3(1f, Low / high, 1f));
            }
            PcConfig.Log("RIFT: " + mounds.Count + " mounds within reach; free: the player's cell " + Free(Edge) + ", the tear's " + Free(Tear) + ", a tiny Pokemon's " + Free(Near) + ", the Pokemon's " + Free(Middle));
        }

        // (heaps are round: the corners of the box around one are free)
        static bool Free(Vector2Int cell)
        {
            return !mounds.Exists(m =>
            {
                float x = (-cell.x - m.center.x) / (m.width * .5f + .4f), y = (cell.y - m.center.y) / (m.height * .5f + .4f);
                return x * x + y * y < 1f;
            });
        }

        // The walkway goes, with its walls and the door at its end; the islands move out, and every second one of those above goes, or they
        // hide the sky. The view past the Pokemon stays open: there the sky has its middle.
        static void Room()
        {
            int seen = 0;
            foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>())
            {
                if (!RiftRoom.OfRoom(r.transform)) continue;
                if (r.name == "P_D_064_FloorTile_02" || r.name == "P_D_064_FloorCliff_02" || r.name == "Plane" || r.name == "Plane (1)" || r.name.StartsWith("P_C_001_ComWall_01", StringComparison.Ordinal))
                {
                    r.gameObject.SetActive(false);
                    continue;
                }
                if (!r.name.StartsWith("P_D_063_CrystalRock", StringComparison.Ordinal)) continue;
                Vector3 d = r.bounds.center - Centre; d.y = 0f;
                float half = .5f * Mathf.Max(r.bounds.size.x, r.bounds.size.z), free = Mathf.Max(Radius + half + 5f, d.magnitude * 1.6f);
                if (d.z < 0f && Mathf.Abs(d.x) < -.8f * d.z || r.bounds.center.y > 6f && (++seen & 1) == 0) { r.gameObject.SetActive(false); continue; }
                r.transform.position += (d.sqrMagnitude < .01f ? Vector3.back : d.normalized) * (free - d.magnitude);
            }
            foreach (var c in UnityEngine.Object.FindObjectsByType<BoxCollider>())
                if (c.name.StartsWith("BoxCollision", StringComparison.Ordinal) && RiftRoom.OfRoom(c.transform)) c.gameObject.SetActive(false);
            foreach (var door in EntityManager.fieldDoorObjects) if (door != null) door.doorEnable = false;       // (the tear is the way back)
        }

        static void Ground()
        {
            var flat = new GameObject("Ground") { layer = Layer.GroundLayer };
            flat.transform.SetParent(root.transform, false);
            flat.transform.position = Centre - Vector3.up * .5f;
            flat.AddComponent<BoxCollider>().size = new Vector3(Radius * 2f + 4f, 1f, Radius * 2f + 4f);
            const int Walls = 32;
            for (int i = 0; i < Walls; i++)
            {
                var wall = new GameObject("Wall") { layer = Layer.ObstacleLayer };
                wall.transform.SetParent(root.transform, false);
                float a = i * 2f * Mathf.PI / Walls;
                wall.transform.SetPositionAndRotation(Centre + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (Walk + .7f) + Vector3.up * 3f, Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f));
                wall.AddComponent<BoxCollider>().size = new Vector3(.8f, 10f, Walk * .24f);
            }
            foreach (var m in mounds)
            {
                var wall = new GameObject("Mound") { layer = Layer.ObstacleLayer };
                wall.transform.SetParent(root.transform, false);
                wall.transform.position = new Vector3(m.center.x, Height + 3f, m.center.y);
                wall.AddComponent<BoxCollider>().size = new Vector3(m.width * .92f, 10f, m.height * .38f);
                wall.AddComponent<BoxCollider>().size = new Vector3(m.width * .7f, 10f, m.height * .7f);
                wall.AddComponent<BoxCollider>().size = new Vector3(m.width * .38f, 10f, m.height * .92f);
            }
        }

        static void Grid(ZoneID zone)
        {
            if (sheet != null) return;                                          // (still ours: back from a battle)
            var data = GameManager.mapInfo[(int)zone];
            int free = data.Attribute[0, 0][16, 19], shut = data.Attribute[0, 0][1, 1];       // (a cell of the walkway, one beside it)
            grid = Cells(free, shut, true);
            sounds = Cells(Rock * 1000 + Rock, 0, false);                               // (above and below the height that parts two floors)
            (before, soundsBefore, sheet) = (data.Attribute, data.AttributeEx, data);
            (data.Attribute, data.AttributeEx) = (grid, sounds);
        }

        static AttributeMatrix Cells(int inside, int outside, bool around)
        {
            var block = ScriptableObject.CreateInstance<AttributeBlock>();
            block.Width = 32;
            block.Attributes = new int[32 * 32];
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                    block.Attributes[x + 32 * y] = Vector2.Distance(new Vector2(x, y), new Vector2(-Centre.x, Centre.z)) <= Walk + .5f && (!around || Free(new Vector2Int(x, y)) && new Vector2Int(x, y) != Tear) ? inside : outside;
            var matrix = ScriptableObject.CreateInstance<AttributeMatrix>();
            matrix.Width = 1;
            matrix.AttributeBlocks = new[] { block };
            return matrix;
        }

        // ---- the camera: follows the player; how far away and how flat goes with the Pokemon's size

        const float Arrival = .3f, Pull = .6f;
        static float view = Arrival, viewTo = Arrival;

        /// <summary>For a Pokemon this tall and wide (metres).</summary>
        internal static void Fit(float big) { viewTo = Mathf.InverseLerp(.5f, 12f, big); }

        internal static void Frame()
        {
            if (root == null) return;
            view = Mathf.MoveTowards(view, viewTo, Pull * Time.deltaTime);
            var camera = GameManager.fieldCamera;
            if (camera.GetPanCameraFlag()) camera.SetPanCameraFlag(false);      // (the room's own camera only slides along the walkway; it comes back after a battle)
            camera.SetTempNormalCamera(Mathf.Lerp(15f, 11f, view), 40f, Mathf.Lerp(8.5f, 26f, view));      // (flat: a third of the picture is sky)
            // (it looks a little ahead of the player and up, so that both are in the picture)
            camera.offset = new Vector3(0f, Mathf.Lerp(1f, 3.5f, view), Mathf.Lerp(-1.2f, -3f, view));
        }

        /// <summary>The visit is over.</summary>
        internal static void Clear()
        {
            if (sheet != null)
            {
                (sheet.Attribute, sheet.AttributeEx) = (before, soundsBefore);
                foreach (var m in new[] { grid, sounds }) { UnityEngine.Object.Destroy(m.AttributeBlocks[0]); UnityEngine.Object.Destroy(m); }
                sheet = null;
                if (GameManager.fieldCamera != null)
                {
                    GameManager.fieldCamera.offset = Vector3.zero;
                    if (PlayerWork.zoneID != ZoneID.UNKNOWN) GameManager.fieldCamera.SetPanCameraFlag(GameManager.mapInfo[(int)PlayerWork.zoneID].RoomPanCamera);
                }
            }
            if (root != null) UnityEngine.Object.Destroy(root);
            root = null;
            view = viewTo = Arrival;
            prefab = null;
            if (bundle != null && !loading) AssetManager.UnloadAssetBundle(bundle);
            bundle = null;
        }
    }
}
#endif
