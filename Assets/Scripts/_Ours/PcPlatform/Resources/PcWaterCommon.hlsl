// PcWaterCommon.hlsl - shared code of Hidden/Lustre/WaterBump, WaterFlow and WaterGrab (clean-room).
// Implements a written specification of the water options.
// Plain HLSL, no URP includes: Unity's built-in values are declared here by name (URP sets them).

#ifndef PC_WATER_COMMON_INCLUDED
#define PC_WATER_COMMON_INCLUDED

// ---------------------------------------------------------------- Unity built-ins (by name)
float4x4 unity_ObjectToWorld;
float4x4 unity_WorldToObject;
float4x4 unity_MatrixV;
float4x4 unity_MatrixVP;
float3   _WorldSpaceCameraPos;
float4   _ProjectionParams;      // x = +1 / -1 (flipped projection), z = far plane
float4   _ZBufferParams;
float4   _Time;                  // y = seconds
float4   _ScreenParams;          // xy = target size in pixels
float4   unity_WorldTransformParams;

// ---------------------------------------------------------------- port globals
float  _PcMipBias;
float4 _WorldSpaceLightPos0;     // xyz = direction towards the main light
float4 _LightColor0;             // rgb = colour x intensity, w = intensity
float4 _ReflectorColor;          // the environment's reflector / ambient sky tint

sampler2D _CameraOpaqueTexture;
sampler2D _CameraDepthTexture;
sampler2D _OpaqueDepthTexture;

// ---------------------------------------------------------------- PcWater globals (ours)
float     _PcWaterReflOn;
sampler2D _PcWaterReflTex;
float4    _PcWaterReflPlane;     // x = plane height, y = distortion, z = flip v, w = unused
float     _PcWaterEnhanced;
float4    _PcWaterLook;          // x = foam width, y = foam strength, z = refraction strength, w = glint strength
float4    _PcWaterAbsorb;        // rgb = absorption per _TransDistance of thickness, w = overall strength
float     _PcWaterReflStyle;     // 0 = Subtle, 1 = Clear; read only while _PcWaterReflOn = 1
float4    _PcWaterReflSize;      // reflection texture (1/w, 1/h, w, h); set while _PcWaterReflOn = 1

static const float kPcShoreRingRadius = 0.015;   // shore ring for the foam gate: 1.5% of the screen height

// ---------------------------------------------------------------- small helpers
float4 PcTex(sampler2D s, float2 uv)
{
    return tex2Dbias(s, float4(uv, 0, _PcMipBias));
}

float PcMax3(float3 c)
{
    return max(c.x, max(c.y, c.z));
}

float PcLuma(float3 c)
{
    return dot(c, float3(0.299, 0.587, 0.114));
}

float3 PcSafeNormalize(float3 v, float3 fallback)
{
    float l2 = dot(v, v);
    return l2 > 1e-12 ? v * rsqrt(l2) : fallback;
}

// Main light colour without its intensity (rgb / w). Intensity 0 (night, indoors) -> the raw rgb, never NaN / inf.
float3 PcLightColour()
{
    return _LightColor0.w > 1e-5 ? _LightColor0.rgb / _LightColor0.w : _LightColor0.rgb;
}

float3 PcLightDir()
{
    return PcSafeNormalize(_WorldSpaceLightPos0.xyz, float3(0, 1, 0));
}

// ---------------------------------------------------------------- vertex helpers
struct PcWaterPos
{
    float4 clipPos;
    float3 worldPos;
    float4 screenPos;   // xy / w = screen UV
    float  eyeDepth;    // view-space distance along the view axis (positive)
};

PcWaterPos PcWaterTransform(float4 objectPos)
{
    PcWaterPos o;
    float4 world = mul(unity_ObjectToWorld, float4(objectPos.xyz, 1.0));
    o.worldPos = world.xyz;
    o.clipPos = mul(unity_MatrixVP, world);
    o.eyeDepth = -mul(unity_MatrixV, world).z;
    float4 c = o.clipPos;
    o.screenPos = float4(0.5 * (c.xy * float2(1.0, _ProjectionParams.x) + c.w), c.zw);
    return o;
}

// ---------------------------------------------------------------- thickness / density / Fresnel
float PcEyeDepthFromDevice(float z)
{
    return 1.0 / (z * _ZBufferParams.z + _ZBufferParams.w);
}

// Water thickness behind the pixel: scene eye depth - surface eye depth, >= 0.
// isFar = 1 where the scene depth is the far plane (nothing behind the water).
float PcThickness(float rawSceneDepth, float surfaceEyeDepth, out float isFar)
{
    float sceneEye = PcEyeDepthFromDevice(rawSceneDepth);
    isFar = sceneEye >= _ProjectionParams.z * 0.999 ? 1.0 : 0.0;
    return max(sceneEye - surfaceEyeDepth, 0.0);
}

// Density without the final cap: only the thickness-ratio term is capped at 1, the _MaxDensity multiply comes after.
// WaterGrab uses this as is (its _MaxDensity is a plain Float, shipped up to 4).
float PcDensityUncapped(float thickness, float transDistance, float densityExponential, float maxDensity)
{
    float ratio = thickness / max(transDistance, 1e-5);
    float d = ratio > 0.0 ? pow(ratio, densityExponential) : 0.0;   // waterline clear for every exponent
    return min(d, 1.0) * maxDensity;
}

