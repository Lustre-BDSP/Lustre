#if !SWITCH
// PC platform layer: game controllers through SDL (SDL3's gamepad API, else SDL2's game controller API).
// Backported from uDPRE 0.5.11 ("PlayStation and Nintendo controllers work directly in the game"), PcSdlPad of its 0.5.15
// player (Start, Scan, Tick, Read, Controls, UpdateRumble),
// reproduced as read from that build, with these differences:
//   - SDL takes every pad on every system, Xbox ones too - every controller then has the same layout (SDL's controller database),
//     where Unity's joystick numbers differ per model. (uDPRE left Xbox pads to XInput on Windows.) Without SDL PcPadRaw falls
//     back to XInput on Windows (PcXInput: Xbox pads only), then to Unity's joystick.
//   - Windows: Lustre ships SDL3 (Lustre_Data/Plugins, setup/data/sdl3.json). Linux: the system's SDL3, else its SDL2.
//     uDPRE bound SDL2. Both APIs number the buttons (south / east / west / north = A / B / X / Y positions) and axes the same.
//   - uDPRE's motion part (gyro / accelerometer into the six-axis sensor) is not ported: PcSixAxis keeps reporting a pad at rest.
// Rumble: the game's vibration (PcVibration.SendValue) drives the pads' motors (left = low, right = high frequency side).
// settings.ini pad_native=0 turns SDL off, pad_rumble=0 the rumble.
// Mouse, keyboard and touch are not SDL's: they stay with Unity (legacy Input and, from Unity 6.7 on, the Input System package).
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

namespace PcPlatform
{
    /// <summary>What a controller is, for the button prompts (PcButtonPrompts): its face buttons' symbols and names.</summary>
    public enum PcPadFamily { Unknown = 0, Xbox = 1, PlayStation = 2, Nintendo = 3 }

    public static class PcSdlPad
    {
        const int BtnA = 0, BtnB = 1, BtnX = 2, BtnY = 3, BtnBack = 4, BtnStart = 6, BtnLStick = 7, BtnRStick = 8, BtnLB = 9, BtnRB = 10,
            BtnUp = 11, BtnDown = 12, BtnLeft = 13, BtnRight = 14, BtnTouchpad = 20;
        const int AxLX = 0, AxLY = 1, AxRX = 2, AxRY = 3, AxLT = 4, AxRT = 5;
        const int StickMax = 32767;
        const float StickDead = 0.1f;
        const int TriggerOn = 16384;
        const uint RumbleMs = 250;
        const float RumbleRenew = 0.15f;
        const float AmpFloor = 0.02f;

        // ---- the two SDL APIs behind one face ---------------------------------------------------------------------------------

        struct Found { public int id; public bool isVirtual; public PcPadFamily family; }

        interface ISdl
        {
            string Name { get; }
            bool Start(bool rumble, out string version, out string error);
            void Update();
            void List(List<Found> into);              // every gamepad SDL knows now
            IntPtr Open(int id);
            void Close(IntPtr pad);
            bool Attached(IntPtr pad);
            string PadName(IntPtr pad);
            bool Button(IntPtr pad, int button);
            short Axis(IntPtr pad, int axis);
            bool HasRumble(IntPtr pad);
            void Rumble(IntPtr pad, ushort low, ushort high, uint ms);
            void TryAgain();                          // devices SDL knows but could not open: open them now (PcPadNodes)
            void Stop();                              // Start's part of SDL off again (every pad closed before)
        }

        // (the drivers look at every known device again when this hint gets another value; both mean on, so nothing else changes)
        static bool hintWord;
        static string OtherOn() { return (hintWord = !hintWord) ? "true" : "1"; }

