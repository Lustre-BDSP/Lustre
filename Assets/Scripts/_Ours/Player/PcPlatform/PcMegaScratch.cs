// PC platform layer: reuse particle upload buffers within a battle.
#if !SWITCH
using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PcPlatform
{
    public sealed partial class PcMegaSequence
    {
        // Scratch arrays the binding fills and hands to the mesh in the same step (main thread only), so a move start
        // does not allocate a new per-vertex array for every input of every emitter (they went to the large-object heap
        // and set off collections in the move's first frames). Each array is kept up to KeepBytes (8 MiB: 512K vertices of
        // rows, one 1024 x 1024 half-float texture), so they hold at most 48 MiB between a battle's moves, and are dropped when
        // the active scene changes (the battle ends); a bigger request gets an array of its own that is not kept.
        static Vector4[] scratchRows;
        static Vector3[] scratchPoints;
        static Color[] scratchColors;
        static int[] scratchIndices;
        static ushort[] scratchHalves;
        static byte[] scratchBytes;
        const int KeepBytes=8<<20;
        static bool scratchHooked;

        /// <summary>Drops the kept scratch arrays (on a scene change: a battle's end).</summary>
        internal static void ReleaseScratch()
        {
            scratchRows=null; scratchPoints=null; scratchColors=null; scratchIndices=null; scratchHalves=null; scratchBytes=null;
        }
        static T[] Scratch<T>(ref T[] kept,int length,int keep)
        {
            if (!scratchHooked)
            {
                // An additive battle scene can also unload without changing the active scene.
                SceneManager.activeSceneChanged+=(_,_)=>ReleaseScratch();
                SceneManager.sceneUnloaded+=scene=>{ if (scene.name=="Battle") ReleaseScratch(); };
                Application.lowMemory+=ReleaseScratch;
                scratchHooked=true;
            }
            if (kept!=null && kept.Length>=length) return kept;
            if (length>keep) return new T[length];
            return kept=new T[Math.Min(keep,Math.Max(length,(kept?.Length ?? 0)*2))];
        }
    }
}
#endif
