#if !SWITCH
// PC platform layer: the moving sun. NOT shipped code; a Lustre extension (option "daylight", off = the game's own light).
//
// The game has five sets of light values per place (EnvironmentSettings: morning, day, evening, night, midnight), each with one direction,
// and goes from one to the next in ten minutes. Here the sun goes round all day through those same five directions - in the order of the day
// they are one full turn: from the east over the south to the west, then the moon - and the colours change slowly. The sun
// also comes down low at its rise and set, which no set of the game has; the shadows are faint while it changes places with the moon there.
// No other value is added: a place's own sets decide its look, and a place whose sets share one direction (inside) keeps it.
//
// Where: the callback EnvironmentController has before it hands its values to the shaders, only for the place's own light (not in a
// cut-in, at a fixed time or for a sequence's light). A battle keeps the hour it began at. The sky's colours and the lamps and windows
// (EmissionColorChanger) come through the edit layer (m247); each lamp has its own minute.
using System;
using UnityEngine;
using Set = EnvironmentSettings;

namespace PcPlatform
{
    [DefaultExecutionOrder(4000)]
    public sealed class PcDaylight : MonoBehaviour
    {
        public const string Option = "daylight";
        static PcDaylight instance;
        public static bool On { get; private set; }

        // The hours at which one set alone is shown; between them it goes over to the next. The middle of each change is near the hour at
        // which the game itself changes (4, 10, 17, 20, 2).
        static readonly (float from, float to, PeriodOfDay period)[] Alone =
        {
            (2.4f, 3.4f, PeriodOfDay.Midnight), (6f, 9f, PeriodOfDay.Morning), (11f, 15.5f, PeriodOfDay.Daytime),
            (17.8f, 18.9f, PeriodOfDay.Evening), (21f, 25.6f, PeriodOfDay.Night),
        };
        // The hour at which the light stands where the set has it, in the order midnight, morning, day, evening, night.
        static readonly float[] Stands = { 3f, 8f, 13f, 18f, 23f };
        const float Rise = 5.4f, Fall = 19.7f, Low = 24f;
        static readonly PeriodOfDay[] Order = { PeriodOfDay.Midnight, PeriodOfDay.Morning, PeriodOfDay.Daytime, PeriodOfDay.Evening, PeriodOfDay.Night };
        // The game's own hours: when each of its periods begins.
        static readonly (float hour, PeriodOfDay period)[] Begins =
        {
            (2f, PeriodOfDay.Midnight), (4f, PeriodOfDay.Morning), (10f, PeriodOfDay.Daytime), (17f, PeriodOfDay.Evening), (20f, PeriodOfDay.Night),
        };

        static EnvironmentController watched;
        static Light sun;
        static float sunShadow = 1f;
        static float battleHour = -1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install() { Reload(); }

        /// <summary>The option changed (PcGameOptions.Set).</summary>
        public static void Reload()
        {
            bool on = false;
            try { on = PcGameOptions.On(Option); } catch (Exception) { }
            On = on;
            if (on && instance == null)
            {
                var go = new GameObject("PcDaylight") { hideFlags = HideFlags.HideInHierarchy };
                DontDestroyOnLoad(go);
                instance = go.AddComponent<PcDaylight>();
            }
            if (instance == null) return;
            instance.enabled = on;
            if (!on) Leave();
        }

        static void Leave()
        {
            if (watched != null) watched.callback -= Light;
            if (sun != null) sun.shadowStrength = sunShadow;
            watched = null;
            sun = null;
        }

        void Update()
        {
            var env = EnvironmentController.global;
            if (env == watched) return;
            Leave();
            if (env == null) return;
            watched = env;
            sun = env.GetComponent<Light>();
            if (sun != null) sunShadow = sun.shadowStrength;
            env.callback += Light;
        }

        // ---- the hour

        /// <summary>Which two sets are shown at an hour, and how much of the second.</summary>
        internal static (PeriodOfDay a, PeriodOfDay b, float weight) Mix(float hour)
        {
            if (hour < Alone[0].from) hour += 24f;
            for (int i = 0; i < Alone.Length; i++)
            {
                var next = Alone[(i + 1) % Alone.Length];
                float until = next.from + (i == Alone.Length - 1 ? 24f : 0f);
                if (hour >= until) continue;
                float x = Mathf.Clamp01((hour - Alone[i].to) / (until - Alone[i].to));
                return (Alone[i].period, next.period, x * x * (3f - 2f * x));
            }
            return (Alone[0].period, Alone[1].period, 0f);
        }

