#if !SWITCH
// PC platform layer: lets a profiler of the same user inspect this process (tests only).
//
// Linux with yama ptrace_scope 1 lets a process be ptraced only by its ancestors; a sampling profiler
// (or gdb) attaches to a player that run.sh started through gamescope. With LUSTRE_ALLOW_PTRACE=1 the
// player allows it for itself (prctl PR_SET_PTRACER_ANY: this process only, no system setting). Without the variable: nothing.
using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace PcPlatform
{
    static class PcProfilerAccess
    {
        const int PR_SET_PTRACER = 0x59616d61;

        [DllImport("libc.so.6", EntryPoint = "prctl")]
        static extern int Prctl(int option, ulong arg2, ulong arg3, ulong arg4, ulong arg5);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Allow()
        {
            if (Application.platform != RuntimePlatform.LinuxPlayer || PcEnvironment.Get("ALLOW_PTRACE") != "1")
                return;
            try
            {
                int r = Prctl(PR_SET_PTRACER, ulong.MaxValue, 0, 0, 0);
                UnityEngine.Debug.Log("[PcProfilerAccess] ptrace by this user's processes allowed (" + r + ")");
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[PcProfilerAccess] " + e.Message);
            }
        }
    }
}
#endif
