#if !SWITCH
// National Dex: a distortion rift as it is seen - a floating tear in space. The look
// is the project author's design: one tall crack with sharp, irregular teeth (our own mesh, 2.4 m), a thin seam when
// closed, door-sized when open, its bottom just above the ground; RiftTear.shader draws the Distortion World inside, a thin purple glow
// at the torn edges and a faint haze outside. It turns to the camera. Drawing one says nothing about whose it is (Rifts keeps that).
using System.Collections;
using UnityEngine;

namespace NatDex
{
    public sealed class RiftTear : MonoBehaviour
    {
        const float Height = 2.4f, Lift = 1.35f;
        const int Rows = 15;
        const float MaxHalf = .55f, MinHalf = .06f, Zig = .13f;     // open: about 1.1 m wide
        const float HazeClosed = .55f, HazeOpen = .5f;    // the glow beside it: at the field's camera it is what somebody passing sees

        static readonly Color Glow = new Color(.80f, .50f, 1.25f);
        const float GlowPower = 2.7f;       // of the shader's own faint haze

        Transform tear;
        Material core, glow;
        Mesh coreMesh, hazeMesh;
        readonly float[] mid = new float[Rows + 1], toothL = new float[Rows + 1], toothR = new float[Rows + 1];
        float open, alpha = 1f, tall = 1f;      // how open the seam is; faded in; its height's share (it shrinks while it closes for good)
        bool stale = true;
        float phase;

        public Vector3 Ground { get { return transform.position; } }
        public bool IsOpen { get { return open > .5f; } }

        /// <summary>A tear over this point of the ground. seed: its shape. Null without the shader.</summary>
        public static RiftTear Make(Vector3 ground, bool isOpen, int seed)
        {
            var shader = Resources.Load<Shader>("Udpr/RiftTear");
            if (shader == null) { PcPlatform.PcConfig.Log("RIFT: no Udpr/RiftTear shader"); return null; }
            var go = new GameObject("DistortionRift");
            // (the layer of the characters: every camera of the field draws it)
            go.layer = EntityManager.activeFieldPlayer != null ? EntityManager.activeFieldPlayer.gameObject.layer : Layer.CharacterLayer;
            go.transform.position = ground;
            var rift = go.AddComponent<RiftTear>();
            rift.open = isOpen ? 1f : 0f;
            rift.phase = seed % 7;
            rift.core = new Material(shader) { name = "RiftSeam" };
            rift.glow = new Material(shader) { name = "RiftSeamHaze" };
            rift.glow.SetFloat("_Glow", 1f);
            rift.glow.SetColor("_Edge", Glow);
            rift.core.SetColor("_Edge", Glow);
            rift.glow.renderQueue = rift.core.renderQueue - 1;
            rift.tear = new GameObject("Seam").transform;
            rift.tear.SetParent(go.transform, false);
            rift.Shape(seed);
            rift.coreMesh = rift.Add("Seam", rift.core);
            rift.hazeMesh = rift.Add("Haze", rift.glow);
            rift.LateUpdate();
            return rift;
        }

        Mesh Add(string name, Material material)
        {
            var mesh = new Mesh { name = "Rift" + name };
            mesh.MarkDynamic();
            var g = new GameObject(name) { layer = gameObject.layer };
            g.transform.SetParent(tear, false);
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = g.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return mesh;
        }

        void OnDestroy()
        {
            Destroy(core); Destroy(glow); Destroy(coreMesh); Destroy(hazeMesh);
        }

        // The crack's line: sharp, irregular kinks (mostly alternating, now and then a double step), and each edge's own torn teeth.
        void Shape(int seed)
        {
            var rnd = new System.Random(seed);
            float x = 0f, dir = 1f;
            for (int k = 0; k <= Rows; k++)
            {
                if (rnd.NextDouble() > .25) dir = -dir;
                x = x * .3f + dir * (.25f + .75f * (float)rnd.NextDouble()) * Zig;
                mid[k] = x;
                // mostly straight torn sides, now and then a big angular notch (not a spike on every row)
                toothL[k] = .85f + .3f * (float)rnd.NextDouble() + (rnd.NextDouble() > .75 ? .35f : 0f);
                toothR[k] = .85f + .3f * (float)rnd.NextDouble() + (rnd.NextDouble() > .75 ? .35f : 0f);
            }
        }

