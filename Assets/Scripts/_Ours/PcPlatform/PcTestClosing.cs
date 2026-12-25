#if !SWITCH
// The -pcinput steps for closing the game (PcClosing, PcExitGuard).
//   closing stall                Linux: Wwise's own output thread stops for good, as when its device is gone
//   closing block                the main thread stops for good once closing has begun
//   closing crash                the game crashes once closing has begun
//   closing slowsave <seconds>   every save takes that much longer to write
//   closing off                  without PcClosing, the game as it was
//   closing term                 closes the way `kill` does (SIGTERM)
//   closing quit                 Application.Quit, as the X menu's and the start menu's Quit call it
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using UnityEngine;

namespace PcPlatform
{
    public static partial class PcTest
    {
        [DllImport("libc.so.6")] static extern int sigaction(int signal, byte[] act, IntPtr old);
        [DllImport("libc.so.6")] static extern long syscall(long number, long a, long b, long c);
        [DllImport("libc.so.6")] static extern int kill(int pid, int signal);
        [DllImport("libc.so.6")] static extern IntPtr dlsym(IntPtr handle, string name);

        static bool ClosingStep(string[] a, float t)
        {
            int me = System.Diagnostics.Process.GetCurrentProcess().Id;
            switch (a[1])
            {
                case "stall": Check(StallSoundEngine(me), "closing stall"); break;
                case "block":
                    Application.quitting += () =>
                    {
                        Log("closing: the main thread stops here");
                        new ManualResetEvent(false).WaitOne();
                    };
                    break;
                case "crash": Application.quitting += () => { Log("closing: crash"); kill(me, 11); Thread.Sleep(60000); }; break;
                case "slowsave": PcSaveWriter.TestSlow = I(a[2]) * 1000; break;
                case "off":
                    PcClosing.Off = true;
                    break;
                case "term": Log("closing term"); kill(me, 15); break;
                case "quit": Log("closing quit"); Application.Quit(); break;
                default: Check(false, "closing " + a[1] + ": unknown"); break;
            }
            return true;
        }

        // The thread is parked in a signal handler that is libc's pause(). Which one: with no sound device it sleeps between two buffers,
        // and it is the newest that does.
        static bool StallSoundEngine(int me)
        {
            if (!PcSystem.LinuxPlayer || !AkSoundEngine.IsInitialized()) return false;
            const int Signal = 46;
            var act = new byte[152];                                    // struct sigaction: the handler first
            BitConverter.GetBytes(dlsym(IntPtr.Zero, "pause").ToInt64()).CopyTo(act, 0);
            if (sigaction(Signal, act, IntPtr.Zero) != 0) return false;
            string own = File.ReadAllText("/proc/" + me + "/comm");
            foreach (string task in Directory.GetDirectories("/proc/self/task").OrderByDescending(x => int.Parse(Path.GetFileName(x))))
            {
                int id = int.Parse(Path.GetFileName(task));
                try { if (id == me || File.ReadAllText(task + "/comm") != own || !File.ReadAllText(task + "/wchan").Contains("nanosleep")) continue; } catch (IOException) { continue; }
                syscall(234, me, id, Signal);                          // tgkill
                Thread.Sleep(60);
                uint tick = AkSoundEngine.GetBufferTick();
                Thread.Sleep(700);
                bool still = AkSoundEngine.GetBufferTick() == tick;
                Log("closing stall: thread " + id + (still ? ": the engine stands still" : " parked, the engine goes on"));
                if (still) return true;
            }
            return false;
        }
    }
}
#endif