        static void CommonHints(Func<string, string, bool> hint, bool rumble)
        {
            hint("SDL_JOYSTICK_HIDAPI", "1");
            hint("SDL_JOYSTICK_ALLOW_BACKGROUND_EVENTS", "1");
            if (rumble)
            {
                hint("SDL_JOYSTICK_HIDAPI_PS4_RUMBLE", "1");   // SDL2 (SDL3 switches the pads to rumble-capable reports itself)
                hint("SDL_JOYSTICK_HIDAPI_PS5_RUMBLE", "1");
            }
        }

        // SDL3: gamepads by joystick instance id; functions answer bool (C bool, one byte)
        sealed class Sdl3 : ISdl
        {
#if UNITY_STANDALONE_LINUX || UNITY_EDITOR_LINUX
            const string Lib = "libSDL3.so.0";
#elif UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
            const string Lib = "libSDL3.0.dylib";
#else
            const string Lib = "SDL3";
#endif
            const uint InitGamepad = 0x2000;
            const int TypeXbox360 = 2, TypeXboxOne = 3;
            [DllImport(Lib)] [return: MarshalAs(UnmanagedType.I1)] static extern bool SDL_SetHint(string name, string value);
            [DllImport(Lib)] [return: MarshalAs(UnmanagedType.I1)] static extern bool SDL_Init(uint flags);
            [DllImport(Lib)] static extern void SDL_QuitSubSystem(uint flags);
            [DllImport(Lib)] static extern IntPtr SDL_GetError();
            [DllImport(Lib)] static extern int SDL_GetVersion();
            [DllImport(Lib)] static extern void SDL_SetGamepadEventsEnabled([MarshalAs(UnmanagedType.I1)] bool enabled);
            [DllImport(Lib)] static extern void SDL_SetJoystickEventsEnabled([MarshalAs(UnmanagedType.I1)] bool enabled);
            [DllImport(Lib)] static extern void SDL_UpdateGamepads();
            [DllImport(Lib)] static extern IntPtr SDL_GetGamepads(out int count);
            [DllImport(Lib)] static extern void SDL_free(IntPtr mem);
            [DllImport(Lib)] static extern int SDL_GetGamepadTypeForID(uint id);
            [DllImport(Lib)] [return: MarshalAs(UnmanagedType.I1)] static extern bool SDL_IsJoystickVirtual(uint id);
            [DllImport(Lib)] static extern IntPtr SDL_OpenGamepad(uint id);
            [DllImport(Lib)] static extern void SDL_CloseGamepad(IntPtr pad);
            [DllImport(Lib)] [return: MarshalAs(UnmanagedType.I1)] static extern bool SDL_GamepadConnected(IntPtr pad);
            [DllImport(Lib)] static extern IntPtr SDL_GetGamepadName(IntPtr pad);
            [DllImport(Lib)] [return: MarshalAs(UnmanagedType.I1)] static extern bool SDL_GetGamepadButton(IntPtr pad, int button);
            [DllImport(Lib)] static extern short SDL_GetGamepadAxis(IntPtr pad, int axis);
            [DllImport(Lib)] static extern uint SDL_GetGamepadProperties(IntPtr pad);
            [DllImport(Lib)] [return: MarshalAs(UnmanagedType.I1)] static extern bool SDL_GetBooleanProperty(uint props, string name, [MarshalAs(UnmanagedType.I1)] bool fallback);
            [DllImport(Lib)] [return: MarshalAs(UnmanagedType.I1)] static extern bool SDL_RumbleGamepad(IntPtr pad, ushort low, ushort high, uint ms);

            public string Name { get { return "SDL3"; } }

            public bool Start(bool rumble, out string version, out string error)
            {
                version = error = null;
                CommonHints((n, v) => SDL_SetHint(n, v), rumble);
                if (!SDL_Init(InitGamepad))
                {
                    error = Marshal.PtrToStringAnsi(SDL_GetError());
                    return false;
                }
                SDL_SetGamepadEventsEnabled(false);
                SDL_SetJoystickEventsEnabled(false);
                int v = SDL_GetVersion();
                version = (v / 1000000) + "." + (v / 1000 % 1000) + "." + (v % 1000);
                return true;
            }

