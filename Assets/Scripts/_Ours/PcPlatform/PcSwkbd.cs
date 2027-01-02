#if !SWITCH
// PC platform layer: nn::swkbd (the system software keyboard applet) on the PC.
//
// On the console ShowKeyboard suspends the game while the applet runs: the user types, the applet calls the game's text-check
// callback (Dpr.UI.SoftwareKeyboard.TextCheckCallback), shows the failure / confirm text the callback writes, and returns the text,
// or ResultCanceled (159-1). The PC does the same on the calling (main) thread:
//   - an answer queued by the play script (PcInput `swkbd <text>` / `swkbdcancel`) is used first;
//   - else, in the editor, a modal window (PcSwkbdWindow, EditorWindow.ShowModal) blocks like the applet; in a Windows player a
//     native modal dialog box (PcSwkbdNative) does the same;
//   - else, a script is running but queued nothing: the initial text is accepted, as if OK was pressed; with no script and no
//     dialog (a Linux / macOS player with swkbd=dialog) the request is canceled.
// ShowKeyboardAsync (from uDPRE 0.5.0) is what the game uses unless settings.ini says `swkbd=dialog`: the in-game
// keyboard (PcTextInput) asks without blocking the main thread and reports through a callback; the same text check runs
// on OK, its failure text is shown in the keyboard. A queued script answer or a scripted run still takes the blocking path.
// Every answer goes through the game's text-check callback with the console's buffers (UTF-16 string + NUL, a 500-character
// dialog buffer); a failure is shown (editor) / logged (script) and the input is asked again.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using nn.swkbd;
using UnityEngine;

namespace PcPlatform
{
    public static class PcSwkbd
    {
        public static readonly nn.Result ResultCanceled = new nn.Result(159, 1);

        static string initialText = "";
        static TextCheckCallback textCheck;
        static readonly Queue<string> answers = new Queue<string>(); // null entry = cancel

        // ---- the play script's answers ------------------------------------------------------------------------------
        public static void Enqueue(string text) { answers.Enqueue(text); }
        /// <summary>The next request shows the in-game keyboard although a script runs (`swkbdshow`).</summary>
        public static bool ShowNext;

        // ---- config / arg (the console keeps these in the applet's native structs) ----------------------------------
        public static void InitializeKeyboardConfig(ref KeyboardConfig cfg)
        {
            cfg = new KeyboardConfig();
            cfg.keyboardMode = KeyboardMode.Full;
            cfg.isPredictionEnabled = true;
            cfg.initialCursorPos = InitialCursorPos.Last;
            cfg.passwordMode = PasswordMode.Show;
            cfg.inputFormMode = InputFormMode.OneLine;
            cfg.isUseBlurBackground = true;
            cfg.PcInitArrays();
        }

        public static void MakePreset(ref KeyboardConfig cfg, Preset preset)
        {
            switch (preset)
            {
                case Preset.Password:
                    cfg.passwordMode = PasswordMode.Hide;
                    cfg.isPredictionEnabled = false;
                    break;
                case Preset.UserName:
                    cfg.isPredictionEnabled = false;
                    cfg.invalidCharFlag = InvalidChar.AtMark;
                    break;
                case Preset.DownloadCode:
                    cfg.keyboardMode = KeyboardMode.ASCII;
                    cfg.isPredictionEnabled = false;
                    cfg.invalidCharFlag = InvalidChar.OutsideOfDownloadCode;
                    break;
            }
        }

        public static string Clip(string s, int max)
        {
            if (s == null)
                return null;
            return s.Length > max ? s.Substring(0, max) : s;
        }

        public static void SetInitialText(string text) { initialText = text ?? ""; }

        public static void SetTextCheckCallback(TextCheckCallback cb) { textCheck = cb; }

        public static void Initialize(ref ShowKeyboardArg arg)
        {
            InitializeKeyboardConfig(ref arg.keyboardConfig);
            initialText = "";
            textCheck = null;
        }

        public static void Destroy(ref ShowKeyboardArg arg)
        {
            textCheck = null;
        }

        // what the log says of an answer: a password never stands in it
        static string Said(KeyboardConfig cfg, string text) => cfg.passwordMode == PasswordMode.Hide ? "(hidden)" : "'" + text + "'";

