#if !SWITCH
// National Dex, distortion rifts: what surrounds the platform of a visit - a sky of our own (Udpr/RiftSky) with the place where the player
// opened the tear woven into it, bent round its middle and mirrored (RiftOutside: the
// distorted view is part of the background, beside the vortex), and the room's crystal islands once more
// as mirrored pairs farther out. Which sky: RiftTable.Sky. The battle shows the same one: this object stays while the scene
// changes, and takes the place of the arena's own sky there.
using System.Collections;
using System.Collections.Generic;
using PcPlatform;
using UnityEngine;

namespace NatDex
{
    public sealed class RiftSky : MonoBehaviour
    {
        const string RoomSky = "P_D_063_SkyWall_01", ArenaSky = "SM_B_032_SkySphere_03";
        internal static int Look = RiftTable.Sky;
        internal static Vector4 Weave = new Vector4(RiftTable.SkyOutside, 3f, 0f, .15f);        // how strong, how far wound up at the eye, (how much smaller: as it fits), how blue
        internal static Shader shader;
        internal static bool? simpleTest;
        internal static float laterTest;            // tests: the sky as it is after so many seconds
        static RiftSky now;
        static Texture2D noise;

        readonly List<(Transform at, Vector3 home, float phase)> drifting = new List<(Transform, Vector3, float)>();
        readonly List<Object> made = new List<Object>();
        GameObject islands;
        MeshRenderer dome;
        Material sky;
        bool battle, replaced;
        float time, nextLook;
        Vector3 field;

        /// <summary>Phones and cards with little memory: one layer of cloud, no place outside, no islands.</summary>
        static bool Simple { get { return simpleTest ?? (Application.isMobilePlatform || SystemInfo.graphicsMemorySize < 2500); } }

        /// <summary>What a visit's sky needs, made while the player reads the hint of the tear (at: where it stands).</summary>
        internal static IEnumerator Prepare(Vector3 at)
        {
            if (!RiftTable.WideFloor || Look == 0) yield break;
            if (shader == null) shader = Resources.Load<Shader>("Udpr/RiftSky");
            if (shader == null || !shader.isSupported) { PcConfig.Log("RIFT: no sky shader, the room keeps its own"); yield break; }
            if (!Simple && Weave.x > 0f) yield return RiftOutside.Take(at, shader);
            if (noise == null) yield return Noise();
        }

        internal static void Show(Vector3 centre, float radius)
        {
            if (Look == 0 || now != null || shader == null || !shader.isSupported || noise == null) return;
            var go = new GameObject("RiftSky");
            DontDestroyOnLoad(go);
            now = go.AddComponent<RiftSky>();
            now.Make(centre, radius);
        }

        internal static void Clear()
        {
            if (now != null) Destroy(now.gameObject);
            now = null;
            RiftOutside.Clear();
        }

        void OnDestroy() { foreach (var o in made) if (o != null) Destroy(o); }

        // The light of the hour outside: dusk there is dusk here.
        static Color Hour()
        {
            switch (GameManager.currentPeriodOfDay)
            {
                case PeriodOfDay.Morning: return new Color(1.12f, .98f, .92f);
                case PeriodOfDay.Evening: return new Color(1.55f, .82f, .62f);
                case PeriodOfDay.Night: case PeriodOfDay.Midnight: return new Color(.62f, .68f, .88f);
                default: return Color.white;
            }
        }

        void Make(Vector3 centre, float radius)
        {
            field = centre;
            sky = new Material(shader) { renderQueue = 2499 };
            made.Add(sky);
            sky.SetTexture("_Noise", noise);
            sky.SetFloat("_Look", Look - 1);
            sky.SetFloat("_Simple", Simple ? 1f : 0f);
            still = 1f;
            later = laterTest;
            Pace();
            sky.SetColor("_Tint", Hour());
            if (RiftOutside.Picture != null) sky.SetTexture("_Outside", RiftOutside.Picture);
            Middle();
            var mesh = Ball(20, 12);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 5000f);
            made.Add(mesh);
            var go = new GameObject("Sky");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            dome = go.AddComponent<MeshRenderer>();
            dome.sharedMaterial = sky;
            dome.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            islands = new GameObject("Islands");
            islands.transform.SetParent(transform, false);
            islands.transform.position = centre;
            if (!Simple) Islands(radius);
            LateUpdate();
        }

        // How fast it turns. The shader's clock is (time + _Later) * _Still: when Reduce Flashing is switched during a visit, _Later makes up for
        // it, so that the sky goes on from where it is.
        float still, later;
        void Pace()
        {
            float now = PcScreenAdjust.ReduceFlashing ? .1f : 1f;
            if (dome != null && now == still) return;
            if (dome != null) later = (Time.time + later) * still / now - Time.time;
            still = now;
            sky.SetFloat("_Still", still);
            sky.SetFloat("_Later", later);
        }