            public void Update() { SDL_UpdateGamepads(); }

            public void List(List<Found> into)
            {
                into.Clear();
                IntPtr ids = SDL_GetGamepads(out int n);
                if (ids == IntPtr.Zero)
                    return;
                for (int i = 0; i < n; i++)
                {
                    uint id = (uint)Marshal.ReadInt32(ids, i * 4);
                    int type = SDL_GetGamepadTypeForID(id);
                    into.Add(new Found { id = (int)id, isVirtual = SDL_IsJoystickVirtual(id),
                        family = type == TypeXbox360 || type == TypeXboxOne ? PcPadFamily.Xbox : type >= 4 && type <= 6 ? PcPadFamily.PlayStation
                            : type >= 7 && type <= 11 ? PcPadFamily.Nintendo : PcPadFamily.Unknown });   // (SDL_GamepadType: PS3-PS5 4-6, Switch Pro / Joy-Cons / GameCube 7-11)
                }
                SDL_free(ids);
            }

            public IntPtr Open(int id) { return SDL_OpenGamepad((uint)id); }
            public void Close(IntPtr pad) { SDL_CloseGamepad(pad); }
            public bool Attached(IntPtr pad) { return SDL_GamepadConnected(pad); }
            public string PadName(IntPtr pad) { return Marshal.PtrToStringAnsi(SDL_GetGamepadName(pad)); }
            public bool Button(IntPtr pad, int button) { return SDL_GetGamepadButton(pad, button); }
            public short Axis(IntPtr pad, int axis) { return SDL_GetGamepadAxis(pad, axis); }
            public bool HasRumble(IntPtr pad) { return SDL_GetBooleanProperty(SDL_GetGamepadProperties(pad), "SDL.joystick.cap.rumble", false); }
            public void Rumble(IntPtr pad, ushort low, ushort high, uint ms) { SDL_RumbleGamepad(pad, low, high, ms); }
            public void TryAgain() { SDL_SetHint("SDL_JOYSTICK_HIDAPI", OtherOn()); }
            public void Stop() { SDL_QuitSubSystem(InitGamepad); }
        }

        // SDL2: game controllers by device index (opened) and joystick instance id (kept); functions answer int (0 = success)
        sealed class Sdl2 : ISdl
        {
#if UNITY_STANDALONE_LINUX || UNITY_EDITOR_LINUX
            const string Lib = "libSDL2-2.0.so.0";
#elif UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
            const string Lib = "libSDL2-2.0.0.dylib";
#else
            const string Lib = "SDL2";
#endif
            const uint InitGameController = 0x2000;
            const int TypeXbox360 = 1, TypeXboxOne = 2, TypeVirtual = 6;
            [DllImport(Lib)] static extern int SDL_SetHint(string name, string value);
            [DllImport(Lib)] static extern int SDL_Init(uint flags);
            [DllImport(Lib)] static extern void SDL_QuitSubSystem(uint flags);
            [DllImport(Lib)] static extern IntPtr SDL_GetError();
            [DllImport(Lib)] static extern void SDL_GetVersion(out SdlVersion v);
            [DllImport(Lib)] static extern int SDL_GameControllerEventState(int state);
            [DllImport(Lib)] static extern int SDL_JoystickEventState(int state);
            [DllImport(Lib)] static extern void SDL_GameControllerUpdate();
            [DllImport(Lib)] static extern int SDL_NumJoysticks();
            [DllImport(Lib)] static extern int SDL_IsGameController(int index);
            [DllImport(Lib)] static extern int SDL_JoystickGetDeviceInstanceID(int index);
            [DllImport(Lib)] static extern int SDL_GameControllerTypeForIndex(int index);
            [DllImport(Lib)] static extern IntPtr SDL_GameControllerOpen(int index);
            [DllImport(Lib)] static extern void SDL_GameControllerClose(IntPtr pad);
            [DllImport(Lib)] static extern int SDL_GameControllerGetAttached(IntPtr pad);
            [DllImport(Lib)] static extern IntPtr SDL_GameControllerName(IntPtr pad);
            [DllImport(Lib)] static extern byte SDL_GameControllerGetButton(IntPtr pad, int button);
            [DllImport(Lib)] static extern short SDL_GameControllerGetAxis(IntPtr pad, int axis);
            [DllImport(Lib)] static extern int SDL_GameControllerHasRumble(IntPtr pad);
            [DllImport(Lib)] static extern int SDL_GameControllerRumble(IntPtr pad, ushort low, ushort high, uint ms);

