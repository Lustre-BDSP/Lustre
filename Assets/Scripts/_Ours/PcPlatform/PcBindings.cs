#if !SWITCH
// PC platform layer: rebindable keyboard keys and controller buttons.
// Backported from uDPRE (PcAction, PadControl, PcBindingTable, PcBindings of its 0.5.15 player), reproduced as read from that build.
// The defaults are the bindings this project always had (Ryujinx's keyboard; pads by position), plus Tab /
// left-stick click = fast-forward (PcGameSpeed).
//
// settings.ini: key.<action>=<Unity KeyCode>[,<KeyCode>] (empty = none), pad.<action>=A|B|X|Y|LB|RB|LT|RT|Back|Start|LS|RS|
// DpadUp|DpadDown|DpadLeft|DpadRight|None. A missing or unreadable line keeps the default; A, B, X, Y, +, and the d-pad can not be
// left unbound. Pad controls are named as on an Xbox pad; PcPadRaw reads them (SDL).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using nn.hid;
using UnityEngine;

namespace PcPlatform
{
    // The game's inputs a key or pad control can be bound to (uDPRE PcAction).
    public enum PcAction
    {
        A = 0, B = 1, X = 2, Y = 3, L = 4, R = 5, ZL = 6, ZR = 7, Plus = 8, Minus = 9, LStickPress = 10, RStickPress = 11,
        DpadUp = 12, DpadDown = 13, DpadLeft = 14, DpadRight = 15,
        LStickUp = 16, LStickDown = 17, LStickLeft = 18, LStickRight = 19, RStickUp = 20, RStickDown = 21, RStickLeft = 22, RStickRight = 23,
        FastForward = 24,
    }

    // Two keys and one pad control per action (uDPRE PcBindingTable).
    public class PcBindingTable
    {
        public const int Actions = 25;
        public KeyCode[,] keys = new KeyCode[Actions, 2];
        public PadControl[] pad = new PadControl[Actions];

        public PcBindingTable Clone()
        {
            var t = new PcBindingTable();
            t.CopyFrom(this);
            return t;
        }

        public void CopyFrom(PcBindingTable o)
        {
            Array.Copy(o.keys, keys, keys.Length);
            Array.Copy(o.pad, pad, pad.Length);
        }

        public void DefaultKeys()
        {
            for (int a = 0; a < Actions; a++)
            {
                KeyCode[] d = PcBindings.DefaultKeys[a];
                keys[a, 0] = d[0];
                keys[a, 1] = d.Length > 1 ? d[1] : KeyCode.None;
            }
        }

        public void DefaultPad() { Array.Copy(PcBindings.DefaultPad, pad, pad.Length); }

        public bool HasKey(int a) { return keys[a, 0] != KeyCode.None || keys[a, 1] != KeyCode.None; }

        public bool SameKeys(PcBindingTable o)
        {
            for (int a = 0; a < Actions; a++)
                if (keys[a, 0] != o.keys[a, 0] || keys[a, 1] != o.keys[a, 1])
                    return false;
            return true;
        }

        public bool SamePad(PcBindingTable o)
        {
            for (int a = 0; a < Actions; a++)
                if (pad[a] != o.pad[a])
                    return false;
            return true;
        }
    }

    public static class PcBindings
    {
        public static readonly KeyCode[][] DefaultKeys =
        {
            new[] { KeyCode.Z }, new[] { KeyCode.X }, new[] { KeyCode.C }, new[] { KeyCode.V },
            new[] { KeyCode.E }, new[] { KeyCode.U }, new[] { KeyCode.Q }, new[] { KeyCode.O },
            new[] { KeyCode.Equals, KeyCode.KeypadPlus }, new[] { KeyCode.Minus, KeyCode.KeypadMinus },
            new[] { KeyCode.F }, new[] { KeyCode.H },
            new[] { KeyCode.UpArrow }, new[] { KeyCode.DownArrow }, new[] { KeyCode.LeftArrow }, new[] { KeyCode.RightArrow },
            new[] { KeyCode.W }, new[] { KeyCode.S }, new[] { KeyCode.A }, new[] { KeyCode.D },
            new[] { KeyCode.I }, new[] { KeyCode.K }, new[] { KeyCode.J }, new[] { KeyCode.L },
            new[] { KeyCode.Tab },
        };

