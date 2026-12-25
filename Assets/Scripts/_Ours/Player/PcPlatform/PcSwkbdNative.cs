#if !SWITCH
// PC platform layer (Windows PLAYER only): the software keyboard applet as a native modal dialog box.
//
// On the console ShowKeyboard suspends the game while the applet runs. In the editor PcSwkbdWindow (EditorWindow.ShowModal) does that;
// a player has no editor, so a Win32 modal dialog owned by the Unity window takes its place: DialogBoxIndirectParamW runs its own
// message loop on the calling (main) thread, the game's frame does not advance until OK / Cancel - the applet's behaviour. The dialog
// template is built in memory (no resource file): header / sub / guide / failure text, one edit line limited to maxLength UTF-16
// units, OK and Cancel. The game's text-check confirm dialog is the same dialog without the edit line (OK / Back).
// Controllers (without this the nickname window could only be closed with the mouse):
// the dialog's own message loop runs instead of the game's frame, so nothing read the pad. A 30 ms timer now polls the pads (SDL's:
// PcSdlPad.ReadNow; without SDL, XInput's: PcXInput.ReadRawButtons) with the game's positional mapping: Switch A (pad B, the game's confirm) or + (Start) = OK, Switch B
// (pad A) = Cancel / Back. A button acts on RELEASE, after the dialog first saw every pad button up - the press that opened the
// dialog does not close it, and the closing press is not held into the game's next frame.
// Compiled for every system: the game side (PcSwkbd) is one build for all of them and calls it in the Windows player only. Elsewhere
// it answers as if the user had backed out, and loads nothing.
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace PcPlatform
{
    public static class PcSwkbdNative
    {
        const int IdInfo = 100, IdEdit = 101, IDOK = 1, IDCANCEL = 2;
        const uint WM_INITDIALOG = 0x0110, WM_COMMAND = 0x0111, WM_TIMER = 0x0113, EM_SETSEL = 0x00B1, EM_LIMITTEXT = 0x00C5;
        const int PadTimer = 1, PadPollMs = 30;
        // XInput button bits (positional mapping, PcXInput): Start = Plus, pad B (right) = Switch A, pad A (bottom) = Switch B
        const int XStart = 0x0010, XPadA = 0x1000, XPadB = 0x2000;
        const string PadHint = "Controller: A or + = OK, B = ";

        delegate IntPtr DialogProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr DialogBoxIndirectParamW(IntPtr hInstance, IntPtr template, IntPtr owner, DialogProc proc, IntPtr param);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool SetDlgItemTextW(IntPtr dlg, int id, string text);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetDlgItemTextW(IntPtr dlg, int id, StringBuilder text, int max);
        [DllImport("user32.dll")]
        static extern IntPtr SendDlgItemMessageW(IntPtr dlg, int id, uint msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")]
        static extern IntPtr GetDlgItem(IntPtr dlg, int id);
        [DllImport("user32.dll")]
        static extern IntPtr SetFocus(IntPtr hwnd);
        [DllImport("user32.dll")]
        static extern bool EndDialog(IntPtr dlg, IntPtr result);
        [DllImport("user32.dll")]
        static extern IntPtr GetActiveWindow();
        [DllImport("user32.dll")]
        static extern IntPtr SendMessageW(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll", SetLastError = true)]
        static extern UIntPtr SetTimer(IntPtr hwnd, UIntPtr id, uint ms, IntPtr proc);
        [DllImport("user32.dll")]
        static extern bool KillTimer(IntPtr hwnd, UIntPtr id);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr GetModuleHandleW(string name);

        // the dialog's state lives here while DialogBoxIndirectParamW runs (one dialog at a time, main thread)
        static readonly DialogProc proc = Proc;
        static string info, initial, answer;
        static int limit;
        static bool hasEdit;
        // per pad slot (XInput's four; SDL's pads together in slot 0): every button of that pad seen up since the dialog opened (or
        // the pad appeared), and the OK / Cancel buttons down at the last poll
        static readonly bool[] padArmed = new bool[PcXInput.Slots];
        static readonly int[] padDown = new int[PcXInput.Slots];
        static int nextProbe;   // Environment.TickCount of the next read of the empty slots (once a second)

        static bool Here => UnityEngine.Application.platform == UnityEngine.RuntimePlatform.WindowsPlayer;

        // The game-facing adapter extracts these strings. A game-owned configuration type cannot be part of this DLL's ABI.
        public static bool Ask(string header, string sub, string guide, string ok, int maxLength, ref string text, string error)
        {
            if (!Here) return false;
            var sb = new StringBuilder();
            foreach (var line in new[] { header, sub, guide })
                if (!string.IsNullOrEmpty(line))
                    sb.Append(line).Append("\r\n");
            if (!string.IsNullOrEmpty(error))
                sb.Append("\r\n").Append(error).Append("\r\n");
            sb.Append(PadHint).Append("Cancel");
            initial = text ?? "";
            limit = maxLength;
            long r = Show(sb.ToString(), true, string.IsNullOrEmpty(ok) ? "OK" : ok, "Cancel");
            if (r == -1)
            {
                PcConfig.Log("swkbd: the native dialog failed (error " + Marshal.GetLastWin32Error() + ") - accepting the initial text");
                return error == null;
            }
            if (r != 1 || answer == null)
                return false;
            text = answer;
            return true;
        }

        // The game's text-check confirm text (TextCheckResult.ShowConfirmDialog): OK keeps the text, Back returns to the input.
        public static bool Confirm(string dialog)
        {
            if (!Here) return false;
            initial = "";
            limit = 0;
            long r = Show((dialog ?? "") + "\r\n\r\n" + PadHint + "Back", false, "OK", "Back");
            if (r == -1)
            {
                PcConfig.Log("swkbd: the native confirm dialog failed (error " + Marshal.GetLastWin32Error() + ") - accepting");
                return true;
            }
            return r == 1;
        }

        static long Show(string text, bool edit, string okText, string cancelText)
        {
            info = text.TrimEnd();
            hasEdit = edit;
            answer = null;
            Array.Clear(padArmed, 0, padArmed.Length);
            Array.Clear(padDown, 0, padDown.Length);
            nextProbe = Environment.TickCount;
            int infoLines = Math.Max(2, info.Split('\n').Length + 1);
            byte[] template = Template("Software keyboard", infoLines, edit, okText, cancelText);
            IntPtr mem = Marshal.AllocHGlobal(template.Length);
            try
            {
                Marshal.Copy(template, 0, mem, template.Length);
                return (long)DialogBoxIndirectParamW(GetModuleHandleW(null), mem, GetActiveWindow(), proc, IntPtr.Zero);
            }
            finally
            {
                Marshal.FreeHGlobal(mem);
            }
        }

        static int padSet;

        // WM_TIMER: OK / Cancel from the pad, on release (see the header).
        static void PollPad(IntPtr hwnd)
        {
            bool probe = unchecked(Environment.TickCount - nextProbe) >= 0;
            if (probe)
                nextProbe = Environment.TickCount + 1000;
            int released = 0;
            if (PcSdlPad.ReadNow(probe, out int controls))
            {
                // (all of SDL's pads as one; with one gone, what it held is no release)
                released = Released(0, PcSdlPad.Changes == padSet, XButtons(controls));
                padSet = PcSdlPad.Changes;
            }
            else
                for (int user = 0; user < PcXInput.Slots; user++)
                    released |= Released(user, PcXInput.ReadRawButtons(user, probe, out int k), k);
            int id = (released & XPadA) != 0 ? IDCANCEL : (released & (XPadB | XStart)) != 0 ? IDOK : 0;
            if (id == 0)
                return;
            KillTimer(hwnd, (UIntPtr)PadTimer);
            PcConfig.Log("swkbd: " + (id == IDOK ? "OK" : "Cancel") + " from the game pad");
            SendMessageW(hwnd, WM_COMMAND, (IntPtr)id, IntPtr.Zero);
        }

        // The OK / Cancel buttons let go since the last poll of a pad slot that holds the buttons k now.
        static int Released(int slot, bool present, int k)
        {
            if (!present)
            {
                padArmed[slot] = false;         // (gone: what it held is no release; back, it starts from all buttons up)
                padDown[slot] = 0;
                return 0;
            }
            if (!padArmed[slot])
            {
                padArmed[slot] = k == 0;
                return 0;
            }
            int released = padDown[slot] & ~k;
            padDown[slot] = k & (XStart | XPadA | XPadB);
            return released;
        }

        // PadControl bits as XInput's for the three buttons used here; any other control only counts as "a button is down"
        static int XButtons(int controls)
        {
            const int A = 1 << (int)PadControl.A, B = 1 << (int)PadControl.B, Start = 1 << (int)PadControl.Start, Other = 1 << 16;
            return ((controls & A) != 0 ? XPadA : 0) | ((controls & B) != 0 ? XPadB : 0) | ((controls & Start) != 0 ? XStart : 0) |
                ((controls & ~(A | B | Start)) != 0 ? Other : 0);
        }

        [AOT.MonoPInvokeCallback(typeof(DialogProc))]
        static IntPtr Proc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
        {
            switch (msg)
            {
                case WM_INITDIALOG:
                    if (SetTimer(hwnd, (UIntPtr)PadTimer, PadPollMs, IntPtr.Zero) == UIntPtr.Zero)
                    {
                        // no WM_TIMER, no pad: the keyboard and mouse only, and the text says no more than that
                        PcConfig.Log("swkbd: the controller poll did not start (error " + Marshal.GetLastWin32Error() + ") - keyboard and mouse only");
                        int hint = info.LastIndexOf(PadHint, StringComparison.Ordinal);
                        if (hint >= 0)
                            info = info.Substring(0, hint).TrimEnd();
                    }
                    SetDlgItemTextW(hwnd, IdInfo, info);
                    if (!hasEdit)
                        return (IntPtr)1; // TRUE: the default focus (the OK button)
                    SendDlgItemMessageW(hwnd, IdEdit, EM_LIMITTEXT, (IntPtr)limit, IntPtr.Zero);
                    SetDlgItemTextW(hwnd, IdEdit, initial);
                    SendDlgItemMessageW(hwnd, IdEdit, EM_SETSEL, IntPtr.Zero, (IntPtr)(-1));
                    SetFocus(GetDlgItem(hwnd, IdEdit));
                    return IntPtr.Zero; // FALSE: the focus was set here
                case WM_TIMER:
                    if ((long)wParam == PadTimer)
                    {
                        PollPad(hwnd);
                        return (IntPtr)1;
                    }
                    break;
                case WM_COMMAND:
                    int id = (int)((long)wParam & 0xFFFF);
                    if (id == IDOK)
                    {
                        if (hasEdit)
                        {
                            var sb = new StringBuilder(limit + 2);
                            GetDlgItemTextW(hwnd, IdEdit, sb, limit + 1);
                            answer = sb.ToString();
                        }
                        KillTimer(hwnd, (UIntPtr)PadTimer);
                        EndDialog(hwnd, (IntPtr)1);
                        return (IntPtr)1;
                    }
                    if (id == IDCANCEL)
                    {
                        KillTimer(hwnd, (UIntPtr)PadTimer);
                        EndDialog(hwnd, IntPtr.Zero);
                        return (IntPtr)1;
                    }
                    break;
            }
            return IntPtr.Zero;
        }

        // ---- in-memory DLGTEMPLATE (dialog units; DS_SETFONT 9 pt Segoe UI) ----------------------------------------------------
        static byte[] Template(string title, int infoLines, bool edit, string okText, string cancelText)
        {
            const uint DS_SETFONT = 0x40, DS_MODALFRAME = 0x80, DS_CENTER = 0x800;
            const uint WS_POPUP = 0x80000000, WS_CAPTION = 0x00C00000, WS_SYSMENU = 0x00080000;
            const uint CHILD = 0x50000000;                       // WS_CHILD | WS_VISIBLE
            const uint SS_LEFT = 0x0, ES_AUTOHSCROLL = 0x80, WS_BORDER = 0x00800000, WS_TABSTOP = 0x00010000;
            const uint BS_PUSHBUTTON = 0x0, BS_DEFPUSHBUTTON = 0x1;
            const ushort BUTTON = 0x0080, EDIT = 0x0081, STATIC = 0x0082;
            int width = 300, infoH = 10 * infoLines, editH = edit ? 20 : 0, height = infoH + editH + 30;

            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write(DS_SETFONT | DS_MODALFRAME | DS_CENTER | WS_POPUP | WS_CAPTION | WS_SYSMENU);
            w.Write(0u);                 // extended style
            w.Write((ushort)(edit ? 4 : 3));   // items
            w.Write((short)0); w.Write((short)0); w.Write((short)width); w.Write((short)height);
            w.Write((ushort)0);          // no menu
            w.Write((ushort)0);          // default dialog class
            Sz(w, title);
            w.Write((ushort)9);
            Sz(w, "Segoe UI");
            Item(w, CHILD | SS_LEFT, 7, 6, width - 14, infoH, IdInfo, STATIC, "");
            if (edit)
                Item(w, CHILD | WS_BORDER | WS_TABSTOP | ES_AUTOHSCROLL, 7, infoH + 10, width - 14, 14, IdEdit, EDIT, "");
            Item(w, CHILD | WS_TABSTOP | BS_DEFPUSHBUTTON, width - 124, infoH + editH + 10, 56, 14, IDOK, BUTTON, okText);
            Item(w, CHILD | WS_TABSTOP | BS_PUSHBUTTON, width - 63, infoH + editH + 10, 56, 14, IDCANCEL, BUTTON, cancelText);
            w.Flush();
            return ms.ToArray();
        }

        static void Item(BinaryWriter w, uint style, int x, int y, int cx, int cy, int id, ushort cls, string text)
        {
            while (w.BaseStream.Position % 4 != 0)
                w.Write((byte)0);        // every DLGITEMTEMPLATE starts on a DWORD boundary
            w.Write(style);
            w.Write(0u);
            w.Write((short)x); w.Write((short)y); w.Write((short)cx); w.Write((short)cy);
            w.Write((ushort)id);
            w.Write((ushort)0xFFFF); w.Write(cls);   // predefined class by atom
            Sz(w, text);
            w.Write((ushort)0);          // no creation data
        }

        static void Sz(BinaryWriter w, string s)
        {
            foreach (char c in s ?? "")
                w.Write((ushort)c);
            w.Write((ushort)0);
        }
    }
}
#endif
