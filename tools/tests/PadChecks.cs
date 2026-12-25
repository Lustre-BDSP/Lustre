// Authored host for the real controller code (PcSdlPad, PcXInput) against the installed SDL3 and its virtual gamepads: no game,
// no Unity, no real controller. Prints "ok", or "no SDL3" where the library is not installed.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using PcPlatform;

namespace UnityEngine
{
    public enum RuntimePlatform { LinuxPlayer, WindowsPlayer, WindowsEditor, OSXPlayer }
    public static class Application { public static RuntimePlatform platform; }
    public static class Time { public static int frameCount = 1; public static float unscaledTime = 1; }
    public static class Mathf
    {
        public static float Clamp(float v, float a, float b) => Math.Clamp(v, a, b);
        public static float Clamp01(float v) => Math.Clamp(v, 0f, 1f);
        public static float Abs(float v) => Math.Abs(v);
        public static float Sign(float v) => v < 0 ? -1 : 1;
    }
}
namespace PcPlatform
{
    public static class PcSettingsIni { public static string Get(string key) => null; }
    public static class PcConfig { public static readonly List<string> Lines = new(); public static void Log(string s) => Lines.Add(s); }
}

static class PadChecks
{
    const string Lib = "libSDL3.so.0";
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)] delegate bool RumbleCall(IntPtr user, ushort low, ushort high);
    [StructLayout(LayoutKind.Sequential)]
    struct Desc
    {
        public uint version; public ushort type, padding, vendor, product, axes, buttons, balls, hats, touchpads, sensors, padding2, padding3;
        public uint buttonMask, axisMask;
        public IntPtr name, touchpadList, sensorList, user, update, setPlayer, rumble, rumbleTriggers, led, effect, sensorsEnabled, cleanup;
    }
    [DllImport(Lib)] static extern uint SDL_AttachVirtualJoystick(ref Desc desc);
    [DllImport(Lib)] [return: MarshalAs(UnmanagedType.I1)] static extern bool SDL_DetachVirtualJoystick(uint id);
    [DllImport(Lib)] static extern IntPtr SDL_OpenJoystick(uint id);
    [DllImport(Lib)] [return: MarshalAs(UnmanagedType.I1)] static extern bool SDL_SetJoystickVirtualButton(IntPtr joystick, int button, [MarshalAs(UnmanagedType.I1)] bool down);
    [DllImport(Lib)] [return: MarshalAs(UnmanagedType.I1)] static extern bool SDL_SetJoystickVirtualAxis(IntPtr joystick, int axis, short value);
    [DllImport(Lib)] static extern IntPtr SDL_GetError();

    static void Need(bool ok, string what) { if (!ok) throw new Exception(what + "\n" + string.Join("\n", PcConfig.Lines)); }
    static int Bit(PadControl c) => 1 << (int)c;

    static uint Attach(string name, ushort vendor, ushort product, RumbleCall rumble)
    {
        var d = new Desc { version = (uint)Marshal.SizeOf<Desc>(), type = 1, vendor = vendor, product = product, axes = 6, buttons = 21,
            buttonMask = (1u << 21) - 1, axisMask = 63, name = Marshal.StringToHGlobalAnsi(name), rumble = Marshal.GetFunctionPointerForDelegate(rumble) };
        uint id = SDL_AttachVirtualJoystick(ref d);
        Need(id != 0, "virtual pad: " + Marshal.PtrToStringAnsi(SDL_GetError()));
        return id;
    }

    static (int controls, int lx, int ly) Frame(float seconds = 0.6f)
    {
        UnityEngine.Time.frameCount++;
        UnityEngine.Time.unscaledTime += seconds;
        int c = 0, lx = 0, ly = 0, rx = 0, ry = 0;
        Need(PcSdlPad.Read(ref c, ref lx, ref ly, ref rx, ref ry), "SDL is off");
        return (c, lx, ly);
    }

    static PcPadWatch.Node Node(string name, long stamp, bool mine = true) => new PcPadWatch.Node { Name = name, Stamp = stamp, Mine = mine };
    static List<PcPadWatch.Node> Nodes(params PcPadWatch.Node[] n) => new List<PcPadWatch.Node>(n);

    // when SDL is asked to look again, with nodes made up here
    static void Watch()
    {
        const float never = float.NegativeInfinity;
        // half-second looks from `now` on until something is to be done, at most `seconds`
        (PcPadWatch.Act act, float at) Run(PcPadWatch w, float now, float seconds, List<PcPadWatch.Node> nodes, int connects, float lastInput = never)
        {
            for (float t = now; t <= now + seconds; t += 0.5f)
            {
                var act = w.Step(t, nodes, connects, lastInput);
                if (act != PcPadWatch.Act.None) return (act, t);
            }
            return (PcPadWatch.Act.None, now + seconds);
        }
        var mouse = Node("/dev/hidraw0", 1, false);

        // a Steam Controller's first plug-in: the node is made, taken over by another driver and made again under the same name
        var w = new PcPadWatch();
        Need(Run(w, 0, 5, Nodes(mouse), 0).act == PcPadWatch.Act.None && !w.Pending, "nothing new, nothing done");
        w.Step(10, Nodes(mouse, Node("/dev/hidraw12", 100)), 0, never);
        w.Step(10.5f, Nodes(mouse, Node("/dev/hidraw12", 200)), 0, never);
        var r = Run(w, 11, 20, Nodes(mouse, Node("/dev/hidraw12", 200)), 0);
        Need(r.act == PcPadWatch.Act.TryAgain && r.at == 12f, "SDL tries again when it is quiet: " + r);
        Need(Run(w, 12.5f, 60, null, 1).act == PcPadWatch.Act.None && !w.Pending, "it connected: done");

        // that did not help: one restart, then nothing more
        w.Step(100, Nodes(mouse), 1, never);
        Need(Run(w, 100.5f, 10, null, 1).act == PcPadWatch.Act.None, "unplugged: nothing to do");
        r = Run(w, 120, 20, Nodes(mouse, Node("/dev/hidraw12", 300)), 1);
        Need(r.act == PcPadWatch.Act.TryAgain, "plugged in again and missed: " + r);
        r = Run(w, r.at + 0.5f, 20, null, 1);
        Need(r.act == PcPadWatch.Act.Restart, "then a restart: " + r);
        Need(Run(w, r.at + 0.5f, 300, null, 1).act == PcPadWatch.Act.None && !w.Pending, "and only one");

        // the rights come late (the node itself stays the same)
        w = new PcPadWatch();
        w.Step(0, Nodes(), 0, never);
        Need(Run(w, 1, 5, Nodes(Node("/dev/hidraw12", 5, false)), 0).act == PcPadWatch.Act.None && !w.Pending, "a node of somebody else");
        Need(Run(w, 7, 5, Nodes(Node("/dev/hidraw12", 5)), 0).act == PcPadWatch.Act.TryAgain, "now it may be opened");

        // the same as PcPadNodes looks: the folder changes once, the right to open the node comes two seconds later, unannounced
        w = new PcPadWatch();
        w.Step(0, w.Reads(0, true) ? Nodes() : null, 0, never);
        var act = PcPadWatch.Act.None;
        int reads = 0;
        for (float t = 100; t < 160 && act == PcPadWatch.Act.None; t += 0.5f)
        {
            bool read = w.Reads(t, t == 100);
            if (read) reads++;
            act = w.Step(t, read ? Nodes(Node("/dev/hidraw12", 5, t >= 102)) : null, 0, never);
        }
        Need(act == PcPadWatch.Act.TryAgain, "a node given to the user later");
        for (float t = 200; t < 300; t += 0.5f) if (new PcPadWatch().Reads(t, false)) reads = -1;
        Need(reads > 0, "nothing is read without a change");

        // SDL took it by itself; a pad in use is never interrupted
        w = new PcPadWatch();
        w.Step(0, Nodes(), 0, never);
        w.Step(1, Nodes(Node("/dev/hidraw12", 5)), 0, never);
        Need(Run(w, 1.5f, 20, null, 1).act == PcPadWatch.Act.None && !w.Pending, "SDL was quick enough");
        w.Step(50, Nodes(Node("/dev/hidraw12", 5), Node("/dev/hidraw13", 6)), 1, 49);
        r = Run(w, 50.5f, 5, null, 1, 50);
        Need(r.act == PcPadWatch.Act.TryAgain, "trying again leaves the pad in use alone");
        for (float t = r.at + 0.5f; t < 90; t += 0.5f)
            Need(w.Step(t, null, 1, t - 3) == PcPadWatch.Act.None, "no restart while playing");
        Need(Run(w, 90, 30, null, 1, 87).act == PcPadWatch.Act.Restart, "later, when it rests");
    }

    static int Main(string[] args)
    {
        Watch();
        if (!NativeLibrary.TryLoad(Lib, out _)) { Console.Write("no SDL3"); return 0; }
        // off Windows XInput is never there, and asking loads nothing
        UnityEngine.Application.platform = UnityEngine.RuntimePlatform.LinuxPlayer;
        Need(!PcXInput.Available && !PcXInput.ReadRawButtons(0, true, out int raw) && raw == 0, "XInput off Windows");

        PcSdlPad.AllowVirtual = true;
        Need(PcSdlPad.Running, "SDL3 did not start");
        Need(PcConfig.Lines.Exists(l => l.StartsWith("hid: SDL3 ") && l.Contains("for game controllers")), "start line");
        int idle = Frame().controls;                                  // (a controller of this PC may be connected: expected at rest)
        Need(idle == 0, "a real controller is in use; run this again with it at rest");

        var sent = new List<string>();
        RumbleCall one = (_, low, high) => { sent.Add("xbox " + low + " " + high); return true; }, two = (_, low, high) => { sent.Add("ps " + low + " " + high); return true; };
        uint xbox = Attach("Xbox One Controller", 0x045e, 0x02ea, one);
        Frame();
        Need(PcConfig.Lines.Exists(l => l.Contains("connected (SDL3, rumble)")), "the Xbox pad was not taken by SDL");
        IntPtr jx = SDL_OpenJoystick(xbox);

        // every button by position, one at a time
        var order = new[] { PadControl.A, PadControl.B, PadControl.X, PadControl.Y, PadControl.Back, (PadControl)(-1), PadControl.Start, PadControl.LS, PadControl.RS,
            PadControl.LB, PadControl.RB, PadControl.DpadUp, PadControl.DpadDown, PadControl.DpadLeft, PadControl.DpadRight };
        for (int b = 0; b < order.Length; b++)
        {
            if ((int)order[b] < 0) continue;
            SDL_SetJoystickVirtualButton(jx, b, true);
            Need(Frame(0).controls == Bit(order[b]), "button " + order[b]);
            SDL_SetJoystickVirtualButton(jx, b, false);
            Need(Frame(0).controls == 0, "button " + order[b] + " up");
        }
        Need(PcSdlPad.LastFamily == PcPadFamily.Xbox, "Xbox prompts, got " + PcSdlPad.LastFamily);

        // a second pad while playing: both count, the prompts follow the one used last
        uint ps = Attach("DualSense Wireless Controller", 0x054c, 0x0ce6, two);
        Frame();
        IntPtr jp = SDL_OpenJoystick(ps);
        SDL_SetJoystickVirtualButton(jx, 0, true);
        SDL_SetJoystickVirtualAxis(jp, 0, 32767);
        SDL_SetJoystickVirtualAxis(jp, 1, -32767);
        var both = Frame(0);
        Need(both.controls == Bit(PadControl.A) && both.lx > 30000 && both.ly > 30000, "two pads together: " + both);
        SDL_SetJoystickVirtualButton(jx, 0, false);
        Frame(0);
        Need(PcSdlPad.LastFamily == PcPadFamily.PlayStation, "PlayStation prompts, got " + PcSdlPad.LastFamily);
        SDL_SetJoystickVirtualAxis(jp, 0, 0);
        SDL_SetJoystickVirtualAxis(jp, 1, 0);

        // rumble reaches every pad and stops
        PcSdlPad.Vibrate(0, 1f);
        PcSdlPad.Vibrate(1, 0.5f);
        Frame(0.2f);
        Need(sent.Contains("xbox 65535 32767") && sent.Contains("ps 65535 32767"), "rumble on: " + string.Join(", ", sent));
        PcSdlPad.Vibrate(0, 0f);
        PcSdlPad.Vibrate(1, 0f);
        Frame(0.2f);
        Need(sent.Contains("xbox 0 0") && sent.Contains("ps 0 0"), "rumble off: " + string.Join(", ", sent));

        // a native dialog: no frame passes, the buttons still arrive
        SDL_SetJoystickVirtualButton(jp, 1, true);
        Need(PcSdlPad.ReadNow(false, out int now) && now == Bit(PadControl.B), "read inside a dialog");
        SDL_SetJoystickVirtualButton(jp, 1, false);
        Need(PcSdlPad.ReadNow(false, out now) && now == 0, "release inside a dialog");

        // unplugged while a button is down: nothing stays pressed; plugged in again it works
        SDL_SetJoystickVirtualButton(jx, 0, true);
        Need(Frame(0).controls == Bit(PadControl.A), "held");
        int changes = PcSdlPad.Changes;
        Need(SDL_DetachVirtualJoystick(xbox), "detach");
        Need(Frame(0).controls == 0, "a held button stayed after unplugging");
        Need(PcSdlPad.Changes > changes, "a dialog is told that a pad went");
        Need(PcConfig.Lines.Exists(l => l.EndsWith(" disconnected")), "disconnect line");
        xbox = Attach("Xbox One Controller", 0x045e, 0x02ea, one);
        Frame();
        jx = SDL_OpenJoystick(xbox);
        SDL_SetJoystickVirtualButton(jx, 3, true);
        Need(Frame(0).controls == Bit(PadControl.Y), "plugged in again");
        SDL_SetJoystickVirtualButton(jx, 3, false);

        // SDL is asked to try again (nothing changes for the pads that work), then its controller part starts again (SDL drops the
        // virtual pads with it; one attached afterwards works)
        PcSdlPad.LookAgain(PcPadWatch.Act.TryAgain);
        SDL_SetJoystickVirtualButton(jx, 2, true);
        Need(Frame().controls == Bit(PadControl.X), "a working pad after SDL tried again");
        PcSdlPad.LookAgain(PcPadWatch.Act.Restart);
        Need(Frame().controls == 0 && PcConfig.Lines.Exists(l => l.Contains("started again for a device plugged in later")), "restart");
        xbox = Attach("Xbox One Controller", 0x045e, 0x02ea, one);
        Frame();
        jx = SDL_OpenJoystick(xbox);
        SDL_SetJoystickVirtualButton(jx, 0, true);
        Need(Frame(0).controls == Bit(PadControl.A), "a pad after the restart");
        SDL_SetJoystickVirtualButton(jx, 0, false);
        Frame(0);

        // plugged in while the game runs and silent: SDL's controller part starts again, once, when no pad is in use; one that
        // moved is left alone
        int Restarts() => PcConfig.Lines.FindAll(l => l.Contains("started again for")).Count;
        int before = Restarts();
        for (int i = 0; i < 40; i++) Frame(0.5f);
        Need(Restarts() == before, "a pad found right after a start is not doubted");
        ps = Attach("DualSense Wireless Controller", 0x054c, 0x0ce6, two);
        Frame();
        jp = SDL_OpenJoystick(ps);
        SDL_SetJoystickVirtualAxis(jp, 2, 40);              // (a stick at rest trembles)
        for (int i = 0; i < 40; i++) Frame(0.5f);
        Need(Restarts() == before, "a pad that reports is left alone");
        uint silent = Attach("Pro Controller", 0x057e, 0x2009, one);
        Frame();
        SDL_SetJoystickVirtualButton(jx, 0, true);
        for (int i = 0; i < 10; i++) Frame(0.5f);
        Need(Restarts() == before, "not while another pad is held");
        SDL_SetJoystickVirtualButton(jx, 0, false);
        for (int i = 0; i < 60; i++) Frame(0.5f);
        Need(Restarts() == before + 1, "one restart for the silent pad, got " + (Restarts() - before));
        GC.KeepAlive(one);
        GC.KeepAlive(two);
        Console.Write("ok");
        return 0;
    }
}