// Density capped to 0..1 (the two blended families: their _MaxDensity is a 0..1 range).
float PcDensity(float thickness, float transDistance, float densityExponential, float maxDensity)
{
    return saturate(PcDensityUncapped(thickness, transDistance, densityExponential, maxDensity));
}

// The water surface's own depth-buffer value in the port's reversed-depth encoding: 1 at the near plane, 0 at the far
// plane, about near / eyeDepth in between. Computed from the surface eye depth and the clip planes (_ProjectionParams.yz).
float PcSurfaceReversedDepth(float surfaceEyeDepth)
{
    float nearP = _ProjectionParams.y;
    float farP = _ProjectionParams.z;
    return saturate(nearP * (farP - surfaceEyeDepth) / (max(surfaceEyeDepth, 1e-5) * max(farP - nearP, 1e-5)));
}

// Schlick-style: _Reflectivity head-on, 1 at grazing, _FresnelPower sharpens the rise.
// viewDir = camera to point (unit), n = surface normal (unit).
float PcFresnel(float3 viewDir, float3 n, float reflectivity, float fresnelPower)
{
    float cosTheta = saturate(dot(n, -viewDir));
    return saturate(reflectivity + (1.0 - reflectivity) * pow(1.0 - cosTheta, fresnelPower));
}

// ---------------------------------------------------------------- flow map phases
// Two saw-tooth phases half a cycle apart; triangle weights (0 at a reset, 1 mid-cycle) that sum to 1.
struct PcFlowPhases
{
    float progA, progB;   // 0..1 saw-tooth per phase
    float cycleA, cycleB; // completed cycles (for the per-cycle jump)
    float wA, wB;         // triangle weights
};

PcFlowPhases PcFlowTimers(float t)
{
    PcFlowPhases p;
    float tB = t + 0.5;
    p.progA = frac(t);
    p.progB = frac(tB);
    p.cycleA = t - p.progA;
    p.cycleB = tB - p.progB - 0.5;   // the half-cycle-shifted phase counts its jumps half a cycle behind
    p.wA = 1.0 - abs(1.0 - 2.0 * p.progA);
    p.wB = 1.0 - abs(1.0 - 2.0 * p.progB);
    return p;
}

// ---------------------------------------------------------------- planar reflection
// Returns the reflection colour (rgb) and its weight (a) = coverage x height weight x edge fade.
// Call only inside a uniform `_PcWaterReflOn > 0.5` branch: it samples _PcWaterReflTex.
float4 PcPlanarReflection(float2 screenUV, float3 worldPos, float3 normalForDistortion)
{
    float h = abs(worldPos.y - _PcWaterReflPlane.x);
    float heightW = saturate((0.25 - h) / 0.20);           // 1 within 0.05, 0 at 0.25

    float2 uv = screenUV + normalForDistortion.xz * _PcWaterReflPlane.y;
    float2 edge = min(uv, 1.0 - uv);
    float edgeW = saturate(min(edge.x, edge.y) / 0.03);  // soft fade over the last 3% of the screen

    uv = saturate(uv);
    if (_PcWaterReflPlane.z > 0.5)
        uv.y = 1.0 - uv.y;

    float3 refl = max(PcTex(_PcWaterReflTex, uv).rgb, 0.0);
    float coverage = saturate(PcMax3(refl) * 1000.0);    // pure black = mirrored view saw nothing; full from 0.001 linear
    return float4(refl, coverage * heightW * edgeW);
}

// ------------------------------------------------------------- Water Reflections "Clear"
// A stylised reflection layer drawn OVER the water's own final result (Original or Realistic, Subtle reflection included),
// meant to be seen from the steep field camera. Only where the planar reflection saw geometry and the pixel is on the
// mirror plane; open sky adds nothing. Soft and wavy: opacity k = kPcClearOpacity x blurred coverage x height
// weight x the 3% edge fade x shore fade (0 at the waterline, 1 at 1 x the foam band) x length fade (1 at the reflection's
// start below the shore, kPcClearFadeTo after the run taps' span), never below the Subtle share. Colour = the blurred
// planar sample (blur radius growing with the run), x 0.85, each channel limited to 1, then lifted kPcClearLift towards
// the water's own colour (in the "over" functions).
// The sample wobbles sideways (animated wave + the surface ripple), growing with the run so the base
// stays anchored at the shore. No own lighting (the texture is the lit scene).

static const float kPcClearOpacity    = 0.50;   // tuned by eye: 0.30 is too faint
static const float kPcClearRipple     = 1.5;    // vertical ripple x _PcWaterReflPlane.y
static const float kPcClearDim        = 0.85;   // brightness of the reflected colour
static const float kPcClearShoreBands = 1.0;    // shore fade full at this x _PcWaterLook.x of thickness (at 3 x the
                                                // shallow marsh never gets past it)