            [StructLayout(LayoutKind.Sequential)]
            struct SdlVersion { public byte major, minor, patch; }

            readonly Dictionary<int, int> indexOf = new Dictionary<int, int>();    // instance id -> device index, at the last List

            public string Name { get { return "SDL2"; } }

            public bool Start(bool rumble, out string version, out string error)
            {
                version = error = null;
                // the newest call used here, SDL_GameControllerHasRumble, came in 2.0.18 (an older library would fail with
                // EntryPointNotFoundException once a pad opens): older ones are not used, the other input stays
                SDL_GetVersion(out SdlVersion linked);
                if (linked.major == 2 && linked.minor == 0 && linked.patch < 18)
                {
                    error = "SDL2 " + linked.major + "." + linked.minor + "." + linked.patch + " is older than 2.0.18";
                    return false;
                }
                CommonHints((n, v) => SDL_SetHint(n, v) != 0, rumble);
                SDL_SetHint("SDL_GAMECONTROLLER_USE_BUTTON_LABELS", "0");
                if (SDL_Init(InitGameController) != 0)
                {
                    error = Marshal.PtrToStringAnsi(SDL_GetError());
                    return false;
                }
                SDL_GameControllerEventState(0);
                SDL_JoystickEventState(0);
                SDL_GetVersion(out SdlVersion ver);
                version = ver.major + "." + ver.minor + "." + ver.patch;
                return true;
            }

            public void Update() { SDL_GameControllerUpdate(); }

            public void List(List<Found> into)
            {
                into.Clear();
                indexOf.Clear();
                int n = SDL_NumJoysticks();
                for (int i = 0; i < n; i++)
                {
                    if (SDL_IsGameController(i) == 0)
                        continue;
                    int id = SDL_JoystickGetDeviceInstanceID(i);
                    int type = SDL_GameControllerTypeForIndex(i);
                    indexOf[id] = i;
                    into.Add(new Found { id = id, isVirtual = type == TypeVirtual,
                        family = type == TypeXbox360 || type == TypeXboxOne ? PcPadFamily.Xbox : type == 3 || type == 4 || type == 7 ? PcPadFamily.PlayStation
                            : type == 5 || (type >= 11 && type <= 13) ? PcPadFamily.Nintendo : PcPadFamily.Unknown });   // (SDL_GameControllerType: PS3/PS4/PS5 3/4/7, Switch Pro 5, Joy-Cons 11-13)
                }
            }

            public IntPtr Open(int id) { return indexOf.TryGetValue(id, out int i) ? SDL_GameControllerOpen(i) : IntPtr.Zero; }
            public void Close(IntPtr pad) { SDL_GameControllerClose(pad); }
            public bool Attached(IntPtr pad) { return SDL_GameControllerGetAttached(pad) != 0; }
            public string PadName(IntPtr pad) { return Marshal.PtrToStringAnsi(SDL_GameControllerName(pad)); }
            public bool Button(IntPtr pad, int button) { return SDL_GameControllerGetButton(pad, button) != 0; }
            public short Axis(IntPtr pad, int axis) { return SDL_GameControllerGetAxis(pad, axis); }
            public bool HasRumble(IntPtr pad) { return SDL_GameControllerHasRumble(pad) != 0; }
            public void Rumble(IntPtr pad, ushort low, ushort high, uint ms) { SDL_GameControllerRumble(pad, low, high, ms); }
            public void TryAgain() { SDL_SetHint("SDL_JOYSTICK_HIDAPI", OtherOn()); }
            public void Stop() { SDL_QuitSubSystem(InitGameController); }
        }