        void Rebuild()
        {
            const int n = Rows + 1;
            float h = Height * tall;
            var v = new Vector3[n * 3]; var uv = new Vector2[n * 3]; var col = new Color[n * 3];
            var hv = new Vector3[n * 4]; var huv = new Vector2[n * 4]; var hcol = new Color[n * 4];
            for (int k = 0; k < n; k++)
            {
                float t = (float)k / Rows, y = (t - .5f) * h, m = mid[k];
                float taper = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(t * Mathf.PI)), .45f);
                float half = Mathf.Lerp(MinHalf, MaxHalf, open) * taper, wide = Mathf.Lerp(HazeClosed, HazeOpen, open) * taper;
                float l = m - half * toothL[k], r = m + half * toothR[k];
                for (int i = 0; i < 3; i++)
                {
                    float x = i == 0 ? l : i == 1 ? m : r;
                    v[k * 3 + i] = new Vector3(x, y, 0f);
                    uv[k * 3 + i] = new Vector2(x, y);
                    col[k * 3 + i] = new Color(1f, 1f, 1f, i == 1 ? 0f : 1f);
                }
                for (int i = 0; i < 4; i++)
                {
                    float x = i == 0 ? l : i == 1 ? l - wide : i == 2 ? r : r + wide;
                    hv[k * 4 + i] = new Vector3(x, y, 0f);
                    huv[k * 4 + i] = new Vector2(x, y);
                    hcol[k * 4 + i] = new Color(1f, 1f, 1f, i == 0 || i == 2 ? 1f : 0f);
                }
            }
            var tri = new int[Rows * 12]; var htri = new int[Rows * 12];
            for (int k = 0; k < Rows; k++)
            {
                int o = k * 12, a = k * 3, b = a + 3, c = k * 4, d = c + 4;
                tri[o] = a; tri[o + 1] = a + 1; tri[o + 2] = b; tri[o + 3] = a + 1; tri[o + 4] = b + 1; tri[o + 5] = b;
                tri[o + 6] = a + 1; tri[o + 7] = a + 2; tri[o + 8] = b + 1; tri[o + 9] = a + 2; tri[o + 10] = b + 2; tri[o + 11] = b + 1;
                htri[o] = c; htri[o + 1] = c + 1; htri[o + 2] = d; htri[o + 3] = c + 1; htri[o + 4] = d + 1; htri[o + 5] = d;
                htri[o + 6] = c + 2; htri[o + 7] = d + 2; htri[o + 8] = c + 3; htri[o + 9] = c + 3; htri[o + 10] = d + 2; htri[o + 11] = d + 3;
            }
            Fill(coreMesh, v, uv, col, tri);
            Fill(hazeMesh, hv, huv, hcol, htri);
        }

        static void Fill(Mesh mesh, Vector3[] v, Vector2[] uv, Color[] col, int[] tri)
        {
            mesh.Clear();
            mesh.vertices = v; mesh.uv = uv; mesh.colors = col; mesh.triangles = tri;
            mesh.RecalculateBounds();
        }

        void LateUpdate()
        {
            float t = Time.time + phase;
            tear.position = transform.position + Vector3.up * (Lift + .03f * Mathf.Sin(t * 1.3f));
            var cam = GameManager.fieldCamera != null ? GameManager.fieldCamera.GetCamera() : Camera.main;
            if (cam != null)
            {
                Vector3 d = cam.transform.position - tear.position; d.y = 0f;
                if (d.sqrMagnitude > .01f)
                    tear.rotation = Quaternion.LookRotation(-d.normalized, Vector3.up) * Quaternion.Euler(0f, 0f, 4f * Mathf.Sin(t * .7f));
            }
            // a slow swell, so that it catches the eye from afar
            glow.SetFloat("_Open", alpha * GlowPower * (.8f + .2f * Mathf.Sin(t * 1.7f)));
            if (!stale) return;
            stale = false;
            Rebuild();
            core.SetFloat("_Open", alpha);
        }

        // ---- its scenes (the cut-in before them is Rifts')

        /// <summary>It tears open and stays open.</summary>
        public IEnumerator Open()
        {
            for (float t = 0f; t < 1f; t += Time.deltaTime / .9f)
            {
                open = Mathf.SmoothStep(0f, 1f, t);
                stale = true;
                yield return null;
            }
            open = 1f;
            stale = true;
        }

        /// <summary>It narrows, closes in on itself and is gone (the object too).</summary>
        public IEnumerator Close()
        {
            float start = open;
            for (float t = 0f; start > 0f && t < 1f; t += Time.deltaTime / .8f)
            {
                open = Mathf.Lerp(start, 0f, Mathf.SmoothStep(0f, 1f, t));
                stale = true;
                yield return null;
            }
            open = 0f;
            for (float t = 0f; t < 1f; t += Time.deltaTime / .7f)
            {
                tall = 1f - Mathf.SmoothStep(0f, 1f, t);
                alpha = 1f - t * t;
                stale = true;
                yield return null;
            }
            Destroy(gameObject);
        }
    }
}
#endif
