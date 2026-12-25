#if !SWITCH
// PC platform layer: what the player and the game are told of a save that is not written (PcSaveWriter).
//
// While a save is stuck, a line at the top of the screen says why and that Lustre keeps trying. Holding Y for two seconds goes on
// without it (Y, because B is held to run and an autosave runs beside the walk); with the window asked to close, closing it once more
// does. The line then says for a while that it was not saved.
// A setting that could not be saved (PcSettingsIni) is told here too, once.
// Told once, too: that another window had changed this save, or that the last write was cut off (PcSaveWriter.Notice).
// It also keeps a save the game asks for while another is being written; that one follows (the game dropped it).
using Dpr.NX;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PcPlatform
{
    public sealed class PcSaveNotice : MonoBehaviour
    {
        // ---- the save that follows (main thread)

        sealed class Asked
        {
            public byte[] Data, DexEx, Nuzlocke;
            public bool Main, Backup;
        }
        static Asked next, starting;

        /// <summary>A save asked for while the save system is busy (SaveSystem.SaveAsync). The newest one counts, for every file one of
        /// them was meant for.</summary>
        public static void Queue(byte[] data, bool main, bool backup)
        {
            var copy = (byte[])data.Clone();
            next = new Asked
            {
                Data = copy, DexEx = global::ZukanWorkEx.BuildSaveFile(copy), Nuzlocke = global::Nuzlocke.NzRun.BuildSaveFile(copy),
                Main = main || next != null && next.Main, Backup = backup || next != null && next.Backup,
            };
        }

        /// <summary>The save system is free again (SaveSystem.OnPostSave).</summary>
        public static void StartNext()
        {
            if (next == null || SaveSystem.IsBusy()) return;
            starting = next;
            next = null;
            try { SaveSystem.SaveAsync(starting.Data, starting.Main, starting.Backup); }
            finally { starting = null; }
        }

        /// <summary>The side files of the save StartNext starts, made when it was asked for.</summary>
        public static bool SideFiles(out byte[] dexEx, out byte[] nuzlocke)
        {
            dexEx = starting?.DexEx;
            nuzlocke = starting?.Nuzlocke;
            return starting != null;
        }

        // ---- the line

        const float HoldSeconds = 2f, LostSeconds = 8f, NoticeSeconds = 15f, ReadSeconds = 1f;
        const int YBit = 4;

        static readonly System.Reflection.MethodInfo ReportCloses = typeof(Dpr.UI.ReportWindowBase).GetMethod("OpWaitingClose",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);

        /// <summary>The player has had time to read that the save is stuck.</summary>
        public static bool Shown { get; private set; }

        GameObject canvas;
        TextMeshProUGUI text;
        string told;
        float since, held, lostUntil;
        bool armed, wasLost, settingTold;
        float settingUntil, noticeUntil;
        string notice;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            var go = new GameObject("PcSaveNotice") { hideFlags = HideFlags.HideInHierarchy };
            DontDestroyOnLoad(go);
            go.AddComponent<PcSaveNotice>();
        }

        void Update()
        {
            StartNext();
            string why = PcSaveWriter.Stuck;
            float now = Time.realtimeSinceStartup;
            if (why == null)
            {
                Shown = armed = false;
                held = since = 0f;
                bool lost = PcSaveWriter.Lost;
                if (lost && !wasLost) lostUntil = now + LostSeconds;
                wasLost = lost;
                if (PcSettingsIni.NotSaved && !settingTold) { settingTold = true; settingUntil = now + LostSeconds; }      // (once per run)
                // (once there is a font for it, and long enough for two sentences; what the start found out when the player is in the game, not
                // during the intro)
                if (PcSaveWriter.Notice != null && now >= noticeUntil && Dpr.Message.FontManager.Instance != null
                    && (PcSaveWriter.Notice != PcSaveWriter.CutOff || PcMouseUi.FieldControl))
                {
                    notice = PcSaveWriter.Notice;
                    PcSaveWriter.Notice = null;
                    noticeUntil = now + NoticeSeconds;
                    PcTest.Probe("save_notice");
                }
                Tell(now < noticeUntil ? PcStartMenuWords.W(notice) : lost && now < lostUntil ? PcStartMenuWords.W("Not saved: your save is still the one from before.")
                    : now < settingUntil ? PcStartMenuWords.W("A setting could not be saved. At the next start it is the old one again.") : null);
                return;
            }
            wasLost = false;
            if (since == 0f)
            {
                since = now;
                PcTest.Probe("save_stuck");
            }
            Shown = now - since >= ReadSeconds;
            if (why is PcSaveWriter.Full or PcSaveWriter.Denied) why = PcStartMenuWords.W(why);
            Tell((why.Length == 0 ? PcStartMenuWords.W("Not saved yet: another Lustre window is changing this save.") : PcStartMenuWords.W("Not saved yet: {0}", why))
                + "\n" + PcStartMenuWords.W(PcExitGuard.Waits ? "Lustre keeps trying. Close it again to quit without saving."
                                                              : "Lustre keeps trying. Hold Y to go on without saving."));
            bool y = ((PcFirstRun.ScreenButtons?.Invoke() ?? 0) & YBit) != 0;
            if (!y) armed = true;               // (a press from before the line does not count)
            held = y && armed ? held + Time.unscaledDeltaTime : 0f;
            if (held < HoldSeconds) return;
            held = 0f;
            armed = false;
            next = null;
            // the report window waits for the save to say "You saved your progress!": it closes instead, as after that message
            foreach (var report in FindObjectsByType<Dpr.UI.ReportWindowBase>())
                if (ReportCloses?.Invoke(report, null) is System.Collections.IEnumerator closing)
                {
                    report.StopAllCoroutines();
                    SmartPoint.AssetAssistant.Sequencer.Start(closing);
                }
            PcSaveWriter.GiveUp();
        }

        void Tell(string line)
        {
            if (line == told) return;
            told = line;
            if (line == null) { if (canvas != null) canvas.SetActive(false); return; }
            if (canvas == null) Build();
            canvas.SetActive(true);
            var fonts = Dpr.Message.FontManager.Instance;
            if (fonts != null && fonts.GetFontAsset() != null) text.font = fonts.GetFontAsset();
            try { fonts?.GetFontAssetInfo()?.AddCharacters(line); } catch (System.Exception) { }
            text.text = line;
        }

        void Build()
        {
            canvas = new GameObject("PcSaveNotice canvas", typeof(RectTransform));
            DontDestroyOnLoad(canvas);
            var c = canvas.AddComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = 32650;
            var scaler = canvas.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            var go = new GameObject("line", typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(canvas.transform, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -20f);
            rt.sizeDelta = new Vector2(860f, 76f);
            var plate = go.AddComponent<Image>();
            plate.color = new Color(0f, 0f, 0f, .8f);
            plate.raycastTarget = false;
            var tgo = new GameObject("text", typeof(RectTransform));
            var trt = (RectTransform)tgo.transform;
            trt.SetParent(rt, false);
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(16f, 4f); trt.offsetMax = new Vector2(-16f, -4f);
            text = tgo.AddComponent<TextMeshProUGUI>();
            text.richText = false;
            text.enableAutoSizing = true;
            text.fontSizeMin = 12f;
            text.fontSizeMax = 22f;
            text.alignment = TextAlignmentOptions.Center;
            text.color = new Color(1f, .85f, .45f);
            text.raycastTarget = false;
        }
    }
}
#endif