        // Switch A on the pad's right face button (positional, as Ryujinx), FastForward on the left stick click.
        public static readonly PadControl[] DefaultPad =
        {
            PadControl.B, PadControl.A, PadControl.Y, PadControl.X, PadControl.LB, PadControl.RB, PadControl.LT, PadControl.RT,
            PadControl.Start, PadControl.Back, PadControl.None, PadControl.RS,
            PadControl.DpadUp, PadControl.DpadDown, PadControl.DpadLeft, PadControl.DpadRight,
            0, 0, 0, 0, 0, 0, 0, 0,
            PadControl.LS,
        };

        // The face buttons for Switch A, B, X, Y: by position (the default) or by the letter printed on an Xbox pad.
        static readonly PadControl[] FacePositions = { PadControl.B, PadControl.A, PadControl.Y, PadControl.X };
        static readonly PadControl[] FaceLabels = { PadControl.A, PadControl.B, PadControl.X, PadControl.Y };

        // The Switch button of each action that is one (A .. DpadRight).
        static readonly NpadButton[] NpadOf =
        {
            NpadButton.A, NpadButton.B, NpadButton.X, NpadButton.Y, NpadButton.L, NpadButton.R, NpadButton.ZL, NpadButton.ZR,
            NpadButton.Plus, NpadButton.Minus, NpadButton.StickL, NpadButton.StickR,
            NpadButton.Up, NpadButton.Down, NpadButton.Left, NpadButton.Right,
        };

        const int StickMax = 32767;
        public const float CaptureTimeout = 5f;
        // The keys a binding may use: every keyboard / mouse KeyCode below the joystick buttons, except Escape (cancels a capture).
        static readonly KeyCode[] CaptureKeys = ((KeyCode[])Enum.GetValues(typeof(KeyCode)))
            .Where(k => (int)k >= 1 && (int)k <= 0x142 && k != KeyCode.Escape).Distinct().ToArray();

        static PcBindingTable live;

        public enum CaptureDevice { Keyboard = 0, Pad = 1 }
        enum CaptureState { Idle = 0, WaitRelease = 1, Listening = 2, Done = 3 }
        static CaptureState state;
        static CaptureDevice device;
        static float listenStart;
        static int lastControls = -1;
        static bool resultReady;
        static KeyCode resultKey;
        static PadControl resultPad;

        public static PcBindingTable Live
        {
            get
            {
                if (live == null)
                    live = Load();
                return live;
            }
        }

        public static int Bit(PadControl c) { return c == PadControl.None ? 0 : 1 << (int)c; }

        // Actions a pad control can be bound to: the Switch buttons and FastForward (sticks stay the pad's sticks).
        public static bool OnPad(PcAction a) { return (int)a < 16 || a == PcAction.FastForward; }

        // Actions that must keep a binding: A, B, X, Y, +, and the d-pad (the menus can not be left without them).
        public static bool Required(PcAction a)
        {
            int i = (int)a;
            return i < 4 || i == 8 || (i >= 12 && i < 16);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            UnityEngine.Debug.Log("[PcPlatform] bindings: keyboard " + (Live.SameKeys(Defaults()) ? "default" : "custom") + ", pad "
                + DescribePad(Live) + " (settings.ini key.* / pad.*; Options > Keyboard Keys / Controller Buttons)");
        }

        public static PcBindingTable Defaults()
        {
            var t = new PcBindingTable();
            t.DefaultKeys();
            t.DefaultPad();
            return t;
        }

        public static string DescribePad(PcBindingTable t)
        {
            if (t.SamePad(Defaults()))
                return "default (Switch positions)";
            return Layout(t) == 1 ? "Xbox labels" : "custom";
        }

        // ---- reading -------------------------------------------------------------------------------------------------------

        // Android's Back, which LustreActivity sends as Backspace and X at once: always the game's B, whatever the player has put on those two keys.
        static bool Back => Application.platform == RuntimePlatform.Android && Input.GetKey(KeyCode.X) && Input.GetKey(KeyCode.Backspace);

