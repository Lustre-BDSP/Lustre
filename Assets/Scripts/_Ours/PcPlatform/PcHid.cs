#if !SWITCH
// PC platform layer: nn::hid Npad on the PC.
//
// The emulated console has ONE controller: NpadId.No1 with style FullKey (a Pro Controller, Ryujinx's default player 1), always
// connected; Handheld and the other ids report style None. Its state is built every Unity frame from three sources, OR-ed:
//   1. the keyboard, with Ryujinx's default key bindings (so the editor plays like the reference emulator):
//        left stick W/A/S/D (click F), d-pad arrow keys, Minus = '-', L = E, ZL = Q,
//        right stick I/J/K/L (click H), A = Z, B = X, X = C, Y = V, Plus = '=' / keypad '+', R = U, ZR = O;
//   2. the controllers (PcPadRaw: SDL, or without it XInput on Windows, else Unity's legacy Input joystick 1 with the "PcPad.*"
//      axes of ProjectSettings/InputManager.asset), mapped by POSITION as Ryujinx does: Switch A = pad B, B = A, X = Y, Y = X,
//      L/R = LB/RB, ZL/ZR = LT/RT, Minus = Back, Plus = Start, stick clicks = LS/RS;
//   3. a scripted input queue (PcInput) that the editor play driver loads for automated runs.
// Stick values are -32767..32767 (nn::hid AnalogStickMax); the stick-direction buttons (StickLLeft ...) are set past half
// deflection, as Ryujinx's NpadDevices does (StickButtonThreshold = short.MaxValue / 2).
using System;
using nn.hid;
using UnityEngine;

namespace PcPlatform
{
    public static class PcHid
    {
        const int StickMax = 32767;
        const int StickButtonThreshold = short.MaxValue / 2;

        static NpadStyle supportedStyles = NpadStyle.FullKey | NpadStyle.Handheld | NpadStyle.JoyDual | NpadStyle.JoyLeft | NpadStyle.JoyRight;
        static int lastFrame = -1;
        static long samplingNumber;
        static NpadButton buttons;
        static AnalogStickState stickL, stickR;

        // nn::hid keeps the last 16 samples per pad (NpadStateCountMax); GetStates returns them newest first.
        const int HistoryMax = 16;
        static readonly long[] histSampling = new long[HistoryMax];
        static readonly NpadButton[] histButtons = new NpadButton[HistoryMax];
        static readonly AnalogStickState[] histL = new AnalogStickState[HistoryMax];
        static readonly AnalogStickState[] histR = new AnalogStickState[HistoryMax];
        static int histHead, histCount;

        public static void Initialize()
        {
            PcConfig.Log("hid: one Pro Controller (Npad No1, FullKey): keyboard (Ryujinx default bindings) + XInput pad + scripted input");
        }

        public static void SetSupportedStyleSet(NpadStyle styles) { supportedStyles = styles; }

        public static NpadStyle GetSupportedStyleSet() { return supportedStyles; }

        public static NpadStyle GetStyleSet(NpadId id)
        {
            return id == NpadId.No1 && (supportedStyles & NpadStyle.FullKey) != 0 ? NpadStyle.FullKey : NpadStyle.None;
        }

        // The state of `id` read as `style`: the controller only answers for its own id and style; anything else reads as a
        // disconnected pad (zeroed, attributes None) with the sampling number still counting, as the console's shared memory does.
        public static void Read(NpadId id, NpadStyle style, out long sampling, out NpadButton outButtons, out AnalogStickState l,
            out AnalogStickState r, out NpadAttribute attributes)
        {
            Sample();
            sampling = samplingNumber;
            if (id == NpadId.No1 && style == NpadStyle.FullKey && (supportedStyles & NpadStyle.FullKey) != 0)
            {
                outButtons = buttons;
                l = stickL;
                r = stickR;
                attributes = NpadAttribute.IsConnected | NpadAttribute.IsWired;
            }
            else
            {
                outButtons = NpadButton.None;
                l = new AnalogStickState();
                r = new AnalogStickState();
                attributes = NpadAttribute.None;
            }
        }

        public delegate void StateSink(int index, long sampling, NpadButton buttons, AnalogStickState l, AnalogStickState r, NpadAttribute attributes);

        // GetStates: up to `count` samples of `id` read as `style`, newest first; returns how many were written.
        public static int ReadHistory(NpadId id, NpadStyle style, int count, StateSink sink)
        {
            Sample();
            int n = Math.Min(count, histCount);
            bool mine = id == NpadId.No1 && style == NpadStyle.FullKey && (supportedStyles & NpadStyle.FullKey) != 0;
            for (int i = 0; i < n; i++)
            {
                int k = (histHead - i + HistoryMax) % HistoryMax;
                if (mine)
                    sink(i, histSampling[k], histButtons[k], histL[k], histR[k], NpadAttribute.IsConnected | NpadAttribute.IsWired);
                else
                    sink(i, histSampling[k], NpadButton.None, new AnalogStickState(), new AnalogStickState(), NpadAttribute.None);
            }
            return n;
        }

