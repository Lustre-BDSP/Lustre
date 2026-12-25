#if !SWITCH
// PC platform layer: game pads through XInput itself.
//
// Not "Joystick 1" of Unity's legacy Input: that is whatever HID joystick Windows lists first, read with Xbox axis numbers. A
// DirectInput device (DualShock 4 / DualSense, Switch Pro Controller, wheels, virtual joysticks) numbers its axes differently: a DS4's
// L2 trigger rests at -1 on the axis read as right stick X, so every menu that takes the right stick scrolled left forever.
// XInputGetState sees XInput pads only (Xbox pads and most PC pads; a DS4 / DualSense through Steam Input or DS4Windows)
// with one fixed layout, so no other device can inject input.
// Every connected pad (user index 0..3) is OR-ed into the one emulated Pro Controller, mapped by POSITION as Ryujinx does:
// Switch A = pad B, B = A, X = Y, Y = X, L/R = LB/RB, ZL/ZR = LT/RT, Minus = Back, Plus = Start, stick clicks = LS/RS.
// The fallback on Windows when SDL (PcSdlPad: every pad, every system) cannot be loaded or is turned off: Xbox pads only.
// Compiled for every system: the game side (PcBindings) is one build for all of them and asks Available first. Off Windows that is
// false and nothing is loaded.
using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace PcPlatform
{
    public static class PcXInput
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Gamepad
        {
            public ushort buttons;
            public byte leftTrigger, rightTrigger;
            public short thumbLX, thumbLY, thumbRX, thumbRY;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct State
        {
            public uint packet;
            public Gamepad pad;
        }

        [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
        static extern uint GetState14(uint user, out State state);

        [DllImport("xinput9_1_0.dll", EntryPoint = "XInputGetState")]
        static extern uint GetState910(uint user, out State state);

        const int Users = 4;
        const int StickMax = 32767;
        const float StickDead = 0.1f;   // the InputManager stick dead zone (rescaled outside it, as Unity did)
        const int TriggerOn = 128;      // the trigger threshold (axis > 0.5)
        // Primitive signed-64-bit button ABI, matching the game's metadata. The independent player must not reference nn.
        const long A = 1L, B = 2L, X = 4L, Y = 8L, StickL = 16L, StickR = 32L, L = 64L, R = 128L,
                   ZL = 256L, ZR = 512L, Plus = 1024L, Minus = 2048L, Left = 4096L, Up = 8192L, Right = 16384L, Down = 32768L;

        static int dll;                 // 0 = not tried, 1 = xinput1_4.dll (Windows 8+), 2 = xinput9_1_0.dll, -1 = none
        static readonly bool[] connected = new bool[Users];
        static float nextScan;          // empty slots are polled once a second: XInputGetState on an empty slot is slow

        public static void Read(ref long b, ref int lx, ref int ly, ref int rx, ref int ry)
        {
            bool scan = Time.unscaledTime >= nextScan;
            if (scan)
                nextScan = Time.unscaledTime + 1f;
            for (int user = 0; user < Users; user++)
            {
                if (!connected[user] && !scan)
                    continue;
                State s;
                bool now = Get(user, out s);
                if (now != connected[user])
                {
                    connected[user] = now;
                    PcConfig.Log("hid: XInput pad " + user + (now ? " connected" : " disconnected"));
                }
                if (!now)
                    continue;

                var g = s.pad;
                int k = g.buttons;
                if ((k & 0x0001) != 0) b |= Up;
                if ((k & 0x0002) != 0) b |= Down;
                if ((k & 0x0004) != 0) b |= Left;
                if ((k & 0x0008) != 0) b |= Right;
                if ((k & 0x0010) != 0) b |= Plus;     // Start
                if ((k & 0x0020) != 0) b |= Minus;    // Back
                if ((k & 0x0040) != 0) b |= StickL;
                if ((k & 0x0080) != 0) b |= StickR;
                if ((k & 0x0100) != 0) b |= L;        // LB
                if ((k & 0x0200) != 0) b |= R;        // RB
                if ((k & 0x1000) != 0) b |= B;        // pad A (bottom)
                if ((k & 0x2000) != 0) b |= A;        // pad B (right)
                if ((k & 0x4000) != 0) b |= Y;        // pad X (left)
                if ((k & 0x8000) != 0) b |= X;        // pad Y (top)
                if (g.leftTrigger >= TriggerOn) b |= ZL;
                if (g.rightTrigger >= TriggerOn) b |= ZR;
                // XInput thumb Y is up-positive, as nn::hid's
                lx += Axis(g.thumbLX);
                ly += Axis(g.thumbLY);
                rx += Axis(g.thumbRX);
                ry += Axis(g.thumbRY);
            }
        }

        // The pads' controls as PadControl bits (1 << control) + the sticks, for PcBindings (Backported from uDPRE: PcXInput.Controls).
        public static int ReadControls(ref int lx, ref int ly, ref int rx, ref int ry)
        {
            bool scan = Time.unscaledTime >= nextScan;
            if (scan)
                nextScan = Time.unscaledTime + 1f;
            int c = 0;
            for (int user = 0; user < Users; user++)
            {
                if (!connected[user] && !scan)
                    continue;
                State s;
                bool now = Get(user, out s);
                if (now != connected[user])
                {
                    connected[user] = now;
                    PcConfig.Log("hid: XInput pad " + user + (now ? " connected" : " disconnected"));
                }
                if (!now)
                    continue;
                var g = s.pad;
                int k = g.buttons;
                if ((k & 0x0001) != 0) c |= 1 << (int)PadControl.DpadUp;
                if ((k & 0x0002) != 0) c |= 1 << (int)PadControl.DpadDown;
                if ((k & 0x0004) != 0) c |= 1 << (int)PadControl.DpadLeft;
                if ((k & 0x0008) != 0) c |= 1 << (int)PadControl.DpadRight;
                if ((k & 0x0010) != 0) c |= 1 << (int)PadControl.Start;
                if ((k & 0x0020) != 0) c |= 1 << (int)PadControl.Back;
                if ((k & 0x0040) != 0) c |= 1 << (int)PadControl.LS;
                if ((k & 0x0080) != 0) c |= 1 << (int)PadControl.RS;
                if ((k & 0x0100) != 0) c |= 1 << (int)PadControl.LB;
                if ((k & 0x0200) != 0) c |= 1 << (int)PadControl.RB;
                if ((k & 0x1000) != 0) c |= 1 << (int)PadControl.A;
                if ((k & 0x2000) != 0) c |= 1 << (int)PadControl.B;
                if ((k & 0x4000) != 0) c |= 1 << (int)PadControl.X;
                if ((k & 0x8000) != 0) c |= 1 << (int)PadControl.Y;
                if (g.leftTrigger >= TriggerOn) c |= 1 << (int)PadControl.LT;
                if (g.rightTrigger >= TriggerOn) c |= 1 << (int)PadControl.RT;
                lx += Axis(g.thumbLX);
                ly += Axis(g.thumbLY);
                rx += Axis(g.thumbRX);
                ry += Axis(g.thumbRY);
            }
            return c;
        }

        /// <summary>The XInput slots (user indices 0..3).</summary>
        public const int Slots = Users;

        // One pad's raw XInput button bits, for a modal Win32 dialog (PcSwkbdNative) that runs while the game's frame is
        // suspended; false when the slot has no pad (or it is gone). Time does not advance inside the dialog, so Read's
        // once-a-second scan never comes: probe also reads a slot no pad was seen in (slow when empty: the caller throttles it by
        // the wall clock); a pad found so counts as connected for the game too.
        public static bool ReadRawButtons(int user, bool probe, out int buttons)
        {
            buttons = 0;
            if (!connected[user] && !probe)
                return false;
            if (!Get(user, out State s))
            {
                if (connected[user])                                       // (gone: the throttled probe finds it again)
                {
                    connected[user] = false;
                    PcConfig.Log("hid: XInput pad " + user + " disconnected");
                }
                return false;
            }
            if (!connected[user])
            {
                connected[user] = true;
                PcConfig.Log("hid: XInput pad " + user + " connected");
            }
            buttons = s.pad.buttons;
            return true;
        }

        static int Axis(short raw)
        {
            float v = Mathf.Clamp(raw / (float)StickMax, -1f, 1f);
            float a = Mathf.Abs(v);
            if (a < StickDead)
                return 0;
            return (int)(Mathf.Sign(v) * (a - StickDead) / (1f - StickDead) * StickMax);
        }

        /// <summary>Windows has an XInput DLL to ask (loaded by the first call); false everywhere else.</summary>
        public static bool Available
        {
            get
            {
                Load();
                return dll > 0;
            }
        }

        static void Load()
        {
            if (dll == 0 && Application.platform != RuntimePlatform.WindowsPlayer && Application.platform != RuntimePlatform.WindowsEditor)
                dll = -1;
            if (dll == 0)
            {
                State s;
                try
                {
                    GetState14(0, out s);
                    dll = 1;
                }
                catch (Exception)
                {
                    try
                    {
                        GetState910(0, out s);
                        dll = 2;
                    }
                    catch (Exception)
                    {
                        dll = -1;
                    }
                }
                PcConfig.Log(dll > 0 ? "hid: XInput through " + (dll == 1 ? "xinput1_4.dll" : "xinput9_1_0.dll") : "hid: no XInput DLL");
            }
        }

        static bool Get(int user, out State s)
        {
            s = default(State);
            Load();
            if (dll < 0)
                return false;
            return (dll == 1 ? GetState14((uint)user, out s) : GetState910((uint)user, out s)) == 0;
        }
    }
}
#endif