static const float kPcClearLift       = 0.12;   // reflected colour mixed this far towards the water's colour
static const float kPcClearRunStep    = 0.03;   // run taps spaced 3% of the screen height (the
static const float kPcClearRunTaps    = 6.0;    // 2x stretched reflections are ~20% long) ... 6 of them (span 18%)
static const float kPcClearUp         = 1.0;    // screen-up in screen-UV v (towards the reflection's base at the shore;
                                                // +v fades the tree reflections from their bases)
static const float kPcClearWobble     = 0.006;  // sideways shift, fraction of the screen width, full strength
static const float kPcClearWobbleRip  = 0.10;   // surface tilt that drives the full ripple part of the wobble
static const float kPcClearBlur       = 0.005;  // blur radius at run 1, fraction of the screen height (small enough
                                                // that tree shapes stay recognisable)
static const float kPcClearFadeTo     = 0.60;   // the length fade ends at this share of k (0 = faded out, 1 = no fade)
static const float kPcClearDarken     = 0.75;   // WaterGrab: this share of the darkening a dark reflection would give

// 1 = Clear (only meaningful inside a `_PcWaterReflOn > 0.5` branch). A uniform test.
bool PcReflClear()
{
    return _PcWaterReflStyle > 0.5;
}

// Coverage of one planar-reflection sample: pure black = the mirrored view saw nothing; full from 0.001 linear (as Subtle).
float PcReflCoverage(float3 refl)
{
    return saturate(PcMax3(refl) * 1000.0);
}

// One planar-reflection read at an (unclamped) screen UV: clamped to 0..1, v flipped on request, never negative.
float3 PcReflRead(float2 uv)
{
    uv = saturate(uv);
    if (_PcWaterReflPlane.z > 0.5)
        uv.y = 1.0 - uv.y;
    return max(PcTex(_PcWaterReflTex, uv).rgb, 0.0);
}

// Run length above the pixel: how far up the screen (towards the far shore, where the reflection hangs
// from) the reflection continues without a break. 6 taps straight up from the pixel's reflection UV, 3% of the screen
// height apart; a tap continues the run only if the reflection is covered there AND that screen point is water past the
// shore band (scene depth more than kPcClearShoreBands x the foam band below the extrapolated water plane, i.e. where the
// shore fade is complete; far plane = water). The water test keeps the mirrored content that the texture also holds over land from
// counting, so the reflection starts (run 0) where the shore fade has let it in. Taps off the
// screen end the run. Returns 0 (start) .. 1 (deep down a long reflection), in steps of 1/6.
float PcClearRun(float2 reflUV, float2 screenUV, sampler2D depthTex, float surfaceEyeDepth, float2 invDepthGradUV)
{
    float invSurface = 1.0 / max(surfaceEyeDepth, 1e-5);
    float shoreBand = kPcClearShoreBands * max(_PcWaterLook.x, 1e-4);   // = where the shore fade is complete
    float alive = 1.0;
    float run = 0.0;
    [unroll] for (int i = 1; i <= 6; i++)
    {
        float2 o = float2(0.0, kPcClearUp * kPcClearRunStep * i);
        float2 ruv = reflUV + o;
        float2 suv = screenUV + o;
        float cov = PcReflCoverage(PcReflRead(ruv)) * ((ruv.y >= 0.0 && ruv.y <= 1.0) ? 1.0 : 0.0);
        float invEye = invSurface + dot(invDepthGradUV, o);
        float water = 0.0;
        if (suv.y >= 0.0 && suv.y <= 1.0 && invEye > 1e-6)
        {
            float sceneEye = PcEyeDepthFromDevice(tex2Dlod(depthTex, float4(suv, 0, 0)).r);
            water = (sceneEye >= _ProjectionParams.z * 0.999 || sceneEye > 1.0 / invEye + shoreBand) ? 1.0 : 0.0;
        }
        alive *= step(0.5, cov) * water;
        run += alive;
    }
    return run / kPcClearRunTaps;
}