        // ---- state ------------------------------------------------------------------------------------------------------------

        class Pad
        {
            public IntPtr handle;
            public int instance;
            public string name;
            public bool rumble;
            public bool used;               // it gave input (logged once)
            public float openedAt;
            public bool late;               // plugged in while the game ran
            public bool alive;              // something it reports has changed since it was opened
            public readonly short[] first = new short[6];
            public PcPadFamily family;
        }

        /// <summary>Tests: every connected pad with its raw sticks, triggers and pressed buttons as SDL has them now.</summary>
        public static string Raw()
        {
            if (!Start())
                return "SDL off";
            Refresh(true);                      // (a scripted run does not read the pads)
            var sb = new System.Text.StringBuilder(sdl.Name + ", " + pads.Count + " pads");
            foreach (var p in pads)
            {
                sb.Append("; ").Append(p.name).Append(" axes");
                for (int a = 0; a < 6; a++)
                    sb.Append(' ').Append(sdl.Axis(p.handle, a));
                sb.Append(" controls ").Append(Controls(p.handle).ToString("x"));
            }
            return sb.ToString();
        }

        static ISdl sdl;
        static int state;                 // 0 = not tried, 1 = running, -1 = off
        static readonly List<Pad> pads = new List<Pad>();
        static readonly List<Found> found = new List<Found>();
        static float nextScan;
        static int lastTick = -1;
        static bool rumbleOn;
        public static bool AllowVirtual;  // Steam Input's virtual pads (off: they mirror a real pad SDL already reads)
        static readonly float[] amp = new float[2];
        static readonly float[] sentAmp = new float[2];
        static float rumbleRenewAt;

        public static bool Running { get { return Start(); } }

        static bool Start()
        {
            if (state != 0)
                return state > 0;
            state = -1;
            string v = PcSettingsIni.Get("pad_native");
            if (v != null && v.Trim() == "0")
            {
                PcConfig.Log("hid: controllers through SDL off (settings.ini pad_native=0)");
                return false;
            }
            v = PcSettingsIni.Get("pad_rumble");
            rumbleOn = v == null || v.Trim() != "0";
            string tried = "";
            foreach (ISdl candidate in new ISdl[] { new Sdl3(), new Sdl2() })
            {
                try
                {
                    if (!candidate.Start(rumbleOn, out string version, out string error))
                    {
                        tried += candidate.Name + " did not start (" + error + "); ";
                        continue;
                    }
                    sdl = candidate;
                    settledAt = Time.unscaledTime + Settle;
                    PcConfig.Log("hid: " + sdl.Name + " " + version + " for game controllers (rumble " + (rumbleOn ? "on" : "off")
                        + "; settings.ini pad_native / pad_rumble = 0 turn them off)" + (tried.Length > 0 ? " - " + tried.TrimEnd(' ', ';') : ""));
                    state = 1;
                    return true;
                }
                catch (Exception e) when (e is DllNotFoundException || e is EntryPointNotFoundException)
                {
                    tried += "no " + candidate.Name + " (" + e.Message + "); ";
                }
            }
            PcConfig.Log("hid: " + tried.TrimEnd(' ', ';') + (Application.platform == RuntimePlatform.WindowsPlayer ? " - Xbox pads through XInput" : "")
                + " - PlayStation / Nintendo pads only through Steam Input / DS4Windows");
            return false;
        }

