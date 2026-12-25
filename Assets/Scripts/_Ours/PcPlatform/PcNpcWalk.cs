#if !SWITCH
// PC platform layer: a walk for field characters whose model carries only a run.
//
// Dechibified Platinum's full-size NPCs (two body types, "_s_mt" and "_m_mt") each carry two clips: a wait and a run
// ("02_run_f_s_mt"); the mod's author put the run in the walk slot, so NPCs ran at walking pace and ran in place while turning
// (its FAQ #3). Their skeleton is the protagonists' (the same bone names and paths: Origin/Waist/Hips/LThigh ...), and the field
// player's model has a real walk ("walk_f"). So such an NPC gets the player's walk in its walk slot, retargeted after the animation
// each frame: the clip keys every bone's position too, which would give the NPC the protagonist's bone lengths - every bone below
// the waist keeps the NPC's own rest position and scale, and the waist's bob is scaled by the two hip heights. Only the walk's
// rotations carry over. With a real walk in the slot the game's own step-in-place turn comes back (FieldCharacterEntity.Pc_WalkIsRun
// is false then). settings.ini npc_walk=run keeps the mod's run.
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace PcPlatform
{
    public static class PcNpcWalk
    {
        sealed class State
        {
            public bool done, active;
            public int walk, nextTry;
            public Transform origin, waist;
            public Transform[] bones;
            public Vector3[] pos, scale;
            public Vector3 originRest, waistRest, donorMean;
            public float ratio = 1f;
        }

        static readonly ConditionalWeakTable<FieldCharacterEntity, State> states = new ConditionalWeakTable<FieldCharacterEntity, State>();
        static int on = -1, borrowed;

        static bool On
        {
            get
            {
                if (on < 0)
                {
                    on = PcSettingsIni.Get("npc_walk") == "run" ? 0 : 1;
                    if (on == 0) UnityEngine.Debug.Log("[PcNpcWalk] settings.ini npc_walk=run: models with only a run keep it");
                }
                return on == 1;
            }
        }

        /// <summary>FieldCharacterEntity.OnLateUpdate (after the animation): sets the walk up once, then retargets it while it plays.</summary>
        public static void LateUpdate(FieldCharacterEntity e, Transform root)
        {
            if (e == null || e is FieldPlayerEntity || !On)
                return;
            if (root == null)
                root = e.transform;                                   // (variation.root left empty: search the entity)
            var st = states.GetValue(e, _ => new State());
            if (!st.done && Time.frameCount >= st.nextTry)
                Setup(e, root, st);
            if (!st.active)
                return;
            var ap = e.GetAnimationPlayer();
            float w = ap.Pc_Weight(st.walk);
            if (w <= 0f)
                return;
            for (int i = 0; i < st.bones.Length; i++)
            {
                var b = st.bones[i];
                if (b == null) continue;
                b.localPosition = Vector3.LerpUnclamped(b.localPosition, st.pos[i], w);
                b.localScale = Vector3.LerpUnclamped(b.localScale, st.scale[i], w);
            }
            if (st.origin != null)
                st.origin.localPosition = Vector3.LerpUnclamped(st.origin.localPosition, st.originRest, w);
            // the waist now = (1 - w) * the NPC's own pose + w * the borrowed walk's: take the walk's part, scale its bob around the NPC's hips
            Vector3 now = st.waist.localPosition;
            Vector3 donor = w >= 0.999f ? now : (now - (1f - w) * st.waistRest) / w;
            Vector3 fitted = st.waistRest + (donor - st.donorMean) * st.ratio;
            st.waist.localPosition = Vector3.LerpUnclamped(now, fitted, w);
        }

        static void Setup(FieldCharacterEntity e, Transform root, State st)
        {
            st.nextTry = Time.frameCount + 30;
            int walk = e.GetWalkAnimationIndex();
            if (!e.Pc_WalkIsRun(walk)) { st.done = true; return; }                 // (the game's models, and ones with a walk)
            var player = EntityManager.activeFieldPlayer;
            var donorClips = player?.GetAnimationPlayer()?.clips;
            if (donorClips == null || FieldCharacterEntity.Animation.Walk >= donorClips.Length) { Why(e, "no field player yet"); return; }   // (later)
            var clip = donorClips[FieldCharacterEntity.Animation.Walk];
            st.done = true;
            if (clip == null || clip.name.IndexOf("walk", System.StringComparison.OrdinalIgnoreCase) < 0)
            { Why(e, "the player's walk slot holds " + (clip != null ? clip.name : "nothing")); return; }
            var origin = Find(root, "Origin", t => t.Find("Waist") != null && t.gameObject.activeInHierarchy);
            var waist = origin?.Find("Waist");
            var donorOrigin = Find(player.transform, "Origin", t => t.Find("Waist/Hips") != null);
            if (waist == null || waist.Find("Hips") == null || donorOrigin == null)
            { Why(e, $"no Origin/Waist/Hips (NPC root {root.name}: {(waist != null)}, player: {(donorOrigin != null)})"); return; }

            // the NPC's rest pose (as it stands now, in its idle) and the walk's hip height (sampled on the NPC, then put back)
            var list = new List<Transform>();
            foreach (var t in waist.GetComponentsInChildren<Transform>(true))
                if (t != waist) list.Add(t);
            st.bones = list.ToArray();
            st.pos = new Vector3[st.bones.Length];
            st.scale = new Vector3[st.bones.Length];
            for (int i = 0; i < st.bones.Length; i++) { st.pos[i] = st.bones[i].localPosition; st.scale[i] = st.bones[i].localScale; }
            st.origin = origin; st.waist = waist;
            st.originRest = origin.localPosition; st.waistRest = waist.localPosition;
            var host = origin.parent != null ? origin.parent.gameObject : root.gameObject;
            Vector3 sum = Vector3.zero;
            const int Samples = 8;
            // (everything the clip can key under the host is put back after: positions, rotations and scales - an idle NPC
            // must not show a frame of the player's walk pose)
            var keyed = host.GetComponentsInChildren<Transform>(true);
            var kPos = new Vector3[keyed.Length]; var kRot = new Quaternion[keyed.Length]; var kScale = new Vector3[keyed.Length];
            for (int i = 0; i < keyed.Length; i++) { kPos[i] = keyed[i].localPosition; kRot[i] = keyed[i].localRotation; kScale[i] = keyed[i].localScale; }
            for (int k = 0; k < Samples; k++)
            {
                clip.SampleAnimation(host, clip.length * k / Samples);
                sum += waist.localPosition;
            }
            st.donorMean = sum / Samples;
            for (int i = 0; i < keyed.Length; i++) { keyed[i].localPosition = kPos[i]; keyed[i].localRotation = kRot[i]; keyed[i].localScale = kScale[i]; }
            st.ratio = st.donorMean.y > 0.01f ? Mathf.Clamp(st.waistRest.y / st.donorMean.y, 0.4f, 2.5f) : 1f;

            var ap = e.GetAnimationPlayer();
            string had = ap.clips[walk] != null ? ap.clips[walk].name : "-";
            if (!ap.Pc_ReplaceClip(walk, clip))
            { Why(e, "the clip could not be replaced"); return; }
            st.walk = walk;
            st.active = true;
            if (borrowed++ < 40)
                UnityEngine.Debug.Log($"[PcNpcWalk] {e.name}: walk slot {walk} {had} -> {player.name}'s {clip.name} (hips {st.waistRest.y:F3} vs {st.donorMean.y:F3}, x{st.ratio:F2}, {st.bones.Length} bones keep their rest)");
        }

        static int whys;
        static void Why(FieldCharacterEntity e, string why)
        {
            if (whys++ < 12) UnityEngine.Debug.Log($"[PcNpcWalk] {e.name}: no borrowed walk - {why}");
        }

        public static Transform Find(Transform t, string name, System.Func<Transform, bool> ok)
        {
            if (t.name == name && ok(t)) return t;
            for (int i = 0; i < t.childCount; i++)
            {
                var r = Find(t.GetChild(i), name, ok);
                if (r != null) return r;
            }
            return null;
        }
    }
}
#endif