        // The keyboard through the bindings: Switch buttons, stick directions, fast-forward.
        public static void ReadKeyboard(ref NpadButton b, ref int lx, ref int ly, ref int rx, ref int ry, ref bool fastForward)
        {
            PcBindingTable t = Live;
            bool back = Back;
            if (back)
                b |= NpadButton.B;
            for (int a = 0; a < PcBindingTable.Actions; a++)
            {
                KeyCode k0 = t.keys[a, 0], k1 = t.keys[a, 1];
                if (back && (k0 == KeyCode.X || k0 == KeyCode.Backspace)) k0 = KeyCode.None;
                if (back && (k1 == KeyCode.X || k1 == KeyCode.Backspace)) k1 = KeyCode.None;
                if (!((k0 != KeyCode.None && Input.GetKey(k0)) || (k1 != KeyCode.None && Input.GetKey(k1))))
                    continue;
                if (a < NpadOf.Length)
                {
                    b |= NpadOf[a];
                    continue;
                }
                switch ((PcAction)a)
                {
                    case PcAction.LStickUp: ly += StickMax; break;
                    case PcAction.LStickDown: ly -= StickMax; break;
                    case PcAction.LStickLeft: lx -= StickMax; break;
                    case PcAction.LStickRight: lx += StickMax; break;
                    case PcAction.RStickUp: ry += StickMax; break;
                    case PcAction.RStickDown: ry -= StickMax; break;
                    case PcAction.RStickLeft: rx -= StickMax; break;
                    case PcAction.RStickRight: rx += StickMax; break;
                    case PcAction.FastForward: fastForward = true; break;
                }
            }
        }

        // Pad controls (PcPadRaw bits) through the bindings.
        public static void ApplyPad(int controls, ref NpadButton b, ref bool fastForward)
        {
            if (controls == 0)
                return;
            PcBindingTable t = Live;
            for (int a = 0; a < NpadOf.Length; a++)
                if ((controls & Bit(t.pad[a])) != 0)
                    b |= NpadOf[a];
            if ((controls & Bit(t.pad[(int)PcAction.FastForward])) != 0)
                fastForward = true;
        }

        public static NpadButton PadButtons(int controls)
        {
            NpadButton b = 0;
            bool ff = false;
            ApplyPad(controls, ref b, ref ff);
            return b;
        }

        // ---- editing (Options > Keyboard Keys / Controller Buttons) --------------------------------------------------------

        // 0 = face buttons by position, 1 = by Xbox label, 2 = anything else.
        public static int Layout(PcBindingTable t)
        {
            bool pos = true, lab = true;
            for (int i = 0; i < 4; i++)
            {
                pos &= t.pad[i] == FacePositions[i];
                lab &= t.pad[i] == FaceLabels[i];
            }
            return pos ? 0 : (lab ? 1 : 2);
        }

        public static void SetLayout(PcBindingTable t, int layout)
        {
            PadControl[] face = layout == 1 ? FaceLabels : FacePositions;
            for (int i = 0; i < 4; i++)
                AssignPad(t, (PcAction)i, face[i], false);
        }

        // Binds key k to slot `slot` of action a. A key bound elsewhere moves here, and that action gets this slot's old key in
        // its place - unless that would leave a required action with no key: then nothing changes and `conflict` names it.
        public static bool AssignKey(PcBindingTable t, PcAction a, int slot, KeyCode k, out PcAction conflict)
        {
            conflict = a;
            KeyCode old = t.keys[(int)a, slot];
            if (old == k)
                return true;
            // every conflict first, then the change: a rejected assignment leaves the whole table as it was
            if (old == KeyCode.None)
                for (int o = 0; o < PcBindingTable.Actions; o++)
                {
                    KeyCode k0 = t.keys[o, 0], k1 = t.keys[o, 1];
                    if (o != (int)a && Required((PcAction)o) && (k0 == k || k1 == k)
                        && (k0 == k || k0 == KeyCode.None) && (k1 == k || k1 == KeyCode.None))
                    {
                        conflict = (PcAction)o;     // (it would be left with no key)
                        return false;
                    }
                }
            for (int o = 0; o < PcBindingTable.Actions; o++)
                for (int s = 0; s < 2; s++)
                {
                    if (t.keys[o, s] != k || (o == (int)a && s == slot))
                        continue;
                    t.keys[o, s] = old;
                }
            t.keys[(int)a, slot] = k;
            for (int o = 0; o < PcBindingTable.Actions; o++)
                Compact(t, o);
            return true;
        }