        /// <summary>The whirl's clock now (tests).</summary>
        internal static float Clock { get { return now != null ? (Time.time + now.later) * now.still : 0f; } }

        // The middle of the whirl: just above the platform's far rim, where the player looks; in the battle over the opponent.
        // The horizon of the place outside is just above the picture, so that its things hang into it.
        void Middle()
        {
            float horizon = battle ? .19f : .115f;
            var weave = Weave;
            if (RiftOutside.Picture == null) weave.x = 0f;
            // (its highest things end just before the eye; whoever stands near the tear hangs on the other side of it, in a size of their own)
            bool someone = RiftOutside.WhoFeet < 0f;
            float feet = !someone ? horizon : battle ? .18f : .095f;
            float Smaller(float tall, float room) { return Mathf.Clamp(1.1f * tall / room, 1.6f, 4.4f); }
            weave.z = Smaller(RiftOutside.Tall, horizon);
            sky.SetVector("_Axis", (battle ? new Vector3(0f, .16f, -1f) : new Vector3(0f, -.02f, -1f)).normalized);
            sky.SetVector("_Place", new Vector4(RiftOutside.Best, horizon, RiftOutside.Who, feet));
            sky.SetVector("_Middle", battle ? Vector3.zero : field);
            sky.SetVector("_Weave", weave);
            sky.SetVector("_Who", new Vector4(RiftOutside.WhoFeet, Smaller(RiftOutside.WhoTall, feet), someone ? 1f : 0f, 0f));
        }

