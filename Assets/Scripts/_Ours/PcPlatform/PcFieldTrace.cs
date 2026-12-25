#if !SWITCH
// PC platform layer (tests): fieldtrace <seconds> - the field characters at the start (name, grid, walk and idle clips, model scale)
// and, until the end, the frames each one turned on the spot (yaw changing, position not) by the clip it played then. NOT shipped
// code. (2026-11-22: Dechibified Platinum's NPCs ran in place while turning to face the player - their walk slot holds a run
// clip; FieldCharacterEntity.Pc_WalkIsRun.)
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace PcPlatform
{
    public sealed class PcFieldTrace : MonoBehaviour
    {
        float until;
        readonly Dictionary<FieldCharacterEntity, (Vector3 pos, float yaw, int frame)> last = new Dictionary<FieldCharacterEntity, (Vector3, float, int)>();
        readonly Dictionary<string, int> turning = new Dictionary<string, int>();     // "<entity>: <clip>" -> frames
        readonly Dictionary<string, int> moving = new Dictionary<string, int>();

        public static void Begin(float seconds)
        {
            var go = new GameObject("PcFieldTrace");
            DontDestroyOnLoad(go);
            var t = go.AddComponent<PcFieldTrace>();
            t.until = Time.unscaledTime + seconds;      // (the script's clock: runs on while the game is paused)
            var sb = new StringBuilder("[PcFieldTrace] field characters:");
            foreach (var e in FindObjectsByType<FieldCharacterEntity>(FindObjectsInactive.Exclude))
            {
                var ap = e.GetAnimationPlayer();
                e.GetIdleAnimationIndex(out int idle, out _);
                int walk = e.GetWalkAnimationIndex();
                Transform model = e.transform.childCount > 0 ? e.transform.GetChild(0) : null;
                sb.Append(string.Format(CultureInfo.InvariantCulture, "\n  {0} grid {1},{2} yaw {3:F0} walk[{4}] {5}{6} idle[{7}] {8}  model {9} scale {10:F2}",
                    e.name, e.gridPosition.x, e.gridPosition.y, e.transform.eulerAngles.y, walk, Clip(ap, walk), e.Pc_WalkIsRun(walk) ? " (a run)" : "",
                    idle, Clip(ap, idle), model != null ? model.name : "-", model != null ? model.lossyScale.y : 0f));
            }
            UnityEngine.Debug.Log(sb.ToString());
        }

        static string Clip(AnimationPlayer ap, int i) =>
            ap?.clips != null && i >= 0 && i < ap.clips.Length && ap.clips[i] != null ? ap.clips[i].name : "-";

        void LateUpdate()
        {
            foreach (var e in FindObjectsByType<FieldCharacterEntity>(FindObjectsInactive.Exclude))
            {
                var now = (e.transform.position, e.transform.eulerAngles.y, Time.frameCount);
                // (compared with the frame just before only: one back after a gap - inactive meanwhile - starts a new baseline)
                bool had = last.TryGetValue(e, out var p) && p.frame == Time.frameCount - 1;
                if (had && Vector3.Distance(p.pos, now.position) < 0.002f && Mathf.Abs(Mathf.DeltaAngle(p.yaw, now.y)) > 0.5f)
                {
                    var ap = e.GetAnimationPlayer();
                    string k = e.name + ": " + Clip(ap, ap != null ? ap.currentIndex : -1);
                    turning.TryGetValue(k, out int n);
                    turning[k] = n + 1;
                }
                else if (had && Vector3.Distance(p.pos, now.position) >= 0.002f && !(e is FieldPlayerEntity))
                {
                    var ap = e.GetAnimationPlayer();
                    string k = e.name + ": " + Clip(ap, ap != null ? ap.currentIndex : -1);
                    moving.TryGetValue(k, out int n);
                    moving[k] = n + 1;
                }
                last[e] = now;
            }
            if (Time.unscaledTime < until) return;
            var sb = new StringBuilder("[PcFieldTrace] frames turning on the spot, by the clip playing:");
            if (turning.Count == 0) sb.Append(" none");
            foreach (var kv in turning) sb.Append("\n  ").Append(kv.Value).Append("  ").Append(kv.Key);
            sb.Append("\n[PcFieldTrace] frames moving (not the player), by the clip playing:");
            if (moving.Count == 0) sb.Append(" none");
            foreach (var kv in moving) sb.Append("\n  ").Append(kv.Value).Append("  ").Append(kv.Key);
            UnityEngine.Debug.Log(sb.ToString());
            Destroy(gameObject);
        }
    }
}
#endif