// The Clear layer: rgb = reflected colour (before the lift towards the water colour), a = its opacity k (0..1).
// n = the surface normal used for the ripple / wobble; thickness = the family's water thickness (unshifted);
// subtleShare = the family's reflection share (the share the Subtle planar colour would enter with). In
// Clear the blended families do not mix the planar sample into their own result at that share (it would
// draw the stretched trees sharp and dark under the layer); the share moves into the layer instead:
// k = max(kPcClearOpacity x shore fade, share) x blurred coverage x height x edge x length fade, so the whole reflection
// is soft, wavy, lifted and fades along its length, and is never weaker than the share at the reflection's start.
// depthTex / surfaceEyeDepth / invDepthGradUV: the family's depth texture, the surface eye depth and PcInvDepthGradient
// (for the run's water test). Call only inside a uniform `_PcWaterReflOn > 0.5` branch: it samples _PcWaterReflTex.
float4 PcClearReflection(float2 screenUV, float3 worldPos, float3 n, float thickness, float subtleShare,
                         sampler2D depthTex, float surfaceEyeDepth, float2 invDepthGradUV)
{
    float h = abs(worldPos.y - _PcWaterReflPlane.x);
    float heightW = saturate((0.25 - h) / 0.20);           // as Subtle: 1 within 0.05, 0 at 0.25
    if (heightW <= 0.0)
        return (float4)0;                                  // (off the plane the layer is invisible: no reads)

    // vertical ripple; the sideways part is the wobble below
    float2 uv = screenUV + float2(0.0, n.z * (_PcWaterReflPlane.y * kPcClearRipple));

    // run length above the pixel (unwobbled UV: the wobble itself depends on it)
    float run = PcClearRun(uv, screenUV, depthTex, surfaceEyeDepth, invDepthGradUV);

    // animated sideways wobble, x 0.5 at the reflection's start, x 1 at the end of the run; a travelling wave about
    // one cycle per 2 s and 3 cycles over the screen height (plus a faster, weaker one so rows sway irregularly) and the
    // surface's own sideways tilt
    float t = _Time.y;
    float wave = 0.45 * sin(6.28318531 * (3.0 * screenUV.y - 0.5 * t))
               + 0.20 * sin(6.28318531 * (7.0 * screenUV.y + 0.35 * t));
    float ripple = 0.35 * clamp(n.x / kPcClearWobbleRip, -1.0, 1.0);
    uv.x += kPcClearWobble * lerp(0.5, 1.0, run) * (wave + ripple);

    float2 edge = min(uv, 1.0 - uv);
    float edgeW = saturate(min(edge.x, edge.y) / 0.03);  // as Subtle: soft fade over the last 3% of the screen

    // blur growing with the run, 0 at the start (at least ~1.5 reflection texels there, to soften
    // the silhouette) to 1% of the screen height at the end; 9 taps (centre, cross, diagonals). Coverage for k from the same
    // taps; black taps (sky / void) count as uncovered and do not enter the colour.
    float texelV = _PcWaterReflSize.y > 0.0 ? _PcWaterReflSize.y : 1.0 / max(_ScreenParams.y, 1.0);
    float rV = max(run * kPcClearBlur, 1.5 * texelV);
    float2 r = float2(rV * max(_ScreenParams.y, 1.0) / max(_ScreenParams.x, 1.0), rV);   // round on screen
    float2 d = r * 0.70710678;
    float3 cSum = 0.0;
    float covSum = 0.0;
    float2 offs[9] = { float2(0, 0), float2(r.x, 0), float2(-r.x, 0), float2(0, r.y), float2(0, -r.y),
                       float2(d.x, d.y), float2(-d.x, d.y), float2(d.x, -d.y), float2(-d.x, -d.y) };
    [unroll] for (int j = 0; j < 9; j++)
    {
        float3 c = PcReflRead(uv + offs[j]);
        float v = PcReflCoverage(c);
        cSum += c * v;
        covSum += v;
    }
    float coverage = covSum / 9.0;
    float3 colour = cSum / max(covSum, 1e-5);

    float shore = smoothstep(0.0, kPcClearShoreBands * max(_PcWaterLook.x, 1e-4), thickness);
    float lengthFade = 1.0 - (1.0 - kPcClearFadeTo) * smoothstep(0.0, 1.0, run);   // fades over its length
    // the stylised layer keeps off the waterline (shore fade); the family's own share does not (as in Subtle)
    float k = max(kPcClearOpacity * shore, saturate(subtleShare)) * coverage * heightW * edgeW * lengthFade;
    colour = min(max(colour, 0.0) * kPcClearDim, 1.0);
    return float4(colour, saturate(k));
}

// The reflected colour lifted (kPcClearLift) towards the water's own colour (the result the layer is drawn
// over).
float3 PcClearLifted(float3 reflected, float3 water)
{
    return lerp(reflected, max(water, 0.0), kPcClearLift);
}

// Clear layer over an opaque result (WaterGrab), per channel: a dark reflected rock darkens the glow by
// kPcClearDarken of what the plain layer would; a bright lamp lifts it fully.
float3 PcClearOverOpaque(float3 result, float4 layer)
{
    float3 over = lerp(result, PcClearLifted(layer.rgb, result), saturate(layer.a));
    return lerp(max(result, over), over, kPcClearDarken);
}

// Clear layer over a blended family's output (straight colour + alpha, drawn with Blend SrcAlpha OneMinusSrcAlpha):
// alpha' = k + (1 - k) x alpha, colour pre-mixed so the blend over the framebuffer equals
// reflection x k + (what the family alone would have shown) x (1 - k). The reflection is lifted towards the family's own
// (straight) colour first. Returns straight colour + alpha.
float4 PcClearOverBlended(float4 src, float4 layer)
{
    float k = saturate(layer.a);
    float a = saturate(src.a);
    float A = k + (1.0 - k) * a;
    float3 refl = PcClearLifted(layer.rgb, src.rgb);
    float3 p = refl * k + (1.0 - k) * max(src.rgb, 0.0) * a;
    float3 rgb = A > 1e-5 ? p / A : (float3)0;
    return float4(max(rgb, 0.0), A);
}

// Screen combine (WaterGrab): 1 - (1 - a) x (1 - b), weighted reflection b. Only ever brightens `a`: inputs
// are taken as 0..1 in the product, and a channel of `a` above 1 (HDR glow) is kept as is.
float3 PcScreen(float3 a, float3 b)
{
    float3 s = 1.0 - (1.0 - saturate(a)) * (1.0 - saturate(b));
    return max(a, s);
}

