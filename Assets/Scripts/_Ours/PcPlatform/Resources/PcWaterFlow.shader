// Hidden/Lustre/WaterFlow - replacement for the sea water family (clean-room).
// Base look: from a written specification of the family's shader. Options (planar reflection, Realistic): PcWaterOptions.
Shader "Hidden/Lustre/WaterFlow"
{
    Properties
    {
        // Names and types are what the game's water materials carry (PcWater swaps the shader, the values stay the material's).
        // Those materials set every number and colour themselves, so the defaults here are only neutral values.
        _FlowMap ("Current direction (RG)", 2D) = "gray" {}
        _FlowStrength ("How far the current drags the light net", Float) = 0
        _TimeOffsetMap ("Per-spot time shift (A)", 2D) = "black" {}
        _TimeScale ("Animation speed", Float) = 1
        _UJump ("U shift at each cycle", Float) = 0
        _VJump ("V shift at each cycle", Float) = 0

        _CausticsTex ("Light net", 2D) = "black" {}
        _CausticsExponential ("Light net contrast", Float) = 1
        _CausticsIntensity ("Light net brightness", Float) = 1
        _AdditionRatio ("Light net everywhere (1) or in the sun spot only (0)", Float) = 1

        _WaterColor ("Colour and opacity of deep water", Color) = (1,1,1,1)
        _TransDistance ("Depth at which the water closes", Float) = 1
        _DensityExponential ("Curve of the depth fade", Float) = 1
        _MaxDensity ("Highest opacity from depth", Float) = 1

        _Reflectivity ("Mirror share seen from above", Float) = 0
        _FresnelPower ("Curve towards the grazing angle", Float) = 1

        _SpecularColor ("Sun spot colour", Color) = (1,1,1,1)
        _SpecularIntensity ("Sun spot brightness", Float) = 0
        _SpecularCosinePower ("Sun spot sharpness", Float) = 1
        _LightPitchScale ("Height of the sun for the sun spot", Float) = 1
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }

        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend One OneMinusSrcAlpha, SrcAlpha OneMinusSrcAlpha   // premultiplied colour (PcWaterOut)
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5      // (5.0 would ask for tessellation, which phones do not have)
            #pragma vertex vert
            #pragma fragment frag

            #include "PcWaterCommon.hlsl"

            sampler2D _FlowMap;       float4 _FlowMap_ST;
            sampler2D _TimeOffsetMap; float4 _TimeOffsetMap_ST;
            sampler2D _CausticsTex;   float4 _CausticsTex_ST;

            float  _FlowStrength;
            float  _UJump;
            float  _VJump;
            float  _TimeScale;
            float  _CausticsExponential;
            float  _CausticsIntensity;
            float4 _WaterColor;
            float  _Reflectivity;
            float  _FresnelPower;
            float  _DensityExponential;
            float  _TransDistance;
            float  _MaxDensity;
            float4 _SpecularColor;
            float  _SpecularCosinePower;
            float  _SpecularIntensity;
            float  _AdditionRatio;
            float  _LightPitchScale;

            // Enhanced fake normal: texture-space step for the caustics slope, and tilt per unit brightness step.
            static const float kCausticsStep = 1.0 / 256.0;
            static const float kTiltPerStep  = 1.5;
            static const float kMaxTilt      = 0.15;

            struct Attributes
            {
                float4 vertex : POSITION;
                float4 color  : COLOR;      // unused by the family
                float4 uv     : TEXCOORD0;  // xy = mesh UV
            };

            struct Varyings
            {
                float4 pos       : SV_POSITION;
                float2 uv        : TEXCOORD0;
                float3 worldPos  : TEXCOORD1;
                float4 screenPos : TEXCOORD2;
                float  eyeDepth  : TEXCOORD3;
            };

            Varyings vert(Attributes v)
            {
                PcWaterPos p = PcWaterTransform(v.vertex);
                Varyings o;
                o.pos = p.clipPos;
                o.uv = v.uv.xy;
                o.worldPos = p.worldPos;
                o.screenPos = p.screenPos;
                o.eyeDepth = p.eyeDepth;
                return o;
            }

            // Both flow phases of the caustics, cross-faded (weights sum to 1), before shaping.
            float3 CausticsMix(float2 uvA, float2 uvB, PcFlowPhases ph)
            {
                return PcTex(_CausticsTex, uvA).rgb * ph.wA + PcTex(_CausticsTex, uvB).rgb * ph.wB;
            }

            float4 frag(Varyings i) : SV_Target
            {
                float2 screenUV = i.screenPos.xy / i.screenPos.w;

                // ---- caustics in two flow phases
                float2 drift = (PcTex(_FlowMap, i.uv * _FlowMap_ST.xy + _FlowMap_ST.zw).rg * 2.0 - 1.0) * _FlowStrength;
                float timeOffset = PcTex(_TimeOffsetMap, i.uv * _TimeOffsetMap_ST.xy + _TimeOffsetMap_ST.zw).a;
                PcFlowPhases ph = PcFlowTimers(_Time.y * _TimeScale + timeOffset);

                float2 jump = float2(_UJump, _VJump);
                float2 scale = _CausticsTex_ST.xy;
                float2 uvA = (i.uv - drift * ph.progA) * scale + _CausticsTex_ST.zw + jump * ph.cycleA;     // (with the material's offset)
                float2 uvB = (i.uv - drift * ph.progB + 0.5) * scale + _CausticsTex_ST.zw + jump * ph.cycleB;
                float3 causticsRaw = CausticsMix(uvA, uvB, ph);
                float3 caustics = pow(max(causticsRaw, 1e-6), _CausticsExponential) * _CausticsIntensity;

                // ---- directions; the surface is flat
                const float3 flatN = float3(0, 1, 0);
                float3 viewDir = normalize(i.worldPos - _WorldSpaceCameraPos);
                float3 mirroredView = float3(viewDir.x, -viewDir.y, viewDir.z);
                float3 seaLight = PcSafeNormalize(float3(_WorldSpaceLightPos0.x, _WorldSpaceLightPos0.y * _LightPitchScale,
                                                         _WorldSpaceLightPos0.z), float3(0, 1, 0));

                // ---- colour terms
                float facing = dot(mirroredView, seaLight);
                float3 lightTint = lerp(_ReflectorColor.rgb, PcLightColour(), facing * 0.5 + 0.5);
                float3 highlight = pow(max(saturate(facing), 1e-6), _SpecularCosinePower)
                                 * _SpecularIntensity * _SpecularColor.rgb * lightTint;
                highlight = max(highlight, 0.0);

                float isFar;
                float thickness = PcThickness(PcTex(_OpaqueDepthTexture, screenUV).r, i.eyeDepth, isFar);
                float density = PcDensity(thickness, _TransDistance, _DensityExponential, _MaxDensity);
                float fresnel = PcFresnel(viewDir, flatN, _Reflectivity, _FresnelPower);
                float share = saturate(fresnel * density);
                float alpha = saturate(density * _WaterColor.a);
                float3 added = lerp(highlight * caustics, highlight + caustics, _AdditionRatio);

                bool enhanced = _PcWaterEnhanced > 0.5;
                bool clear = _PcWaterReflOn > 0.5 && PcReflClear();   // Water Reflections Clear
                float2 invDepthGrad = PcInvDepthGradient(i.eyeDepth, screenUV);   // shore ring for the foam (uniform flow)

                // Enhanced fake normal from the slope of the caustics brightness.
                // Also built for Clear in the Original look, where only the Clear ripple uses it.
                float3 fakeN = flatN;
                [branch] if (enhanced || clear)
                {
                    float2 du = float2(kCausticsStep, 0);
                    float2 dv = float2(0, kCausticsStep);
                    float b0 = PcLuma(causticsRaw);
                    float bu = PcLuma(CausticsMix(uvA + du, uvB + du, ph));
                    float bv = PcLuma(CausticsMix(uvA + dv, uvB + dv, ph));
                    float2 tilt = -float2(bu - b0, bv - b0) * kTiltPerStep;   // texture u -> world X, v -> world Z
                    float tl = length(tilt);
                    tilt *= tl > kMaxTilt ? kMaxTilt / tl : 1.0;
                    fakeN = normalize(float3(tilt.x, 1.0, tilt.y));
                }

                // The reflected colour (the base colour's target); the highlight keeps the plain light tint.
                float3 mirrored = lightTint;
                float4 planar = (float4)0;   // the Subtle planar sample (rgb, weight)
                [branch] if (_PcWaterReflOn > 0.5)
                {
                    float3 subtleN = enhanced ? fakeN : flatN;                          // flat (no nudge) when Original
                    planar = PcPlanarReflection(screenUV, i.worldPos, subtleN);
                    if (!clear)   // in Clear the reflection is drawn by the layer only
                        mirrored = lerp(mirrored, planar.rgb, planar.a);
                    else
                        planar.a = 0.0;
                }

                float4 result;
                float3 glint = 0.0;          // additive (Enhanced), on top in the premultiplied output
                float subtleShare;   // the share the Subtle planar colour enters with (Clear: the layer's minimum opacity)
                [branch] if (enhanced)
                {
                    // realistic water: the
                    // caustics light the refracted BOTTOM before absorption (as in the base look's addition: plain sum at
                    // _AdditionRatio 1, only inside the family highlight at 0), so they fade with depth. The reflected
                    // colour is the light tint (or the planar reflection where it covers); the family highlight is
                    // replaced by the two-lobe glint on the fake normal, with the pitch-scaled sea light.
                    // The caustics are sunlight on the floor, so they scale with the light's brightness
                    // (PcLightLevel: unchanged by day, dimmed at night). The scattering colour takes
                    // the light's brightness, not its hue, the ambient carries the hue, and the caustics
                    // brightness modulates it +-15%. The Schlick share uses the fake normal,
                    // so the far sea shows a rippled sky.
                    float detail = saturate(PcLuma(caustics));
                    // the scattering detail centred on the caustics texture's own average brightness
                    float detailGain = PcScatterDetailGainCentred(PcLuma(causticsRaw), PcLuma(PcTexMean2(_CausticsTex, uvA, uvB, ph.wA, ph.wB)));
                    float3 causticsOnBottom = max(lerp(highlight * caustics, caustics, _AdditionRatio), 0.0) * PcLightLevel();
                    float3 bottom = PcRefractedBottom(screenUV, fakeN, thickness, _TransDistance) + causticsOnBottom;
                    float3 trans = PcTransmittance(_WaterColor.rgb, thickness, _TransDistance, isFar);
                    float3 body = PcWaterBody(bottom, trans, PcScatterColour(_WaterColor.rgb, detailGain));
                    // dusk sheen (see PcWaterBump; factor 0 by day and at night = the plain mix exactly)
                    float dusk = PcDuskFactor();
                    float4 duskRefl = PcDuskReflected(lightTint, planar, PcSchlickWater(viewDir, fakeN), dusk,
                                                      reflect(viewDir, fakeN), detail);
                    float3 finalRgb = lerp(body, duskRefl.rgb, duskRefl.a);
                    float foam = PcFoam(_OpaqueDepthTexture, screenUV, i.eyeDepth, invDepthGrad, thickness, isFar, detail);
                    float bodyAlpha = PcEnhancedAlpha(alpha, thickness, _TransDistance);
                    float3 behindBg = PcTex(_CameraOpaqueTexture, saturate(screenUV)).rgb;
                    result = PcEnhancedBlend(finalRgb, bodyAlpha, behindBg, foam);
                    glint = PcGlint(fakeN, viewDir, seaLight) * (1.0 + kPcDuskGlint * dusk);
                    subtleShare = duskRefl.a;
                }
                else
                {
                    float3 colour = lerp(_WaterColor.rgb, mirrored, share) + added;
                    result = float4(max(colour, 0.0), alpha);
                    subtleShare = share;
                }

                // Water Reflections Clear: the reflection layer over the result above, through the
                // alpha / pre-mix rule so it shows over the see-through Original sea too. Ripple from the fake
                // normal in both looks. Off / Subtle never get here.
                [branch] if (clear)
                {
                    float4 layer = PcClearReflection(screenUV, i.worldPos, fakeN, thickness, subtleShare,
                                                     _OpaqueDepthTexture, i.eyeDepth, invDepthGrad);
                    result = PcClearOverBlended(result, layer);
                    glint *= 1.0 - saturate(layer.a);    // (under the layer, as the water it was part of)
                }
                return PcWaterOut(result, glint);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
