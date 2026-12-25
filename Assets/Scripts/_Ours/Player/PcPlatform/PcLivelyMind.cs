// PC platform layer: what a following or roaming Pokemon does while it stands about.
//
// A Lustre extension; the timings and choices are ours. No engine types: the field code (PcLivelyField) tells it what the Pokemon
// can see and which motions its body has, and shows the act, part and time it answers with. Checked in tools/tests/LivelyChecks.cs.
using System;

namespace PcPlatform
{
    /// <summary>The number goes over the network (PcLivelyField.PeerAnim): append only.</summary>
    public enum LivelyAct : byte { None, Look, Search, Notice, Glad, Hate, Inquire, Rest, Sleep, Eat, Hop }

    /// <summary>The motions a body can show in the stance it is in.</summary>
    public interface ILivelyBody
    {
        bool Has(LivelyAct act);
        /// <summary>The motion can start now; asking starts loading it.</summary>
        bool Ready(LivelyAct act);
        /// <summary>Seconds of a part: 0 the whole act or its start, 1 its loop, 2 its end. 0 without that part.</summary>
        float Length(LivelyAct act, int part);
    }

    public struct LivelySense
    {
        public float Time;              // since the last call
        public bool Moving;             // it is walking itself
        public bool PlayerMoving, PlayerRunning;
        public float PlayerDistance;    // from skin to skin
        public bool SeesPlayer;
        public bool Facing;             // it looks at the player already
        public bool Taken;              // a script, a talk, a chase or a battle has it: nothing of its own
        public bool Paused;             // a menu is open: its time stands still
        public bool Bedtime;            // the hours its kind sleeps
        public bool Water;
    }

    public sealed class LivelyMind
    {
        public enum Role { Follower, Wild }
        /// <summary>How it takes the player: a follower's friendship and health, a wild one's nature.</summary>
        public enum Mood { Cold, Calm, Warm, Fond }

        readonly Random random;
        readonly Role role;
        public Mood Feeling = Mood.Calm;
        /// <summary>Hurt or ill: rests sooner and is not glad.</summary>
        public bool Tired;

        public LivelyAct Act { get; private set; }
        public int Part { get; private set; }
        /// <summary>Seconds into the part.</summary>
        public float Time { get; private set; }
        /// <summary>Goes up when the pose does not follow on from the last one, so the body blends.</summary>
        public int Change { get; private set; }
        /// <summary>It wants to look at the player.</summary>
        public bool FacePlayer { get; private set; }
        /// <summary>It is getting up; it should not walk off before it stands.</summary>
        public bool Waking { get { return Act != LivelyAct.None && Part == 2 && (Act == LivelyAct.Rest || Act == LivelyAct.Sleep); } }
        public bool Asleep { get { return Act == LivelyAct.Sleep && Part < 2; } }
        /// <summary>From lying down to standing up again, while its sleep is about to begin, and before it is known whether it sleeps:
        /// it knows of nobody.</summary>
        public bool Unaware { get { return Act == LivelyAct.Sleep || next == LivelyAct.Sleep || fresh && role == Role.Wild; } }
        /// <summary>For a wild one that is taken off the field: asleep or up; null before its first moment there.</summary>
        public bool? Rests { get { return fresh ? Resume : Asleep || next == LivelyAct.Sleep; } }
        /// <summary>It is back on the field (after a battle) as it was: asleep, or up. Set before the first Tick.</summary>
        public bool? Resume;
        /// <summary>It does something or is about to: a wanderer stays where it is.</summary>
        public bool Busy { get { return Act != LivelyAct.None || next != LivelyAct.None; } }

        LivelyAct next, then;           // chosen, waiting for its motion or for the turn to the player; what follows it
        float waited, still, pause, restAt, sleepAt, loopFor, noticeAfter, stirred;
        bool ate, leaving, fresh = true, bedtime, clocked;

        public LivelyMind(Role role, int seed)
        {
            this.role = role;
            random = new Random(seed);
            Settle();
        }

        float Between(float a, float b) { return a + (float)random.NextDouble() * (b - a); }

        // A new spell of standing about.
        void Settle()
        {
            still = 0;
            stirred = 0;
            ate = false;
            pause = role == Role.Follower ? Between(4, 9) : Between(1.5f, 6);
            restAt = Between(16, 26);
            sleepAt = restAt + Between(16, 30);
        }

        static bool Lies(LivelyAct act) { return act == LivelyAct.Rest || act == LivelyAct.Sleep; }