        // a curve through points that never swings past them (Fritsch-Carlson), once round in 24 hours
        static float Curve(float[] at, float[] value, float round, float hour)
        {
            int n = at.Length;
            while (hour < at[0]) hour += 24f;
            int i = n - 1;
            while (at[i] > hour) i--;
            float X(int k) { return at[(k % n + n) % n] + 24f * Mathf.Floor((float)k / n); }
            float Y(int k) { return value[(k % n + n) % n] + round * Mathf.Floor((float)k / n); }
            float D(int k) { return (Y(k + 1) - Y(k)) / (X(k + 1) - X(k)); }
            float M(int k)
            {
                float before = D(k - 1), after = D(k);
                if (before * after <= 0f) return 0f;
                float l = X(k) - X(k - 1), r = X(k + 1) - X(k);
                return 3f * (l + r) / ((2f * r + l) / before + (r + 2f * l) / after);
            }
            float h = X(i + 1) - X(i), t = (hour - X(i)) / h, u = t * t, w = u * t;
            return (2f * w - 3f * u + 1f) * Y(i) + (w - 2f * u + t) * h * M(i) + (3f * u - 2f * w) * Y(i + 1) + (w - u) * h * M(i + 1);
        }

        static readonly float[] yaws = new float[5];
        static readonly float[] pitches = new float[7], pitchAt = { 3f, Rise, 8f, 13f, 18f, Fall, 23f };

        /// <summary>Pitch and yaw of the light at an hour; false: this place has one direction all day.</summary>
        internal static bool Direction(Set light, float hour, bool low, out Vector2 pitchYaw)
        {
            pitchYaw = default;
            var first = light[Order[0]];
            bool moves = false;
            for (int i = 0; i < 5; i++)
            {
                var p = light[Order[i]];
                moves |= Mathf.Abs(Mathf.DeltaAngle(p.LightYaw, first.LightYaw)) > 1f || Mathf.Abs(p.LightPitch - first.LightPitch) > 1f;
                yaws[i] = i == 0 ? p.LightYaw : yaws[i - 1] + Mathf.DeltaAngle(yaws[i - 1], p.LightYaw);
            }
            if (!moves) return false;
            float round = yaws[4] + Mathf.DeltaAngle(yaws[4], yaws[0]) - yaws[0];
            float P(PeriodOfDay period) { return light[period].LightPitch; }
            float Lowest(PeriodOfDay a, PeriodOfDay b) { float m = Mathf.Min(P(a), P(b)); return low ? Mathf.Min(m, Low) : m; }
            pitches[0] = P(PeriodOfDay.Midnight);
            pitches[1] = Lowest(PeriodOfDay.Midnight, PeriodOfDay.Morning);
            pitches[2] = P(PeriodOfDay.Morning);
            pitches[3] = P(PeriodOfDay.Daytime);
            pitches[4] = P(PeriodOfDay.Evening);
            pitches[5] = Lowest(PeriodOfDay.Evening, PeriodOfDay.Night);
            pitches[6] = P(PeriodOfDay.Night);
            pitchYaw = new Vector2(Curve(pitchAt, pitches, 0f, hour), Mathf.Repeat(Curve(Stands, yaws, round, hour) + 180f, 360f) - 180f);
            return true;
        }

        // how strong the shadows are: faint around the minute the sun and the moon change places
        static float Shadows(float hour)
        {
            // (the low moon's long shadows on dark ground stand out more than the sun's: they take longer to come and go)
            float rise = hour - Rise, fall = Fall - hour;
            float day = Mathf.Min(rise, fall) / .7f, night = Mathf.Max(-rise, -fall) / 1.6f;
            return Mathf.Lerp(.25f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.Max(day, night)));
        }

        // ---- the place's light (EnvironmentController.callback)

        static void Light(EnvironmentController env, float deltaTime)
        {
            try
            {
                if (sun != null) sun.shadowStrength = sunShadow;
                var connector = GameManager.connector;
                var light = env.latestSettings;
                if (connector == null || light == null || light != connector.renderSettings || !connector.IsEnableUpdate) return;
                bool battle = connector.sceneID == SceneID.Battle;
                if (!battle) battleHour = -1f;
                float hour = GameManager.elapsedTimeOfDay;
                if (battle)
                {
                    if (battleHour < 0f) battleHour = hour;
                    hour = battleHour;
                }
                else if (connector.sceneID != SceneID.Field || PlayerWork.zoneID == ZoneID.UNKNOWN || GameManager.mapInfo[(int)PlayerWork.zoneID].FixedTime
                    || env.periodOfDay != GameManager.currentPeriodOfDay) return;          // (a cut-in has the day's light)
                var (a, b, weight) = Mix(hour);
                // the game's own way to set a mixture; the period and the windows' threshold are the hour's, as it set them
                var period = env.periodOfDay;
                float threshold = env._EmissionThreshold;
                env.SetLight(light, a, 0f, weight);
                env.periodOfDay = period;
                env._EmissionThreshold = threshold;
                Grade(light[a], light[b], weight);
                if (Direction(light, hour, !battle, out var at))
                {
                    env.parameters.PitchYaw = at;
                    if (sun != null) sun.shadowStrength = sunShadow * Shadows(hour);
                }
            }
            catch (Exception e)
            {
                PcConfig.Log("daylight: " + e);
                env.callback -= Light;
            }
        }

