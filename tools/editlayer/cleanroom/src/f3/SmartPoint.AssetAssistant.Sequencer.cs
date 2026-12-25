// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of SmartPoint.AssetAssistant.Sequencer.FinishStartup() (second half of the shipped Awake, split
// off by us), written only from the clean-room fast 3 spec and
// its interface.

namespace SmartPoint.AssetAssistant
{
    public sealed partial class Sequencer
    {
        /// <summary>Second half of the shipped Awake: message box manifest, start-up initialise methods, logical screen size,
        /// DontDestroyOnLoad and the AfterUpdate coroutine. Run at once or after the first-run conversion (ours: when).</summary>
        private void FinishStartup()
        {
            global::SmartPoint.AssetAssistant.Forms.MessageBox.SetManifest(global::SmartPoint.AssetAssistant.StartupSettings.messageBoxManifest);

            global::SmartPoint.AssetAssistant.UnityExtensions.SerializedMethod[] initializeMethods =
                global::SmartPoint.AssetAssistant.StartupSettings.initializeMethods;
            for (int i = 0; i < initializeMethods.Length; i++)
            {
                global::System.Reflection.MethodInfo methodInfo = initializeMethods[i].GetMethodInfo();
                if (methodInfo != null)
                {
                    methodInfo.Invoke(null, null); // static, no arguments; exceptions propagate
                }
            }

            int width = global::UnityEngine.Screen.width;
            int height = global::UnityEngine.Screen.height;
            float aspect = (float)width / (float)height;
            aspectRatio = aspect; // always from the real screen (shipped)

            // Shipped quirk: only WindowsPlayer skips the minimum-resolution scaling.
            if (global::UnityEngine.Application.platform != global::UnityEngine.RuntimePlatform.WindowsPlayer)
            {
                int minimum = global::SmartPoint.AssetAssistant.StartupSettings.minimumResolution;
                if (minimum != 0)
                {
                    if (height < width)
                    {
                        height = minimum;
                        width = (int)(aspect * (float)minimum);
                    }
                    else
                    {
                        width = minimum;
                        height = (int)((float)minimum / aspect);
                    }
                }
            }

            global::UnityEngine.Debug.Log(string.Format(global::PcPlatform.PcGameText.Lit(16091), width, height)); // shipped spelling

            _onetimeSkipFlag = true;
            screenWidth = width;
            screenHeight = height;

            // Second DontDestroyOnLoad overall (our Awake did one before the hold); harmless, kept as the game's half.
            global::UnityEngine.Object.DontDestroyOnLoad(gameObject);
            StartCoroutine(AfterUpdate());
        }
    }
}
