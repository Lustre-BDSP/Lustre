#if !SWITCH
// The game's "zzz" balloon just above the head of a sleeping wild Pokemon (PcLivelyField).
//
// The game puts every balloon 1.5 m over the feet. A sleeper lies anywhere from 0.1 m to some metres high, so this one has a target
// of its own: over the head as the model is drawn asleep (its skin in the pose it has, not its bounds, which are often wrong). The
// place is kept in the Pokemon's own space, so a model that is scaled on the field takes it along. It follows the first breath up to
// its highest and then stays there.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace PcPlatform
{
    [DefaultExecutionOrder(20000)]      // (after the pose of the frame)
    sealed class PcSleepBalloon : MonoBehaviour
    {
        const int Zzz = 10;
        const float Gap = .12f;         // metres between the head and the balloon's tip
        const float Lowest = .25f;      // the tip over the ground, for the flattest
        const float ScreenTop = .9f;    // the tip's highest place on the screen: the balloon still fits above it

        static readonly List<Vector3> points = new List<Vector3>();
        static Mesh posed;
        static FieldCanvas canvas;

        Transform anchor;
        global::Balloon balloon;
        bool asleep, inPicture, measured;
        float since, breath, nextLook;
        Vector3 local;                  // over the head, in the space of the Pokemon
        float shown;                    // the height it is drawn at (local.y, eased)

        internal bool Visible { get { return balloon != null; } }
        internal Vector3 Tip { get { return transform.TransformPoint(new Vector3(local.x, shown, local.z)); } }
        internal string Measured { get; private set; }

        internal static void Set(ref PcSleepBalloon own, GameObject owner, bool asleep, float loop)
        {
            if (own == null)
            {
                if (!asleep) return;
                own = owner.AddComponent<PcSleepBalloon>();
            }
            if (own.asleep == asleep) return;
            own.asleep = asleep;
            own.since = 0f;
            own.breath = Mathf.Clamp(loop, .5f, 5f);
            own.measured = false;
            if (!asleep) own.Hide(false);
            own.enabled = asleep;
        }

        void Hide(bool now)
        {
            Lost();
            if (balloon == null) return;
            FieldCanvas.DeleteBalloon(balloon, now);
            balloon = null;
        }

        // The game can clear every balloon of the canvas; the one it was may be somebody else's by now.
        void Lost() { if (balloon != null && (anchor == null || balloon.Target != anchor)) balloon = null; }

        void OnDisable() { Hide(false); }

        void OnDestroy()
        {
            Hide(true);
            if (anchor != null) Destroy(anchor.gameObject);
        }

        void LateUpdate()
        {
            if (!asleep) return;
            since += Time.deltaTime;
            if (Time.unscaledTime >= nextLook)
            {
                nextLook = Time.unscaledTime + .2f;
                // (the canvas has twenty balloons for everybody: one that is not in the picture has none)
                inPicture = PcRoaming.InView(transform.position, 1f);
                // The motion has blended in by then; from there through one breath.
                if (inPicture && since > .35f && (!measured || since < .35f + breath)) Measure();
            }
            if (!inPicture || !measured) { Hide(false); return; }
            shown = Mathf.MoveTowards(shown, local.y, .3f * Time.deltaTime * Mathf.Max(.1f, local.y));
            if (anchor == null) anchor = new GameObject("PcSleepBalloon").transform;
            Place();
            Lost();
            if (balloon == null) balloon = FieldCanvas.SetBalloon(Zzz, anchor);
        }

        void Place()
        {
            Vector3 tip = Tip, feet = transform.position;
            tip.y = Mathf.Max(tip.y + Gap, feet.y + Lowest);
            var camera = GameManager.fieldCamera != null ? GameManager.fieldCamera.GetCamera() : null;
            if (camera != null)
            {
                // A giant's head can be above the picture while the rest of it is in it: then down along it, as far as needed.
                float top = camera.WorldToViewportPoint(tip).y, low = camera.WorldToViewportPoint(new Vector3(tip.x, feet.y, tip.z)).y;
                if (top > ScreenTop && low < ScreenTop && top - low > .001f)
                    tip.y = Mathf.Lerp(feet.y, tip.y, (ScreenTop - low) / (top - low));
            }
            if (canvas == null) canvas = FindAnyObjectByType<FieldCanvas>();
            anchor.position = tip - (canvas != null ? canvas.BalloonOffset : new Vector3(0f, 1.5f, 0f));
        }

        // The highest drawn point of the head (all that hangs on its joint: ears, horns), over everything measured since it lay down.
        // A model without such a joint is all head.
        void Measure()
        {
            if (Mathf.Abs(transform.lossyScale.y) < .01f) return;       // (it is just appearing)
            var feet = transform.position;
            var head = new Box(headPoints);
            var body = new Box(bodyPoints);
            string joint = null;
            if (posed == null) posed = new Mesh { hideFlags = HideFlags.HideAndDontSave };
            if (!measured) heads.Clear();
            foreach (var skin in GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!skin.enabled || skin.forceRenderingOff || skin.sharedMesh == null) continue;
                if (!heads.TryGetValue(skin, out var part)) heads.Add(skin, part = Part(skin));
                if (part.joint != null) joint = part.joint.name;
                skin.BakeMesh(posed, true);
                posed.GetVertices(points);
                var world = skin.localToWorldMatrix;
                for (int i = 0; i < points.Count; i++)
                {
                    var p = world.MultiplyPoint3x4(points[i]);
                    body.Add(p, feet);
                    if (part.vertices != null && i < part.vertices.Length && part.vertices[i]) head.Add(p, feet);
                }
                // (a skin that cannot be read: its joints)
                if (points.Count > 0) continue;
                foreach (var bone in skin.bones)
                {
                    if (bone == null) continue;
                    body.Add(bone.position, feet);
                    if (part.joint != null && bone.IsChildOf(part.joint)) head.Add(bone.position, feet);
                }
            }
            if (body.Count == 0) return;
            var box = head.Count > 0 ? head : body;
            // Over the middle of its top fifth: ears and plumes that trail behind do not pull the balloon away from the rest.
            float slab = box.High.y - .2f * (box.High.y - box.Low.y);
            var over = Vector3.zero;
            int count = 0;
            foreach (var p in box.Points)
                if (p.y >= slab) { over += p; count++; }
            over /= count;
            var at = transform.InverseTransformPoint(new Vector3(over.x, box.High.y, over.z));
            if (!measured) { local = at; shown = at.y; }
            else local.y = Mathf.Max(local.y, at.y);
            measured = true;
            Measured = body.Count + " points, " + (joint == null ? "no head" : joint + " " + head.Count) + ", " + (body.High.y - body.Low.y).ToString("F2") + " m high, head's top " + (box.High.y - feet.y).ToString("F2");
        }

        static readonly List<Vector3> headPoints = new List<Vector3>(), bodyPoints = new List<Vector3>();

        struct Box
        {
            internal int Count { get { return Points.Count; } }
            internal readonly List<Vector3> Points;
            internal Box(List<Vector3> points) { Points = points; points.Clear(); Low = High = default; }
            internal Vector3 Low, High;
            internal void Add(Vector3 p, Vector3 feet)
            {
                if (float.IsNaN(p.x + p.y + p.z) || (p - feet).sqrMagnitude > 60f * 60f) return;
                Low = Count == 0 ? p : Vector3.Min(Low, p);
                High = Count == 0 ? p : Vector3.Max(High, p);
                Points.Add(p);
            }
        }

        readonly Dictionary<SkinnedMeshRenderer, (Transform joint, bool[] vertices)> heads = new Dictionary<SkinnedMeshRenderer, (Transform joint, bool[] vertices)>();

        // Which vertices of a skin follow the head more than anything else.
        static (Transform joint, bool[] vertices) Part(SkinnedMeshRenderer skin)
        {
            var bones = skin.bones;
            var joint = Head(bones);
            if (joint == null || !skin.sharedMesh.isReadable) return (joint, null);
            var under = new bool[bones.Length];
            for (int i = 0; i < bones.Length; i++) under[i] = bones[i] != null && bones[i].IsChildOf(joint);
            var weights = skin.sharedMesh.boneWeights;
            var found = new bool[weights.Length];
            for (int i = 0; i < found.Length; i++)
            {
                var w = weights[i];
                found[i] = On(w.boneIndex0, w.weight0) + On(w.boneIndex1, w.weight1) + On(w.boneIndex2, w.weight2) + On(w.boneIndex3, w.weight3) > .5f;
            }
            return (joint, found);
            float On(int bone, float weight) { return bone >= 0 && bone < under.Length && under[bone] ? weight : 0f; }
        }

        static Transform Head(Transform[] bones)
        {
            Transform like = null;
            foreach (var bone in bones)
            {
                if (bone == null) continue;
                if (bone.name.Equals("head", StringComparison.OrdinalIgnoreCase)) return bone;
                if (like == null && bone.name.StartsWith("head", StringComparison.OrdinalIgnoreCase)) like = bone;
            }
            return like;
        }
    }
}
#endif
