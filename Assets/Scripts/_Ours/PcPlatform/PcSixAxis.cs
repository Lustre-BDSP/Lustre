#if !SWITCH
// PC platform layer: nn::hid six-axis sensor of the PC Pro Controller.
// The play-test reference (Ryujinx, keyboard-driven Pro Controller, no motion source) reports every sample with zero acceleration,
// angular velocity, angle AND a zero direction matrix, attribute IsConnected, and the sampling number counting up
// (NpadController.GetHLEMotionState / NpadDevices.SetSixAxisState). Fusion is off with parameters 0 / 0, the zero-drift mode is
// Standard, the sensor is at rest (IHidServer defaults).
using nn.hid;
using nn.util;

namespace PcPlatform
{
    public static class PcSixAxis
    {
        static bool fusionEnabled;
        static float revisePower, reviseRange;
        static GyroscopeZeroDriftMode driftMode = GyroscopeZeroDriftMode.Standard;
        static long samplingNumber;
        static int lastFrame = -1;

        // nn::hid::GetSixAxisSensorHandles: a fixed number of sensors per style (FullKey / JoyLeft / JoyRight 1, Handheld / JoyDual 2).
        // Handle = style index | npad id << 8 | device index << 16 (the console's TypeValue layout).
        public static int GetHandles(SixAxisSensorHandle[] handles, int count, NpadId id, NpadStyle style)
        {
            int styleIndex, n;
            switch (style)
            {
                case NpadStyle.FullKey: styleIndex = 3; n = 1; break;
                case NpadStyle.Handheld: styleIndex = 4; n = 2; break;
                case NpadStyle.JoyDual: styleIndex = 5; n = 2; break;
                case NpadStyle.JoyLeft: styleIndex = 6; n = 1; break;
                case NpadStyle.JoyRight: styleIndex = 7; n = 1; break;
                default: return 0;
            }
            n = System.Math.Min(n, System.Math.Min(count, handles.Length));
            for (int i = 0; i < n; i++)
                handles[i]._storage = styleIndex | ((int)id & 0xFF) << 8 | i << 16;
            return n;
        }

        static bool IsPcController(SixAxisSensorHandle handle)
        {
            return (handle._storage & 0xFF) == 3 && ((handle._storage >> 8) & 0xFF) == (int)NpadId.No1 && (handle._storage >> 16) == 0;
        }

        public static void GetState(ref SixAxisSensorState state, SixAxisSensorHandle handle)
        {
            int frame = UnityEngine.Time.frameCount;
            if (frame != lastFrame)
            {
                lastFrame = frame;
                samplingNumber++;
            }
            state = new SixAxisSensorState();
            state.samplingNumber = samplingNumber;
            if (IsPcController(handle))
                state.attributes = SixAxisSensorAttribute.IsConnected;
        }

        public static int GetStates(SixAxisSensorState[] states, int count, SixAxisSensorHandle handle)
        {
            int n = System.Math.Min(count, states.Length) > 0 ? 1 : 0;
            if (n == 1)
                GetState(ref states[0], handle);
            return n;
        }

        public static bool IsRest(SixAxisSensorHandle handle) { return true; }
        public static bool IsFusionEnabled() { return fusionEnabled; }
        public static void EnableFusion(bool enable) { fusionEnabled = enable; }
        public static void SetFusionParameters(float power, float range) { revisePower = power; reviseRange = range; }
        public static void GetFusionParameters(ref float power, ref float range) { power = revisePower; range = reviseRange; }
        public static void ResetFusionParameters() { revisePower = 0f; reviseRange = 0f; }
        public static void SetGyroscopeZeroDriftMode(GyroscopeZeroDriftMode mode) { driftMode = mode; }
        public static GyroscopeZeroDriftMode GetGyroscopeZeroDriftMode() { return driftMode; }

        /// <summary>
        /// The controller's orientation as a unit quaternion, from the rows of the sample's rotation matrix. The component of
        /// largest size is positive (the last one in the order x, y, z, w if several share it).
        /// (PC) There is no motion sensor: the matrix is all zero, which gives (0, 0, 0, 1).
        /// </summary>
        public static void Quaternion(ref nn.hid.SixAxisSensorState s, out float qx, out float qy, out float qz, out float qw)
        {
            var a = s.direction.x;
            var b = s.direction.y;
            var c = s.direction.z;
            double xx = a.x, yy = b.y, zz = c.z;

            // The matrix gives every product 4 * q[i] * q[j]. The squares add up to 4, so the largest is at least 1 and it is
            // safe to divide by: that keeps half turns (w = 0) as accurate as all others.
            double x2 = 1 + xx - yy - zz, y2 = 1 - xx + yy - zz, z2 = 1 - xx - yy + zz, w2 = 1 + xx + yy + zz;
            double xy = (double)a.y + b.x, xz = (double)a.z + c.x, yz = (double)b.z + c.y;
            double xw = (double)b.z - c.y, yw = (double)c.x - a.z, zw = (double)a.y - b.x;

            // The products with the largest component are the quaternion times a factor, which the normalisation removes.
            double x, y, z, w;
            if (w2 >= x2 && w2 >= y2 && w2 >= z2)
                (x, y, z, w) = (xw, yw, zw, w2);
            else if (z2 >= x2 && z2 >= y2)
                (x, y, z, w) = (xz, yz, z2, zw);
            else if (y2 >= x2)
                (x, y, z, w) = (xy, y2, yz, yw);
            else
                (x, y, z, w) = (x2, xy, xz, xw);

            double scale = 1 / System.Math.Sqrt(x * x + y * y + z * z + w * w);
            qx = (float)(x * scale);
            qy = (float)(y * scale);
            qz = (float)(z * scale);
            qw = (float)(w * scale);

            // Both signs mean the same rotation; settle it on the rounded results, where equal sizes really are equal.
            float largest = qx;
            if (System.Math.Abs(qy) >= System.Math.Abs(largest)) largest = qy;
            if (System.Math.Abs(qz) >= System.Math.Abs(largest)) largest = qz;
            if (System.Math.Abs(qw) >= System.Math.Abs(largest)) largest = qw;
            if (largest < 0)
                (qx, qy, qz, qw) = (0 - qx, 0 - qy, 0 - qz, 0 - qw);    // "0 -" makes no negative zeros
        }
    }
}
#endif