// ---------------------------------------------------------------- Water Quality Realistic
// Light transport through the water: the refracted bottom seen through Beer-Lambert absorption, the water body's own
// scattered light where the bottom is absorbed away, a physical (Schlick, F0 = 0.02) Fresnel mix with the reflected
// colour, a two-lobe sun glint and a light shore foam band.

static const float kPcWaterF0          = 0.02;   // water's head-on reflectance
static const float kPcHueBend          = 0.35;   // a favoured channel is absorbed up to 35% less, a lacking one 35% more
static const float kPcScatterLight     = 0.30;   // scattering colour: desaturated hue x light colour x this
static const float kPcScatterAmbient   = 0.15;   //                    + _ReflectorColor x this (x the hue)
static const float kPcScatterDetail    = 0.15;   // deep-water detail modulates the scattering colour by +-15%
static const float kPcReflCap          = 0.5;    // WaterGrab planar reflection per-channel cap before the screen
static const float kPcRefractUVPerTilt = 0.02;   // screen UV per unit of horizontal normal tilt (x _PcWaterLook.z)
static const float kPcRefractFullAt    = 0.5;    // refraction full from thickness = _TransDistance x this
static const float kPcOpaqueFrom       = 0.05;   // blended families: opaque from thickness = _TransDistance x this
static const float kPcFoamMaxOpacity   = 0.7;
static const float kPcGlintCorePower   = 2000.0;
static const float kPcGlintCoreGain    = 4.0;
static const float kPcGlintSheenPower  = 150.0;
static const float kPcGlintSheenGain   = 0.25;

// Material hue: _WaterColor.rgb scaled so its largest channel is 1. A black water colour gives white (neutral).
float3 PcWaterHue(float3 waterRgb)
{
    float3 c = max(waterRgb, 0.0);
    float m = PcMax3(c);
    return m > 1e-5 ? saturate(c / m) : (float3)1;
}

// 1. Transmittance per channel (Beer-Lambert). Optical depth = thickness / _TransDistance x _PcWaterAbsorb.rgb x
// _PcWaterAbsorb.w x the hue bend. Hue bend per channel = 1 + 0.35 x (1 + lowest hue channel - 2 x hue): 0.65 for the
// channel the hue favours, 1.35 for a channel it lacks entirely, scaled down with the hue's saturation (a grey hue bends
// nothing). A far-plane scene depth (nothing behind the water) counts as very deep: transmittance 0.
float3 PcTransmittance(float3 waterRgb, float thickness, float transDistance, float isFar)
{
    float3 hue = PcWaterHue(waterRgb);
    float lo = min(hue.x, min(hue.y, hue.z));
    float3 bend = 1.0 + kPcHueBend * (1.0 + lo - 2.0 * hue);
    float3 opticalDepth = thickness / max(transDistance, 1e-5)
                        * max(_PcWaterAbsorb.rgb, 0.0) * max(_PcWaterAbsorb.w, 0.0) * bend;
    return isFar > 0.5 ? (float3)0 : exp(-opticalDepth);
}

// Brightness of the main light as it actually shines: the luminance of the light colour
// (rgb / intensity, safe at 0) times the intensity capped at 1. A grey level, no hue (a sunset light dims or brightens the
// water, it does not turn it orange). By day (intensity 1 or more) it is the light colour's luminance;
// when the light is dimmed (night) it falls with the intensity, and it is 0 at intensity 0.
float PcLightLevel()
{
    return PcLuma(max(PcLightColour(), 0.0)) * saturate(_LightColor0.w);
}

// Deep-water detail: a gain of 1 +- 0.15 from the family's animated detail, given as 0..1 brightness
// (0.5 = no change). Multiplies the scattering colour, so it shows where the bottom is absorbed away.
float PcScatterDetailGain(float detail01)
{
    return 1.0 + kPcScatterDetail * (2.0 * saturate(detail01) - 1.0);
}

// Deep-water detail measured against its own typical level: the gain is
// 1 + 0.15 x (detail / mean - 1), so it averages to exactly 1 over the surface (the mean of a linear function of the
// detail). `mean` = the detail texture's average brightness, read from its smallest mip (PcTexMean); a texture without
// mips returns the sample itself there, i.e. no modulation (never a darkening). The gain is limited to 0.85 .. 1.45.
float PcScatterDetailGainCentred(float detail, float mean)
{
    if (mean < 0.02)
        return 1.0;
    return clamp(1.0 + kPcScatterDetail * (max(detail, 0.0) / mean - 1.0), 1.0 - kPcScatterDetail, 1.45);
}

// WaterGrab variant (its glow is never darker than without the modulation): only the part above the mean.
// Half of that brightening.
float PcScatterDetailGainBrighten(float detail, float mean)
{
    return 1.0 + 0.5 * max(PcScatterDetailGainCentred(detail, mean) - 1.0, 0.0);
}

// Average colour of a texture: its smallest mip (level 16 is clamped to the last one).
float3 PcTexMean(sampler2D s, float2 uv)
{
    return tex2Dlod(s, float4(uv, 0, 16)).rgb;
}

