#if !SWITCH
// PC platform layer: Linux audio retry and local sound server tracking.
using System;

namespace PcPlatform
{
    internal sealed class PcAudioRecovery
    {
        const float StableSeconds = 30f, MaxRetrySeconds = 60f;
        float delay, deadline, nextPoll, watchUntil;
        DateTime? server;

        internal PcAudioRecovery(DateTime? initial) => server = initial;

        // A named plugin might open but fail as "default". Try both before
        // falling back to Wwise's native Pulse sink.
        internal static string NamedRoute(Func<string, string> tryRoute) =>
            tryRoute("pipewire") ?? tryRoute("pulse");

        internal float Requested(float now)
        {
            // Measure the quiet period from the retry deadline. Measuring from the
            // request itself resets backoff as soon as the delay reaches 32 s.
            delay = delay == 0 || now - deadline >= StableSeconds ? 2f : Math.Min(delay * 2f, MaxRetrySeconds);
            deadline = now + delay;
            return delay;
        }

        internal void Stop() => delay = deadline = nextPoll = watchUntil = 0;

        internal void Replaced(float now)
        {
            watchUntil = now + 10f;
            nextPoll = now;
        }

        internal bool PollDue(float now) => now >= nextPoll && now < watchUntil;

        internal void CheckServer(float now, DateTime? current, Func<bool> reset)
        {
            nextPoll = now + 1f;
            if (!server.HasValue || current == server)
            {
                server = current;
                if (float.IsPositiveInfinity(watchUntil)) watchUntil = now + 10f;
                return;
            }
            // PipeWire can recover before its Pulse socket. Remember the last
            // functioning socket until Unity actually accepts the new one.
            if (current.HasValue && reset())
            {
                server = current;
                watchUntil = now + 10f;
                return;
            }
            nextPoll = now + 5f;
            watchUntil = float.PositiveInfinity;
        }
    }
}
#endif
