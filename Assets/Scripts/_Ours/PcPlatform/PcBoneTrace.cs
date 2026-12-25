#if !SWITCH
// PC platform layer (tests): bonetrace <bone name part> <seconds> - each frame after animation, the local rotation of every bone of
// the battle's characters whose name holds <part>; at the end the biggest changes from one frame to the next, against the
// median. (2026-11-22: Dechibified Platinum's "head twitch after the Poke Ball throw" - a pose snapping in one
// frame shows as a jump many times the median; the camera moves too much for shots to tell.)
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace PcPlatform
{
    public sealed class PcBoneTrace : MonoBehaviour
    {
        string part;
        float until;
        readonly Dictionary<Transform, Quaternion> last = new Dictionary<Transform, Quaternion>();
        readonly Dictionary<Transform, string> names = new Dictionary<Transform, string>();
        readonly List<(float t, float deg, string bone)> steps = new List<(float, float, string)>();
        float start;
        readonly List<string> timeline = new List<string>();          // clip changes and camera cuts, in order
        readonly Dictionary<BattleCharacterEntity, string> clips = new Dictionary<BattleCharacterEntity, string>();
        Vector3 camPos; Quaternion camRot; Camera cam;

        public static void Begin(string part, float seconds)
        {
            var go = new GameObject("PcBoneTrace");
            DontDestroyOnLoad(go);
            var b = go.AddComponent<PcBoneTrace>();
            b.part = part.ToLowerInvariant();
            b.start = Time.unscaledTime;            // (the script's clock: it runs on while the game is paused - timescale 0)
            b.until = Time.unscaledTime + seconds;
        }

        void LateUpdate()
        {
            if (Time.frameCount % 15 == 0 || names.Count == 0)
                foreach (var e in FindObjectsByType<BattleCharacterEntity>(FindObjectsInactive.Exclude))
                    foreach (var tr in e.GetComponentsInChildren<Transform>())
                        if (!names.ContainsKey(tr) && tr.name.ToLowerInvariant().Contains(part)) names[tr] = e.name + "/" + tr.name;
            float now = Time.unscaledTime - start;
            foreach (var e in FindObjectsByType<BattleCharacterEntity>(FindObjectsInactive.Exclude))
            {
                string c = e.Pc_BaseClip();
                if (!clips.TryGetValue(e, out var old) || old != c) { clips[e] = c; timeline.Add(string.Format(CultureInfo.InvariantCulture, "t {0:F2} s  {1}: {2}", now, e.name, c)); }
            }
            var mc = Camera.main;
            if (mc != null)
            {
                var tr = mc.transform;
                if (cam != null && mc != cam)
                    timeline.Add(string.Format(CultureInfo.InvariantCulture, "t {0:F2} s  camera switch: {1} -> {2}", now, cam.name, mc.name));
                else if (mc == cam && (Vector3.Distance(tr.position, camPos) > 0.5f || Quaternion.Angle(tr.rotation, camRot) > 10f))
                    timeline.Add(string.Format(CultureInfo.InvariantCulture, "t {0:F2} s  camera cut ({1:F1} m, {2:F0} deg)", now, Vector3.Distance(tr.position, camPos), Quaternion.Angle(tr.rotation, camRot)));
                cam = mc; camPos = tr.position; camRot = tr.rotation;
            }
            foreach (var kv in names)
            {
                var tr = kv.Key;
                if (tr == null || !tr.gameObject.activeInHierarchy) { last.Remove(tr); continue; }    // (back later: a new baseline)
                var q = tr.localRotation;
                if (last.TryGetValue(tr, out var p)) steps.Add((now, Quaternion.Angle(p, q), kv.Value));
                last[tr] = q;
            }
            if (Time.unscaledTime < until) return;
            var byDeg = new List<(float t, float deg, string bone)>(steps);
            byDeg.Sort((x, y) => y.deg.CompareTo(x.deg));
            var all = steps.ConvertAll(s => s.deg);
            all.Sort();
            float median = all.Count > 0 ? all[all.Count / 2] : 0f, p90 = all.Count > 0 ? all[all.Count * 9 / 10] : 0f;
            var sb = new System.Text.StringBuilder();
            sb.Append(string.Format(CultureInfo.InvariantCulture, "[PcTest] bonetrace {0}: {1} bones, {2} frame steps, median {3:F2} deg, 90th {4:F2} deg; biggest:",
                part, names.Count, steps.Count, median, p90));
            for (int i = 0; i < Mathf.Min(12, byDeg.Count); i++)
                sb.Append(string.Format(CultureInfo.InvariantCulture, "\n  t {0:F2} s  {1,6:F2} deg  {2}", byDeg[i].t, byDeg[i].deg, byDeg[i].bone));
            sb.Append("\n timeline:");
            foreach (var l in timeline) sb.Append("\n  " + l);
            UnityEngine.Debug.Log(sb.ToString());
            Destroy(gameObject);
        }
    }
}
#endif