// The same for a detail read in two flow phases: each phase's coordinates, mixed by the phase weights. With mips it is the
// texture's average as before (the weights add to 1); without mips it is the detail's own mix, so the gain stays 1 in
// whichever phase carries the weight (one phase's sample alone gave 1.3 in the other).
float3 PcTexMean2(sampler2D s, float2 uvA, float2 uvB, float wA, float wB)
{
    return PcTexMean(s, uvA) * wA + PcTexMean(s, uvB) * wB;
}

// 2. Scattering colour: the hue desaturated halfway to its own grey (same luminance) x (0.30 x the light's
// brightness (PcLightLevel: a grey, not the light's hue) + _ReflectorColor x 0.15 as ambient, which carries the
// hue too), x the deep-water detail gain.
// Takes the detail gain itself (WaterBump: PcScatterDetailGain of its slope brightness, centred on a flat spot;
// WaterFlow: PcScatterDetailGainCentred of its caustics).
float3 PcScatterColour(float3 waterRgb, float detailGain)
{
    float3 hue = PcWaterHue(waterRgb);
    float3 desat = lerp(PcLuma(hue).xxx, hue, 0.5);
    float3 lightAndAmbient = kPcScatterLight * PcLightLevel() + kPcScatterAmbient * max(_ReflectorColor.rgb, 0.0);
    return max(desat * lightAndAmbient * detailGain, 0.0);
}

// 3. Water body = bottom x transmittance + scattering colour x (1 - transmittance), per channel.
float3 PcWaterBody(float3 bottom, float3 transmittance, float3 scatter)
{
    return max(bottom, 0.0) * transmittance + max(scatter, 0.0) * (1.0 - transmittance);
}

// 4. Schlick Fresnel with F0 = 0.02 (not x density). viewDir = camera to point, n = surface normal (both unit).
float PcSchlickWater(float3 viewDir, float3 n)
{
    float cosTheta = saturate(dot(n, -viewDir));
    return saturate(kPcWaterF0 + (1.0 - kPcWaterF0) * pow(1.0 - cosTheta, 5.0));
}

// Final = body x (1 - share) + reflected colour x share.
float3 PcFresnelMix(float3 body, float3 reflected, float3 viewDir, float3 n)
{
    return lerp(body, max(reflected, 0.0), PcSchlickWater(viewDir, n));
}

// ---------------------------------------------------------------- Realistic water at dusk (our design)
// The game grades the picture warm AFTER the water is drawn at sunset; a dark, half-desaturated water body comes out of
// that grade muddy brown. A real lake at dusk is mostly the sky's warm sheen on the water plus the sun's path. So in the
// Realistic look, while the sun is low and warm (PcDuskFactor), the sky part of the reflected colour becomes a dusk sky
// colour made from the material's sky inputs (the reflector / ambient tint and the main light's colour, more of the light
// towards the sun, saturation raised), rippled by the family's detail, and the reflection share rises towards
// kPcDuskShare; the glint (sun path) grows. Day (high sun) and night (cool or below-horizon light) give factor 0: exactly
// the plain result. Where the planar reflection covers (trees, piers) it keeps its own colour.
static const float kPcDuskShare     = 0.30;   // reflection share at full dusk (on top of Schlick, never below it;
                                                // 0.45 is too bright)
static const float kPcDuskSaturate  = 2.5;    // dusk sky saturation around its own grey
static const float kPcDuskBright    = 0.60;   // dusk sky brightness (the light-and-tint mix is near 0.83)
static const float kPcDuskGlint     = 0.0;    // glint x (1 + this) at full dusk (x 2 blows the path out to white)
static const float kPcDuskWarmFrom  = 0.12;   // light warmer than the sky tint by ((r - b) / max channel): none below ...
static const float kPcDuskWarmFull  = 0.22;   // ... full from this

// Warmth of a colour: (red - blue) / its largest channel.
float PcWarmth(float3 c)
{
    c = max(c, 0.0);
    return (c.r - c.b) / max(PcMax3(c), 1e-3);
}

// 0 (day / night) .. 1 (dusk): the main light clearly warmer than the environment's sky tint (a warm sun under a cool,
// lilac sky), with the light above the horizon (faded in over its first degrees, as the glint's guard). By day the light
// and the sky tint are both near neutral; at night the light is cool. (A sun-height test does not fire at 18:30:
// the game keeps the sun high.)
float PcDuskFactor()
{
    float above = saturate(PcLightDir().y * 10.0);
    float contrast = PcWarmth(PcLightColour()) - PcWarmth(_ReflectorColor.rgb);
    return above * smoothstep(kPcDuskWarmFrom, kPcDuskWarmFull, contrast);
}

// The dusk sky seen along the reflected direction `reflDir` (world, unit): between the reflector / ambient tint (away from
// the sun) and the light's colour (towards the sun, horizontally), saturation raised; detail01 (0..1, 0.5 = flat) ripples
// its brightness +-15% so the sheen moves with the surface.
float3 PcDuskSky(float3 reflDir, float detail01)
{
    float3 l = PcLightDir();
    float2 lh = PcSafeNormalize(float3(l.x, 0.0, l.z), float3(0, 0, 1)).xz;
    float2 rh = PcSafeNormalize(float3(reflDir.x, 0.0, reflDir.z), float3(0, 0, 1)).xz;
    float sunward = saturate(dot(lh, rh) * 0.5 + 0.5);
    float3 sky = lerp(max(_ReflectorColor.rgb, 0.0), max(PcLightColour(), 0.0), 0.15 + 0.45 * sunward);
    sky = max(lerp(PcLuma(sky).xxx, sky, kPcDuskSaturate), 0.0);
    return sky * kPcDuskBright * (1.0 + kPcScatterDetail * (2.0 * saturate(detail01) - 1.0));
}