        // New controllers are opened (twice a second); gone ones closed.
        static void Scan()
        {
            sdl.List(found);
            foreach (var f in found)
            {
                if (pads.Exists(p => p.instance == f.id))
                    continue;
                if (f.isVirtual && !AllowVirtual)
                    continue;
                IntPtr h = sdl.Open(f.id);
                if (h == IntPtr.Zero)
                    continue;
                var pad = new Pad { handle = h, instance = f.id };
                pad.name = sdl.PadName(h) ?? "controller";
                pad.rumble = rumbleOn && sdl.HasRumble(h);
                pad.family = f.family != PcPadFamily.Unknown ? f.family : FamilyOfName(pad.name);
                pad.openedAt = Time.unscaledTime;
                pad.late = Time.unscaledTime > settledAt;
                for (int a = 0; a < 6; a++)
                    pad.first[a] = sdl.Axis(h, a);
                pads.Add(pad);
                connects++;
                PcConfig.Log("hid: " + pad.name + " connected (" + sdl.Name + (pad.rumble ? ", rumble" : "") + ")");
            }
        }

        static int connects;                            // pads connected since the start
        static float lastInput = float.NegativeInfinity;
        const float SilentFor = 2f;
        static float settledAt = float.PositiveInfinity;    // pads found after this were plugged in while the game ran
        const float Settle = 5f;                       // (a wireless pad answers a moment after SDL's start)

        // A controller plugged in that SDL missed: its nodes are there and nothing connected (PcPadNodes)
        internal static void LookAgain(PcPadWatch.Act act)
        {
            // A controller plugged in while the game runs can be connected and opened and still send nothing here, while the same one
            // there at the start works (a Steam Controller, 2026-12-23). One that has not sent a single changed number for a moment
            // gets what a start would give it: SDL's controller part from the beginning, once. (Pads that only report changes, an Xbox
            // pad nobody touches, get it too: they are not in use then.)
            if (act != PcPadWatch.Act.Restart && Time.unscaledTime - lastInput >= PcPadWatch.InUse
                && pads.Exists(p => p.late && !p.alive && Time.unscaledTime - p.openedAt >= SilentFor))
                act = PcPadWatch.Act.Restart;
            switch (act)
            {
                case PcPadWatch.Act.TryAgain:
                    PcConfig.Log("hid: a new device and no new controller: " + sdl.Name + " tries it again");
                    sdl.TryAgain();
                    break;
                case PcPadWatch.Act.Restart:
                    foreach (var p in pads)
                        sdl.Close(p.handle);
                    pads.Clear();
                    sdl.Stop();
                    if (!sdl.Start(rumbleOn, out _, out string error))
                    {
                        state = -1;
                        PcConfig.Log("hid: " + sdl.Name + " did not start again (" + error + ")");
                        return;
                    }
                    settledAt = Time.unscaledTime + Settle;
                    int before = connects;
                    sdl.Update();
                    Scan();
                    PcConfig.Log("hid: " + sdl.Name + "'s controller part started again for a device plugged in later: "
                        + (connects > before ? "controllers " + pads.Count : "no controller"));
                    break;
            }
        }

        // Once per frame: SDL's controller state, gone pads, (scan) new pads, rumble.
        static void Tick(bool scan)
        {
            int frame = Time.frameCount;
            if (frame == lastTick)
                return;
            lastTick = frame;
            Refresh(scan);
            if (scan)
                LookAgain(PcPadNodes.Look(Time.unscaledTime, connects, pads.Count > 0 ? lastInput : float.NegativeInfinity));
            UpdateRumble();
        }

        static void Refresh(bool scan)
        {
            sdl.Update();
            for (int i = pads.Count - 1; i >= 0; i--)
            {
                if (sdl.Attached(pads[i].handle))
                    continue;
                PcConfig.Log("hid: " + pads[i].name + " disconnected");
                sdl.Close(pads[i].handle);
                pads.RemoveAt(i);
                gone++;
            }
            if (scan)
                Scan();
        }

