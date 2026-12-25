#if !SWITCH
// National Dex, distortion rifts: the place where the player opened the tear, as one picture all round (2048 x 1024, the horizon in its middle),
// for the sky behind the tear (RiftSky). Taken while the player reads the tear's hint: four small pictures from knee
// height, one a frame, with the people and Pokemon that stand there, but without those who go in
// (RiftRoom.IsInside), and without effects, balloons or menus; then laid on the round picture (RiftSky.shader, second pass).
// Alpha 0 where nothing is: only things stand in the sky, trees and roofs and rocks above the horizon. Best is where the most of them are.
using System.Collections;
using System.Collections.Generic;
using PcPlatform;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace NatDex
{
    public static class RiftOutside
    {
        const int Side = 1024, Wide = 2048;
        const float Up = .55f, Far = 400f, Angle = 92f, Near = 12f;
        static RenderTexture round;
        static bool busy;
        static int standing;

        /// <summary>Null when there is none.</summary>
        internal static Texture Picture { get { return round; } }
        /// <summary>The direction with the most to see, as a part of the full turn (0 north, .25 east).</summary>
        internal static float Best { get; private set; }
        /// <summary>How far the things there reach above the horizon, radians.</summary>
        internal static float Tall { get; private set; }
        /// <summary>The same for whoever stands nearest, from the feet (below the horizon) to the head; as above when nobody does.</summary>
        internal static float Who { get; private set; }
        internal static float WhoTall { get; private set; }
        internal static float WhoFeet { get; private set; }

        internal static IEnumerator Take(Vector3 at, Shader shader)
        {
            if (busy) yield break;
            Clear();
            var field = GameManager.fieldCamera != null ? GameManager.fieldCamera.GetComponent<Camera>() : null;
            if (field == null || shader == null) yield break;
            busy = true;
            var go = new GameObject("RiftOutside") { hideFlags = HideFlags.HideAndDontSave };
            var camera = go.AddComponent<Camera>();
            camera.CopyFrom(field);
            camera.enabled = false;
            camera.fieldOfView = Angle;
            camera.aspect = 1f;
            camera.nearClipPlane = .1f;
            camera.farClipPlane = Far;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear;
            camera.cullingMask &= ~(Layer.UI | Layer.Effect);
            var data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = false;
            data.antialiasing = AntialiasingMode.None;
            go.transform.position = at + Vector3.up * Up;
            var picture = new RenderTexture(Wide, Wide / 2, 0, RenderTextureFormat.ARGBHalf) { name = "RiftOutside", useMipMap = true, autoGenerateMips = false, wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            var face = new RenderTexture(Side, Side, 24, RenderTextureFormat.ARGBHalf);
            var lay = new Material(shader);
            bool good = true;
            for (int i = 0; i < 4 && good; i++)
            {
                camera.transform.rotation = Quaternion.Euler(0f, i * 90f, 0f);
                try { good = Render(camera, face); }
                catch (System.Exception e) { PcConfig.Log("RIFT: the place outside: " + e.Message); good = false; }
                if (!good) break;
                lay.SetTexture("_Outside", face);
                lay.SetVector("_FaceRight", camera.transform.right);
                lay.SetVector("_FaceAhead", camera.transform.forward);
                lay.SetFloat("_FaceTan", Mathf.Tan(Angle * .5f * Mathf.Deg2Rad));
                var commands = new CommandBuffer { name = "RiftOutside" };
                commands.SetRenderTarget(picture);
                if (i == 0) commands.ClearRenderTarget(false, true, Color.clear);
                commands.DrawProcedural(Matrix4x4.identity, lay, 1, MeshTopology.Triangles, 3);
                Graphics.ExecuteCommandBuffer(commands);
                commands.Release();
                yield return null;
            }
            if (good) picture.GenerateMips();
            Object.Destroy(go);
            Object.Destroy(face);
            Object.Destroy(lay);
            if (good) yield return Look(picture, at);
            busy = false;
            if (good) round = picture; else Object.Destroy(picture);
            PcConfig.Log("RIFT: the place outside " + (good ? "is in the sky, most to see at " + (Best * 360f).ToString("F0") + ", " + (Tall * Mathf.Rad2Deg).ToString("F0") + " degrees high, " + standing + " near" : "could not be drawn"));
        }

        // What stands above the horizon (4 to 30 degrees), per direction: how high it reaches and how much its colours differ from each other -
        // a house between trees rather than a wood. The best 60 degrees win.
        static IEnumerator Look(RenderTexture picture, Vector3 at)
        {
            // (only people and Pokemon have bones here)
            float nearest = Near;
            standing = 0;
            foreach (var r in Object.FindObjectsByType<SkinnedMeshRenderer>())
            {
                Vector3 d = r.bounds.center - at;
                float rise = r.bounds.max.y - at.y - Up, far = new Vector2(d.x, d.z).magnitude;
                if (!r.enabled || r.forceRenderingOff || RiftRoom.IsInside(r.transform) || far > Near || far < .5f || r.bounds.size.y < .4f || Mathf.Abs(d.y) > 4f) continue;
                standing++;
                if (far >= nearest) continue;
                nearest = far;
                Who = Mathf.Repeat(Mathf.Atan2(d.x, d.z) / (2f * Mathf.PI), 1f);
                WhoFeet = -Mathf.Atan2(Up, far);
                WhoTall = Mathf.Atan2(rise, far) - WhoFeet;
            }
            bool nobody = standing == 0;
            Best = 0f;
            Tall = .3f;
            if (nobody) { Who = Best; WhoTall = Tall; WhoFeet = 0f; }
            if (!SystemInfo.supportsAsyncGPUReadback) yield break;
            const int Mip = 4, W = Wide >> Mip, H = Wide / 2 >> Mip, Low = H / 2 + 1, High = H / 2 + 11, Window = W / 6;
            var ask = AsyncGPUReadback.Request(picture, Mip, TextureFormat.RGBAFloat);
            while (!ask.done) yield return null;
            if (ask.hasError) yield break;
            var pixels = ask.GetData<Vector4>();
            var high = new float[W];
            var top = new float[W];
            var tone = new Vector3[W];
            for (int x = 0; x < W; x++)
            {
                Vector4 sum = Vector4.zero;
                for (int y = Low; y < High; y++) { var p = pixels[x + y * W]; float a = Mathf.Clamp01(p.w); sum += new Vector4(p.x * a, p.y * a, p.z * a, a); }
                for (int y = H / 2; y < H - 1 && pixels[x + y * W].w > .4f; y++) top[x] = (y + 1 - H / 2) * Mathf.PI / H;
                high[x] = sum.w / (High - Low);
                tone[x] = sum.w > .01f ? new Vector3(sum.x, sum.y, sum.z) / sum.w : Vector3.zero;
            }
            float most = -1f;
            for (int x = 0; x < W; x++)
            {
                float height = 0f, colours = 0f, rough = 0f;
                Vector3 mean = Vector3.zero;
                for (int k = -Window / 2; k <= Window / 2; k++) { int i = (x + k + W) % W; height += Mathf.Min(high[i], .5f); mean += tone[i] * high[i]; }
                mean /= Mathf.Max(height, .01f);
                for (int k = -Window / 2; k <= Window / 2; k++)
                {
                    int i = (x + k + W) % W;
                    colours += (tone[i] - mean).magnitude * Mathf.Min(high[i], .5f);
                    rough += Mathf.Abs(high[i] - high[(i + 1) % W]);
                }
                float score = height * .5f + colours * 2f + rough * .5f;
                if (score > most) { most = score; Best = (x + .5f) / W; }
            }
            var tops = new List<float>();
            for (int k = -Window / 2; k <= Window / 2; k++) tops.Add(top[((int)(Best * W) + k + W) % W]);
            tops.Sort();
            Tall = Mathf.Clamp(tops[tops.Count * 9 / 10], .12f, .6f);
            if (nobody) { Who = Best; WhoTall = Tall; WhoFeet = 0f; }
        }

        static bool Render(Camera camera, RenderTexture face)
        {
            var hidden = new List<Renderer>();
            foreach (var r in Object.FindObjectsByType<Renderer>())
                if (!r.forceRenderingOff && (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer || RiftRoom.IsInside(r.transform) || r.GetComponentInParent<RiftTear>() != null))
                {
                    r.forceRenderingOff = true;
                    hidden.Add(r);
                }
            try
            {
                var request = new UniversalRenderPipeline.SingleCameraRequest { destination = face };
                if (!RenderPipeline.SupportsRenderRequest(camera, request)) return false;
                RenderPipeline.SubmitRenderRequest(camera, request);
                return true;
            }
            finally { foreach (var r in hidden) if (r != null) r.forceRenderingOff = false; }
        }

        internal static void Clear()
        {
            if (round != null) Object.Destroy(round);
            round = null;
        }

        /// <summary>Tests: the picture as a PNG with its alpha, and one without.</summary>
        internal static void Write(string path)
        {
            if (round == null) return;
            var read = new Texture2D(round.width, round.height, TextureFormat.RGBAHalf, false, true);
            var was = RenderTexture.active;
            RenderTexture.active = round;
            read.ReadPixels(new Rect(0, 0, round.width, round.height), 0, 0, false);
            RenderTexture.active = was;
            System.IO.File.WriteAllBytes(path + ".exr", read.EncodeToEXR());
            Object.Destroy(read);
        }
    }
}
#endif
