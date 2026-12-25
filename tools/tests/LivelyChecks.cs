// Authored fixtures for the everyday life of followers and roaming Pokemon: the mind, the hop and the motion file. No game input.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PcConvert;
using PcPlatform;

internal static class LivelyChecks
{
    sealed class Body : ILivelyBody
    {
        internal HashSet<LivelyAct> Acts = new();
        internal bool Slow;
        public bool Has(LivelyAct act) => Acts.Contains(act);
        public bool Ready(LivelyAct act) => !Slow;
        public float Length(LivelyAct act, int part) => act is LivelyAct.Rest or LivelyAct.Sleep or LivelyAct.Eat or LivelyAct.Search ? 1 : part == 0 ? 1.5f : 0;
    }
    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); }
    static readonly LivelyAct[] All = { LivelyAct.Look, LivelyAct.Search, LivelyAct.Notice, LivelyAct.Glad, LivelyAct.Hate, LivelyAct.Inquire, LivelyAct.Rest, LivelyAct.Sleep, LivelyAct.Eat };
    static Body Full() => new() { Acts = All.ToHashSet() };
    const float Step = 1 / 30f;
    static LivelySense Quiet(float distance = 1) => new() { Time = Step, PlayerDistance = distance, Facing = true, SeesPlayer = distance < 5 };

    // Runs until `done`, returns the seconds it took, -1 when it never happened.
    static float Until(LivelyMind mind, Body body, LivelySense sense, float limit, Func<bool> done, Action each = null)
    {
        for (float t = 0; t < limit; t += Step)
        {
            mind.Tick(sense, body);
            each?.Invoke();
            if (done()) return t;
        }
        return -1;
    }

    static void Follower()
    {
        for (int seed = 0; seed < 200; seed++)
        {
            var body = Full();
            var mind = new LivelyMind(LivelyMind.Role.Follower, seed) { Feeling = LivelyMind.Mood.Fond };
            var seen = new HashSet<LivelyAct>();
            float asleep = Until(mind, body, Quiet(), 120, () => mind.Asleep && mind.Part == 1, () => seen.Add(mind.Act));
            Check(asleep > 20 && asleep < 110, "follower sleeps after " + asleep);
            Check(seen.Contains(LivelyAct.Rest) || asleep > 30, "follower rests first");
            Check(!seen.Contains(LivelyAct.Hate), "a fond follower is not angry");
            Check(Until(mind, body, Quiet(), 300, () => !mind.Asleep) < 0, "follower sleeps on");
            // A nudge does not wake it, setting off does, through its own last part.
            var walk = Quiet(); walk.PlayerMoving = true;
            mind.Tick(walk, body);
            Check(mind.Asleep, "one frame of moving wakes nobody");
            float up = Until(mind, body, walk, 3, () => mind.Waking);
            Check(up >= 0 && up < .3f, "wakes when the player moves");
            Check(Until(mind, body, walk, 3, () => !mind.Busy) is > .5f and < 1.5f, "stands up");
            Check(Until(mind, body, walk, 30, () => mind.Busy) < 0, "does nothing while the player walks");
        }
        // Its own steps, a script and a menu.
        {
            var body = Full();
            var mind = new LivelyMind(LivelyMind.Role.Follower, 1);
            Until(mind, body, Quiet(), 120, () => mind.Asleep);
            var menu = Quiet(); menu.Paused = true;
            var (part, time) = (mind.Part, mind.Time);
            Until(mind, body, menu, 60, () => false);
            Check(mind.Part == part && mind.Time == time, "time stands still in a menu");
            var script = Quiet(); script.Taken = true;
            int change = mind.Change;
            mind.Tick(script, body);
            Check(!mind.Busy && mind.Change == change + 1, "a script has it at once");
            Check(Until(mind, body, script, 200, () => mind.Busy) < 0, "no sleep in a scene");
            Check(Until(mind, body, Quiet(), 15, () => mind.Asleep) < 0, "a scene starts the wait again");
            var steps = Quiet(); steps.Moving = true;
            Until(mind, body, Quiet(), 120, () => mind.Asleep);
            mind.Tick(steps, body);
            Check(!mind.Busy, "never lies while it moves");
        }
        // Without the motions it does without.
        {
            var body = new Body { Acts = { LivelyAct.Glad } };
            var mind = new LivelyMind(LivelyMind.Role.Follower, 5) { Feeling = LivelyMind.Mood.Warm };
            Until(mind, body, Quiet(), 200, () => false, () => Check(mind.Act is LivelyAct.None or LivelyAct.Glad, "an act without a motion"));
            mind = new LivelyMind(LivelyMind.Role.Follower, 5);
            Check(Until(mind, new Body(), Quiet(), 200, () => mind.Busy) < 0, "nothing to show");
            body = Full(); body.Slow = true;
            Check(Until(mind, body, Quiet(), 200, () => mind.Act != LivelyAct.None) < 0, "starts only what is loaded");
        }
        // A cold one is never glad.
        {
            var body = Full();
            bool angry = false;
            for (int seed = 0; seed < 20; seed++)
            {
                var mind = new LivelyMind(LivelyMind.Role.Follower, seed) { Feeling = LivelyMind.Mood.Cold };
                Until(mind, body, Quiet(), 40, () => false, () => { Check(mind.Act != LivelyAct.Glad, "cold and glad"); angry |= mind.Act == LivelyAct.Hate; });
            }
            Check(angry, "a cold one shows it");
        }
    }

    static void Wild()
    {
        int asleep = 0, dayAsleep = 0;
        for (int seed = 0; seed < 200; seed++)
        {
            var body = Full();
            // (half of them meet the player on the spot)
            var night = Quiet(seed % 2 == 0 ? 20 : 3); night.Bedtime = true;
            var mind = new LivelyMind(LivelyMind.Role.Wild, seed);
            if (Until(mind, body, night, .5f, () => mind.Asleep && mind.Part == 1) >= 0) asleep++;
            mind = new LivelyMind(LivelyMind.Role.Wild, seed);
            if (Until(mind, body, Quiet(20), .5f, () => mind.Asleep) >= 0) dayAsleep++;
        }
        Check(asleep is > 120 and < 180 && dayAsleep == 0, $"asleep on sight {asleep}, {dayAsleep}");
        float cycles = 0;
        for (int seed = 0; seed < 100; seed++)
        {
            var body = Full();
            var mind = new LivelyMind(LivelyMind.Role.Wild, seed) { Feeling = LivelyMind.Mood.Calm };
            Check(mind.Unaware, "sees somebody before its first moment");
            mind.Tick(Quiet(3), body);
            Check(!mind.Unaware, "awake by day");
            Check(Until(mind, body, Quiet(3), 20, () => mind.Act == LivelyAct.Notice) >= 0, "notices the player");
            Check(mind.FacePlayer, "turns to him");
            // Asleep nobody wakes it: beside it, before its eyes, on the run, on a bicycle. It sleeps on for its own time.
            var night = Quiet(20); night.Bedtime = true;
            Until(mind, body, night, 3000, () => mind.Asleep && mind.Part == 0);
            var near = Quiet(0); near.PlayerMoving = near.PlayerRunning = near.Bedtime = true;
            bool blind = true;
            float slept = Until(mind, body, near, 200, () => mind.Waking, () => blind &= mind.Unaware && !mind.FacePlayer);
            Check(slept is > 44 and < 114 && blind, "sleeps on beside a runner: " + slept);
            cycles += slept;
            Check(Until(mind, body, near, 5, () => mind.Act != LivelyAct.Sleep, () => blind &= mind.Unaware || mind.Act != LivelyAct.Sleep) > .5f && blind, "gets up, and knows of nobody until it stands");
            // A touch: it gets up, no frame between lying and standing.
            Until(mind, body, night, 3000, () => mind.Asleep && mind.Part == 1);
            mind.Wake(body);
            Check(mind.Waking && Until(mind, body, Quiet(20), 3, () => mind.Act == LivelyAct.None) > .9f, "touched, it gets up");
            // Morning: up soon, not all at once.
            Until(mind, body, night, 3000, () => mind.Asleep && mind.Part == 1);
            float up = Until(mind, body, Quiet(20), 60, () => mind.Waking);
            Check(up is > 1 and < 23, "up in the morning after " + up);
            // Evening, awake: to bed some time.
            mind = new LivelyMind(LivelyMind.Role.Wild, seed);
            Until(mind, body, Quiet(20), 1, () => false);
            Check(Until(mind, body, night, 3000, () => mind.Asleep) >= 0, "to bed in the evening");
            // Over a battle it stays as it was.
            Check(mind.Rests == true, "asleep when it is taken off the field");
            var again = new LivelyMind(LivelyMind.Role.Wild, seed) { Resume = true };
            again.Tick(Quiet(3), body); again.Tick(Quiet(3), body);
            Check(again.Asleep && again.Part == 1, "asleep when it is back");
            again = new LivelyMind(LivelyMind.Role.Wild, seed) { Resume = false };
            again.Tick(night, body);
            Check(!again.Unaware && again.Rests == false, "up when it is back");
            // On the water it never eats.
            var sea = Quiet(20); sea.Water = true;
            Until(mind, body, sea, 120, () => false, () => Check(mind.Act != LivelyAct.Eat, "eats on the water"));
        }
        Check(cycles / 100 is > 65 and < 90, "a sleep lasts " + cycles / 100);
    }

    static void Allocations()
    {
        var body = Full();
        var mind = new LivelyMind(LivelyMind.Role.Follower, 3);
        var walk = Quiet(); walk.PlayerMoving = true;
        for (int i = 0; i < 100; i++) mind.Tick(walk, body);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10000; i++) mind.Tick(walk, body);
        Check(GC.GetAllocatedBytesForCurrentThread() == before, "allocates while the player walks");
        Until(mind, body, Quiet(), 120, () => mind.Asleep);
        before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10000; i++) mind.Tick(Quiet(), body);
        Check(GC.GetAllocatedBytesForCurrentThread() == before, "allocates while it sleeps");
    }

    static void Peer()
    {
        var body = Full();
        var peer = new LivelyMind.Puppet();
        void Run(LivelyAct act, bool moving, float seconds) { for (float t = 0; t < seconds; t += Step) peer.Tick(act, moving, Step, body); }
        Run(LivelyAct.Sleep, false, 2.5f);
        Check(peer.Act == LivelyAct.Sleep && peer.Part == 1, "a peer's Pokemon sleeps on");
        Run(LivelyAct.None, false, .2f);
        Check(peer.Act == LivelyAct.Sleep && peer.Part == 2, "and gets up");
        Run(LivelyAct.None, false, 1.2f);
        Check(peer.Act == LivelyAct.None, "and stands");
        int change = peer.Change;
        Run(LivelyAct.Glad, false, 8);
        Check(peer.Act == LivelyAct.None && peer.Change == change + 2, "a one-off act shows once");
        Run(LivelyAct.None, false, .2f);
        Run(LivelyAct.Rest, false, 2);
        Run(LivelyAct.Rest, true, Step);
        Check(peer.Act == LivelyAct.None, "never lies while it moves");
    }

    static void Hop()
    {
        float[] lengths = { .1f, .5f, .4f, .5f, .6f };
        Check(LivelyMind.HopAt(.05f, .5f, lengths).part == 0, "off");
        Check(LivelyMind.HopAt(.2f, .5f, lengths).part == 1, "rising");
        Check(LivelyMind.HopAt(.3f, .5f, lengths) is (2, < .06f), "over the top");
        Check(LivelyMind.HopAt(.7f, 1, lengths).part == 2 && LivelyMind.HopAt(.95f, 1, lengths).part == 3, "falling");
        Check(LivelyMind.HopAt(.6f, .5f, lengths) is (4, > .09f and < .11f), "landing");
        Check(LivelyMind.HopAt(2, .5f, lengths).part == 5, "done");
    }

    static void MotionFile(string folder)
    {
        var rig = new TrinityModel();
        foreach (var (name, parent) in new[] { ("root", -1), ("origin", 0), ("waist", 1), ("head", 2) })
            rig.Bones.Add(new TrinityModel.Bone { Name = name, Parent = parent, Rotation = new double[] { 0, 0, 0, 1 }, Translation = new double[] { 0, parent, 0 }, Scale = new double[] { 1, 1, 1 } });
        TrinityMotion Take(int frames, float turn)
        {
            var clip = new TrinityMotion(frames, 60);
            var rotation = new float[frames * 4];
            for (int i = 0; i < frames; i++)
            {
                double a = turn * i / (frames - 1);
                rotation[i * 4 + 1] = (float)-Math.Sin(a / 2);
                rotation[i * 4 + 3] = (float)-Math.Cos(a / 2);      // (the sign has to survive)
            }
            clip.Bones["waist"] = new TrinityMotion.Track[] { new(Enumerable.Repeat(1f, frames * 3).ToArray(), 3), new(rotation, 4), new(new float[] { 0, .5f, 0, 0, .6f, 0 }, 3, new[] { 0, frames - 1 }) };
            clip.Bones["head"] = new TrinityMotion.Track[] { null, new(rotation, 4), null };
            return clip;
        }
        var start = Take(31, 2);
        start.Next = Take(61, 1);
        start.Next.Next = Take(16, -1);
        var look = Take(20, .3f);
        var bytes = LivelyFile.Write(LivelySet.Water, new() {
            [(LivelySet.Water, LivelyClip.Sleep)] = (start, rig), [(LivelySet.Water, LivelyClip.Look)] = (look, rig), [(LivelySet.Air, LivelyClip.Look)] = (look, rig) });
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "7_0.llively"), bytes);
        File.WriteAllBytes(Path.Combine(folder, "7_1.llively"), LivelyFile.Reference(7, 0));
        var file = LivelyFile.Open(Path.Combine(folder, "7_1.llively"));
        Check(file.Stance == LivelySet.Water && file.Entries.Count == 3, "index");
        Check(file.Entries[(LivelySet.Water, LivelyClip.Look)].Offset == file.Entries[(LivelySet.Air, LivelyClip.Look)].Offset, "a shared clip is stored once");
        Check(file.Entries[(LivelySet.Water, LivelyClip.Sleep)].Lengths.SequenceEqual(new[] { .5f, 1, .25f }), "lengths");
        var back = file.Load(LivelySet.Water, LivelyClip.Sleep, file.Rigs[0], 1, false);
        var parts = back.Sections().ToArray();
        Check(parts.Length == 3 && parts[1].Frames == 61, "parts");
        var a = new float[4]; var b = new float[4];
        foreach (var (x, y) in start.Sections().Zip(parts))
            for (int i = 0; i < x.Frames; i++)
            {
                x.Bones["waist"][1].Sample(i, a); y.Bones["waist"][1].Sample(i, b);
                for (int j = 0; j < 4; j++) Check(Math.Abs(a[j] - b[j]) < 1e-4, "rotation");
                x.Bones["waist"][2].Sample(i, a); y.Bones["waist"][2].Sample(i, b);
                for (int j = 0; j < 3; j++) Check(Math.Abs(a[j] - b[j]) < 1e-5, "sparse position");
            }
        Check(parts[0].Bones["waist"][0].values.Length == 3, "a still track is one key");
        // Another skeleton: too few joints in common.
        var other = new TrinityModel();
        other.Bones.Add(new TrinityModel.Bone { Name = "ring", Parent = -1, Rotation = new double[] { 0, 0, 0, 1 }, Translation = new double[3], Scale = new double[] { 1, 1, 1 } });
        Check(file.Load(LivelySet.Water, LivelyClip.Sleep, other, 1, true) == null, "does not fit");
        try { File.WriteAllBytes(Path.Combine(folder, "8_0.llively"), bytes[..40]); LivelyFile.Open(Path.Combine(folder, "8_0.llively")); Check(false, "truncated"); }
        catch (Exception e) when (e is EndOfStreamException or InvalidDataException) { }
    }

    internal static string Run(string folder)
    {
        Follower(); Wild(); Allocations(); Peer(); Hop(); MotionFile(folder);
        return "ok";
    }
}