// The Realistic reflected colour and share with the dusk sheen: reflected' = the family's sky reflection blended to the
// dusk sky by `dusk`, then the Subtle planar sample mixed in by its weight (planar.a, 0 with reflections off or in Clear);
// share' = Schlick raised towards kPcDuskShare by `dusk`. Returns rgb = reflected', a = share'. (Tinting the already mixed
// colour took the planar part down with the sky: 0.5 -> 0.25 at full dusk and weight 0.5. By day, or fully covered, the same.)
float4 PcDuskReflected(float3 sky, float4 planar, float schlick, float dusk, float3 reflDir, float detail01)
{
    float3 duskSky = PcDuskSky(reflDir, detail01);
    float3 refl = max(lerp(lerp(sky, duskSky, dusk), planar.rgb, saturate(planar.a)), 0.0);
    float share = lerp(schlick, max(schlick, kPcDuskShare), dusk);
    return float4(refl, share);
}

// 5. Refracted bottom of the two blended families: _CameraOpaqueTexture shifted AGAINST the normal's horizontal tilt
// (world X -> screen u, world Z -> screen v) by 0.02 UV per unit tilt x _PcWaterLook.z, faded to no shift at thickness 0
// and full from thickness = _TransDistance x 0.5. (WaterGrab uses its own base refraction instead.)
float3 PcRefractedBottom(float2 screenUV, float3 n, float thickness, float transDistance)
{
    float ramp = saturate(thickness / max(kPcRefractFullAt * transDistance, 1e-5));
    float2 uv = saturate(screenUV - n.xz * (kPcRefractUVPerTilt * max(_PcWaterLook.z, 0.0) * ramp));
    return PcTex(_CameraOpaqueTexture, uv).rgb;
}

// 6. Body alpha of the two blended families: opaque from thickness = _TransDistance x 0.05, fading towards the
// Original alpha (density x _WaterColor.a, 0 at the waterline) below that.
float PcEnhancedAlpha(float originalAlpha, float thickness, float transDistance)
{
    float e = saturate(thickness / max(kPcOpaqueFrom * transDistance, 1e-5));
    return lerp(saturate(originalAlpha), 1.0, e);
}

// Shoreline foam (a light band, at most 70% opaque at full strength).
// Screen-space gradient of the water surface's 1 / eye depth with respect to the screen UV. 1 / eye depth of a plane is
// linear in screen space, so this extrapolates the surface's eye depth to nearby screen points (the shore ring below).
// Uses ddx / ddy: call it in uniform control flow (outside per-pixel branches).
float2 PcInvDepthGradient(float surfaceEyeDepth, float2 screenUV)
{
    float f = 1.0 / max(surfaceEyeDepth, 1e-5);
    float2 px = ddx(screenUV);   // UV change per pixel step in x
    float2 py = ddy(screenUV);   // ... in y
    float fx = ddx(f);
    float fy = ddy(f);
    float det = px.x * py.y - px.y * py.x;
    if (abs(det) < 1e-20)
        return (float2)0;
    return float2(fx * py.y - px.y * fy, px.x * fy - py.x * fx) / det;
}

// Shore gate (foam only at a real shore): 0..1, how far the deepest water on a ring around the pixel reaches past
// twice the foam band width (0 at 2 x width, 1 at 4 x width or more). 8 points on a ring of 1.5% of the screen height,
// read from the family's own depth texture. Each point's water thickness is measured against the water plane extrapolated
// to that point (`invDepthGradUV`), not against this pixel's surface depth, so a flat shallow beach seen at a low angle
// does not count as deep just because the ground further up the screen is further away. Points off screen, or beyond the
// water plane's horizon, are skipped; a point at the far plane counts as deep water (as for the foam itself).
float PcShoreGate(sampler2D depthTex, float2 screenUV, float surfaceEyeDepth, float2 invDepthGradUV, float width)
{
    float2 screenPx = max(_ScreenParams.xy, 1.0);
    float2 radius = kPcShoreRingRadius * float2(screenPx.y / screenPx.x, 1.0);   // 1.5% of the height, round on screen
    float invSurface = 1.0 / max(surfaceEyeDepth, 1e-5);
    float deepest = 0.0;
    [unroll] for (int k = 0; k < 8; k++)
    {
        float ang = k * (6.28318531 / 8.0);
        float2 o = float2(cos(ang), sin(ang)) * radius;
        float2 uv = screenUV + o;
        float invEye = invSurface + dot(invDepthGradUV, o);
        bool valid = all(uv >= 0.0) && all(uv <= 1.0) && invEye > 1e-6;
        if (valid)
        {
            float sceneEye = PcEyeDepthFromDevice(tex2Dlod(depthTex, float4(uv, 0, 0)).r);
            float t = sceneEye >= _ProjectionParams.z * 0.999 ? 1e6 : sceneEye - 1.0 / invEye;
            deepest = max(deepest, t);
        }
    }
    return saturate((deepest - 2.0 * width) / (2.0 * width));
}