        public static bool ClearKey(PcBindingTable t, PcAction a, int slot)
        {
            if (Required(a) && t.keys[(int)a, 1 - slot] == KeyCode.None)
                return false;
            t.keys[(int)a, slot] = KeyCode.None;
            Compact(t, (int)a);
            return true;
        }

        static void Compact(PcBindingTable t, int a)
        {
            if (t.keys[a, 0] == KeyCode.None)
            {
                t.keys[a, 0] = t.keys[a, 1];
                t.keys[a, 1] = KeyCode.None;
            }
        }

        public static void AssignPad(PcBindingTable t, PcAction a, PadControl c, bool keepRequired)
        {
            AssignPad(t, a, c, keepRequired, out _);
        }

        // Binds pad control c to action a; the action that had c gets a's old control (swap) - unless keepRequired and that
        // would unbind a required action: then nothing changes and `conflict` names it.
        public static bool AssignPad(PcBindingTable t, PcAction a, PadControl c, bool keepRequired, out PcAction conflict)
        {
            conflict = a;
            PadControl old = t.pad[(int)a];
            if (old == c)
                return true;
            // every owner of c checked first: a rejected assignment leaves the whole table as it was
            if (keepRequired && old == PadControl.None && c != PadControl.None)
                for (int o = 0; o < PcBindingTable.Actions; o++)
                    if (o != (int)a && t.pad[o] == c && Required((PcAction)o))
                    {
                        conflict = (PcAction)o;
                        return false;
                    }
            for (int o = 0; o < PcBindingTable.Actions; o++)
            {
                if (o == (int)a || t.pad[o] != c || c == PadControl.None)
                    continue;
                t.pad[o] = old;
            }
            t.pad[(int)a] = c;
            return true;
        }

        public static bool ClearPad(PcBindingTable t, PcAction a)
        {
            if (Required(a))
                return false;
            t.pad[(int)a] = PadControl.None;
            return true;
        }

        // ---- settings.ini -------------------------------------------------------------------------------------------------

        static PcBindingTable Load()
        {
            PcBindingTable t = Defaults();
            Dictionary<string, string> ini = PcSettingsIni.ReadAll();
            int bad = 0;
            for (int a = 0; a < PcBindingTable.Actions; a++)
            {
                string name = ((PcAction)a).ToString();
                if (ini.TryGetValue("key." + name, out string v))
                {
                    var list = new List<KeyCode>();
                    bool ok = true;
                    foreach (string part in v.Split(','))
                    {
                        string p = part.Trim();
                        if (p.Length == 0)
                            continue;
                        if (TryParseKey(p, out KeyCode k))
                        {
                            if (!list.Contains(k))
                                list.Add(k);
                        }
                        else
                            ok = false;
                    }
                    if (!ok || list.Count > 2 || (list.Count == 0 && Required((PcAction)a)))
                        bad++;
                    else
                    {
                        t.keys[a, 0] = list.Count > 0 ? list[0] : KeyCode.None;
                        t.keys[a, 1] = list.Count > 1 ? list[1] : KeyCode.None;
                    }
                }
                if (OnPad((PcAction)a) && ini.TryGetValue("pad." + name, out v))
                {
                    if (!TryParsePad(v.Trim(), out PadControl c) || (c == PadControl.None && Required((PcAction)a)))
                        bad++;
                    else
                        t.pad[a] = c;
                }
            }
            if (bad > 0)
                PcConfig.Log("bindings: " + bad + " unreadable settings.ini key.* / pad.* line(s) - those actions keep their defaults");
            return t;
        }

        static bool TryParseKey(string s, out KeyCode k)
        {
            k = KeyCode.None;
            if (int.TryParse(s, out _))
                return false;
            try
            {
                k = (KeyCode)Enum.Parse(typeof(KeyCode), s, true);
            }
            catch (ArgumentException)
            {
                return false;
            }
            catch (OverflowException)
            {
                return false;
            }
            return Array.IndexOf(CaptureKeys, k) >= 0;
        }