        // ---- the applet --------------------------------------------------------------------------------------------
        public static nn.Result ShowKeyboard(out string result, ShowKeyboardArg arg)
        {
            var cfg = arg.keyboardConfig;
            int maxLength = cfg.textMaxLength > 0 ? Math.Min(cfg.textMaxLength, Swkbd.TextMaxLength) : Swkbd.TextMaxLength;
            string text = initialText ?? "";
            string error = null;
            while (true)
            {
                if (!NextAnswer(cfg, maxLength, ref text, error))
                {
                    PcConfig.Log("swkbd: canceled");
                    result = null;
                    return ResultCanceled;
                }
                if (text.Length > maxLength)
                    text = text.Substring(0, maxLength);
                if (text.Length < cfg.textMinLength)
                {
                    error = "(min " + cfg.textMinLength + " characters)";
                    continue;
                }
                if (textCheck == null)
                    break;
                TextCheckResult check = RunTextCheck(text, out string dialog);
                if (check == TextCheckResult.Success)
                    break;
                if (check == TextCheckResult.ShowConfirmDialog && Confirm(dialog))
                    break;
                PcConfig.Log("swkbd: text check " + check + " for " + Said(cfg, text) + ": " + dialog);
                error = dialog;
            }
            PcConfig.Log("swkbd: " + Said(cfg, text));
            result = text;
            return new nn.Result();
        }

        // ---- the in-game keyboard (uDPRE 0.5.0) ---------------------------------------------------------------------------
        static Action<bool, string> asyncDone;
        static KeyboardConfig asyncCfg;
        static int asyncMax;
        static int nativeDialog = -1;

