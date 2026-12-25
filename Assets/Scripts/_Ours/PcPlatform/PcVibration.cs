#if !SWITCH
// PC platform layer: nn::hid vibration.
//
// The emulated Pro Controller accepts vibration and drops it (a keyboard has no motor), but every query answers as the console:
//   GetDeviceHandles - one handle for each motor of a controller style (VibrationMotorsOf): kind | npad id << 8 | motor << 16; stops unless
//                      count > 0 and exactly one style is asked for;
//   GetDeviceInfo    - Ryujinx IHidServer.GetVibrationDeviceInfo: a defined style index -> LinearResonantActuator, device index
//                      0 = Left, 1 = Right; an invalid npad id (InvalidNpadIdType) / device index > 1 (InvalidDeviceIndex) fails
//                      and the SDK aborts on it;
//   InitializeDevice - success, nothing to do;
//   SendValue        - Ryujinx SendVibrationValue -> Npads.UpdateRumbleQueue: the player's last value pair becomes (sent, neutral)
//                      or (neutral, sent) by device index, then the queue is drained by the input driver (here: dropped);
//   GetActualValue   - the last value of that player / device, the neutral value (0.01, 160, 0, 320) before any send;
//   IsPermitted      - true (IHidServer: _vibrationPermitted = true).
using System.Collections.Generic;
using nn.hid;

namespace PcPlatform
{
    public static class PcVibration
    {
        static readonly VibrationValue Neutral = new VibrationValue(0.01f, 160f, 0f, 320f);

        // PlayerId -> (Left, Right)
        static readonly Dictionary<int, VibrationValue[]> lastValues = new Dictionary<int, VibrationValue[]>();

        static int StyleIndex(VibrationDeviceHandle h) { return (int)(h._storage & 0xFF); }
        static int PlayerId(VibrationDeviceHandle h) { return (int)((h._storage >> 8) & 0xFF); }
        static int DeviceIdx(VibrationDeviceHandle h) { return (int)((h._storage >> 16) & 0xFF); }

        /// <summary>
        /// Lists the vibration motors of one controller, left before right, and returns how many handles were written:
        /// at most <paramref name="count"/>, and none for the styles that have no motors.
        /// A handle holds the style index in bits 0-7, the npad id in bits 8-15 and the device index in bits 16-23.
        /// </summary>
        public static int GetDeviceHandles(nn.hid.VibrationDeviceHandle[] pOutValues, int count, nn.hid.NpadId npadId,
            nn.hid.NpadStyle npadStyle)
        {
            if (count <= 0)
                throw new NnAbortException($"GetDeviceHandles: no room for a handle (count {count})");

            int id = (int)npadId;
            bool knownId = (id >= 0 && id <= 7) || id == 0x10 || id == 0x20;
            if (!knownId)
                throw new NnAbortException($"GetDeviceHandles: invalid npad id 0x{id:X}");

            var (styleIndex, firstDevice, motors) = VibrationMotorsOf((int)npadStyle);
            int written = System.Math.Min(motors, count);
            for (int i = 0; i < written; i++)
                pOutValues[i]._storage = (uint)(styleIndex | id << 8 | (firstDevice + i) << 16);
            return written;
        }

        /// <summary>
        /// The style index of a single npad style bit, its first device index (0 = left, 1 = right) and its number of motors.
        /// Everything that is not exactly one known bit aborts.
        /// </summary>
        private static (int styleIndex, int firstDevice, int motors) VibrationMotorsOf(int style)
        {
            switch (style)
            {
                case 0x1: return (0x03, 0, 2);          // FullKey
                case 0x2: return (0x04, 0, 2);          // Handheld
                case 0x4: return (0x05, 0, 2);          // JoyDual
                case 0x8: return (0x06, 0, 1);          // JoyLeft
                case 0x10: return (0x07, 1, 1);         // JoyRight
                case 0x20: return (0x08, 0, 1);
                case 0x100: return (0x04, 0, 2);
                case 0x400: return (0x0D, 0, 1);
                case 0x20000000: return (0x20, 0, 2);
                case 0x40000000: return (0x21, 0, 2);

                case 0x40:
                case 0x80:
                case 0x200:
                    return (0, 0, 0);                   // controllers without motors

                default:
                    throw new NnAbortException($"GetDeviceHandles: not a single known npad style: 0x{style:X}");
            }
        }


        public static void GetDeviceInfo(ref VibrationDeviceInfo pOutValue, VibrationDeviceHandle handle)
        {
            int player = PlayerId(handle);
            if (!((player >= 0 && player <= 7) || player == 0x20 || player == 0x10)) // HidUtils.IsValidNpadIdType
                throw new NnAbortException("nn::hid::GetVibrationDeviceInfo: InvalidNpadIdType (202-123)");
            int idx = DeviceIdx(handle);
            if (idx > 1)
                throw new NnAbortException("nn::hid::GetVibrationDeviceInfo: InvalidDeviceIndex (202-124)");
            int styleIndex = StyleIndex(handle);
            bool lra = (styleIndex >= 3 && styleIndex <= 7) || styleIndex == 32 || styleIndex == 33; // Enum.IsDefined(NpadStyleIndex)
            // style index 8 (Gc) = GcErm in Ryujinx, which this SDK's VibrationDeviceType does not name (value 2)
            pOutValue.deviceType = lra ? VibrationDeviceType.LinearResonantActuator : (styleIndex == 8 ? (VibrationDeviceType)2 : VibrationDeviceType.Unknown);
            pOutValue.position = lra ? (idx == 0 ? VibrationDevicePosition.Left : VibrationDevicePosition.Right) : VibrationDevicePosition.None;
        }

        public static void InitializeDevice(VibrationDeviceHandle handle) { }

        public static void SendValue(VibrationDeviceHandle handle, VibrationValue value)
        {
            VibrationValue[] pair = new VibrationValue[] { Neutral, Neutral };
            int idx = DeviceIdx(handle);
            if (idx <= 1)
                pair[idx] = value;
            lastValues[PlayerId(handle)] = pair;
            PcSdlPad.Vibrate(idx, UnityEngine.Mathf.Max(value.amplitudeLow, value.amplitudeHigh));   // uDPRE 0.5.11: the game's vibration drives the pads' motors (SDL3 / SDL2)
        }

        public static void GetActualValue(ref VibrationValue pOutValue, VibrationDeviceHandle handle)
        {
            VibrationValue[] pair;
            if (!lastValues.TryGetValue(PlayerId(handle), out pair))
            {
                pOutValue = Neutral;
                return;
            }
            pOutValue = DeviceIdx(handle) == 0 ? pair[0] : pair[1];
        }

        public static bool IsPermitted() { return true; }
    }
}
#endif