        /// <summary>Drops everything at once; the body blends back to standing.</summary>
        public void Cancel()
        {
            next = then = LivelyAct.None;
            FacePlayer = false;
            if (Act == LivelyAct.None) return;
            Act = LivelyAct.None;
            Part = 0;
            Time = 0;
            leaving = false;
            Change++;
        }

        void Begin(LivelyAct act, ILivelyBody body)
        {
            Act = act;
            Part = 0;
            Time = 0;
            leaving = false;
            next = LivelyAct.None;
            Change++;
            if (body.Length(act, 1) <= 0) return;
            clocked = bedtime;
            loopFor = act == LivelyAct.Sleep ? role == Role.Follower ? float.MaxValue : Between(45, 110)
                : act == LivelyAct.Rest ? role == Role.Follower ? Between(14, 26) : Between(15, 40)
                : act == LivelyAct.Eat ? Between(3, 8) : Between(1.5f, 4);
        }

        /// <summary>Ends a lying or lasting act the way its game does: through its last part.</summary>
        public void Wake(ILivelyBody body)
        {
            next = then = LivelyAct.None;
            if (Act == LivelyAct.None || Part == 2) return;
            if (body.Length(Act, 2) <= 0 || Part == 0 && Time < .4f * body.Length(Act, 0)) { Cancel(); return; }
            // On the way down it finishes lying down unless it has hardly begun; a hurried one gets up from there.
            Part = 2;
            Time = 0;
            Change++;
        }

        void End(ILivelyBody body, in LivelySense sense)
        {
            var done = Act;
            Act = LivelyAct.None;
            Part = 0;
            Time = 0;
            FacePlayer = false;
            leaving = false;
            Change++;
            pause = role == Role.Follower ? Between(5, 12) : Between(2, 7);
            if (then != LivelyAct.None)
            {
                Want(then, body, social: true);
                then = LivelyAct.None;
                return;
            }
            // From resting on to sleep without standing about in between.
            if (role == Role.Follower && done == LivelyAct.Rest && !sense.PlayerMoving) pause = Between(.2f, 1);
        }

        void Want(LivelyAct act, ILivelyBody body, bool social)
        {
            if (act == LivelyAct.None || !body.Has(act)) return;
            next = act;
            waited = 0;
            FacePlayer = social;
            body.Ready(act);
        }

        /// <summary>For tests: this act next.</summary>
        public bool Ask(LivelyAct act, ILivelyBody body)
        {
            if (!body.Has(act)) return false;
            Cancel();
            Want(act, body, Social(act));
            return true;
        }

        static bool Social(LivelyAct act)
        {
            return act == LivelyAct.Notice || act == LivelyAct.Glad || act == LivelyAct.Hate || act == LivelyAct.Inquire;
        }

        public void Tick(in LivelySense sense, ILivelyBody body)
        {
            if (sense.Taken) { Cancel(); if (still > 0) Settle(); return; }
            if (sense.Paused || sense.Time <= 0) return;
            noticeAfter -= sense.Time;
            bedtime = sense.Bedtime;
            if (Act != LivelyAct.None && !body.Has(Act)) Cancel();      // (it left the water, its motion failed to load)
            if (sense.Moving)
            {
                if (Busy) Cancel();
                if (still > 0) Settle();
                return;
            }
            if (fresh)
            {
                fresh = false;
                // Met in its sleeping hours, most of a kind is asleep already.
                if (role == Role.Wild && body.Has(LivelyAct.Sleep) && (Resume ?? sense.Bedtime && random.NextDouble() < .75))
                {
                    asleepAtOnce = true;
                    Want(LivelyAct.Sleep, body, false);
                }
            }
            still += sense.Time;
            if (Act != LivelyAct.None) Advance(sense, body);
            else if (next != LivelyAct.None) Await(sense, body);
            else Choose(sense, body);
            if (Act != LivelyAct.None || next != LivelyAct.None) React(sense, body);
        }

        bool asleepAtOnce;

        void Await(in LivelySense sense, ILivelyBody body)
        {
            waited += sense.Time;
            bool ready = body.Ready(next);
            bool turned = !Social(next) || sense.Facing || waited > 1.5f;
            if (ready && turned)
            {
                var act = next;
                Begin(act, body);
                if (asleepAtOnce && act == LivelyAct.Sleep && body.Length(act, 1) > 0) Part = 1;
                asleepAtOnce = false;
            }
            else if (waited > 4) { next = then = LivelyAct.None; FacePlayer = false; asleepAtOnce = false; }
        }