// Foam amount (0..0.7: the opacity of the foam layer). detail = 0..1 brightness of the family's animated detail texture. depthTex = the depth texture the
// family reads its thickness from; invDepthGradUV from PcInvDepthGradient. The shore ring is read only inside the band.
float PcFoam(sampler2D depthTex, float2 screenUV, float surfaceEyeDepth, float2 invDepthGradUV,
             float thickness, float isFar, float detail)
{
    float width = max(_PcWaterLook.x, 1e-4);
    float band = saturate(1.0 - thickness / width);
    band *= band;                                         // soft (squared) falloff
    band *= 1.0 - isFar;                                  // far plane = deep water, no foam
    float foam = 0.0;
    [branch] if (band > 0.0)
    {
        float fringes = saturate((saturate(detail) + band - 0.5) * 2.0);
        foam = saturate(band * fringes * _PcWaterLook.y);
        foam *= PcShoreGate(depthTex, screenUV, surfaceEyeDepth, invDepthGradUV, width);
    }
    return foam * kPcFoamMaxOpacity;
}

// Foam colour over `under` (the colour the foam covers, as displayed). Near-white lit by the main light colour
// (rgb / intensity) x the intensity capped at 1 (it dims with a dimmed light, unchanged by day); with no
// main light (intensity 0: night, caves) the environment's reflector / ambient tint lights it instead. Never darker than
// what it covers (per channel), so it can never form a dark band; with neither light nor ambient it equals `under`,
// i.e. it fades out.
float3 PcFoamColour(float3 under)
{
    const float3 nearWhite = float3(0.92, 0.96, 1.0);
    float3 lit = nearWhite * max(PcLightColour(), 0.0) * saturate(_LightColor0.w);   // 0 at intensity 0
    float3 ambient = nearWhite * max(_ReflectorColor.rgb, 0.0);
    float3 foam = min(max(lit, ambient), 1.0);
    return max(foam, max(under, 0.0));
}

// 7. Sun glint, two half-vector lobes between the family's light direction and the direction to the camera, in the light
// colour (with intensity): a tight core (power 2000, 4 x _PcWaterLook.w) and a soft sheen (power 150, 0.25 x .w).
// Additive, never negative; it scales with the actual light (_LightColor0.rgb includes the intensity). A light below the
// surface plane gives none (faded over the last few degrees). The real main light below the horizon
// (_WorldSpaceLightPos0, world up) fades it the same way, also where the family's own light vector is a fixed direction
// (WaterBump's water light vector), so no glint shows at night from a sun under the horizon.
float3 PcGlint(float3 n, float3 viewDir, float3 lightDir)
{
    float3 l = PcSafeNormalize(lightDir, float3(0, 1, 0));
    float3 h = PcSafeNormalize(l - viewDir, n);
    float nh = max(saturate(dot(n, h)), 1e-6);
    float g = pow(nh, kPcGlintCorePower) * kPcGlintCoreGain + pow(nh, kPcGlintSheenPower) * kPcGlintSheenGain;
    g *= max(_PcWaterLook.w, 0.0) * saturate(dot(n, l) * 10.0) * saturate(PcLightDir().y * 10.0);
    return max(g * _LightColor0.rgb, 0.0);
}

// Enhanced output of the two blended families, composed in premultiplied form (rgb = colour x alpha, a = alpha): the
// framebuffer result of `Blend SrcAlpha OneMinusSrcAlpha` is p + dst x (1 - A). Returns straight colour + alpha.
// finalRgb = the Fresnel mix; bodyAlpha = PcEnhancedAlpha; behindBg = the unshifted scene behind the pixel
// (to know what the foam covers); foam = PcFoam (0..0.7). The glint (PcGlint) is not in it: the families add it in the
// premultiplied output (PcWaterOut), alpha unchanged - raising alpha for it took part of a bright background away.
float4 PcEnhancedBlend(float3 finalRgb, float bodyAlpha, float3 behindBg, float foam)
{
    float A = saturate(bodyAlpha);
    float3 p = max(finalRgb, 0.0) * A;

    // foam: a near-white layer over the water, never darker than the displayed water + background it covers
    float3 shown = p + (1.0 - A) * max(behindBg, 0.0);
    float3 foamRgb = PcFoamColour(shown);
    p = lerp(p, foamRgb, foam);
    A = lerp(A, 1.0, foam);

    A = saturate(A);
    float3 rgb = A > 1e-5 ? p / A : (float3)0;
    return float4(max(rgb, 0.0), A);
}

// The two blended families' output for `Blend One OneMinusSrcAlpha` (premultiplied colour): the straight result as
// `Blend SrcAlpha OneMinusSrcAlpha` drew it, plus additive light (the Enhanced glint) that keeps the background's weight.
float4 PcWaterOut(float4 result, float3 additive)
{
    float a = saturate(result.a);
    return float4(max(result.rgb, 0.0) * a + max(additive, 0.0), a);
}

#endif // PC_WATER_COMMON_INCLUDED