        static bool TryParsePad(string s, out PadControl c)
        {
            c = PadControl.None;
            if (int.TryParse(s, out _))
                return false;
            try
            {
                c = (PadControl)Enum.Parse(typeof(PadControl), s, true);
            }
            catch (ArgumentException)
            {
                return false;
            }
            catch (OverflowException)
            {
                return false;
            }
            return true;
        }

        // Makes t the live bindings; with save, writes what differs from before to settings.ini (every key.* / pad.* line).
        public static void Apply(PcBindingTable t, bool save)
        {
            bool sameKeys = Live.SameKeys(t), samePad = Live.SamePad(t);
            live = t.Clone();
            if (!save || (sameKeys && samePad))
                return;
            var lines = new List<string>();
            for (int a = 0; a < PcBindingTable.Actions; a++)
            {
                var ks = new[] { t.keys[a, 0], t.keys[a, 1] }.Where(k => k != KeyCode.None).Select(k => k.ToString());
                lines.Add("key." + (PcAction)a + "=" + string.Join(",", ks));
            }
            for (int a = 0; a < PcBindingTable.Actions; a++)
                if (OnPad((PcAction)a))
                    lines.Add("pad." + (PcAction)a + "=" + t.pad[a]);
            PcSettingsIni.Set("# controls (Options > Keyboard Keys / Controller Buttons): key.<action>=<Unity KeyCode>[,<KeyCode>] (empty = none), "
                + "pad.<action>=A|B|X|Y|LB|RB|LT|RT|Back|Start|LS|RS|DpadUp|DpadDown|DpadLeft|DpadRight|None; a missing line = the default",
                lines.ToArray());
            PcConfig.Log("bindings saved to settings.ini: keyboard " + (t.SameKeys(Defaults()) ? "default" : "custom") + ", pad " + DescribePad(t));
        }

        // ---- capturing a key / button for the options pages ----------------------------------------------------------------

        public static bool Capturing { get { return state != CaptureState.Idle; } }
        public static bool Listening { get { return state == CaptureState.Listening || state == CaptureState.WaitRelease; } }
        public static float ListenSecondsLeft
        {
            get { return state != CaptureState.Listening ? CaptureTimeout : Mathf.Max(0f, CaptureTimeout - (Time.unscaledTime - listenStart)); }
        }

        // Waits until nothing is held, then takes the next key (Keyboard) or pad control (Pad); Escape or 5 s = nothing.
        public static void BeginCapture(CaptureDevice d)
        {
            device = d;
            state = CaptureState.WaitRelease;
            listenStart = Time.unscaledTime;        // (the wait for release has the same deadline and Escape)
            resultReady = false;
            lastControls = -1;
        }

        public static bool TakeResult(out KeyCode key, out PadControl pad)
        {
            key = resultKey;
            pad = resultPad;
            if (!resultReady)
                return false;
            resultReady = false;
            return true;
        }

        // Called by PcHid every frame with the pad's controls; true = the game gets no input this frame.
        public static bool CaptureFrame(int controls)
        {
            if (state == CaptureState.Idle)
                return false;
            bool held = controls != 0 || Input.GetKey(KeyCode.Escape) || CaptureKeys.Any(k => Input.GetKey(k));
            if (state == CaptureState.WaitRelease)
            {
                if (!held)
                {
                    state = CaptureState.Listening;
                    listenStart = Time.unscaledTime;
                }
                else if (Input.GetKeyDown(KeyCode.Escape) || Time.unscaledTime - listenStart > CaptureTimeout)
                    Finish(KeyCode.None, PadControl.None);  // (a control that stays held - a stuck trigger - must not hold the capture)
            }
            else if (state == CaptureState.Listening)
            {
                if (Input.GetKeyDown(KeyCode.Escape) || Time.unscaledTime - listenStart > CaptureTimeout)
                    Finish(KeyCode.None, PadControl.None);
                else if (device == CaptureDevice.Keyboard)
                {
                    foreach (KeyCode k in CaptureKeys)
                        if (Input.GetKeyDown(k))
                        {
                            Finish(k, PadControl.None);
                            break;
                        }
                }
                else
                {
                    int fresh = lastControls < 0 ? 0 : controls & ~lastControls;
                    for (int c = 1; c <= 16; c++)
                        if ((fresh & (1 << c)) != 0)
                        {
                            Finish(KeyCode.None, (PadControl)c);
                            break;
                        }
                }
            }
            else if (state == CaptureState.Done && (!held || Time.unscaledTime - listenStart > CaptureTimeout))
                state = CaptureState.Idle;
            lastControls = controls;
            return true;
        }