        void Advance(in LivelySense sense, ILivelyBody body)
        {
            // Getting up it hurries after a player who has set off.
            Time += role == Role.Follower && Part == 2 && sense.PlayerMoving ? 1.6f * sense.Time : sense.Time;
            float length = body.Length(Act, Part);
            if (Part == 1)
            {
                loopFor -= sense.Time;
                // Its hours of sleep are over: it is up soon, not at the stroke.
                if (clocked && !sense.Bedtime && Act == LivelyAct.Sleep && role == Role.Wild) { clocked = false; loopFor = Math.Min(loopFor, Between(3, 20)); }
                if (loopFor <= 0) leaving = true;
                if (Time < length) return;
                // Leave at the seam, where the loop meets its end.
                if (leaving && body.Length(Act, 2) > 0) { Part = 2; Time = 0; }
                else if (leaving) End(body, sense);
                else if (length > 0) Time %= length;
                return;
            }
            if (Time < length) return;
            if (Part == 0 && body.Length(Act, 1) > 0) { Part = 1; Time -= length; return; }
            End(body, sense);
        }

        // Things that reach it while it is at something.
        void React(in LivelySense sense, ILivelyBody body)
        {
            if (role == Role.Follower)
            {
                // The player sets off: up again. A step on the spot does not count.
                stirred = sense.PlayerMoving ? stirred + sense.Time : 0;
                if (stirred < .12f || Part == 2) return;
                if (Act == LivelyAct.None) { next = then = LivelyAct.None; FacePlayer = false; }
                else if (body.Length(Act, 1) > 0) Wake(body);
                return;
            }
            // Asleep it hears nobody, however near: only a touch or its own rhythm wakes it.
            if (Unaware) return;
            if (Act == LivelyAct.Rest && Part < 2)
            {
                float hears = sense.PlayerRunning ? 3.2f : sense.PlayerMoving ? 1.8f : 0;
                if (sense.PlayerDistance >= hears) return;
                Wake(body);
                if (noticeAfter <= 0) Meet(body);
                return;
            }
            if (!Lies(Act) && next != LivelyAct.Rest && !Social(Act) && !Social(next) && Notices(sense))
            {
                if (Act != LivelyAct.None && body.Length(Act, 1) > 0) { Wake(body); Meet(body); }
                else if (Act == LivelyAct.None) { next = LivelyAct.None; Greet(body); }
            }
        }

        bool Notices(in LivelySense sense)
        {
            return noticeAfter <= 0 && sense.SeesPlayer && sense.PlayerDistance < 4.5f;
        }

        // The reaction comes after what it is doing now.
        void Meet(ILivelyBody body)
        {
            noticeAfter = Between(16, 30);
            then = body.Has(LivelyAct.Notice) ? LivelyAct.Notice : Answer(body);
        }

        void Greet(ILivelyBody body)
        {
            noticeAfter = Between(16, 30);
            if (body.Has(LivelyAct.Notice))
            {
                Want(LivelyAct.Notice, body, true);
                if (random.NextDouble() < .7) then = Answer(body);
            }
            else Want(Answer(body), body, true);
        }

        LivelyAct Answer(ILivelyBody body)
        {
            float glad = Feeling == Mood.Fond ? 4 : Feeling == Mood.Warm ? 2.5f : Feeling == Mood.Calm ? .6f : 0;
            if (Tired) glad *= .2f;
            float hate = Feeling == Mood.Cold ? 3 : Feeling == Mood.Calm ? .4f : 0;
            float inquire = Feeling == Mood.Cold ? .5f : 2;
            return Pick(body, (LivelyAct.Glad, glad), (LivelyAct.Hate, hate), (LivelyAct.Inquire, inquire));
        }

        void Choose(in LivelySense sense, ILivelyBody body)
        {
            if (role == Role.Follower)
            {
                if (sense.PlayerMoving) { still = 0; return; }
                pause -= sense.Time;
                if (pause > 0) return;
                float hurry = sense.Bedtime || Tired ? 1.8f : 1;
                if (still * hurry > sleepAt && body.Has(LivelyAct.Sleep)) { Want(LivelyAct.Sleep, body, false); return; }
                if (still * hurry > restAt && still * hurry < sleepAt && body.Has(LivelyAct.Rest)) { Want(LivelyAct.Rest, body, false); return; }
                pause = Between(5, 12);
                bool near = sense.PlayerDistance < 3;
                var act = near && random.NextDouble() < .45 ? Answer(body) : LivelyAct.None;
                if (act == LivelyAct.None)
                    act = Pick(body, (LivelyAct.Look, 4), (LivelyAct.Search, 2), (LivelyAct.Eat, ate || sense.Water ? 0 : 1.2f));
                ate |= act == LivelyAct.Eat;
                Want(act, body, Social(act));
                return;
            }
            if (Notices(sense)) { Greet(body); return; }
            pause -= sense.Time;
            if (pause > 0) return;
            pause = Between(2, 7);
            if (random.NextDouble() < .25) return;
            Want(Pick(body, (LivelyAct.Look, 4), (LivelyAct.Search, 3), (LivelyAct.Eat, sense.Water || sense.Bedtime ? 0 : 3),
                (LivelyAct.Rest, sense.Bedtime ? 5 : 1.6f), (LivelyAct.Sleep, sense.Bedtime ? 7 : .25f)), body, false);
        }

