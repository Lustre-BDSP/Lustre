#if UNITY_IOS && !UNITY_EDITOR
// PC platform layer: the system's file and folder chooser on an iPhone or iPad (native/ios_app/LustreChooser.m). What is chosen is read where it lies: no copy, no more room.
using System.Runtime.InteropServices;
using UnityEngine;

namespace PcPlatform
{
    sealed class PcIosChooser : MonoBehaviour
    {
        /// <summary>FileHere: one that has to be on the phone already (others are loaded from iCloud first; a folder always has to be).</summary>
        public enum What { File, Files, Folder, FileHere }

        [DllImport("__Internal")] static extern int lustre_choose(int what);
        [DllImport("__Internal")] static extern int lustre_choose_done();
        [DllImport("__Internal")] static extern void lustre_choose_cancel();
        [DllImport("__Internal")] static extern string lustre_choose_paths();
        [DllImport("__Internal")] static extern string lustre_choose_problem();

        PcFilePicker.Request request;

        public static void Pick(PcFilePicker.Request request, What what)
        {
            if (lustre_choose((int)what) == 0) { request.Problem = "iOS opened no file chooser."; request.Done = true; return; }
            var o = new GameObject("Lustre file chooser") { hideFlags = HideFlags.HideInHierarchy };
            DontDestroyOnLoad(o);
            o.AddComponent<PcIosChooser>().request = request;
        }

        void Update()
        {
            if (request.Cancelled) lustre_choose_cancel();
            if (lustre_choose_done() == 0) return;
            if (!request.Cancelled)
            {
                request.Path = lustre_choose_paths();
                request.Problem = lustre_choose_problem();
            }
            request.Done = true;
            Destroy(gameObject);
        }
    }
}
#endif
