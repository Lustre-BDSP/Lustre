// Hidden/Lustre/WaterGrab - replacement for the background-grab water family (clean-room).
// Base look: from a written specification of the family's shader. Options (planar reflection, Realistic): PcWaterOptions.
Shader "Hidden/Lustre/WaterGrab"
{
    Properties
    {
        // Names and types are what the game's water materials carry (PcWater swaps the shader, the values stay the material's).
        // Those materials set every number and colour themselves, so the defaults here are only neutral values.
        // Default that matters: some of the game's materials leave this texture slot empty.
        _FlowMap ("Current direction (RG)", 2D) = "gray" {}  // (gray: no current)
        _FlowSpeed ("Speed of the current", Float) = 0
        // Default that matters: some of the game's materials leave this texture slot empty.
        _NormalMap ("Ripples", 2D) = "bump" {}  // (bump: a flat surface)
        _AddColorTex ("Glow on top", 2D) = "black" {}

        _WaterColor ("Colour and opacity of deep water", Color) = (1,1,1,1)
        _TransDistance ("Depth at which the water closes", Float) = 1
        _DensityExponential ("Curve of the depth fade", Float) = 1
        _MaxDensity ("Highest opacity from depth", Float) = 1
        _RefractionScale ("Shift of the ground behind the ripples", Float) = 0

        _SkyColor ("Mirrored sky", Color) = (1,1,1,1)
        _Reflectivity ("Mirror share seen from above", Float) = 0
        _FresnelPower ("Curve towards the grazing angle", Float) = 1

        _SpecularColor ("Sun spot colour", Color) = (1,1,1,1)
        _SpecularIntensity ("Sun spot brightness", Float) = 0
        _SpecularCosinePower ("Sun spot sharpness", Float) = 1
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Opaque" }

        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5      // (5.0 would ask for tessellation, which phones do not have)
            #pragma vertex vert
            #pragma fragment frag

            #include "PcWaterCommon.hlsl"

            sampler2D _FlowMap;     float4 _FlowMap_ST;
            sampler2D _AddColorTex; float4 _AddColorTex_ST;
            sampler2D _NormalMap;   float4 _NormalMap_ST;

            float  _FlowSpeed;
            float4 _SkyColor;
            float4 _WaterColor;
            float  _Reflectivity;
            float  _FresnelPower;
            float  _RefractionScale;
            float  _DensityExponential;
            float  _TransDistance;
            float  _MaxDensity;
            float4 _SpecularColor;
            float  _SpecularCosinePower;
            float  _SpecularIntensity;

            // Refraction size: a horizontal tilt of 0.01 shifts the background by 20 pixels of a
            // 1080-line screen, x _RefractionScale x density (uncapped) x the surface's own reversed depth-buffer value.
            // Taken on 1080 lines and scaled with the screen height, so the wobble keeps its size relative to the picture.
            static const float kRefractionPixelsPerTilt = 2000.0;   // at the reference height
            static const float kReferenceLines = 1080.0;
            static const float kCycleSeconds = 2.0;

            struct Attributes
            {
                float4 vertex  : POSITION;
                float3 normal  : NORMAL;
                float4 tangent : TANGENT;    // w = handedness
                float4 color   : COLOR;      // r = specular mask
                float4 uv      : TEXCOORD0;  // xy = mesh UV
            };

            struct Varyings
            {
                float4 pos       : SV_POSITION;
                float2 uv        : TEXCOORD0;
                float3 worldPos  : TEXCOORD1;
                float4 screenPos : TEXCOORD2;
                float  eyeDepth  : TEXCOORD3;
                float3 worldN    : TEXCOORD4;
                float3 worldT    : TEXCOORD5;
                float3 worldB    : TEXCOORD6;
                float  specMask  : TEXCOORD7;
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

                // normals go to world space with the inverse transpose (row vector x WorldToObject)
                float3 n = PcSafeNormalize(mul(v.normal, (float3x3)unity_WorldToObject), float3(0, 1, 0));
                float3 t = PcSafeNormalize(mul((float3x3)unity_ObjectToWorld, v.tangent.xyz), float3(1, 0, 0));
                float handedness = v.tangent.w * unity_WorldTransformParams.w;
                o.worldN = n;
                o.worldT = t;
                o.worldB = cross(n, t) * handedness;
                o.specMask = v.color.r;
                return o;
            }

            // DXT5nm-style: x = alpha (scaled by red, Unity's packing), y = green, z reconstructed.
            float3 UnpackNormalAG(float4 s)
            {
                float2 xy = float2(s.r * s.a, s.g) * 2.0 - 1.0;
                return float3(xy, sqrt(max(1.0 - saturate(dot(xy, xy)), 0.0)));
            }

            float4 frag(Varyings i) : SV_Target
            {
                float2 screenUV = i.screenPos.xy / i.screenPos.w;

                // ---- two flow phases at a fixed rate
                float2 drift = (PcTex(_FlowMap, i.uv * _FlowMap_ST.xy + _FlowMap_ST.zw).rg - 0.5) * _FlowSpeed;
                PcFlowPhases ph = PcFlowTimers(_Time.y / kCycleSeconds);

                float2 uvN = i.uv * _NormalMap_ST.xy + _NormalMap_ST.zw;
                float3 nA = UnpackNormalAG(PcTex(_NormalMap, uvN + drift * ph.progA));
                float3 nB = UnpackNormalAG(PcTex(_NormalMap, uvN + drift * ph.progB));
                float2 slopes = nA.xy / max(nA.z, 1e-3) * ph.wA + nB.xy / max(nB.z, 1e-3) * ph.wB;
                float3 nT = normalize(float3(slopes, 1.0));

                float3 baseN = normalize(i.worldN);
                float3 n = PcSafeNormalize(i.worldT * nT.x + i.worldB * nT.y + baseN * nT.z, baseN);

                // ---- additive colour, same drift and timers
                float2 uvAdd = i.uv * _AddColorTex_ST.xy + _AddColorTex_ST.zw;
                float3 addColour = PcTex(_AddColorTex, uvAdd + drift * ph.progA).rgb * ph.wA
                                 + PcTex(_AddColorTex, uvAdd + drift * ph.progB).rgb * ph.wB;

                // ---- density (camera depth) and refraction
                float isFar;
                float thickness = PcThickness(PcTex(_CameraDepthTexture, screenUV).r, i.eyeDepth, isFar);
                // NOT capped at 1 after the _MaxDensity multiply (shipped materials go up to 4); drives the tint amount,
                // the reflection share and the refraction shift. Amounts above 1 extrapolate past the target colour.
                float density = PcDensityUncapped(thickness, _TransDistance, _DensityExponential, _MaxDensity);
                float2 invDepthGrad = PcInvDepthGradient(i.eyeDepth, screenUV);   // shore ring for the foam (uniform flow)

                bool enhanced = _PcWaterEnhanced > 0.5;
                float refrScale = _RefractionScale * (enhanced ? 1.0 + _PcWaterLook.z : 1.0);
                float2 screenPx = max(_ScreenParams.xy, 1.0);
                float pixelsPerTilt = kRefractionPixelsPerTilt * (screenPx.y / kReferenceLines)
                                    * refrScale * density * PcSurfaceReversedDepth(i.eyeDepth);
                float2 shiftPixels = -n.xz * pixelsPerTilt;     // against world X tilt in u, against world Z tilt in v
                float2 refrUV = saturate(screenUV + shiftPixels / screenPx);
                // (Ours: a shifted sample that lands on something in front of the water - a pillar beside it - would put
                // that object's colour on the water outside its outline: the unshifted background there instead)
                // compared with the water surface at the shifted point (the plane's 1 / depth is linear on screen): a bottom
                // nearer than this pixel's water is still under the water there
                float sceneEyeR = PcEyeDepthFromDevice(PcTex(_CameraDepthTexture, refrUV).r);
                float invSurfR = 1.0 / max(i.eyeDepth, 1e-5) + dot(invDepthGrad, refrUV - screenUV);
                float surfR = invSurfR > 1e-6 ? 1.0 / invSurfR : i.eyeDepth;
                if (sceneEyeR < surfR)
                    refrUV = screenUV;
                float3 background = PcTex(_CameraOpaqueTexture, refrUV).rgb;

                float3 viewDir = normalize(i.worldPos - _WorldSpaceCameraPos);
                float fresnel = PcFresnel(viewDir, n, _Reflectivity, _FresnelPower);
                float share = fresnel * density;                                      // unclamped

                bool clear = _PcWaterReflOn > 0.5 && PcReflClear();   // Water Reflections Clear
                float3 sky = _SkyColor.rgb;
                float4 planar = (float4)0;   // the Subtle planar sample (rgb, weight)
                [branch] if (_PcWaterReflOn > 0.5)
                {
                    // screen-combined with _SkyColor, never replacing it (the sky colour is often the
                    // water's own glow). Only brightens: dark reflected rocks leave the glow, bright lamps lift it.
                    // Each channel of the reflection capped at 0.5 before the combine, so a white
                    // waterfall only tints the glow pale and never reaches white (coverage still from the uncapped read).
                    // The screen combine stays in Clear too (without it
                    // Clear shows less than Subtle on the Victory Road pool); the Clear layer only adds on top.
                    planar = PcPlanarReflection(screenUV, i.worldPos, n);
                    sky = PcScreen(sky, min(planar.rgb, kPcReflCap) * planar.a);
                }
                sky += addColour;

                float3 r = reflect(viewDir, n);
                float3 highlight = pow(max(saturate(dot(r, PcLightDir())), 1e-6), _SpecularCosinePower)
                                 * _SpecularIntensity * _SpecularColor.rgb * saturate(i.specMask);

                float3 result;
                float subtleShare;   // the reflection share (0..1) the planar reflection enters with (Clear: the layer's minimum opacity)
                [branch] if (enhanced)
                {
                    // realistic water: the bottom
                    // is this family's own refracted background (scale x (1 + _PcWaterLook.z) above); its scattering colour
                    // is the sky colour + add colour (its glow, not darkened), so glowing pools stay glowing where deep and
                    // turn clear in the shallows. Schlick-mixed with the reflected sky (planar screen-combined, + add
                    // colour, as in the base look); the family highlight is replaced by the two-lobe glint, masked by the
                    // vertex red like the highlight.
                    // The glow's deep parts move with the add colour (+-15%, add colour brightness
                    // 0..1, 0.5 = unchanged). The light's brightness and hue do not enter: this family's scattering colour
                    // is its own glow, not light-lit.
                    float3 trans = PcTransmittance(_WaterColor.rgb, thickness, _TransDistance, isFar);
                    // measured against the add colour texture's own average, only brightening
                    float3 scatter = (_SkyColor.rgb + addColour)
                                   * PcScatterDetailGainBrighten(PcLuma(addColour), PcLuma(PcTexMean2(_AddColorTex, uvAdd + drift * ph.progA, uvAdd + drift * ph.progB, ph.wA, ph.wB)));
                    float3 body = PcWaterBody(background, trans, scatter);
                    float3 finalRgb = PcFresnelMix(body, sky, viewDir, n);
                    float detail = saturate(PcLuma(addColour) * 2.0 + length(slopes) * 2.0);
                    float foam = PcFoam(_CameraDepthTexture, screenUV, i.eyeDepth, invDepthGrad, thickness, isFar, detail);
                    finalRgb = lerp(finalRgb, PcFoamColour(finalRgb), foam);   // never darker than the water it covers
                    finalRgb += PcGlint(n, viewDir, PcLightDir()) * saturate(i.specMask);
                    result = max(finalRgb, 0.0);
                    subtleShare = PcSchlickWater(viewDir, n);
                }
                else
                {
                    float3 waterColour = lerp(background, _WaterColor.rgb, density * _WaterColor.a);   // unclamped
                    float3 colour = lerp(waterColour, sky, share) + max(highlight, 0.0);
                    result = max(colour, 0.0);
                    subtleShare = saturate(share);
                }

                // Water Reflections Clear: the same soft, wavy layer over the glow (the
                // result above, Subtle screen combine included). A dark reflection darkens the glow part of the
                // way, a bright one lifts it (PcClearOverOpaque, kPcClearDarken). Off / Subtle never get here.
                [branch] if (clear)
                {
                    float4 layer = PcClearReflection(screenUV, i.worldPos, n, thickness, subtleShare,
                                                     _CameraDepthTexture, i.eyeDepth, invDepthGrad);
                    result = PcClearOverOpaque(result, layer);
                }
                return float4(result, 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