        static void Finish(KeyCode k, PadControl p)
        {
            resultKey = k;
            resultPad = p;
            resultReady = true;
            state = CaptureState.Done;
            listenStart = Time.unscaledTime;        // (Done holds the game's input until released, at most CaptureTimeout)
        }

        // ---- names ---------------------------------------------------------------------------------------------------------

        public static string KeyName(KeyCode k)
        {
            int v = (int)k;
            if (k == KeyCode.None) return "-";
            if (v >= '0' && v <= '9') return (v - '0').ToString();
            if (v >= 0x100 && v < 0x10a) return "Num " + (v - 0x100);
            switch (k)
            {
                case KeyCode.Backspace: return "BkSp";
                case KeyCode.Return: return "Enter";
                case KeyCode.Quote: return "'";
                case KeyCode.Plus: return "+";
                case KeyCode.Comma: return ",";
                case KeyCode.Minus: return "-";
                case KeyCode.Period: return ".";
                case KeyCode.Slash: return "/";
                case KeyCode.Semicolon: return ";";
                case KeyCode.Equals: return "=";
                case KeyCode.LeftBracket: return "[";
                case KeyCode.Backslash: return "\\";
                case KeyCode.RightBracket: return "]";
                case KeyCode.BackQuote: return "`";
                case KeyCode.Delete: return "Del";
                case KeyCode.KeypadPeriod: return "Num .";
                case KeyCode.KeypadDivide: return "Num /";
                case KeyCode.KeypadMultiply: return "Num *";
                case KeyCode.KeypadMinus: return "Num -";
                case KeyCode.KeypadPlus: return "Num +";
                case KeyCode.KeypadEnter: return "Num Enter";
                case KeyCode.KeypadEquals: return "Num =";
                case KeyCode.UpArrow: return "Up";
                case KeyCode.DownArrow: return "Down";
                case KeyCode.RightArrow: return "Right";
                case KeyCode.LeftArrow: return "Left";
                case KeyCode.Insert: return "Ins";
                case KeyCode.PageUp: return "PgUp";
                case KeyCode.PageDown: return "PgDn";
                case KeyCode.RightShift: return "R-Shift";
                case KeyCode.LeftShift: return "L-Shift";
                case KeyCode.RightControl: return "R-Ctrl";
                case KeyCode.LeftControl: return "L-Ctrl";
                case KeyCode.RightAlt: return "R-Alt";
                case KeyCode.LeftAlt: return "L-Alt";
            }
            return k.ToString();
        }

        public static string PadName(PadControl c)
        {
            switch (c)
            {
                case PadControl.None: return "-";
                case PadControl.DpadUp: return "D-Pad Up";
                case PadControl.DpadDown: return "D-Pad Down";
                case PadControl.DpadLeft: return "D-Pad Left";
                case PadControl.DpadRight: return "D-Pad Right";
            }
            return c.ToString();
        }
    }

    // The controllers' raw controls as PadControl bits (1 << control) plus the sticks: SDL for every pad (PcSdlPad). Without SDL,
    // XInput on Windows (Xbox pads), else Unity's first joystick (button numbers as an Xbox pad reports them through evdev;
    // triggers and d-pad through the PcPad.* axes of InputManager.asset).
    public static class PcPadRaw
    {
        const int StickMax = 32767;
        static bool axesChecked, axesPresent;

