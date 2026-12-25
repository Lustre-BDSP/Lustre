#if !SWITCH
// PC platform layer: a RenderDoc frame capture from a test script (`gpucapture <name>`, PcInput).
//
// Only when the player was started under RenderDoc (renderdoccmd capture ... ./Lustre.x86_64), which has loaded librenderdoc.so into
// the process: this asks RenderDoc's in-application API (renderdoc_app.h, version 1.6) to capture the next frame into
// <folder>/<name>_frame<N>.rdc. Without RenderDoc it logs that and does nothing. Linux only for now.
using System;
using System.Runtime.InteropServices;

namespace PcPlatform
{
    public static class PcRenderDoc
    {
#if UNITY_STANDALONE_LINUX
        [DllImport("libdl.so.2")] static extern IntPtr dlopen(string file, int flags);
        [DllImport("libdl.so.2")] static extern IntPtr dlsym(IntPtr handle, string name);
        [DllImport("libdl.so.2")] static extern int dlclose(IntPtr handle);
        const int RTLD_NOW = 2, RTLD_NOLOAD = 4;
        const int ApiVersion_1_6_0 = 10600;
        const int SetCaptureFilePathTemplateSlot = 11, TriggerCaptureSlot = 15;   // RENDERDOC_API_1_6_0 members, in order

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int GetApiFn(int version, out IntPtr api);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void VoidFn();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void TemplateFn([MarshalAs(UnmanagedType.LPStr)] string template);
#endif

        public static void Capture(string pathTemplate)
        {
            UnityEngine.Debug.Log("[PcPlatform] gpucapture " + pathTemplate + ": " + Trigger(pathTemplate));
        }

        static string Trigger(string pathTemplate)
        {
#if UNITY_STANDALONE_LINUX
            IntPtr lib = IntPtr.Zero;
            try
            {
                lib = dlopen("librenderdoc.so", RTLD_NOW | RTLD_NOLOAD);
                if (lib == IntPtr.Zero)
                    return "not running under RenderDoc - nothing captured";
                IntPtr get = dlsym(lib, "RENDERDOC_GetAPI");
                if (get == IntPtr.Zero)
                    return "librenderdoc.so has no RENDERDOC_GetAPI";
                if (Marshal.GetDelegateForFunctionPointer<GetApiFn>(get)(ApiVersion_1_6_0, out IntPtr api) != 1 || api == IntPtr.Zero)
                    return "RenderDoc refused API 1.6";
                IntPtr Slot(int i) => Marshal.ReadIntPtr(api, i * IntPtr.Size);
                Marshal.GetDelegateForFunctionPointer<TemplateFn>(Slot(SetCaptureFilePathTemplateSlot))(pathTemplate);
                Marshal.GetDelegateForFunctionPointer<VoidFn>(Slot(TriggerCaptureSlot))();
                return "the next frame is captured";
            }
            catch (Exception e)
            {
                return "failed: " + e.Message;
            }
            finally
            {
                // the lookup's own reference (RTLD_NOLOAD still counts one); RenderDoc stays loaded by whoever injected it
                if (lib != IntPtr.Zero) dlclose(lib);
            }
#else
            return "only on Linux for now";
#endif
        }
    }
}
#endif