        /// <summary>Another number after ReadNow: a pad came or went, so a control that is up now may never have been let go.</summary>
        internal static int Changes => connects + gone;
        static int gone;

        /// <summary>Every pad's controls right now (PadControl bits, OR-ed), for a native dialog that holds the game's frame
        /// (PcSwkbdNative): Read answers once per frame, and no frame passes there. false = SDL is off.</summary>
        internal static bool ReadNow(bool scan, out int controls)
        {
            controls = 0;
            if (!Start())
                return false;
            Refresh(scan);
            foreach (var p in pads)
                controls |= Controls(p.handle);
            return true;
        }

        // Every pad's controls (PadControl bits, OR-ed) and the strongest of their sticks. false = SDL is off.
        public static bool Read(ref int controls, ref int lx, ref int ly, ref int rx, ref int ry)
        {
            if (!Start())
                return false;
            bool scan = Time.unscaledTime >= nextScan;
            if (scan)
                nextScan = Time.unscaledTime + 0.5f;
            Tick(scan);
            foreach (var p in pads)
            {
                int c = Controls(p.handle);
                if (!p.alive)
                {
                    p.alive = c != 0;
                    for (int a = 0; a < 6 && !p.alive; a++)
                        p.alive = sdl.Axis(p.handle, a) != p.first[a];
                }
                int plx = Axis(sdl.Axis(p.handle, AxLX)), ply = -Axis(sdl.Axis(p.handle, AxLY));
                int prx = Axis(sdl.Axis(p.handle, AxRX)), pry = -Axis(sdl.Axis(p.handle, AxRY));
                controls |= c;
                Stronger(ref lx, ref ly, plx, ply);
                Stronger(ref rx, ref ry, prx, pry);
                if (c != 0 || Busy(plx, ply) || Busy(prx, pry))
                {
                    if (!p.used)
                    {
                        p.used = true;
                        PcConfig.Log("hid: " + p.name + " gives input");
                    }
                    lastInput = Time.unscaledTime;
                    LastFamily = p.family;                 // (the button prompts follow the pad last used: PcButtonPrompts)
                    LastActiveFrame = Time.frameCount;
                }
            }
            return true;
        }

        /// <summary>The kind of the pad that gave input last (Unknown before any did); the button prompts follow it.</summary>
        public static PcPadFamily LastFamily { get; private set; }

        /// <summary>The frame a pad of SDL's last gave input (-1: never).</summary>
        public static int LastActiveFrame { get; private set; } = -1;

        /// <summary>The kind of the first connected pad (Unknown with none, or SDL off).</summary>
        public static PcPadFamily ConnectedFamily
        {
            get { return state > 0 && pads.Count > 0 ? pads[0].family : PcPadFamily.Unknown; }
        }

        static bool Busy(int x, int y) { return (long)x * x + (long)y * y > (long)StickMax * StickMax / 4; }

        /// <summary>A pad's kind from its name, when its driver does not say (SDL's "standard" pads, Unity's joysticks).</summary>
        public static PcPadFamily FamilyOfName(string name)
        {
            string n = (name ?? "").ToLowerInvariant();
            if (n.Contains("xbox") || n.Contains("x-box") || n.Contains("xinput"))
                return PcPadFamily.Xbox;
            if (n.Contains("playstation") || n.Contains("dualsense") || n.Contains("dualshock") || n.Contains("ps3") || n.Contains("ps4")
                || n.Contains("ps5") || n.Contains("sony") || n == "wireless controller")
                return PcPadFamily.PlayStation;
            if (n.Contains("nintendo") || n.Contains("switch") || n.Contains("pro controller") || n.Contains("joy-con") || n.Contains("gamecube"))
                return PcPadFamily.Nintendo;
            return PcPadFamily.Unknown;
        }

