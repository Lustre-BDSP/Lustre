// PC platform layer: the Z-A post chain option (a Lustre extension, off by default). At prepare it takes Legends Z-A's post
// programs and bokeh texture from the user's dump, picks each pass's program variation from the master light's Global record,
// and builds the constant block those programs read. NOT shipped code: the format readings, the variation rule and the block
// layout are documented findings; the code is ours. The shader converter (ParticleShaderWriter) compiles the programs, the
// runtime (PcZaPost) draws them.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcConvert
{
    internal static class ZaPostChain
    {
        // Files beside the Presentation pack's other resources.
        internal const string ProgramList = "zapost.programs", ConstantFile = "zapost.bin", BokehFile = "zapost_bokeh.rgba";
        internal static string Bank(string program) => "zapost_" + program + ".bnsh";
        internal static string Options(string program) => "zapost_" + program + ".trsha";
        const string ShaderFolder = "system_resource/gfx2/shader/NX64/env_ikkaku/system/post_effects_";
        internal const string BokehSource = "system_resource/gfx2/texture/default_bokeh.bntx";

        // vec4 rows of the constant block, up to the last one the programs read (0x11b0, TexMipBias).
        internal const int Rows = 0x11c;
        internal const int BlockBytes = Rows * 16;
        // The block is followed by one byte per row: bit c set when component c holds a defined value. The shader converter
        // refuses a program that reads anything else.
        internal const int FileBytes = BlockBytes + Rows;

        // Pass key, program, in the order the runtime draws them.
        internal static readonly (string Pass, string Program)[] Passes = {
            ("down0", "down_sample"), ("down", "down_sample"), ("blurx", "gaussian_blur"), ("blury", "gaussian_blur"),
            ("eye", "eye_adaptation"), ("bokeh", "lens_flares"), ("ghost", "lens_flares"), ("composite", "composite"),
            ("combine", "combine_lut"), ("tonemap", "tonemap"), ("fxaa", "fxaa"),
        };

        internal sealed class Light
        {
            readonly Dictionary<string, double[]> values;
            internal Light(IEnumerable<(string Name, double[] Values)> parameters) =>
                values = parameters.GroupBy(p => p.Name).ToDictionary(g => g.Key, g => g.First().Values);
            internal bool Has(string key) => values.ContainsKey(key);
            internal float Scalar(string key, float fallback) =>
                values.TryGetValue(key, out var v) && v.Length > 0 && double.IsFinite(v[0]) ? (float)v[0] : fallback;
            internal float[] Vector(string key) =>
                values.TryGetValue(key, out var v) && v.Length >= 4 ? v.Take(4).Select(x => (float)x).ToArray() : null;
        }

        /// <summary>What a Mega Presentation pack imported by an older importer lacks that prepare cannot add: both come from the
        /// user's Legends Z-A dump, which only the import reads (prepare has the BDSP dump alone), so the notice asks for the Z-A
        /// data to be imported again. Z-A's FXAA program (every import since it copies all the chain's programs, fxaa included,
        /// whatever the light record asks for) and the field-side finish after the Full scene (m_shinka_fin).</summary>
        internal static IEnumerable<string> ImportNotices(IEnumerable<string> mods)
        {
            foreach (string mod in mods)
            {
                string pack = Path.Combine(mod, "Mega", "Presentation");
                if (!File.Exists(Path.Combine(pack, ProgramList))) continue;        // no Z-A data in this pack
                var missing = new List<string>();
                if (!File.Exists(Path.Combine(pack, Bank("fxaa")))) missing.Add("Z-A's FXAA (Z-A post chain option)");
                if (!File.Exists(Path.Combine(pack, TrinityPresentation.Finale.Name + ".trtml")))
                    missing.Add("the field-side finish after the full Mega Evolution scene (" + TrinityPresentation.Finale.Name + ")");
                if (missing.Count > 0)
                    yield return Path.GetFileNameWithoutExtension(mod) + ": imported before " + string.Join(" and ", missing) +
                        "; import the Legends Z-A data again to add them (prepare cannot: they come from the Z-A dump)";
            }
        }

        internal static Light ReadGlobal(TrinityTable global) =>
            // The scalar and colour banks share key names but have different value widths. Reading
            // only scalars leaves the eight ghosts invisible even when the lens pass is enabled.
            new Light(global.Children(3).Select(k => (k.Text(0), k.Floats(1, 1)))
                .Concat(global.Children(4).Select(k => (k.Text(0), k.Floats(1, 4)))));

        internal static void Prepare(TrinityArchive source, TrinityTable global, string directory)
        {
            var light = ReadGlobal(global);
            var lines = new List<string>();
            var banks = new Dictionary<string, int>();
            foreach (string program in Passes.Select(p => p.Program).Distinct())
            {
                byte[] bank = source.Read(ShaderFolder + program + ".bnsh");
                byte[] options = source.Read(ShaderFolder + program + ".trsha");
                if (bank.Length < 136 || BitConverter.ToUInt32(bank, 0) != 0x48534e42 || BitConverter.ToInt32(bank, 28) != bank.Length)
                    throw new InvalidDataException("Invalid Z-A post program bank " + program);
                banks[program] = BitConverter.ToInt32(bank, 124);
                File.WriteAllBytes(Path.Combine(directory, Bank(program)), bank);
                File.WriteAllBytes(Path.Combine(directory, Options(program)), options);
            }
            bool lens = light.Scalar("PfxBloomEnable", 0) > 0 && light.Scalar("PfxLensFlareEnable", 0) > 0;
            // Z-A's FXAA pass runs after the tone mapping when the record's PfxAntiAliasingMode is 1 (FXAA; findings: the
            // anti-aliasing slot draws nothing for another mode).
            bool fxaa = (int)light.Scalar("PfxAntiAliasingMode", 0) == 1;
            foreach (var (pass, program) in Passes)
            {
                if ((!lens && pass is "bokeh" or "ghost") || (!fxaa && pass == "fxaa")) continue;
                var table = new TrinityTable(File.ReadAllBytes(Path.Combine(directory, Options(program))));
                int variation = Variation(OptionValues(table), Settings(pass, light), banks[program]);
                lines.Add(pass + " " + program + " " + variation);
            }
            File.WriteAllLines(Path.Combine(directory, ProgramList), lines);
            File.WriteAllBytes(Path.Combine(directory, ConstantFile), Block(light));
            var bokeh = new TrinityTexture(source.Read(BokehSource));
            if (bokeh.Width <= 0 || bokeh.Height <= 0 || bokeh.Pixels.Length != bokeh.Width * bokeh.Height * 4)
                throw new InvalidDataException("Invalid Z-A bokeh texture");
            using var output = new BinaryWriter(File.Create(Path.Combine(directory, BokehFile)));
            output.Write(bokeh.Width);
            output.Write(bokeh.Height);
            output.Write(bokeh.Pixels);
        }

        // The options of a .trsha in file order: each option's value ids in value order (an absent id is 0).
        internal static List<(string Name, int[] Ids)> OptionValues(TrinityTable table) =>
            table.Children(3).Select(o => (o.Text(0), o.Children(1).Select(v => v.Int(1)).ToArray())).ToList();

        // The bank holds one program per option combination: mixed radix over the options in file order, the first option the
        // lowest digit, each digit the POSITION of the chosen value (not its id).
        internal static int Variation(IReadOnlyList<(string Name, int[] Ids)> options, IReadOnlyDictionary<string, int> chosen, int count)
        {
            long index = 0, radix = 1;
            foreach (var (name, ids) in options)
            {
                int id = chosen.TryGetValue(name, out int value) ? value : 0;
                int position = Array.IndexOf(ids, id);
                if (position < 0 || ids.Length == 0)
                    throw new InvalidDataException($"Z-A post option {name} has no value {id}");
                index += position * radix;
                radix *= ids.Length;
            }
            foreach (string name in chosen.Keys)
                if (!options.Any(o => o.Name == name))
                    throw new InvalidDataException("Z-A post program has no option " + name);
            if (index >= count) throw new InvalidDataException($"Z-A post variation {index} past the bank's {count}");
            return (int)index;
        }

        // What the game sets per pass (the option setters read the light parameters; unset options stay 0). Features whose
        // inputs this chain does not draw (depth of field, displacement, distortion, feedback, colour grading, chromatic
        // aberration, film noise) must be off in the light record: the chain refuses to stand in for them. Light shafts need
        // the sky's own pass, which BDSP's battle has no counterpart of: that option stays off.
        internal static Dictionary<string, int> Settings(string pass, Light light)
        {
            int On(string key) => light.Scalar(key, 0) > 0 ? 1 : 0;
            void Off(params string[] keys)
            {
                foreach (string key in keys)
                    if (On(key) != 0) throw new InvalidDataException("The Z-A post chain does not draw " + key);
            }
            var s = new Dictionary<string, int>();
            switch (pass)
            {
                case "down0": s["EnableClamp"] = 1; break;
                case "down": s["EnableClamp"] = 0; break;
                case "blurx":
                case "blury":
                    s["PassType"] = pass == "blurx" ? 0 : 1;
                    if (pass == "blury")
                    {
                        s["CompositeBlur"] = light.Scalar("BlurRadius", 0) > 0 ? 1 : 0;
                        s["CompositeBloom"] = On("PfxBloomEnable");
                        if (s["CompositeBlur"] == 0 && s["CompositeBloom"] == 0)
                            throw new InvalidDataException("The Z-A vertical blur without a composite has no program");
                    }
                    s["BlurSampleQuality"] = (int)light.Scalar("BlurSampleQuality", 0);
                    s["BlurClampUV"] = On("BlurClampUV");
                    s["BlurClampColor"] = On("BlurClampColor");
                    break;
                case "bokeh": s["PassType"] = 0; break;
                case "ghost": s["PassType"] = 1; break;
                case "composite":
                    Off("DofEnable", "PfxDisplacementEnable", "PfxDistortionEnable", "PfxFeedbackEnable", "BlurClampUV");
                    s["EnableBloom"] = On("PfxBloomEnable");
                    s["EnableEyeAdaptation"] = On("PfxEyeAdaptationEnable");
                    break;
                case "fxaa":
                    // FxaaQuality takes the record's PfxFXAAQuality (value ids Low 0, Mid 1, High 2); ScreenCapture stays off
                    // (the variation for a screenshot capture)
                    s["FxaaQuality"] = (int)light.Scalar("PfxFXAAQuality", 0);
                    break;
                case "combine":
                case "tonemap":
                    Off("PfxCgEnabled");
                    s["TonemapMode"] = (int)light.Scalar("PfxTonemapMode", 0);
                    s["AcesCurveType"] = (int)light.Scalar("PfxAcesCurveType", 0);
                    if (pass == "tonemap") Off("PfxChromaticAberrationEnable", "PfxFilmNoiseEnable");
                    break;
            }
            return s;
        }

        // The constant block (the c3 buffer of every post program). Row 0 (target size) is the runtime's; everything else is
        // fixed for the light record. Unread fields and fields the chain leaves unbound stay 0 with their defined bit clear.
        internal static byte[] Block(Light light)
        {
            var block = new float[Rows * 4];
            var defined = new byte[Rows];
            void Set(int offset, params float[] values)
            {
                if ((offset & 3) != 0 || offset / 4 + values.Length > block.Length) throw new ArgumentOutOfRangeException(nameof(offset));
                for (int i = 0; i < values.Length; i++)
                {
                    if (!float.IsFinite(values[i])) throw new InvalidDataException($"Z-A post constant 0x{offset + 4 * i:x} is not finite");
                    block[offset / 4 + i] = values[i];
                    defined[(offset / 4 + i) / 4] |= (byte)(1 << ((offset / 4 + i) & 3));
                }
            }
            float S(string key, float fallback) => light.Scalar(key, fallback);
            float Clamp(string key, float fallback, float lo, float hi) => Math.Clamp(S(key, fallback), lo, hi);

            defined[0] = 15;                                     // target width, height, 1/width, 1/height: per frame
            Set(0x10, 1, 1, 1, 1);                               // render resolution / target (the port renders at target size)
            Set(0x20, 1, 1, 1, 1);                               // the previous frame's
            Set(0x30, 1, 1, 1, 1);                               // 3D / 2D resolution
            float[] m = ColorMatrix(Clamp("ContrastMid", .5f, 0, 1), Clamp("ContrastVol", 1, 0, 5), Clamp("CbCrScale", 1, 0, 2),
                Clamp("CbOffset", 0, -1, 1), Clamp("CrOffset", 0, -1, 1));
            Set(0x180, m);
            Set(0x1c0, S("IBLWeight", 1), S("Gamma", 1));
            float scale = S("TMScale", 1);
            Set(0x310, S("TMChangeSpeed", 0), S("TMMinBrightness", 0), S("TMMaxBrightness", 0), scale);
            // ScreenCircle packs the inner position in the inner colour's alpha lane,
            // while the outer colour retains its own blend weight.
            var inner = light.Vector("ScreenCircleInColor") ?? new float[4];
            var outer = light.Vector("ScreenCircleOutColor") ?? new float[4];
            Set(0x320, inner[0], inner[1], inner[2], S("ScreenCircleInPos", 0));
            Set(0x330, outer);
            Set(0x340, S("ScreenCircleOutPos", 0));
            float size = Clamp("PfxLensFlareBokehSize", 0, 0, 64);
            Set(0x350, size, size * size > 1 ? 1 / (size * size) : 1, Clamp("PfxLensFlareThreshold", 0, 0, 10));
            Set(0x360, 160, 90, 1f / 160, 1f / 90);              // LensFlareResolution: the 160x90 source at scale 1
            float intensity = Clamp("PfxLensFlareIntensity", 1, 0, 10);
            var tints = Enumerable.Range(0, 8).Select(i => light.Vector("PfxLensFlareTintColor" + i)).ToArray();
            var overall = light.Vector("PfxLensFlareTintOverall");
            if (overall == null && tints.Any(t => t != null))
                throw new InvalidDataException("Z-A lens flare tints without their overall tint");
            // Without tints in the record the ghost colours are 0 (the light reader leaves them unset).
            Set(0x380, overall == null ? new float[4] : new[] { overall[0], overall[1], overall[2], overall[3] * intensity });
            for (int i = 0; i < 8; i++) Set(0x390 + 16 * i, tints[i] ?? new float[4]);
            Set(0x410, Clamp("PfxBloomIntensity", 0, 0, 2), Clamp("PfxBloomThreshold", 0, 0, 10));
            Set(0x41c, S("PfxBloomIntensityMax", 0));
            // The colour-grading curve (combine_lut applies it when its enable, 0x58c, is set).
            float cgEnabled = S("PfxCgCurveEnabled", 0);
            var grading = Curve(S("PfxCgToeStrength", 0), S("PfxCgToeLength", 0), S("PfxCgShoulderStrength", 0),
                S("PfxCgShoulderLength", 0), S("PfxCgShoulderAngle", 0), S("PfxCgCurveGamma", 1), cgEnabled);
            if (grading.All(float.IsFinite)) Set(0x580, grading);
            else if (cgEnabled > 0) throw new InvalidDataException("Invalid Z-A colour-grading curve");
            else Set(0x58c, 0);
            Set(0x6b0, Clamp("BlurRadius", 0, 0, 15) * .5f, Clamp("BlurIntensity", 0, 0, 1));
            // The filmic curve block: the five PfxFilmic values for Aces/Filmic2, else the Hable curve of PfxToe*/PfxShoulder*
            // with the post exposure (natural log, 0x72c) in its row-0 slot. Left undefined when the record's values do not
            // make a curve (none of the chain's Global programs reads it then).
            if ((int)S("PfxTonemapMode", 0) == 3 && (int)S("PfxAcesCurveType", 0) == 1)
                Set(0x720, S("PfxFilmicSlope", 0), S("PfxFilmicToe", 0), S("PfxFilmicShoulder", 0), S("PfxFilmicBlackClip", 0),
                    S("PfxFilmicWhiteClip", 0));
            else
            {
                var tone = Curve(S("PfxToeStrength", 0), S("PfxToeLength", 0), S("PfxShoulderStrength", 0), S("PfxShoulderLength", 0),
                    S("PfxShoulderAngle", 0), S("PfxTonemapGamma", 1), S("PfxTonemapPostExposure", 0));
                if (tone.All(float.IsFinite)) Set(0x720, tone);
                else Set(0x72c, S("PfxTonemapPostExposure", 0));
            }
            Set(0x1108, scale <= 1e-4f ? 10000 : 1 / scale, S("TMScaleForEffect", 1));
            Set(0x11b0, S("TexMipBias", 0));

            var bytes = new byte[FileBytes];
            Buffer.BlockCopy(block, 0, bytes, 0, BlockBytes);
            defined.CopyTo(bytes, BlockBytes);
            return bytes;
        }

        // The BT.601 YCbCr adjustment (contrast about a mid level, chroma scale and offsets) as four column vectors: rgb' =
        // c0*r + c1*g + c2*b + c3. Neutral settings (mid .5, volume 1, scale 1, offsets 0) give the identity up to the
        // rounding of the four-digit coefficients.
        internal static float[] ColorMatrix(float mid, float volume, float chroma, float cb, float cr)
        {
            float[] y = { 1, 1, 1, 0 }, u = { 0, -.344f, 1.772f, 0 }, v = { 1.402f, -.714f, 0, 0 };
            var m = new float[16];
            for (int i = 0; i < 4; i++)
            {
                m[i] = y[i] * .299f * volume + u[i] * -.169f * chroma + v[i] * .5f * chroma;
                m[4 + i] = y[i] * .587f * volume + u[i] * -.331f * chroma + v[i] * -.419f * chroma;
                m[8 + i] = y[i] * .114f * volume + u[i] * .5f * chroma + v[i] * -.081f * chroma;
                m[12 + i] = y[i] * mid * (1 - volume) + u[i] * cb + v[i] * cr + (i == 3 ? 1 : 0);
            }
            return m;
        }

        // John Hable's piecewise power tone curve ("Filmic Tonemapping with Piecewise Power Curves", public reference code
        // CalcDirectParamsFromUser + CreateCurve), as the post block stores it: row 0 = 1/W, x0/W, x1/W, `extra`; then the toe,
        // linear and shoulder segments (offsetX, offsetY, scaleX, scaleY); then each segment's (lnA, B, 0, 0). Single precision
        // like the original. Z-A's variant differs from the reference in two places: the shoulder's linear-part length is
        // clamped to at most 0.99999 (so the linear part never vanishes), and the shoulder segment's x offset is the
        // gamma-corrected overshoot (1 + oy)^g with the y offset 1 + oy (the reference: 1 + ox/W and (1 + oy)^g). The
        // parameters keep Z-A's names: ShoulderStrength is the reference's shoulder length (0..1), ShoulderLength its strength
        // in F stops.
        internal static float[] Curve(float toeStrength, float toeLength, float shoulderStrength, float shoulderLength,
            float angle, float gamma, float extra)
        {
            // direct parameters
            float x0 = MathF.Pow(toeLength, 2.2f) * .5f;
            float y0 = (1 - toeStrength) * x0;
            float remaining = 1 - y0;
            float linear = 1 - MathF.Min(MathF.Max(shoulderStrength, 1e-5f), .99999f);
            float offset = linear * remaining;
            float x1 = x0 + offset, y1 = y0 + offset;
            float w = MathF.Pow(2, shoulderLength) - 1 + x0 + remaining;
            float overshootY = .5f * angle * shoulderLength;

            // curve
            float x0n = x0 / w, x1n = x1 / w;
            float m = x1n - x0n != 0 ? (y1 - y0) / (x1n - x0n) : 1;
            float b = y0 - x0n * m;
            float Slope(float x) => gamma * m * MathF.Pow(m * x + b, gamma - 1);
            float toeM = Slope(x0n), shoulderM = Slope(x1n);
            float y0g = MathF.Max(1e-5f, MathF.Pow(y0, gamma)), y1g = MathF.Max(1e-5f, MathF.Pow(y1, gamma));
            (float lnA, float B) Solve(float x, float y, float slope)
            {
                float bb = slope * x / y;
                return (MathF.Log(y) - bb * MathF.Log(x), bb);
            }
            var toe = Solve(x0n, y0g, toeM);
            var mid = (gamma * MathF.Log(m), gamma);
            float top = 1 + overshootY, right = MathF.Pow(top, gamma);
            var shoulder = Solve(right - x1n, top - y1g, shoulderM);
            float[] segments = {
                0, 0, 1, 1,
                -(b / m), 0, 1, 1,
                right, top, -1, -1,
            };
            // normalise: the curve reaches 1 at x = W
            float end = right - 1;
            float atEnd = end > 0 ? MathF.Exp(shoulder.lnA + shoulder.B * MathF.Log(end)) : 0;
            float inverse = 1 / (atEnd * -1 + top);
            for (int s = 0; s < 3; s++)
            {
                segments[4 * s + 1] *= inverse;
                segments[4 * s + 3] *= inverse;
            }
            var result = new List<float> { 1 / w, x0n, x1n, extra };
            result.AddRange(segments);
            foreach (var (lnA, bb) in new[] { toe, mid, shoulder }) result.AddRange(new[] { lnA, bb, 0, 0 });
            return result.ToArray();
        }

        // Evaluates a stored curve at x (synthetic checks).
        internal static float Evaluate(float[] curve, float x)
        {
            float xn = x * curve[0];
            int s = xn < curve[1] ? 0 : xn < curve[2] ? 1 : 2;
            float ox = curve[4 + 4 * s], oy = curve[5 + 4 * s], sx = curve[6 + 4 * s], sy = curve[7 + 4 * s];
            float lnA = curve[16 + 4 * s], b = curve[17 + 4 * s];
            float t = (xn - ox) * sx;
            float y = t > 0 ? MathF.Exp(lnA + b * MathF.Log(t)) : 0;
            return y * sy + oy;
        }
    }
}