        // The game fades the first colour table out and has the second one only once the change is over: too short to be seen in its ten minutes.
        static void Grade(Set.Parameters a, Set.Parameters b, float weight)
        {
            if (weight < .0001f || weight > .9999f || !a.ColorGradingEnable || !b.ColorGradingEnable) return;
            SmartPoint.Rendering.Fxaa.SetColorGrading(a.ColorGradingLookup, Mathf.Lerp(a.ColorGradingInfluence, b.ColorGradingInfluence, weight), b.ColorGradingLookup, weight);
        }

        // ---- the sky's colours (SkyColorSettings.OnUpdate, after the game set those of the period)

        static MaterialPropertyBlock block;
        static readonly int Upper = Shader.PropertyToID("_UpperColor"), Lower = Shader.PropertyToID("_LowerColor"), Stars = Shader.PropertyToID("_StarlightPower"),
            Scenery = Shader.PropertyToID("_SceneryColor"), Cloud = Shader.PropertyToID("_CloudColor"), Shade = Shader.PropertyToID("_ShadowColor");

        // (the game multiplies green twice with the strength and blue never: its skies are made for that)
        static Color Strong(Color c, float strength) { return new Color(c.r * strength, c.g * strength * strength, c.b, c.a); }

        public static void Sky(SkyColorSettings sky)
        {
            if (!On || sky._renderer == null || GameManager.connector == null || GameManager.connector.sceneID == SceneID.Battle) return;
            var sets = sky.GetProperties(sky.CurrentWeather);
            var (a, b, weight) = Mix(GameManager.elapsedTimeOfDay);
            SkyColorSettings.Property from = sets[(int)a], to = sets[(int)b];
            block ??= new MaterialPropertyBlock();
            sky._renderer.GetPropertyBlock(block);
            block.SetColor(Upper, Color.Lerp(Strong(from.upperColor, from.upperIntensity), Strong(to.upperColor, to.upperIntensity), weight));
            block.SetColor(Lower, Color.Lerp(Strong(from.lowerColor, from.lowerIntensity), Strong(to.lowerColor, to.lowerIntensity), weight));
            block.SetFloat(Stars, Mathf.Lerp(from.starlightPower, to.starlightPower, weight));
            block.SetColor(Scenery, Color.Lerp(from.sceneryColor, to.sceneryColor, weight));
            block.SetColor(Cloud, Color.Lerp(from.cloudColor, to.cloudColor, weight));
            block.SetColor(Shade, Color.Lerp(from.shadowColor, to.shadowColor, weight));
            sky._renderer.SetPropertyBlock(block);
        }

        // ---- lamps and windows (EmissionColorChanger.Update): each at its own minute around the game's hour

        const float Spread = .45f, Glow = .05f;         // hours: earliest / latest, how long one takes

        /// <summary>The colour and strength a lamp has now.</summary>
        public static (Color color, float intensity) Lamp(EmissionColorChanger lamp)
        {
            var at = lamp.transform.position;
            uint x = unchecked((uint)Mathf.RoundToInt(at.x * 8f) * 73856093u ^ (uint)Mathf.RoundToInt(at.y * 8f) * 19349663u ^ (uint)Mathf.RoundToInt(at.z * 8f) * 83492791u ^ (uint)lamp._materialIndex * 2654435761u);
            x = unchecked((x ^ x >> 16) * 0x7feb352du);
            float own = ((x ^ x >> 15) % 1000u / 999f * 2f - 1f) * Spread;
            float hour = Mathf.Repeat(GameManager.elapsedTimeOfDay - own, 24f);
            int now = Begins.Length - 1;
            while (now > 0 && Begins[now].hour > hour) now--;
            if (hour < Begins[0].hour) { now = Begins.Length - 1; hour += 24f; }
            var after = lamp[Begins[now].period];
            float done = Mathf.Clamp01((hour - Begins[now].hour) / Glow);
            if (done >= 1f) return (after.color, after.intensity);
            var before = lamp[Begins[(now + Begins.Length - 1) % Begins.Length].period];
            return (Color.Lerp(before.color, after.color, done), Mathf.Lerp(before.intensity, after.intensity, done));
        }
    }
}
#endif
