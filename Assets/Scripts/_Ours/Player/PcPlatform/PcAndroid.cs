#if UNITY_ANDROID && !UNITY_EDITOR
// PC platform layer: Android's own doors, in Java (native/android_app): the file chooser and the start anew; and what leaves the app (PcShare).
using UnityEngine;

namespace PcPlatform
{
    static class PcAndroid
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Start() => Screen.sleepTimeout = SleepTimeout.NeverSleep;         // (a movie or a long text is no reason to go dark)

        static AndroidJavaObject Activity()
        {
            using var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            return unity.GetStatic<AndroidJavaObject>("currentActivity");
        }

        public static void RequestRefreshRate(int cap)
        {
            try
            {
                using var activity = Activity();
                activity?.Call("requestRefreshRate", cap);
            }
            catch (System.Exception e)
            {
                UnityEngine.Debug.LogWarning("[PcAndroid] refresh preference: " + e.Message);
            }
        }

        /// <summary>Ends this run and opens the app again, with these arguments (PcArgs reads and removes the file).</summary>
        public static void StartAnew(System.Collections.Generic.IList<string> args = null)
        {
            if (args != null)
                System.IO.File.WriteAllLines(PcArgs.AgainFile, args);
            using var activity = Activity();
            using var again = new AndroidJavaClass("org.lustre.app.LustreAgain");
            PcPhoneLog.StartsAnew();
            again.CallStatic("start", activity);
        }

        /// <summary>A copy of the file in one of the phone's shared folders, which an app may add to without a permission (Android 10 and later).</summary>
        public static AndroidJavaObject Keep(string file, string mime, string collection, string folder)
        {
            using var activity = Activity();
            using var resolver = activity.Call<AndroidJavaObject>("getContentResolver");
            using var place = new AndroidJavaClass(collection);
            using var all = place.GetStatic<AndroidJavaObject>("EXTERNAL_CONTENT_URI");
            using var values = new AndroidJavaObject("android.content.ContentValues");
            values.Call("put", "_display_name", System.IO.Path.GetFileName(file));
            values.Call("put", "mime_type", mime);
            values.Call("put", "relative_path", folder);
            byte[] bytes = System.IO.File.ReadAllBytes(file);                   // (before Android has a new file: one that cannot be read leaves none)
            var signed = new sbyte[bytes.Length];
            System.Buffer.BlockCopy(bytes, 0, signed, 0, bytes.Length);
            var uri = resolver.Call<AndroidJavaObject>("insert", all, values);
            if (uri == null) throw new System.IO.IOException("Android took no new file.");
            try
            {
                using var o = resolver.Call<AndroidJavaObject>("openOutputStream", uri);
                if (o == null) throw new System.IO.IOException("Android took no new file.");
                try { o.Call("write", signed); }
                finally { o.Call("close"); }
                return uri;
            }
            catch
            {
                // (an empty or half file must not stay in the phone's folder)
                try { resolver.Call<int>("delete", uri, "", new string[0]); }
                catch (System.Exception e) { UnityEngine.Debug.LogWarning("[PcAndroid] " + e.Message); }
                uri.Dispose();
                throw;
            }
        }

        /// <summary>A copy in Downloads, and Android's menu of the apps that can take it.</summary>
        public static void Send(string file, string mime)
        {
            using var uri = Keep(file, mime, "android.provider.MediaStore$Downloads", "Download");
            using var intents = new AndroidJavaClass("android.content.Intent");
            using var send = new AndroidJavaObject("android.content.Intent", "android.intent.action.SEND");
            send.Call<AndroidJavaObject>("setType", mime).Dispose();
            send.Call<AndroidJavaObject>("putExtra", "android.intent.extra.STREAM", uri).Dispose();
            send.Call<AndroidJavaObject>("addFlags", 1).Dispose();                // (FLAG_GRANT_READ_URI_PERMISSION)
            using var menu = intents.CallStatic<AndroidJavaObject>("createChooser", send, System.IO.Path.GetFileName(file));
            using var activity = Activity();
            activity.Call("startActivity", menu);
        }

        /// <summary>Android's file chooser. What is chosen is copied into the folder; the request is done when that is.
        /// several: more than one file may be chosen (Request.Path has a line for each).</summary>
        public static void Pick(PcFilePicker.Request request, string folder, bool several)
        {
            var o = new GameObject("Lustre file chooser") { hideFlags = HideFlags.HideInHierarchy };
            Object.DontDestroyOnLoad(o);
            o.AddComponent<Choice>().Begin(request, folder, several);
        }

        /// <summary>Android's folder chooser, for a Switch game's folder. Of what is chosen the parts named (paths below the game's own folder) are copied into `folder`, which is
        /// emptied first; room: bytes that have to stay free besides.</summary>
        public static void PickFolder(PcFilePicker.Request request, string folder, string[] parts, long room)
        {
            var o = new GameObject("Lustre folder chooser") { hideFlags = HideFlags.HideInHierarchy };
            Object.DontDestroyOnLoad(o);
            o.AddComponent<Choice>().Begin(request, folder, parts, room);
        }

        sealed class Choice : MonoBehaviour
        {
            PcFilePicker.Request request;
            AndroidJavaClass picker;

            public void Begin(PcFilePicker.Request r, string folder, bool several)
            {
                request = r;
                picker = new AndroidJavaClass("org.lustre.app.LustrePicker");
                using var activity = Activity();
                picker.CallStatic<bool>("open", activity, folder, several);
            }

            public void Begin(PcFilePicker.Request r, string folder, string[] parts, long room)
            {
                request = r;
                picker = new AndroidJavaClass("org.lustre.app.LustreFolder");
                using var activity = Activity();
                picker.CallStatic<bool>("open", activity, folder, string.Join("\n", parts), room);
            }

            void Update()
            {
                request.Copied = picker.GetStatic<long>("done");
                request.Size = picker.GetStatic<long>("size");
                if (request.Cancelled) picker.CallStatic("cancel");
                if (picker.GetStatic<bool>("busy")) return;
                request.Path = picker.GetStatic<string>("path");
                request.Problem = picker.GetStatic<string>("problem");
                request.Done = true;
                picker.Dispose();
                Destroy(gameObject);
            }
        }
    }
}
#endif
