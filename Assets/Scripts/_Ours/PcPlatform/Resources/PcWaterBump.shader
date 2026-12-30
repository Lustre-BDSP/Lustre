// Hidden/Lustre/WaterBump - replacement for the lake / pond / river / cave-pool water family (clean-room).
// Base look: from a written specification of the family's shader. Options (planar reflection, Realistic): PcWaterOptions.
Shader "Hidden/Lustre/WaterBump"
{
    Properties
    {
        // Names and types are what the game's water materials carry (PcWater swaps the shader, the values stay the material's).
        // Those materials set every number and colour themselves, so the defaults here are only neutral values.
        // Default that matters: some of the game's materials leave this texture slot empty.
        _FlowMap ("Current direction (RG)", 2D) = "gray" {}  // (gray: no current)
        _FlowStrength ("How far the current drags the ripples", Float) = 0
        _FlowVelocityX ("Steady drift along U", Float) = 0
        _FlowVelocityY ("Steady drift along V", Float) = 0
        _TimeOffsetMap ("Per-spot time shift (A)", 2D) = "black" {}
        _TimeScale ("Animation speed", Float) = 1
        _UJump ("U shift at each cycle", Float) = 0
        _VJump ("V shift at each cycle", Float) = 0
        _DerivHeightMap ("Ripple slopes (A = X, G = Z)", 2D) = "gray" {}
        _HeightScale ("Ripple steepness", Float) = 1
        _BlendScale ("Ripple amount", Float) = 1

        _WaterColor ("Colour and opacity of deep water", Color) = (1,1,1,1)
        _TransDistance ("Depth at which the water closes", Float) = 1
        _DensityExponential ("Curve of the depth fade", Float) = 1
        _MaxDensity ("Highest opacity from depth", Float) = 1

        _Reflectivity ("Mirror share seen from above", Float) = 0
        _FresnelPower ("Curve towards the grazing angle", Float) = 1
        // Default that matters: some of the game's materials leave this texture slot empty.
        _EnvironmentMap ("Surroundings to mirror", Cube) = "white" {}  // (white: the plain light tint)
        _EnvironmentExponential ("Contrast of the surroundings", Float) = 1
        _EnvironmentExposure ("Brightness of the surroundings", Float) = 1

        _SpecularColor ("Sun spot colour", Color) = (1,1,1,1)
        _SpecularIntensity ("Sun spot brightness", Float) = 0
        _SpecularCosinePower ("Sun spot sharpness", Float) = 1
        _SpecularAnisotropicLevel ("Sun spot stretch along X", Float) = 1
        _WaterLightVector ("Own light direction (W = share)", Vector) = (0,1,0,0)
        _CameraPositionOffset ("Eye offset for the sun spot (W = share)", Vector) = (0,0,0,0)
        _FakeTargetPosition ("Fixed view vector for the sun spot (W = share)", Vector) = (0,0,0,0)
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

            sampler2D _FlowMap;        float4 _FlowMap_ST;
            sampler2D _TimeOffsetMap;  float4 _TimeOffsetMap_ST;
            sampler2D _DerivHeightMap; float4 _DerivHeightMap_ST;
            samplerCUBE _EnvironmentMap;

            float  _FlowStrength;
            float  _FlowVelocityX;
            float  _FlowVelocityY;
            float  _UJump;
            float  _VJump;
            float  _TimeScale;
            float  _HeightScale;
            float4 _WaterColor;
            float  _Reflectivity;
            float  _FresnelPower;
            float  _DensityExponential;
            float  _TransDistance;
            float  _MaxDensity;
            float  _EnvironmentExponential;
            float  _EnvironmentExposure;
            float4 _SpecularColor;
            float  _SpecularCosinePower;
            float  _SpecularIntensity;
            float  _SpecularAnisotropicLevel;
            float4 _WaterLightVector;
            float4 _CameraPositionOffset;
            float4 _FakeTargetPosition;
            float  _BlendScale;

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

            float4 frag(Varyings i) : SV_Target
            {
                float2 screenUV = i.screenPos.xy / i.screenPos.w;

                // ---- ripples: derivative map in two flow phases
                float2 flowTex = PcTex(_FlowMap, i.uv * _FlowMap_ST.xy + _FlowMap_ST.zw).rg * 2.0 - 1.0;
                float2 drift = (flowTex + float2(_FlowVelocityX, _FlowVelocityY)) * _FlowStrength;
                float timeOffset = PcTex(_TimeOffsetMap, i.uv * _TimeOffsetMap_ST.xy + _TimeOffsetMap_ST.zw).a;
                PcFlowPhases ph = PcFlowTimers(_Time.y * _TimeScale + timeOffset);

                float2 jump = float2(_UJump, _VJump);
                float2 scale = _DerivHeightMap_ST.xy;
                float2 uvA = (i.uv - drift * ph.progA) * scale + _DerivHeightMap_ST.zw + jump * ph.cycleA;     // (with the material's offset)
                float2 uvB = (i.uv - drift * ph.progB + 0.5) * scale + _DerivHeightMap_ST.zw + jump * ph.cycleB;
                float2 slopeA = PcTex(_DerivHeightMap, uvA).ag * 2.0 - 1.0;   // a = slope along X, g = along Z
                float2 slopeB = PcTex(_DerivHeightMap, uvB).ag * 2.0 - 1.0;

                float2 slopeMix = slopeA * ph.wA + slopeB * ph.wB;            // cross-faded, before strength
                float2 slope = slopeMix * (length(drift) + _HeightScale) * _BlendScale;
                float3 n = normalize(float3(-slope.x, 1.0, -slope.y));

                // ---- directions
                float3 viewDir = normalize(i.worldPos - _WorldSpaceCameraPos);
                float3 eye = _WorldSpaceCameraPos + _CameraPositionOffset.xyz * _CameraPositionOffset.w;
                float3 specView = PcSafeNormalize(lerp(i.worldPos - eye, _FakeTargetPosition.xyz, _FakeTargetPosition.w), viewDir);
                float3 waterLight = PcSafeNormalize(
                    lerp(_WorldSpaceLightPos0.xyz, PcSafeNormalize(_WaterLightVector.xyz, float3(0, 1, 0)), _WaterLightVector.w),
                    float3(0, 1, 0));
                float3 r = normalize(reflect(viewDir, n));
                float3 nStretched = float3(n.x * _SpecularAnisotropicLevel, n.y, n.z);
                float3 rs = PcSafeNormalize(reflect(specView, nStretched), r);

                // ---- colour terms
                float3 highlight = pow(max(saturate(dot(rs, waterLight)), 1e-6), _SpecularCosinePower)
                                 * _SpecularIntensity * _SpecularColor.rgb;
                float3 lightTint = lerp(_ReflectorColor.rgb, PcLightColour(), dot(r, waterLight) * 0.5 + 0.5);
                float3 env = pow(max(texCUBE(_EnvironmentMap, r).rgb, 1e-6), _EnvironmentExponential) * _EnvironmentExposure;
                float3 mirrored = lightTint * env;

                float4 planar = (float4)0;   // the Subtle planar sample (rgb, weight)
                [branch] if (_PcWaterReflOn > 0.5)
                {
                    planar = PcPlanarReflection(screenUV, i.worldPos, n);
                    if (!PcReflClear())   // in Clear the reflection is drawn by the layer only
                        mirrored = lerp(mirrored, planar.rgb, planar.a);
                    else
                        planar.a = 0.0;
                }
                float3 reflection = max(mirrored, 0.0) + max(highlight, 0.0);

                float isFar;
                float thickness = PcThickness(PcTex(_OpaqueDepthTexture, screenUV).r, i.eyeDepth, isFar);
                float density = PcDensity(thickness, _TransDistance, _DensityExponential, _MaxDensity);
                float fresnel = PcFresnel(viewDir, n, _Reflectivity, _FresnelPower);
                float share = saturate(fresnel * density);
                float alpha = saturate(density * _WaterColor.a);
                float2 invDepthGrad = PcInvDepthGradient(i.eyeDepth, screenUV);   // shore ring for the foam (uniform flow)

                float4 result;
                float3 glint = 0.0;          // additive (Enhanced), on top in the premultiplied output
                float subtleShare;   // the share the Subtle planar colour enters with (Clear: the layer's minimum opacity)
                [branch] if (_PcWaterEnhanced > 0.5)
                {
                    // realistic water: the refracted bottom through
                    // Beer-Lambert absorption + the scattering colour, Schlick-mixed with the reflected colour (the
                    // environment x light tint, or the planar reflection where it covers; the family highlight is
                    // replaced by the two-lobe glint), opaque past the shallow edge, light foam at real shores.
                    // The scattering colour takes the light's brightness, not its hue, the ambient carries the
                    // hue, and the slope brightness (the foam detail, 0.5 on a flat spot) modulates it +-15%.
                    float detail = saturate(0.5 + 2.0 * (slopeMix.x + slopeMix.y));
                    float3 bottom = PcRefractedBottom(screenUV, n, thickness, _TransDistance);
                    float3 trans = PcTransmittance(_WaterColor.rgb, thickness, _TransDistance, isFar);
                    float3 body = PcWaterBody(bottom, trans, PcScatterColour(_WaterColor.rgb, PcScatterDetailGain(detail)));
                    // at dusk the sky part of the reflection becomes the warm dusk sheen and the share rises
                    // (PcDuskReflected; dusk factor 0 by day and at night = the plain mix exactly), the glint grows
                    float dusk = PcDuskFactor();
                    float4 duskRefl = PcDuskReflected(lightTint * env, planar, PcSchlickWater(viewDir, n), dusk, r, detail);
                    float3 finalRgb = lerp(body, duskRefl.rgb, duskRefl.a);
                    float foam = PcFoam(_OpaqueDepthTexture, screenUV, i.eyeDepth, invDepthGrad, thickness, isFar, detail);
                    float bodyAlpha = PcEnhancedAlpha(alpha, thickness, _TransDistance);
                    float3 behindBg = PcTex(_CameraOpaqueTexture, saturate(screenUV)).rgb;
                    result = PcEnhancedBlend(finalRgb, bodyAlpha, behindBg, foam);
                    glint = PcGlint(n, viewDir, waterLight) * (1.0 + kPcDuskGlint * dusk);
                    subtleShare = duskRefl.a;
                }
                else
                {
                    float3 colour = lerp(_WaterColor.rgb, reflection, share);
                    result = float4(max(colour, 0.0), alpha);
                    subtleShare = share;
                }

                // Water Reflections Clear: the soft, wavy reflection layer over the result
                // above, through the alpha / pre-mix rule so it shows over see-through water too. Off / Subtle never get here.
                [branch] if (_PcWaterReflOn > 0.5 && PcReflClear())
                {
                    float4 layer = PcClearReflection(screenUV, i.worldPos, n, thickness, subtleShare,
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
