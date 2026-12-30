#if !SWITCH
// PC platform layer: the Photo Mode option (PcQualityOptions, Graphics page: Off / On).
// Nothing appears unless the option is On.
//
// With the option On, in a battle: F8 (keyboard) or holding the right stick's click for half a second (controller) pauses the battle
// (Time.timeScale 0), hides the 2D interface (every enabled Canvas) and hands the camera to the player:
//   left stick / the stick keys (WASD)      orbit around the point the battle camera looked at
//   right stick up / down (IJKL)            closer / farther
//   L / R                                   the point lower / higher
//   A                                       a PNG of the picture, without the interface (user/screenshots/; a test run: its shot folder)
//   B or F8                                 back to the battle as it was (camera, interface, time)
// By touch (PcTouchControls): the battle's ☰ menu enters it, one finger turns, two zoom (pinch) and raise or lower (drag), a shutter key and a
// cross to leave - not in the picture. On Android the photo also goes to the phone's gallery (PcShare).
// While it runs the game gets no input (PcHid hands the frame's buttons and sticks here, as the in-game keyboard takes them). The
// battle's camera is the enabled base camera with the largest camera stack (BattleCamera_Main and its overlays: the overlays follow
// it with the offsets they had). The field is not offered yet (its maps are built for the fixed camera, far clip 75 m).
using System;
using System.Collections.Generic;
using System.IO;
using nn.hid;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace PcPlatform
{
    public static class PcPhotoMode
    {
        public static bool Enabled { get; private set; }
        public static bool Active { get; private set; }
        /// <summary>The next picture is being taken: the touch controls are not drawn.</summary>
        internal static bool Capturing { get; private set; }

        public static void SetEnabled(bool on)
        {
            if (on == Enabled)
                return;
            Enabled = on;
            if (!on && Active)
                Exit();
            UnityEngine.Debug.Log("[PcPlatform] photo mode: " + (on ? "available in battles (F8 / hold the right stick / the touch menu)" : "off"));
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            Application.onBeforeRender -= Tick;
            Application.onBeforeRender += Tick;
        }

        // ---- input: PcHid hands over the frame's input while photo mode runs ------------------------------------------------------
        static NpadButton fedButtons, lastButtons;
        static float fedLx, fedLy, fedRx, fedRy;

        /// <summary>PcHid.Sample: this frame's buttons / sticks (keyboard, pads, scripted) - the game then gets none.</summary>
        internal static void Feed(NpadButton b, int lx, int ly, int rx, int ry)
        {
            fedButtons = b;
            fedLx = Mathf.Clamp(lx / 32767f, -1f, 1f);
            fedLy = Mathf.Clamp(ly / 32767f, -1f, 1f);
            fedRx = Mathf.Clamp(rx / 32767f, -1f, 1f);
            fedRy = Mathf.Clamp(ry / 32767f, -1f, 1f);
        }

        static bool Pressed(NpadButton b) => (fedButtons & b) != 0 && (lastButtons & b) == 0;

        // ---- state ---------------------------------------------------------------------------------------------------------------
        static Camera cam;
        static Vector3 savedPos;
        static Quaternion savedRot;
        static readonly List<(Camera c, Vector3 pos, Quaternion rot, Matrix4x4 rel)> overlays = new List<(Camera, Vector3, Quaternion, Matrix4x4)>();
        static readonly List<Canvas> hidden = new List<Canvas>();
        static float savedTimeScale = 1f;
        static Vector3 pivot;
        static float yaw, pitch, dist;
        static float r3Held;
        static int shots;

        static bool InBattle => UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "Battle";

        static void Tick()
        {
            if (!Active)
            {
                if (!Enabled || PcInput.Scripted || !InBattle)
                {
                    r3Held = 0f;
                    return;
                }
                int controls = PcPadRaw.Read(out _, out _, out _, out _);
                r3Held = (controls & PcBindings.Bit(PadControl.RS)) != 0 ? r3Held + Time.unscaledDeltaTime : 0f;
                if (Input.GetKeyDown(KeyCode.F8) || r3Held >= 0.5f)
                {
                    r3Held = -1000f;                       // (until released)
                    Enter();
                }
                return;
            }
            if (cam == null)
            {
                Exit();
                return;
            }
            PcHid.SampleNow();
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (Pressed(NpadButton.B) || (!PcInput.Scripted && Input.GetKeyDown(KeyCode.F8)))
            {
                lastButtons = fedButtons;
                Exit();
                return;
            }
            if (Pressed(NpadButton.A))
                Capture(null);
            yaw += fedLx * 90f * dt;
            pitch = Mathf.Clamp(pitch - fedLy * 60f * dt, -10f, 85f);
            dist = Mathf.Clamp(dist * Mathf.Exp(-fedRy * 1.2f * dt), 1f, 80f);
            if ((fedButtons & NpadButton.R) != 0) pivot.y += 3f * dt;
            if ((fedButtons & NpadButton.L) != 0) pivot.y -= 3f * dt;
            lastButtons = fedButtons;
            Apply();
        }

        static Camera FindCamera()
        {
            Camera best = null;
            int bestCount = 0;
            foreach (var c in Camera.allCameras)
            {
                if (c.cameraType != CameraType.Game || !c.TryGetComponent(out UniversalAdditionalCameraData d) || d.renderType != CameraRenderType.Base
                    || d.cameraStack == null)
                    continue;
                int n = d.cameraStack.Count;
                if (n > bestCount)
                {
                    best = c;
                    bestCount = n;
                }
            }
            return best;
        }

        /// <summary>Starts photo mode (the key, or PcTest's `photo enter`); false: not possible here.</summary>
        public static bool Enter()
        {
            if (Active || !Enabled || !InBattle)
                return false;
            cam = FindCamera();
            if (cam == null)
            {
                UnityEngine.Debug.Log("[PcPlatform] photo mode: no battle camera");
                return false;
            }
            Active = true;
            savedTimeScale = Time.timeScale;
            Time.timeScale = 0f;
            savedPos = cam.transform.position;
            savedRot = cam.transform.rotation;
            var inv = Matrix4x4.TRS(savedPos, savedRot, Vector3.one).inverse;
            overlays.Clear();
            if (cam.TryGetComponent(out UniversalAdditionalCameraData data))
                foreach (var o in data.cameraStack)
                    if (o != null)
                        overlays.Add((o, o.transform.position, o.transform.rotation, inv * Matrix4x4.TRS(o.transform.position, o.transform.rotation, Vector3.one)));
            // the point orbited: on the battle camera's view line, nearest the arena's middle (the battle field is built around
            // the world origin) - the first view stays the game's, turning then circles the field
            var f = savedRot * Vector3.forward;
            float t = Mathf.Clamp(Vector3.Dot(-savedPos, f), 2f, 60f);
            pivot = savedPos + f * t;
            dist = t;
            yaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
            pitch = Mathf.Asin(Mathf.Clamp(-f.y, -1f, 1f)) * Mathf.Rad2Deg;
            hidden.Clear();
            // (the nested ones too: with its parent off a nested canvas draws on as a root of its own - the message window's frame)
            foreach (var c in UnityEngine.Object.FindObjectsByType<Canvas>())
                if (c.enabled && !PcTouchControls.Owns(c))
                {
                    c.enabled = false;
                    hidden.Add(c);
                }
            fedButtons = lastButtons = NpadButton.None;
            UnityEngine.Debug.Log("[PcPlatform] photo mode: on (camera " + cam.name + ", " + overlays.Count + " overlays, " + hidden.Count
                + " interface canvases hidden; pivot " + pivot.ToString("F1") + ", distance " + dist.ToString("F1") + ")");
            Apply();
            return true;
        }

        public static void Exit()
        {
            if (!Active)
                return;
            Active = false;
            if (cam != null)
                cam.transform.SetPositionAndRotation(savedPos, savedRot);
            foreach (var o in overlays)
                if (o.c != null)
                    o.c.transform.SetPositionAndRotation(o.pos, o.rot);
            overlays.Clear();
            foreach (var c in hidden)
                if (c != null)
                    c.enabled = true;
            hidden.Clear();
            Time.timeScale = savedTimeScale;
            cam = null;
            UnityEngine.Debug.Log("[PcPlatform] photo mode: off (" + shots + " photos this session)");
        }

        /// <summary>PcTest's `photo orbit`: turn / tilt (degrees) and zoom (factor) at once.</summary>
        public static void Orbit(float dYaw, float dPitch, float zoom)
        {
            if (!Active)
                return;
            yaw += dYaw;
            pitch = Mathf.Clamp(pitch + dPitch, -10f, 85f);
            dist = Mathf.Clamp(dist * zoom, 1f, 80f);
            Apply();
        }

        /// <summary>The point orbited higher or lower, by a part of what the view shows from top to bottom.</summary>
        internal static void Raise(float views)
        {
            if (!Active || cam == null)
                return;
            pivot.y = Mathf.Clamp(pivot.y + views * 2f * dist * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad), -2f, 20f);
            Apply();
        }

        static void Apply()
        {
            var rot = Quaternion.Euler(pitch, yaw, 0f);
            var pos = pivot - rot * Vector3.forward * dist;
            cam.transform.SetPositionAndRotation(pos, rot);
            var m = Matrix4x4.TRS(pos, rot, Vector3.one);
            foreach (var o in overlays)
            {
                if (o.c == null)
                    continue;
                var w = m * o.rel;
                o.c.transform.SetPositionAndRotation(w.GetColumn(3), w.rotation);
            }
        }

        /// <summary>A PNG of the screen (the interface is hidden): screenshots/ in the Lustre folder (PcPaths),
        /// or the test run's shot folder.</summary>
        public static string Capture(string name)
        {
            string file = (name ?? "Lustre_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff")) + ".png";
            string folder;
            if (PcInput.Scripted && !string.IsNullOrEmpty(PcInput.ShotFolder))
                folder = PcInput.ShotFolder;
            else
                folder = PcPaths.Screenshots;
            try
            {
                Directory.CreateDirectory(folder);
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[PcPlatform] photo mode: " + e.Message);
            }
            string path = Path.Combine(folder, file);
            if (Capturing)
                return path;
            if (!PcTarget.Phone && !PcTouchControls.Shown)
                ScreenCapture.CaptureScreenshot(path);
            else
            {
                Capturing = true;
                var go = new GameObject("PcPhoto") { hideFlags = HideFlags.HideInHierarchy };
                UnityEngine.Object.DontDestroyOnLoad(go);
                go.AddComponent<Shutter>().StartCoroutine(Shutter.Take(go, path));
            }
            shots++;
            UnityEngine.Debug.Log("[PcPlatform] photo mode: photo " + path);
            return path;
        }

        // The picture without the touch controls: they are gone at the end of the next frame. (Unity's own CaptureScreenshot also puts every
        // file of a phone into one fixed folder.)
        sealed class Shutter : MonoBehaviour
        {
            public static System.Collections.IEnumerator Take(GameObject own, string path)
            {
                yield return null;
                yield return new WaitForEndOfFrame();
                Texture2D picture = null;
                try
                {
                    picture = ScreenCapture.CaptureScreenshotAsTexture();
                    File.WriteAllBytes(path, picture.EncodeToPNG());
                    PcShare.ToGallery(path);
                }
                catch (Exception e)
                {
                    UnityEngine.Debug.LogWarning("[PcPlatform] photo mode: the photo could not be kept: " + e.Message);
                }
                finally
                {
                    if (picture != null)
                        UnityEngine.Object.Destroy(picture);
                    Capturing = false;
                    UnityEngine.Object.Destroy(own);
                }
            }
        }
    }
}
#endif