        public static int Read(out int lx, out int ly, out int rx, out int ry)
        {
            lx = ly = rx = ry = 0;
            int c = 0;
            if (PcSdlPad.Read(ref c, ref lx, ref ly, ref rx, ref ry))
            {
                if (PcSdlPad.LastActiveFrame == Time.frameCount)
                    lastFamily = PcSdlPad.LastFamily;
                return c;
            }
            if (PcXInput.Available)
            {
                c = PcXInput.ReadControls(ref lx, ref ly, ref rx, ref ry);
                if (c != 0 || Busy(lx, ly) || Busy(rx, ry))
                    lastFamily = PcPadFamily.Xbox;          // (XInput: Xbox pads and the pads that act as one)
                return c;
            }
            if (Input.GetKey(KeyCode.Joystick1Button0)) c |= 1 << (int)PadControl.A;
            if (Input.GetKey(KeyCode.Joystick1Button1)) c |= 1 << (int)PadControl.B;
            if (Input.GetKey(KeyCode.Joystick1Button2)) c |= 1 << (int)PadControl.X;
            if (Input.GetKey(KeyCode.Joystick1Button3)) c |= 1 << (int)PadControl.Y;
            if (Input.GetKey(KeyCode.Joystick1Button4)) c |= 1 << (int)PadControl.LB;
            if (Input.GetKey(KeyCode.Joystick1Button5)) c |= 1 << (int)PadControl.RB;
            if (Input.GetKey(KeyCode.Joystick1Button6)) c |= 1 << (int)PadControl.Back;
            if (Input.GetKey(KeyCode.Joystick1Button7)) c |= 1 << (int)PadControl.Start;
            if (Input.GetKey(KeyCode.Joystick1Button8)) c |= 1 << (int)PadControl.LS;
            if (Input.GetKey(KeyCode.Joystick1Button9)) c |= 1 << (int)PadControl.RS;
            if (AxesPresent())
            {
                if (Input.GetAxisRaw("PcPad.LT") > 0.5f) c |= 1 << (int)PadControl.LT;
                if (Input.GetAxisRaw("PcPad.RT") > 0.5f) c |= 1 << (int)PadControl.RT;
                float dx = Input.GetAxisRaw("PcPad.DX"), dy = Input.GetAxisRaw("PcPad.DY");
                if (dx < -0.5f) c |= 1 << (int)PadControl.DpadLeft;
                if (dx > 0.5f) c |= 1 << (int)PadControl.DpadRight;
                if (dy > 0.5f) c |= 1 << (int)PadControl.DpadUp;
                if (dy < -0.5f) c |= 1 << (int)PadControl.DpadDown;
                lx = (int)(Mathf.Clamp(Input.GetAxisRaw("PcPad.LX"), -1f, 1f) * StickMax);
                ly = (int)(Mathf.Clamp(Input.GetAxisRaw("PcPad.LY"), -1f, 1f) * StickMax);
                rx = (int)(Mathf.Clamp(Input.GetAxisRaw("PcPad.RX"), -1f, 1f) * StickMax);
                ry = (int)(Mathf.Clamp(Input.GetAxisRaw("PcPad.RY"), -1f, 1f) * StickMax);
            }
            if (c != 0 || Busy(lx, ly) || Busy(rx, ry))
            {
                var names = Input.GetJoystickNames();
                lastFamily = PcSdlPad.FamilyOfName(names.Length > 0 ? names[0] : null);
            }
            return c;
        }

        static PcPadFamily lastFamily;

        /// <summary>The kind of the pad that gave input last (Unknown: none yet, or a pad that does not say) - PcButtonPrompts.</summary>
        public static PcPadFamily LastFamily { get { return lastFamily; } }

        static bool Busy(int x, int y) { return (long)x * x + (long)y * y > (long)StickMax * StickMax / 4; }

        static bool AxesPresent()
        {
            if (!axesChecked)
            {
                axesChecked = true;
                try
                {
                    Input.GetAxisRaw("PcPad.LX");
                    axesPresent = true;
                }
                catch (ArgumentException)
                {
                    axesPresent = false;
                    PcConfig.Log("hid: the PcPad.* axes are missing from InputManager.asset - pad sticks / triggers / d-pad disabled");
                }
            }
            return axesPresent;
        }
    }
}
#endif