        static void Stronger(ref int x, ref int y, int nx, int ny)
        {
            if ((long)x * x + (long)y * y < (long)nx * nx + (long)ny * ny)
            {
                x = nx;
                y = ny;
            }
        }

        // SDL's standard layout as PadControl bits (Xbox names: A = bottom, B = right ...); the touchpad press is Back.
        static int Controls(IntPtr h)
        {
            int c = 0;
            if (sdl.Button(h, BtnA)) c |= 1 << (int)PadControl.A;
            if (sdl.Button(h, BtnB)) c |= 1 << (int)PadControl.B;
            if (sdl.Button(h, BtnX)) c |= 1 << (int)PadControl.X;
            if (sdl.Button(h, BtnY)) c |= 1 << (int)PadControl.Y;
            if (sdl.Button(h, BtnBack) || sdl.Button(h, BtnTouchpad)) c |= 1 << (int)PadControl.Back;
            if (sdl.Button(h, BtnStart)) c |= 1 << (int)PadControl.Start;
            if (sdl.Button(h, BtnLStick)) c |= 1 << (int)PadControl.LS;
            if (sdl.Button(h, BtnRStick)) c |= 1 << (int)PadControl.RS;
            if (sdl.Button(h, BtnLB)) c |= 1 << (int)PadControl.LB;
            if (sdl.Button(h, BtnRB)) c |= 1 << (int)PadControl.RB;
            if (sdl.Button(h, BtnUp)) c |= 1 << (int)PadControl.DpadUp;
            if (sdl.Button(h, BtnDown)) c |= 1 << (int)PadControl.DpadDown;
            if (sdl.Button(h, BtnLeft)) c |= 1 << (int)PadControl.DpadLeft;
            if (sdl.Button(h, BtnRight)) c |= 1 << (int)PadControl.DpadRight;
            if (sdl.Axis(h, AxLT) >= TriggerOn) c |= 1 << (int)PadControl.LT;
            if (sdl.Axis(h, AxRT) >= TriggerOn) c |= 1 << (int)PadControl.RT;
            return c;
        }

        // -32768..32767 -> the same dead zone and rescale as XInput's sticks (10 %).
        static int Axis(short raw)
        {
            float v = Mathf.Clamp(raw / (float)StickMax, -1f, 1f);
            float a = Mathf.Abs(v);
            if (a < StickDead)
                return 0;
            return (int)(Mathf.Sign(v) * (a - StickDead) / (1f - StickDead) * StickMax);
        }

        // ---- rumble ----------------------------------------------------------------------------------------------------------

        // The game's vibration for device 0 (left) / 1 (right): the stronger of its two amplitudes - the caller
        // (PcVibration, compiled with the game) passes max(amplitudeLow, amplitudeHigh): this file is in Lustre.Player, which never
        // references the game's types, and its P/Invokes are compiled ahead of time on the phones (the interpreter cannot marshal)
        public static void Vibrate(int device, float amplitude)
        {
            if (device < 0 || device > 1)
                return;
            float a = Mathf.Clamp01(amplitude);
            amp[device] = a < AmpFloor ? 0f : a;
        }

        // Sends the amplitudes when they change, and again every 0.15 s while on (SDL stops a rumble after its 250 ms).
        static void UpdateRumble()
        {
            if (!pads.Exists(p => p.rumble))
                return;
            bool on = amp[0] > 0f || amp[1] > 0f;
            if (amp[0] == sentAmp[0] && amp[1] == sentAmp[1] && (!on || Time.unscaledTime < rumbleRenewAt))
                return;
            sentAmp[0] = amp[0];
            sentAmp[1] = amp[1];
            rumbleRenewAt = Time.unscaledTime + RumbleRenew;
            foreach (var p in pads)
                if (p.rumble)
                    sdl.Rumble(p.handle, (ushort)(int)(amp[0] * 65535f), (ushort)(int)(amp[1] * 65535f), on ? RumbleMs : 0);
        }
    }
}
#endif
