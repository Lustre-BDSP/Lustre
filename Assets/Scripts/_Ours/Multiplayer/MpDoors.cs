#if !SWITCH
// Multiplayer: the doors other players walk through open and close here too.
//
// A player says with its state (MpWorld.Flag.Door) that the door its game's script works on stands open; nothing says which one. The
// others play the same door's own animations: the one nearest to where that player stands, 0 opens and 1 closes, as the scripts do
// (_HIT_DOOR_ANIME), with the sounds those play for it. Only what is seen: no flag, no lock and no warp of this game changes, and a door
// this player is walking through is left to its own script. Limits: docs/MULTIPLAYER_SECURITY.md.
using System.Collections.Generic;
using DG.Tweening;
using Dpr.EvScript;
using UnityEngine;

namespace Udpr.Multiplayer
{
    public static class MpDoors
    {
        const float Reach = 3f;                        // from the player to its door, along the ground
        const float Height = 3f;
        const float Heard = 12f;                       // from this player
        const float AtLeast = .4f, AtMost = 2f;        // seconds open before it closes: its animation is over, or this long

        static readonly Dictionary<FieldEventEntity, float> open = new Dictionary<FieldEventEntity, float>();      // ... and when it opened
        static readonly Dictionary<FieldEventEntity, byte> wanted = new Dictionary<FieldEventEntity, byte>();
        static readonly List<FieldEventEntity> done = new List<FieldEventEntity>();

        /// <summary>How often a door opened and closed for another player (PcTest mpwait doors / doorsclosed).</summary>
        public static int Opened { get; private set; }
        public static int Closed { get; private set; }

        /// <summary>The door this player's own script works on now, or null.</summary>
        static FieldEventEntity Own
        {
            get
            {
                var ev = EvDataManager.Instanse;
                if (ev == null || !ev.IsRunningEvent()) return null;
                return ev._selectDoorObject != null ? ev._selectDoorObject : ev._worpEventData.Entity;
            }
        }

        static bool Swings(FieldEventEntity d) => d != null && d.clips != null && d.clips.Count >= 2;

        /// <summary>This player's door stands open, or is opening.</summary>
        internal static bool MineOpen
        {
            get
            {
                var d = Own;
                if (!Swings(d) || d.clipIndex != 0) return false;
                // (0 is also the number of a door that has not moved yet)
                var clip = d.clips[0];
                return d._graph.IsValid() || clip.sequence != null && (clip.sequence.IsPlaying() || clip.sequence.IsComplete() && clip.sequence.Duration() > 0f) || StandsOpen(clip);
            }
        }

        // on the way out nothing plays: the script puts the door where it ends up open (_DOOR_FORCE_ANIME_END) and only closes it
        static bool StandsOpen(TweenClip clip)
        {
            if (clip.elements == null) return false;
            bool any = false;
            foreach (var e in clip.elements)
            {
                var t = e.target;
                if (t == null) continue;
                bool there;
                switch (e.animationType)
                {
                    case AnimationType.Move: there = (t.position - e.value).sqrMagnitude < .0001f; break;
                    case AnimationType.LocalMove: there = (t.localPosition - e.value).sqrMagnitude < .0001f; break;
                    case AnimationType.Rotate: there = Quaternion.Angle(t.rotation, Quaternion.Euler(e.value)) < 1f; break;
                    case AnimationType.LocalRotate: there = Quaternion.Angle(t.localRotation, Quaternion.Euler(e.value)) < 1f; break;
                    case AnimationType.Scale: there = (t.localScale - e.value).sqrMagnitude < .0001f; break;
                    default: continue;
                }
                if (!there) return false;
                any = true;
            }
            return any;
        }

        /// <summary>(MpWorldAvatars, each frame in the field)</summary>
        internal static void Show(ushort area, float now, float staleAfter)
        {
            wanted.Clear();
            foreach (var kv in MpWorld.Peers)
            {
                var p = kv.Value;
                if (!p.HasState || !p.Last.Is(MpWorld.Flag.Door) || p.Last.Is(MpWorld.Flag.Away) || now - p.LastAt >= staleAfter || MpWorld.AreaOf(p.Last.Zone) != area) continue;
                var d = Nearest(p.Last.Pos);
                if (d != null) wanted[d] = kv.Key;
            }
            if (wanted.Count == 0 && open.Count == 0) return;
            var own = Own;
            foreach (var kv in wanted)
            {
                if (open.ContainsKey(kv.Key) || kv.Key == own) continue;
                open[kv.Key] = now;
                kv.Key.Play(0);
                Opened++;
                Sound(kv.Key, kv.Value, true);
                Debug.Log("[MpDoors] " + kv.Key.name + " opens for a player");
            }
            done.Clear();
            foreach (var kv in open)
            {
                if (kv.Key == null || kv.Key == own) { done.Add(kv.Key); continue; }              // (its area is gone, or this player's script has it now)
                if (wanted.ContainsKey(kv.Key) || now - kv.Value < AtLeast || !kv.Key.isCompleted && now - kv.Value < AtMost) continue;
                done.Add(kv.Key);
                kv.Key.Play(1);
                Closed++;
                Sound(kv.Key, 0, false);
                Debug.Log("[MpDoors] " + kv.Key.name + " closes");
            }
            foreach (var d in done) open.Remove(d);
        }

        /// <summary>(MpWorldAvatars) The session ended, or this player left the area: what stands open is closed without a word.</summary>
        internal static void Drop()
        {
            if (open.Count == 0) return;
            var own = Own;
            foreach (var d in open.Keys) if (d != null && d != own) d.Play(1);
            open.Clear();
        }

        static FieldEventEntity Nearest(Vector3 at)
        {
            FieldEventEntity best = null;
            float least = Reach * Reach;
            void Look(FieldEventEntity[] list)
            {
                if (list == null) return;
                foreach (var d in list)
                {
                    if (!Swings(d) || !d.gameObject.activeInHierarchy) continue;
                    var v = d.worldPosition + new Vector3(d.offset.x, 0f, d.offset.y) - at;
                    if (Mathf.Abs(v.y) > Height) continue;
                    float far = v.x * v.x + v.z * v.z;
                    if (far < least) { least = far; best = d; }
                }
            }
            Look(EntityManager.fieldDoorObjects);
            if (best == null) Look(EntityManager.fieldEventObjects);                                // (a lift's or a gate's, _SET_DOOR_OBJ)
            return best;
        }

        // the sounds of the scripts door_simple, door_pokecen and door_elevator
        static void Sound(FieldEventEntity d, byte who, bool opens)
        {
            var me = EntityManager.activeFieldPlayer;
            if (!(d is FieldEventDoorEntity door) || me == null || opens && MpChat.IsMuted(who)) return;
            if ((door.worldPosition - me.worldPosition).sqrMagnitude > Heard * Heard) return;
            bool slides = door.callLabel == FieldDoor.CallLabel.door_pokecen || door.callLabel == FieldDoor.CallLabel.door_elevator || door.callLabel == FieldDoor.CallLabel.door_tobari;
            if (slides) Audio.AudioManager.Instance?.PlaySe(opens ? AK.EVENTS.S_FI014 : AK.EVENTS.S_FI015, null);
            else if (door.callLabel == FieldDoor.CallLabel.door_simple) Audio.AudioManager.Instance?.PlaySe(opens ? AK.EVENTS.S_FI012 : AK.EVENTS.S_FI013, null);
        }
    }
}
#endif