        // The room's own islands as pairs, one the mirror picture of the other below it, in three distances, beside the whirl.
        void Islands(float radius)
        {
            var random = new System.Random(5);
            float R(float a, float b) { return a + (float)random.NextDouble() * (b - a); }
            var rocks = new List<MeshRenderer>();
            foreach (var r in FindObjectsByType<MeshRenderer>()) if (r.name.StartsWith("P_D_063_CrystalRock_0", System.StringComparison.Ordinal)) rocks.Add(r);
            rocks.Sort((p, q) => string.CompareOrdinal(p.name, q.name));
            for (int i = 0; i < 9 && rocks.Count > 0; i++)
            {
                var from = rocks[random.Next(rocks.Count)];
                float a = i * 2.39996f + .6f, far = radius + 30f + i % 3 * 22f, big = .8f + .5f * (i % 3), y = -16f + i % 4 * 5f;
                if (Mathf.Sin(a) < 0f && Mathf.Abs(Mathf.Cos(a)) < .4f) a += Mathf.Cos(a) < 0f ? -.5f : .5f;
                var pair = new GameObject("Pair").transform;
                pair.SetParent(islands.transform, false);
                for (int side = 0; side < 2; side++)
                {
                    var half = new GameObject(side == 0 ? "Above" : "Below").transform;
                    half.SetParent(pair, false);
                    var one = new GameObject(from.name);
                    one.transform.SetParent(half, false);
                    one.transform.localPosition = from.transform.position - from.bounds.center + Vector3.up * .55f * from.bounds.size.y;
                    one.transform.localRotation = from.transform.rotation;
                    one.transform.localScale = from.transform.lossyScale;
                    if (side == 1) half.localScale = new Vector3(1f, -1f, 1f);
                    one.AddComponent<MeshFilter>().sharedMesh = from.GetComponent<MeshFilter>().sharedMesh;
                    var mr = one.AddComponent<MeshRenderer>();
                    mr.sharedMaterials = from.sharedMaterials;
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                pair.localScale = Vector3.one * big;
                pair.localRotation = Quaternion.Euler(R(-12f, 12f), R(0f, 360f), R(-12f, 12f));
                drifting.Add((pair, new Vector3(Mathf.Cos(a) * far, y, Mathf.Sin(a) * far), i));
            }
        }

        void LateUpdate()
        {
            // (only in the room and in the battle: an evolution or another scene in between has its own surroundings)
            var scene = GameManager.connector != null ? GameManager.connector.sceneID : SceneID.Unknown;
            bool here = scene == SceneID.Battle || scene == SceneID.Field;
            if (dome.enabled != here) { dome.enabled = here; islands.SetActive(here); replaced = false; }
            Pace();
            if (!here) return;
            time += Time.deltaTime * (PcScreenAdjust.ReduceFlashing ? .3f : 1f);
            foreach (var d in drifting)
                d.at.localPosition = d.home + new Vector3(Mathf.Sin(time * .11f + d.phase) * 1.2f, Mathf.Sin(time * .23f + d.phase * 1.7f) * .9f, Mathf.Cos(time * .09f + d.phase) * 1.2f);
            bool fights = scene == SceneID.Battle;
            if (fights != battle)
            {
                battle = fights;
                replaced = false;
                Middle();
                foreach (var t in GetComponentsInChildren<Transform>(true)) t.gameObject.layer = fights ? Layer.FieldLayer : Layer.DefaultLayer;
                islands.transform.localScale = Vector3.one * (fights ? 1.7f : 1f);
                islands.transform.position = fights ? Vector3.zero : field;
            }
            // (each scene comes with a sky of its own, a little later than itself)
            if (replaced || Time.unscaledTime < nextLook) return;
            nextLook = Time.unscaledTime + .1f;
            foreach (var r in FindObjectsByType<MeshRenderer>())
                if (r.name == (fights ? ArenaSky : RoomSky)) { r.enabled = false; replaced = true; }
        }

        // ---- made once

        // (spread over frames: a phone needs a moment for it)
        static IEnumerator Noise()
        {
            const int Size = 256;
            var pixels = new Color32[Size * Size];
            var grids = new float[4][];
            var random = new System.Random(11);
            for (int c = 0; c < 4; c++) { grids[c] = new float[64 * 64]; for (int i = 0; i < 4096; i++) grids[c][i] = (float)random.NextDouble(); }
            // value noise that tiles: a grid of n cells across the picture
            float V(float[] g, float x, float y, int n)
            {
                int x0 = (int)x, y0 = (int)y;
                float fx = x - x0, fy = y - y0;
                fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
                float G(int a, int b) { return g[(a % n) + (b % n) * 64]; }
                return Mathf.Lerp(Mathf.Lerp(G(x0, y0), G(x0 + 1, y0), fx), Mathf.Lerp(G(x0, y0 + 1), G(x0 + 1, y0 + 1), fx), fy);
            }
            // cells around scattered points: how much farther the second nearest point is than the nearest (0 on the border between two)
            const int Cells = 9;
            float Border(float x, float y)
            {
                float one = 9f, two = 9f;
                int cx = (int)(x * Cells), cy = (int)(y * Cells);
                for (int j = -1; j <= 1; j++)
                    for (int i = -1; i <= 1; i++)
                    {
                        int k = (cx + i + Cells) % Cells + (cy + j + Cells) % Cells * 64;
                        float dx = cx + i + grids[2][k] - x * Cells, dy = cy + j + grids[2][k + 2048] - y * Cells, d = Mathf.Sqrt(dx * dx + dy * dy);
                        if (d < one) { two = one; one = d; } else if (d < two) two = d;
                    }
                return Mathf.Clamp01(two - one);
            }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            for (int y = 0; y < Size; y++)
            {
                if (clock.ElapsedMilliseconds > 3) { yield return null; clock.Restart(); }
                for (int x = 0; x < Size; x++)
                {
                    float F(int c)
                    {
                        float sum = 0f, part = .5f;
                        for (int n = 4; n <= 32; n *= 2, part *= .5f) sum += part * V(grids[c], (float)x / Size * n, (float)y / Size * n, n);
                        return sum / .9375f;
                    }
                    pixels[x + y * Size] = new Color(F(0), F(1), Border((float)x / Size, (float)y / Size), V(grids[3], (float)x / Size * 64f, (float)y / Size * 64f, 64));
                }
            }
            var picture = new Texture2D(Size, Size, TextureFormat.RGBA32, true, true) { name = "RiftNoise", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear };
            picture.SetPixels32(pixels);
            picture.Apply(true, true);
            noise = picture;
        }

        static Mesh Ball(int around, int up)
        {
            var at = new List<Vector3>(); var tris = new List<int>();
            for (int j = 0; j <= up; j++)
                for (int i = 0; i <= around; i++)
                {
                    float a = i * 2f * Mathf.PI / around, b = Mathf.PI * j / up;
                    at.Add(new Vector3(Mathf.Sin(b) * Mathf.Cos(a), Mathf.Cos(b), Mathf.Sin(b) * Mathf.Sin(a)));
                }
            int w = around + 1;
            for (int j = 0; j < up; j++)
                for (int i = 0; i < around; i++)
                {
                    int k = i + j * w;
                    tris.AddRange(new[] { k, k + 1, k + w, k + 1, k + w + 1, k + w });
                }
            var mesh = new Mesh { name = "RiftBall" };
            mesh.SetVertices(at); mesh.SetNormals(at); mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
#endif