        // settings.ini `swkbd=dialog`: the blocking dialogs (editor window / Windows dialog box) instead of the in-game keyboard
        public static bool NativeDialog
        {
            get
            {
                if (nativeDialog < 0)
                {
                    string v = PcSettingsIni.Get("swkbd");
                    nativeDialog = v != null && string.Equals(v.Trim(), "dialog", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
                }
                return nativeDialog == 1;
            }
        }

        // Asks for the text with the in-game keyboard; done(ok, text) is called when the user is finished.
        public static void ShowKeyboardAsync(ShowKeyboardArg arg, Action<bool, string> done)
        {
            if (answers.Count < 1 && (!PcInput.Active || ShowNext))
            {
                ShowNext = false;
                if (asyncDone != null)
                {
                    // a request still open: it ends as cancelled (its caller gets an answer) before this one replaces it
                    var first = asyncDone;
                    asyncDone = null;
                    PcTextInput.CloseSilently();
                    PcConfig.Log("swkbd: an open in-game keyboard request cancelled by a new one");
                    first(false, null);
                }
                var cfg = arg.keyboardConfig;
                asyncCfg = cfg;
                asyncMax = cfg.textMaxLength > 0 ? Math.Min(cfg.textMaxLength, Swkbd.TextMaxLength) : Swkbd.TextMaxLength;
                asyncDone = done;
                var req = new PcTextRequest
                {
                    Header = cfg.headerText ?? "",
                    Sub = cfg.subText ?? "",
                    Guide = cfg.guideText ?? "",
                    OkText = cfg.okText ?? "",
                    Initial = initialText ?? "",
                    CaretAtStart = cfg.initialCursorPos == InitialCursorPos.First,
                    Hide = cfg.passwordMode == PasswordMode.Hide,
                    MaxLength = asyncMax,
                    MinLength = cfg.textMinLength,
                    Mode = cfg.keyboardMode == KeyboardMode.Numeric ? PcTextMode.Numeric
                         : ((int)cfg.invalidCharFlag & 0x80) != 0 ? PcTextMode.DownloadCode
                         : cfg.keyboardMode == KeyboardMode.ASCII ? PcTextMode.Ascii : PcTextMode.Full,
                    Invalid = (int)cfg.invalidCharFlag,
                };
                var ui = Dpr.UI.UIManager.Instance;
                if (ui != null)
                    req.Legal = ui.GetInputLimitHashSet();
                PcTextInput.OpenModal(req, AsyncCheck, AsyncOk, AsyncCancel);
                return;
            }
            nn.Result r = ShowKeyboard(out string text, arg);
            done?.Invoke(r.IsSuccess(), text);
        }

        // The game's text check for the in-game keyboard: null = accepted, else the text to show.
        static string AsyncCheck(string text)
        {
            if (asyncDone == null)
                return null;
            if (text.Length > asyncMax)
                text = text.Substring(0, asyncMax);
            if (text.Length < asyncCfg.textMinLength)
                return "(min " + asyncCfg.textMinLength + " characters)";
            if (textCheck == null)
                return null;
            TextCheckResult check = RunTextCheck(text, out string dialog);
            if (((int)check & ~2) == 0)       // Success, or a confirm dialog (accepted, as the in-game keyboard has no second step)
                return null;
            PcConfig.Log("swkbd: text check " + check + " for " + Said(asyncCfg, text) + ": " + dialog);
            return string.IsNullOrEmpty(dialog) ? "?" : dialog;
        }

        static void AsyncOk(string text)
        {
            Action<bool, string> done = asyncDone;
            asyncDone = null;
            if (text.Length > asyncMax)
                text = text.Substring(0, asyncMax);
            PcConfig.Log("swkbd: " + Said(asyncCfg, text) + " (in-game keyboard)");
            done?.Invoke(true, text);
        }

        static void AsyncCancel()
        {
            Action<bool, string> done = asyncDone;
            asyncDone = null;
            PcConfig.Log("swkbd: canceled (in-game keyboard)");
            done?.Invoke(false, null);
        }

        static bool NextAnswer(KeyboardConfig cfg, int maxLength, ref string text, string error)
        {
            if (answers.Count > 0)
            {
                string a = answers.Dequeue();
                if (a == null)
                    return false;
                text = a;
                return true;
            }
            // Generated plugins are compiled as players; Editor services must be selected at runtime. The Editor's window
            // (Assets/Editor/PcPlatform/PcSwkbdWindow) is registered there by PcEditorPlatform.
            if (Application.isEditor && !PcInput.Active && PcEditorServices.AskKeyboard != null)
                return PcEditorServices.AskKeyboard(cfg, maxLength, ref text, error);
            if (PcSystem.WindowsPlayer && !PcInput.Active)
                return PcSwkbdNative.Ask(cfg.headerText, cfg.subText, cfg.guideText, cfg.okText, maxLength, ref text, error);
            if (error != null)
                return false; // a scripted / unattended run cannot answer a failed check: cancel, as the user backing out would
            if (!PcInput.Active)
            {
                // nobody to ask (no dialog in this player - swkbd=dialog is a Windows player's - and no script): cancelled, not the
                // initial text passed off as the user's answer
                PcConfig.Log("swkbd: no keyboard dialog here and no script - canceled");
                return false;
            }
            PcConfig.Log("swkbd: no queued answer - accepting the initial text " + Said(cfg, text));
            return true;
        }

        // The applet's call into the game: UTF-16 text + NUL in a native buffer (nn::swkbd::String), and a dialog buffer the
        // callback fills with a NUL-terminated message.
        static TextCheckResult RunTextCheck(string text, out string dialog)
        {
            byte[] bytes = Encoding.Unicode.GetBytes(text + "\0");
            IntPtr strBuf = Marshal.AllocHGlobal(bytes.Length);
            int dialogBytes = (Swkbd.DialogTextMaxLength + 1) * 2;
            IntPtr dialogBuf = Marshal.AllocHGlobal(dialogBytes);
            try
            {
                Marshal.Copy(bytes, 0, strBuf, bytes.Length);
                var zero = new byte[dialogBytes];
                Marshal.Copy(zero, 0, dialogBuf, dialogBytes);
                var str = new nn.swkbd.String { ptr = strBuf, bufSize = bytes.Length };
                long length = 0;
                TextCheckResult r = textCheck(dialogBuf, ref length, ref str);
                dialog = Marshal.PtrToStringUni(dialogBuf) ?? "";
                return r;
            }
            finally
            {
                Marshal.FreeHGlobal(strBuf);
                Marshal.FreeHGlobal(dialogBuf);
            }
        }

        static bool Confirm(string dialog)
        {
            if (Application.isEditor && !PcInput.Active && PcEditorServices.ConfirmKeyboard != null)
                return PcEditorServices.ConfirmKeyboard(dialog);
#if UNITY_EDITOR
            if (!PcInput.Active)
                return UnityEditor.EditorUtility.DisplayDialog("Software keyboard", dialog, "OK", "Back");
#endif
            if (PcSystem.WindowsPlayer && !PcInput.Active)
                return PcSwkbdNative.Confirm(dialog);
            return true;
        }
    }
}
#endif