        LivelyAct Pick(ILivelyBody body, params (LivelyAct act, float weight)[] choices)
        {
            float sum = 0;
            foreach (var c in choices) if (c.weight > 0 && body.Has(c.act)) sum += c.weight;
            if (sum <= 0) return LivelyAct.None;
            float at = (float)random.NextDouble() * sum;
            foreach (var c in choices)
            {
                if (c.weight <= 0 || !body.Has(c.act)) continue;
                at -= c.weight;
                if (at <= 0) return c.act;
            }
            return LivelyAct.None;
        }

        // ---- a hop over a ledge: timed by the jump, not by the mind

        /// <summary>Which part of a five-part hop (off, rising, turning over, falling, landing) shows at `time` of a jump that is
        /// `flight` seconds in the air. Part 5: done.</summary>
        public static (int part, float time) HopAt(float time, float flight, float[] lengths)
        {
            float half = flight * .5f;
            if (time < flight)
            {
                float off = Math.Min(lengths[0], half);
                if (time < off) return (0, time);
                if (time < half) return (1, lengths[1] > 0 ? (time - off) % lengths[1] : 0);
                if (time - half < lengths[2]) return (2, time - half);
                return (3, lengths[3] > 0 ? (time - half - lengths[2]) % lengths[3] : 0);
            }
            time -= flight;
            return time < lengths[4] ? (4, time) : (5, 0);
        }

        /// <summary>Another player's Pokemon: only the act comes over the network, its parts run here.</summary>
        public sealed class Puppet
        {
            public LivelyAct Act { get; private set; }
            public int Part { get; private set; }
            public float Time { get; private set; }
            public int Change { get; private set; }

            public void Tick(LivelyAct wanted, bool moving, float time, ILivelyBody body)
            {
                if (wanted != LivelyAct.None && !body.Has(wanted)) wanted = LivelyAct.None;
                if (moving) { if (Act != LivelyAct.None) Start(LivelyAct.None); return; }
                Time += time;
                if (Act != LivelyAct.None && Part < 2 && wanted != Act)
                {
                    if (wanted == LivelyAct.None && Part == 1 && body.Length(Act, 2) > 0) { Part = 2; Time = 0; Change++; }
                    else if (wanted != LivelyAct.None || Part == 1 || Time >= body.Length(Act, 0)) Start(LivelyAct.None);
                }
                if (Act == LivelyAct.None)
                {
                    if (wanted != LivelyAct.None && wanted != last && body.Ready(wanted)) Start(wanted);
                    else if (wanted == LivelyAct.None) last = wanted;
                    return;
                }
                float length = body.Length(Act, Part);
                if (Time < length) return;
                if (Part == 0 && body.Length(Act, 1) > 0) { Part = 1; Time -= length; }
                else if (Part == 1 && length > 0) Time %= length;
                else Start(LivelyAct.None);
            }
            LivelyAct last;     // (a one-off act shows once)
            void Start(LivelyAct act) { if (act != LivelyAct.None) last = act; Act = act; Part = 0; Time = 0; Change++; }
        }

        // ---- who sleeps by day

        /// <summary>The kinds that are up at night: Ghost and Dark types (type numbers 7 and 16), and some others known for it. Ours,
        /// not a game's table.</summary>
        public static bool Nocturnal(int species, int type1, int type2)
        {
            if (type1 == 7 || type2 == 7 || type1 == 16 || type2 == 16) return true;
            switch (species)
            {
                case 19: case 20: case 35: case 36: case 39: case 40: case 41: case 42: case 43: case 48: case 49: case 52: case 53:
                case 104: case 105: case 163: case 164: case 165: case 166: case 167: case 168: case 169: case 173: case 174:
                case 190: case 207: case 313: case 314: case 316: case 317: case 337: case 401: case 402: case 424: case 472:
                case 527: case 528: case 572: case 573: case 590: case 591: case 714: case 715: case 755: case 756: case 942: case 943:
                    return true;
            }
            return false;
        }
    }
}
