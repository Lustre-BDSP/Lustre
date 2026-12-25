// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation (pilot 2, batch 4). Written from specs/SmartPoint.AssetAssistant.Sequencer.Awake.spec.md and
// interface/SmartPoint.AssetAssistant.Sequencer.interface.md only.
using System;
using UnityEngine;

namespace SmartPoint.AssetAssistant
{
    public sealed partial class Sequencer
    {
        protected override bool Awake()
        {
            if (!base.Awake())
                return false;

            for (int i = 0; i < LogMessage.MaxLogCount; i++)
                _messageList.Add(new LogMessage(i));

            // Webhook log sender.
            string url = StartupSettings.webhookURL;
            if (!string.IsNullOrEmpty(url) && (!Application.isEditor || StartupSettings.webhookInEditMode))
            {
                if (url.IndexOf(global::PcPlatform.PcGameText.Lit(16088), StringComparison.OrdinalIgnoreCase) >= 0)
                    _webhookTarget = Sequencer.WebhookTarget.Discord;
                if (url.IndexOf(global::PcPlatform.PcGameText.Lit(16089), StringComparison.OrdinalIgnoreCase) >= 0)
                    _webhookTarget = Sequencer.WebhookTarget.Slack;
                if (_webhookTarget != Sequencer.WebhookTarget.None)
                    Start(LogSender(url));
            }

            Application.targetFrameRate = 30;
            Application.logMessageReceivedThreaded += LogReceiver;
            Debug.Log(global::PcPlatform.PcGameText.Lit(16090) + Application.productName);

            nativeScreenWidth = Screen.width;
            nativeScreenHeight = Screen.height;
            nativeAspectRatio = (float)nativeScreenWidth / (float)nativeScreenHeight;

            if (start != null)
            {
                start();
                start = null;
            }

            // Ours: survive scene loads now; on a first start the rest waits for the first-run data conversion.
            UnityEngine.Object.DontDestroyOnLoad(gameObject);
            if (global::PcPlatform.PcFirstRun.Hold(FinishStartup))
                return true;
            FinishStartup();
            return true;
        }
    }
}
