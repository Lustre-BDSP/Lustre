#if !SWITCH
// PC platform layer: livelier followers and visible wild Pokemon. NOT shipped code; a Lustre extension (option "lively", off = the
// game's own behaviour).
//
// This side knows the game: who follows, who roams, what the player does, the time of day, and the clips a BDSP field model has
// itself. PcLivelyMind decides what a Pokemon does, PcLively shows it. Followers are run from Update here, visible wild Pokemon
// from their wander state (PcRoamAI.cs), other players' followers from what they send (PeerAnim, MpWorldAvatars.cs).
using System;
using System.Collections.Generic;
using Dpr.Field.Walking;
using Pml.PokePara;
using UnityEngine;

namespace PcPlatform
{
    [DefaultExecutionOrder(5000)]
    public sealed class PcLivelyField : MonoBehaviour
    {
        public const string Option = "lively";
        static PcLivelyField instance;
        public static bool On { get; private set; }
        /// <summary>Goes up when the option is switched: Pokemon already out get their Life, or lose it (PcRoamWander, MpWorldAvatars).</summary>
        public static int Switched { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install() { Reload(); }

        /// <summary>The option changed (PcGameOptions.Set).</summary>
        public static void Reload()
        {
            bool on = false;
            try { on = PcGameOptions.On(Option); } catch (Exception) { }
            if (on != On) Switched++;
            On = on;
            if (on && instance == null)
            {
                var go = new GameObject("PcLively") { hideFlags = HideFlags.HideInHierarchy };
                DontDestroyOnLoad(go);
                instance = go.AddComponent<PcLivelyField>();
            }
            if (instance == null) return;
            instance.enabled = on;
            if (!on) { instance.wild.Clear(); instance.Clear(); }
        }

        // ---- the clips of a BDSP field model (FieldPokemonEntity.Animation)

        sealed class Clips : ILivelyNative
        {
            // act -> the slots of its parts; the game's own numbers
            static readonly Dictionary<LivelyAct, int[]> Slots = new Dictionary<LivelyAct, int[]>
            {
                { LivelyAct.Glad, new[] { FieldPokemonEntity.Animation.Happy02 } },
                { LivelyAct.Hate, new[] { FieldPokemonEntity.Animation.Hate } },
                { LivelyAct.Sleep, new[] { FieldPokemonEntity.Animation.Kw_DrowseA, FieldPokemonEntity.Animation.Kw_DrowseB, FieldPokemonEntity.Animation.Kw_DrowseC } },
                { LivelyAct.Eat, new[] { FieldPokemonEntity.Animation.EatA, FieldPokemonEntity.Animation.EatB, FieldPokemonEntity.Animation.EatC } },
                { LivelyAct.Hop, new[] { FieldPokemonEntity.Animation.JumpOut, FieldPokemonEntity.Animation.Fall, FieldPokemonEntity.Animation.Fall, FieldPokemonEntity.Animation.Fall, FieldPokemonEntity.Animation.Landing } },
            };
            // (a small gesture of its own; not every model has one, nor the same one)
            static readonly int[] Gestures = { FieldPokemonEntity.Animation.MoveC, FieldPokemonEntity.Animation.MoveA, FieldPokemonEntity.Animation.MoveB };

            readonly FieldPokemonEntity entity;
            readonly WalkingCharacterModel chara;       // null: another player's
            readonly int[][] slots = new int[(int)LivelyAct.Hop + 1][];
            readonly float[][] lengths = new float[(int)LivelyAct.Hop + 1][];
            int before = -1, shown = -1;
            bool forced, looped, shut;
            bool[] blinks;
            static readonly System.Reflection.FieldInfo BlinkSlots = typeof(FieldPokemonEntity).GetField("_blinkEnables",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);

            public Clips(FieldPokemonEntity entity, WalkingCharacterModel chara)
            {
                this.entity = entity;
                this.chara = chara;
                var clips = entity.GetAnimationPlayer() != null ? entity.GetAnimationPlayer().clips : null;
                if (clips == null) return;
                foreach (var pair in Slots) Take(pair.Key, pair.Value, clips);
                foreach (int g in Gestures) if (lengths[(int)LivelyAct.Look] == null) Take(LivelyAct.Look, new[] { g }, clips);
            }

            void Take(LivelyAct act, int[] which, AnimationClip[] clips)
            {
                var l = new float[which.Length];
                for (int i = 0; i < which.Length; i++)
                {
                    if (which[i] >= clips.Length || clips[which[i]] == null) return;
                    l[i] = clips[which[i]].length;
                }
                slots[(int)act] = which;
                lengths[(int)act] = l;
            }

            public float Length(LivelyAct act, int part)
            {
                var l = lengths[(int)act];
                return l != null && part < l.Length ? l[part] : 0f;
            }

            public void Show(LivelyAct act, int part, float fade)
            {
                var player = entity.GetAnimationPlayer();
                if (slots[(int)act] == null || part < 0 || part >= slots[(int)act].Length || player == null) return;
                int index = slots[(int)act][part];
                if (shown < 0)
                {
                    before = player.currentIndex;
                    looped = player.forceLoop;
                    player.forceLoop = false;
                    if (chara != null && !chara.isForceAnimation) { chara.isForceAnimation = true; forced = true; }
                }
                shown = index;
                player.Play(index, part == 0 ? fade : .1f, 0f);
            }

            public void Release(float fade)
            {
                if (shown < 0) return;
                if (forced && chara != null) chara.isForceAnimation = false;
                forced = false;
                var player = entity != null ? entity.GetAnimationPlayer() : null;
                // (the game has started another clip by itself: leave it)
                if (player != null && player.IsValidCurrentPlayable && player.currentIndex == shown && before >= 0)
                {
                    player.forceLoop = looped;
                    player.Play(before, fade, 0f);
                }
                shown = -1;
            }

            public void Eyes(bool closed)
            {
                if (closed == shut || entity == null) return;
                shut = closed;
                if (blinks == null) blinks = BlinkSlots != null ? BlinkSlots.GetValue(entity) as bool[] : null;
                if (blinks == null) return;
                // (with no clip to blink in, the entity leaves the eyes alone; .8 s into its eye clip they are shut, as the game's own
                // sleep has them for a model without a clip for it)
                entity.blinkEnables = closed ? NoBlinks : blinks;
                entity.GetAnimationPlayer().SetAdditiveLayerTime(closed ? .8f : -1f);
            }
            static readonly bool[] NoBlinks = new bool[0];
        }

        // ---- one Pokemon

        public sealed class Life
        {
            internal readonly GameObject Owner;
            internal readonly PcLively Stage;
            internal readonly LivelyMind Mind;
            readonly LivelyMind.Puppet puppet;
            readonly Clips clips;
            readonly WalkingCharacterModel chara;
            readonly FieldPokemonEntity entity;
            readonly bool nocturnal;
            internal readonly int Species, Form;
            internal readonly bool Female;
            internal LivelyAct Peer;
            internal static bool Trace;     // (the test command `lively trace`)
            internal int Part { get { return Mind != null ? Mind.Part : puppet.Part; } }
            bool held;
            Vector3 last;
            internal bool Moving, Stepping;
            float speed, pushing;

            Life(GameObject owner, FieldPokemonEntity entity, WalkingCharacterModel chara, int species, int form, bool female, LivelyMind mind, bool nocturnal)
            {
                Owner = owner;
                this.entity = entity;
                this.chara = chara;
                Species = species;
                Form = form;
                Female = female;
                Mind = mind;
                this.nocturnal = nocturnal;
                if (mind == null) puppet = new LivelyMind.Puppet();
                // an imported model shows none of its host's clips
                bool imported = global::ZukanFormEx.Active && PcMods.HasModFile("NatDex/Models/" + species + "_" + form + ".ref");
                clips = imported ? null : new Clips(entity, chara);
                Stage = PcLively.Attach(owner, species, form, female, clips);
                last = owner.transform.position;
            }

            internal static Life Of(WalkingCharacterController controller, PokemonParam p, LivelyMind.Role role)
            {
                var entity = controller.model.entity as FieldPokemonEntity;
                if (entity == null || p == null) return null;
                uint rnd = p.GetPersonalRnd();
                var mind = new LivelyMind(role, unchecked((int)(rnd * 31 + (uint)Time.frameCount)));
                if (role == LivelyMind.Role.Follower) Judge(mind, p);
                else mind.Feeling = (LivelyMind.Mood)(rnd >> 8 & 3);
                var life = new Life(controller.gameObject, entity, controller.model, (int)p.GetMonsNo(), p.GetFormNo(), p.GetSex() == global::Pml.Sex.FEMALE, mind,
                    LivelyMind.Nocturnal((int)p.GetMonsNo(), (int)p.GetType1(), (int)p.GetType2()));
                if (life.Stage == null) return null;
                var catalog = global::Dpr.SubContents.Utils.GetPokemonCatalog(p);
                life.Stage.FliesToRun = catalog != null && catalog.MoveType == MoveType.RUN_FLY;
                return life;
            }

            /// <summary>Another player's walking Pokemon.</summary>
            internal static Life OfPeer(GameObject owner, FieldPokemonEntity entity, int species, int form, bool female)
            {
                var life = new Life(owner, entity, null, species, form, female, null, false);
                return life.Stage == null ? null : life;
            }

            // Friendship and health, as the talk with it judges them.
            internal static void Judge(LivelyMind mind, PokemonParam p)
            {
                int rank = global::Dpr.SubContents.Utils.GetNakayoshiRank(p.GetFriendship());
                mind.Feeling = rank <= 1 ? LivelyMind.Mood.Cold : rank == 2 ? LivelyMind.Mood.Calm : rank <= 4 ? LivelyMind.Mood.Warm : LivelyMind.Mood.Fond;
                mind.Tired = p.GetHp() * 4 < p.GetMaxHp() || p.GetSick() != Sick.NONE;
            }

            internal void Track(float dt)
            {
                Vector3 p = Owner.transform.position, d = p - last;
                last = p;
                d.y = 0f;
                float now = dt > 0f && d.sqrMagnitude < 4f ? d.magnitude / dt : 0f;
                speed = Mathf.Lerp(speed, now, 1f - Mathf.Exp(-14f * dt));
                Moving = speed > .25f;
            }

            internal LivelySense Sense(float dt)
            {
                Vector3 to = Player.position - Owner.transform.position;
                to.y = 0f;
                float angle = Vector3.Angle(Owner.transform.forward, to);
                return new LivelySense
                {
                    Time = dt, Moving = Moving, PlayerMoving = Player.moving, PlayerRunning = Player.running,
                    PlayerDistance = Mathf.Max(0f, to.magnitude - chara.bodySize - .5f), SeesPlayer = angle < 70f, Facing = angle < 25f,
                    Bedtime = Player.outdoors && Player.night != nocturnal, Water = Stage.Water,
                };
            }

            internal void Show()
            {
                if (puppet != null) Stage.Show(puppet.Act, puppet.Part, puppet.Time, puppet.Change);
                else Stage.Show(Mind.Act, Mind.Part, Mind.Time, Mind.Change);
            }

            internal void TickPeer(float dt)
            {
                Track(dt);
                puppet.Tick(Peer, Moving, dt, Stage);
                Show();
            }

            /// <summary>The walking code leaves it alone (it lies, eats, hops): no step, no turn, no clip of its own.</summary>
            internal void Hold(bool on, bool stopped)
            {
                if (chara == null || chara.isDestroyed) return;
                if (on)
                {
                    chara.walkData.isStopUpdate = true;
                    chara.walkData.nowSpeed = 0f;
                    entity.moveVector = Vector3.zero;
                }
                else if (held && !chara.isWarping) chara.walkData.isStopUpdate = stopped;
                held = on;
            }
            internal bool Held { get { return held; } }
            /// <summary>Falling asleep, asleep or getting up from it (PcRoamModel.Asleep).</summary>
            internal bool Asleep { get { return Mind != null && Mind.Unaware; } }

            /// <summary>The player walked into it: its battle begins. A sleeper gets up while the screen closes (Idle).</summary>
            internal void Touch()
            {
                if (Mind != null && Stage != null && Mind.Unaware) Mind.Wake(Stage);
            }

            // The game's own "zzz" balloon over a sleeping wild one.
            internal PcSleepBalloon Balloon;
            void Doze() { PcSleepBalloon.Set(ref Balloon, Owner, Mind.Asleep && Mind.Part == 1, Stage.Length(LivelyAct.Sleep, 1)); }

            int lived;      // the frame of its last Live

            /// <summary>The walking code stands still (a menu, a talk, a battle that begins or has just ended): it goes on with what it
            /// does, or lies down where it lay before, and begins nothing.</summary>
            internal void Idle(float dt)
            {
                if (lived >= Time.frameCount - 2 || chara.isDestroyed || !Mind.Busy && !Mind.Unaware) return;
                var sense = Sense(dt);
                sense.PlayerDistance = 100f;
                sense.Moving = sense.PlayerMoving = sense.PlayerRunning = sense.SeesPlayer = false;
                Tick(sense);
            }

            void Tick(in LivelySense sense)
            {
                int before = Mind.Change;
                Mind.Tick(sense, Stage);
                if (Trace && before != Mind.Change)
                    PcConfig.Log("LIVELY: " + Species + " " + Mind.Act + " part " + Mind.Part + (sense.Moving ? " moving" : "") + (sense.Bedtime ? " bedtime" : "")
                        + " player " + sense.PlayerDistance.ToString("F1") + " t " + Time.unscaledTime.ToString("F2"));
                Show();
                Doze();
            }

            /// <summary>Back to what the game shows, at once.</summary>
            public void Drop()
            {
                if (Mind != null) Mind.Cancel();
                if (Owner == null || Stage == null) return;
                if (Balloon != null) Doze();
                Stage.Show(LivelyAct.None, 0, 0f, Stage.Changed + 1);
                clips?.Eyes(false);
                Hold(false, false);
            }

            internal void Remove()
            {
                if (Owner == null) return;
                Drop();
                PcLively.Detach(Owner);
            }

            // ---- a visible wild Pokemon, from its wander state

            /// <summary>True while it does something: the wander state leaves it where it is.</summary>
            public bool Live(PcRoamModel roam, float dt)
            {
                var cost = PcLively.Cost.Begin();
                Track(dt);
                lived = Time.frameCount;
                Stage.Water = roam.water;
                var sense = Sense(dt);
                // (against a rock it walks without getting anywhere: after a moment that counts as standing)
                pushing = roam.walkData.nowSpeed > 0f && !Moving ? pushing + dt : 0f;
                sense.Moving = Stepping = Moving || roam.walkData.nowSpeed > 0f && pushing < .5f;
                Tick(sense);
                PcLively.Cost.End(cost);
                if (!Mind.Busy) return false;
                roam.walkData.nowSpeed = 0f;
                roam.walkData.entity.moveVector = Vector3.zero;
                if (Mind.FacePlayer) roam.walkData.LookAtTarget(Player.position, dt, 3f);
                return true;
            }
        }

        /// <summary>For a new visible wild Pokemon (PcRoaming.Place); asleep: what it did before a battle took it off the field. Null
        /// while the option is off.</summary>
        public static Life Wild(WalkingCharacterController controller, PokemonParam p, bool water, bool? asleep)
        {
            if (!On || controller == null) return null;
            try
            {
                var life = Life.Of(controller, p, LivelyMind.Role.Wild);
                if (life != null)
                {
                    life.Stage.Water = water;
                    life.Mind.Resume = asleep;
                    if (instance != null) instance.wild.Add(life);
                }
                return life;
            }
            catch (Exception e) { PcConfig.Log("LIVELY: " + p.GetMonsNo() + ": " + e.GetType().Name + " " + e.Message); return null; }
        }

        // ---- the player, once a frame

        internal static class Player
        {
            internal static Vector3 position;
            internal static bool moving, running, night, outdoors;
            internal static int frame = -1;
            static Vector3 last;
            static float speed;

            internal static void Look()
            {
                if (frame == Time.frameCount) return;
                frame = Time.frameCount;
                var player = EntityManager.activeFieldPlayer;
                if (player == null) return;
                position = player.transform.position;
                float dt = Time.deltaTime;
                Vector3 d = position - last;
                last = position;
                d.y = 0f;
                speed = Mathf.Lerp(speed, dt > 0f && d.sqrMagnitude < 9f ? d.magnitude / dt : 0f, 1f - Mathf.Exp(-20f * dt));
                moving = speed > .4f;
                running = moving && (player.DashFlag || player.IsRideBicycle());
                var time = GameManager.currentPeriodOfDay;
                night = time == PeriodOfDay.Night || time == PeriodOfDay.Midnight;
                var zone = PlayerWork.zoneID;
                outdoors = (int)zone >= 0 && (int)zone < GameManager.mapInfo.ZoneData.Length && !ZoneWork.IsDungeon(zone) && !ZoneWork.IsRoom(zone) && !ZoneWork.IsUnderGround(zone);
            }
        }

        // ---- the follower

        readonly List<Life> wild = new List<Life>();
        Life follower;
        GameObject without;
        int withoutForm;
        PokemonParam partner;
        float judgeAt;
        // the ledge the player went down last
        int sequence;
        Vector3 ledgeFrom, ledgeTo;
        float ledgeAt = -1f;
        // the follower's own jump
        float hop = -1f, hopWait;
        Vector3 hopFrom, hopTo;
        float[] hopParts;
        int hopChange;
        const float Flight = .5f;
        // the clip of a talk, on an imported model
        int talk = -1;
        float talkTime;

        public static Life Follower { get { return instance != null ? instance.follower : null; } }

        void Clear()
        {
            EndHop();
            if (follower != null) follower.Remove();
            follower = null;
            without = null;
        }

        void Update()
        {
            if (!On) return;
            Player.Look();
            var cost = PcLively.Cost.Begin();
            for (int i = wild.Count - 1; i >= 0; i--)
            {
                if (wild[i].Owner == null) wild.RemoveAt(i);
                else wild[i].Idle(Time.deltaTime);
            }
            try { UpdateFollower(); }
            catch (Exception e)
            {
                PcConfig.Log("LIVELY: follower: " + e);
                Clear();
                enabled = false;        // (off until the option is set again)
            }
            PcLively.Cost.End(cost);
        }

        void UpdateFollower()
        {
            var fw = FieldManager.fwMng;
            var ctl = fw != null ? fw.GetPartnerPokeController() : null;
            var model = ctl != null ? ctl.model : null;
            var entity = model != null && !model.isDestroyed ? model.entity as FieldPokemonEntity : null;
            var param = fw != null ? fw.PartnerPokeParam : null;
            if (entity == null || param == null || param.IsNull() || !entity.gameObject.activeInHierarchy)
            {
                if (follower != null) Clear();
                return;
            }
            if (follower == null || follower.Owner != entity.gameObject || follower.Species != (int)param.GetMonsNo() || follower.Form != param.GetFormNo()
                || follower.Female != (param.GetSex() == global::Pml.Sex.FEMALE))
            {
                if (follower != null) Clear();
                // (nothing to show for this one: asked once)
                if (without == entity.gameObject && withoutForm == param.GetFormNo()) return;
                follower = Life.Of(ctl, param, LivelyMind.Role.Follower);
                without = follower == null ? entity.gameObject : null;
                withoutForm = param.GetFormNo();
                partner = param;
                judgeAt = Time.unscaledTime + 10f;
                if (follower == null) return;
            }
            float dt = Time.deltaTime;
            if (Time.unscaledTime > judgeAt) { judgeAt = Time.unscaledTime + 10f; Life.Judge(follower.Mind, partner); }
            follower.Track(dt);

            var fm = FieldManager.Instance;
            var ev = global::Dpr.EvScript.EvDataManager.Instanse;
            bool menu = global::Dpr.UI.UIManager.IsFieldOpenMenu();
            bool scene = fm == null || ev == null || ev.IsRunningEvent() || PlayerWork.isBattling || fm.IsEncountUpdate() || model.isWarping
                || entity.EventParams.IsEventRunning || PlayerWork.transitionZoneID != ZoneID.UNKNOWN || FieldWalkingManager.talkState == FieldWalkingManager.TalkState.Talking;
            WatchLedge();
            if (hop >= 0f)
            {
                if (scene) EndHop();
                else { Hop(dt, entity); return; }
            }
            if (scene || model.isStopUpdate && !follower.Held)
            {
                var taken = follower.Sense(dt);
                taken.Taken = true;
                follower.Mind.Tick(taken, follower.Stage);
                follower.Hold(false, fw.isAllStop);
                if (!Talk(dt, entity)) follower.Show();
                return;
            }
            talk = -1;
            if (StartHop(model, entity)) return;
            var sense = follower.Sense(dt);
            sense.Paused = menu || !PlayerWork.isPlayerInputActive;
            // (waking up, the walking code does not move it: it stands before it goes)
            follower.Mind.Tick(sense, follower.Stage);
            if (follower.Mind.Busy && sense.PlayerDistance > 7f) follower.Mind.Cancel();
            var act = follower.Mind.Act;
            follower.Hold(act == LivelyAct.Rest || act == LivelyAct.Sleep || act == LivelyAct.Eat || act == LivelyAct.Search, fw.isAllStop);
            follower.Show();
        }

        // Talking to it plays a clip of the model underneath; an imported one shows its own for it.
        bool Talk(float dt, FieldPokemonEntity entity)
        {
            var player = entity.GetAnimationPlayer();
            if (player == null || !player.IsValidCurrentPlayable) return false;
            LivelyAct act;
            switch (player.currentIndex)
            {
                case FieldPokemonEntity.Animation.Happy01: case FieldPokemonEntity.Animation.Happy02: case FieldPokemonEntity.Animation.Happy03: act = LivelyAct.Glad; break;
                case FieldPokemonEntity.Animation.Hate: act = LivelyAct.Hate; break;
                default: act = LivelyAct.None; break;
            }
            if (act == LivelyAct.None || !follower.Stage.OnModel || !follower.Stage.Has(act) || !follower.Stage.Ready(act))
            {
                if (talk >= 0) { talk = -1; follower.Stage.Show(LivelyAct.None, 0, 0f, follower.Stage.Changed + 1); return true; }
                return false;
            }
            bool starts = talk != (int)act;
            if (starts) { talk = (int)act; talkTime = 0f; }
            talkTime += dt;
            follower.Stage.Show(act, 0, Mathf.Min(talkTime, follower.Stage.Length(act, 0)), follower.Stage.Changed + (starts ? 1 : 0));
            return true;
        }

        // ---- down a ledge after the player

        void WatchLedge()
        {
            var player = EntityManager.activeFieldPlayer;
            if (player == null) return;
            int now = player.currentSequence;
            if (now != sequence)
            {
                if (now == FieldPlayerEntity.SequenceID.Jump) ledgeFrom = player.transform.position;
                else if (sequence == FieldPlayerEntity.SequenceID.Jump) { ledgeTo = player.transform.position; ledgeAt = Time.time; hopWait = 0f; }
                sequence = now;
            }
        }

        // The game's follower stands at the edge until it is called back in a flash. When it gets there, it jumps too.
        bool StartHop(WalkingCharacterModel model, FieldPokemonEntity entity)
        {
            if (ledgeAt < 0f) return false;
            if (Time.time - ledgeAt > 6f || model.isIgnoreJump) { ledgeAt = -1f; return false; }
            Vector3 at = entity.transform.position, way = ledgeTo - ledgeFrom, off = at - ledgeFrom;
            float drop = way.y;
            way.y = 0f;
            off.y = 0f;
            float along = Vector3.Dot(off, way.normalized);
            // (over already, or called back)
            if (along > way.magnitude * .5f || drop < -.1f && Mathf.Abs(at.y - ledgeTo.y) < Mathf.Abs(at.y - ledgeFrom.y)) { ledgeAt = -1f; return false; }
            if (off.magnitude > 1.4f && !(off.magnitude < 2.2f && model.CollidedCount > 0)) return false;
            var parts = follower.Stage.Hop();
            if (parts == null) { ledgeAt = -1f; return false; }
            // straight down, else beside the player who stands there; no room at all: it waits at the edge a moment, instead of
            // being called back
            Vector3 aside = new Vector3(way.z, 0f, -way.x).normalized * (model.bodySize + .9f), to = ledgeTo;
            bool room = false;
            for (int i = 0; i < 4 && !room; i++)
            {
                to = at + way + (i == 1 ? aside : i == 2 ? -aside : i == 3 ? way * .4f : Vector3.zero);
                Vector3 gap = Player.position - to;
                gap.y = 0f;
                room = gap.magnitude > model.bodySize + .4f && PcRoaming.Clear(to, false, ledgeTo.y);
            }
            if (!room) to = ledgeTo;
            to.y = PcRoaming.GroundY(to, ledgeTo.y);
            if (!follower.Stage.Ready(LivelyAct.Hop) || !room && hopWait < 1.5f)
            {
                hopWait += Time.deltaTime;
                model.CollidedCount = 0;
                if (hopWait > 4f) ledgeAt = -1f;
                return false;
            }
            ledgeAt = -1f;
            follower.Mind.Cancel();
            hop = 0f;
            hopFrom = at;
            hopTo = to;
            hopParts = parts;
            hopChange = follower.Stage.Changed + 1;
            follower.Hold(true, false);
            entity.isLanding = false;
            PcTest.Probe("lively_hop");
            return true;
        }

        void Hop(float dt, FieldPokemonEntity entity)
        {
            hop += dt;
            float t = Mathf.Clamp01(hop / Flight);
            // the arc of a jump: up .5 above the higher end, then down
            float top = Mathf.Max(hopFrom.y, hopTo.y) + .5f, a = Mathf.Sqrt(top - hopFrom.y), b = Mathf.Sqrt(top - hopTo.y), x = Mathf.Lerp(-a, b, t);
            var at = Vector3.Lerp(hopFrom, hopTo, t);
            at.y = top - x * x;
            entity.SetPositionDirect(at);
            var way = hopTo - hopFrom;
            way.y = 0f;
            if (way.sqrMagnitude > .01f)
                entity.transform.rotation = Quaternion.Slerp(entity.transform.rotation, Quaternion.LookRotation(way), 1f - Mathf.Exp(-18f * dt));
            entity.moveVector = Vector3.zero;
            var (part, time) = LivelyMind.HopAt(hop, Flight, hopParts);
            // (it runs on from the landing when the player is off already)
            if (part == 5 || part == 4 && time > .25f && Player.moving) { EndHop(); return; }
            if (t >= 1f && !entity.isLanding) entity.isLanding = true;
            follower.Stage.Show(LivelyAct.Hop, part, time, hopChange);
        }

        void EndHop()
        {
            if (hop < 0f) return;
            hop = -1f;
            if (follower == null || follower.Owner == null) return;
            var entity = follower.Owner.GetComponent<FieldPokemonEntity>();
            if (entity != null)
            {
                entity.SetPositionDirect(hopTo);
                entity.isLanding = true;
            }
            follower.Stage.Show(LivelyAct.None, 0, 0f, follower.Stage.Changed + 1);
            follower.Hold(false, FieldManager.fwMng != null && FieldManager.fwMng.isAllStop);
        }

        // ---- multiplayer: what the follower does goes in the byte of its clip. Numbers past the model's clips: another version, or
        // a player with the option off, keeps the clip it shows (MpWorldAvatars.Move).

        const int PeerBase = 200;
        internal static Life LastPeer;      // (for the tests)

        public static int PeerAnim(int index) { return PeerAnim(Follower, index); }

        /// <summary>The same of a visible wild one (PcRoamShared.cs).</summary>
        internal static int PeerAnim(Life life, int index)
        {
            if (!On || life == null || life.Stage == null) return index;
            var act = life.Stage.Shown;
            return act != LivelyAct.None && life.Stage.Imported(act) ? PeerBase + (int)act : index;
        }

        public static Life Peer(GameObject owner, BaseEntity entity, int species, int form, bool female)
        {
            var own = entity as FieldPokemonEntity;
            if (!On || own == null) return null;
            try { return LastPeer = Life.OfPeer(owner, own, species, form, female); }
            catch (Exception e) { PcConfig.Log("LIVELY: peer: " + e.GetType().Name + " " + e.Message); return null; }
        }

        /// <summary>Every frame a peer's Pokemon is out; its clip byte.</summary>
        public static void TickPeer(Life life, int index)
        {
            if (life == null || life.Owner == null || !On) return;
            life.Peer = index > PeerBase && index <= PeerBase + (int)LivelyAct.Hop ? (LivelyAct)(index - PeerBase) : LivelyAct.None;
            life.TickPeer(Time.deltaTime);
        }

        /// <summary>... of another player's visible wild one: with the balloon over a sleeper.</summary>
        internal static void TickPeer(Life life, int index, bool asleep)
        {
            if (life == null || life.Owner == null || !On) return;
            TickPeer(life, index);
            PcSleepBalloon.Set(ref life.Balloon, life.Owner, asleep, life.Stage.Length(LivelyAct.Sleep, 1));
        }
    }
}
#endif