        // Once per Unity frame (the game polls the pad once per Sequencer update).
        static void Sample()
        {
            int frame = Time.frameCount;
            if (frame == lastFrame)
                return;
            lastFrame = frame;
            samplingNumber++;

            NpadButton b = NpadButton.None;
            int lx = 0, ly = 0, rx = 0, ry = 0;

            // a scripted run ignores the physical keyboard / pad for the whole session - the editor window takes focus when the
            // play driver starts it, and keys typed anywhere on the machine then drove the game (C = X opened the menu, Z = A, X = B).
            // Keyboard and pads go through the bindings (PcBindings, uDPRE 0.5.15 PcHid.Sample): Options > Keyboard Keys /
            // Controller Buttons / settings.ini key.* pad.*; the defaults are the mapping this layer always had. While the
            // in-game keyboard (PcTextInput) or a binding capture has them, the game gets neither.
            bool ff = false;
            if (!PcInput.Scripted)
            {
                int controls = PcPadRaw.Read(out int plx, out int ply, out int prx, out int pry);
                bool keys = false;
                if (!PcTextInput.Captures && !PcBindings.CaptureFrame(controls))
                {
                    PcBindings.ReadKeyboard(ref b, ref lx, ref ly, ref rx, ref ry, ref ff);
                    keys = b != NpadButton.None || lx != 0 || ly != 0 || rx != 0 || ry != 0 || ff;
                    PcBindings.ApplyPad(controls, ref b, ref ff);
                    lx += plx;
                    ly += ply;
                    rx += prx;
                    ry += pry;
                }
                // the device in use, for the button prompts (Options > Controls > Button Prompts: Auto)
                const long Half = (long)StickMax * StickMax / 4;
                PcButtonPrompts.NoteInput(keys, controls, (long)plx * plx + (long)ply * ply > Half || (long)prx * prx + (long)pry * pry > Half);
            }

            // 3. scripted input
            script:
            PcInput.Apply(ref b, ref lx, ref ly, ref rx, ref ry);
            // 4. the touch controls' buttons and stick (PcTouchControls); their pointer finger is PcMouseUi's mouse
            PcTouchControls.Apply(ref b, ref lx, ref ly);
            screenButtons = b;                      // (the pre-game screens: everything but the mouse's A / B - PcFirstRun)
            // 5. the mouse in menus, messages and battles (PcMouseUi); click-to-walk casts through the camera as it is on screen
            PcFieldOrbit.PointerBegin();
            PcMouseUi.Apply(ref b, ref lx, ref ly);
            PcFieldOrbit.PointerEnd();
            // 5b. the Field Camera option's free camera (PcFieldOrbit; Original: nothing): right stick / middle drag / wheel turn and
            // zoom it, the left stick and d-pad turn with it
            PcFieldOrbit.Filter(ref b, ref lx, ref ly, ref rx, ref ry);
            // 6. photo mode (PcPhotoMode, the Graphics page's option) takes the whole input while it runs
            if (PcPhotoMode.Active)
            {
                PcPhotoMode.Feed(b, lx, ly, rx, ry);
                b = NpadButton.None;
                lx = ly = rx = ry = 0;
                ff = false;
            }
            fastForward = ff;

            stickL = new AnalogStickState { x = Clamp(lx), y = Clamp(ly) };
            stickR = new AnalogStickState { x = Clamp(rx), y = Clamp(ry) };
            if (stickL.x < -StickButtonThreshold) b |= NpadButton.StickLLeft;
            if (stickL.x > StickButtonThreshold) b |= NpadButton.StickLRight;
            if (stickL.y > StickButtonThreshold) b |= NpadButton.StickLUp;
            if (stickL.y < -StickButtonThreshold) b |= NpadButton.StickLDown;
            if (stickR.x < -StickButtonThreshold) b |= NpadButton.StickRLeft;
            if (stickR.x > StickButtonThreshold) b |= NpadButton.StickRRight;
            if (stickR.y > StickButtonThreshold) b |= NpadButton.StickRUp;
            if (stickR.y < -StickButtonThreshold) b |= NpadButton.StickRDown;
            buttons = b;

            histHead = (histHead + 1) % HistoryMax;
            histSampling[histHead] = samplingNumber;
            histButtons[histHead] = b;
            histL[histHead] = stickL;
            histR[histHead] = stickR;
            if (histCount < HistoryMax)
                histCount++;
        }

        // The pads alone, through the bindings, for the in-game keyboard (PcTextInput): Switch buttons + left stick.
        public static NpadButton SamplePad(out int lx, out int ly)
        {
            int controls = PcPadRaw.Read(out lx, out ly, out _, out _);
            return PcBindings.PadButtons(controls);
        }

        // The fast-forward binding was held at the last sample (PcGameSpeed).
        public static bool FastForward { get { SampleNow(); return fastForward; } }
        static bool fastForward;

        public static void SampleNow() { Sample(); }

        /// <summary>This frame's buttons (sampled now if not yet): keyboard, pads, scripted input, touch, mouse - for screens
        /// drawn before the game runs.</summary>
        public static NpadButton Current { get { Sample(); return buttons; } }

        // this frame's buttons before the mouse turned its clicks into A / B (the pre-game screens press their own buttons)
        static NpadButton screenButtons;

        // The National Dex screens (PcFirstRun, drawn before the game runs) read A / B / Y here, so pads, the keyboard, the touch
        // controls and test scripts can press Continue / Stop / Open the start menu; the pointer (mouse, touch, a script's mouse)
        // presses their buttons where they are drawn.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void HookFirstRun()
        {
            global::PcPlatform.PcFirstRun.ScreenButtons = () =>
            {
                Sample();
                var b = screenButtons;
                return ((b & NpadButton.A) != 0 ? 1 : 0) | ((b & NpadButton.B) != 0 ? 2 : 0) | ((b & NpadButton.Y) != 0 ? 4 : 0);
            };
            global::PcPlatform.PcFirstRun.ScreenPointer = () => PcMouseUi.Left ? PcMouseUi.Position : (Vector2?)null;
        }

        static int Clamp(int v)
        {
            return v < -StickMax ? -StickMax : (v > StickMax ? StickMax : v);
        }
    }
}
#endif
