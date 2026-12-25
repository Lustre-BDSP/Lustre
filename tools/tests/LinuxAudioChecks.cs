using System;
using PcPlatform;

// No native audio calls. Timestamps stand in for a private Pulse socket.
static class LinuxAudioChecks
{
    public static void Run()
    {
        void Require(bool ok, string what)
        {
            if (!ok) throw new Exception("Linux audio recovery: " + what);
        }

        string attempts = "";
        Require(PcAudioRecovery.NamedRoute(name => { attempts += name; return name == "pulse" ? name : null; }) == "pulse"
                && attempts == "pipewirepulse", "try pulse after failed pipewire override");
        Require(PcAudioRecovery.NamedRoute(name => name) == "pipewire", "prefer pipewire");
        Require(PcAudioRecovery.NamedRoute(name => null) == null, "no plugin");

        var old = new DateTime(2026, 12, 19);
        var fresh = old.AddMinutes(1);
        var audio = new PcAudioRecovery(old);
        float now = 0;
        foreach (float expected in new float[] { 2, 4, 8, 16, 32, 60, 60 })
        {
            Require(audio.Requested(now) == expected, "backoff " + expected);
            now += expected;
        }
        Require(audio.Requested(now + 31) == 2, "stable output clears backoff");

        int attemptsToReset = 0;
        bool Reset() => ++attemptsToReset == 2;
        audio.Replaced(0);
        audio.CheckServer(0, old, Reset);
        audio.CheckServer(1, null, Reset);
        Require(attemptsToReset == 0 && !audio.PollDue(2) && audio.PollDue(20), "late Pulse socket");
        audio.CheckServer(20, fresh, Reset);
        Require(attemptsToReset == 1 && audio.PollDue(25), "failed reset remains pending");
        audio.CheckServer(25, fresh, Reset);
        audio.CheckServer(26, fresh, Reset);
        Require(attemptsToReset == 2 && !audio.PollDue(40), "successful reset consumed once");
        audio.Replaced(41);
        audio.CheckServer(41, null, Reset);
        audio.CheckServer(46, fresh, Reset);
        Require(attemptsToReset == 2 && !audio.PollDue(57), "same socket returned");
        audio.Replaced(58);
        audio.Stop();
        Require(!audio.PollDue(59) && audio.Requested(59) == 2, "engine shutdown");
        var absent = new PcAudioRecovery(null);
        absent.Replaced(0);
        absent.CheckServer(0, null, Reset);
        absent.CheckServer(1, fresh, Reset);
        Require(attemptsToReset == 2 && !absent.PollDue(12), "no prior Pulse session");
    }
}
