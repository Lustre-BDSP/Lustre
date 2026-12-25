// PC platform layer: Legends Arceus radial and history passes.
Shader "Hidden/Lustre/HisuiPost"
{
    Properties { _MainTex ("Scene", 2D) = "white" {} }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZTest Always ZWrite Off Cull Off
        HLSLINCLUDE
        #include "UnityCG.cginc"
        Texture2D<float4> _MainTex;
        SamplerState sampler_linear_clamp;
        float4 _LustreHisuiLens, _LustreHisuiWarp, _LustreHisuiGrade;
        ENDHLSL
        Pass
        {
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment Radial
            float4 Radial(v2f_img input) : SV_Target
            {
                float2 center = _LustreHisuiLens.xy;
                #if UNITY_UV_STARTS_AT_TOP
                    center.y = 1.0 - center.y;
                #endif
                float2 delta = input.uv - center;
                // ha_radial_blur uses a fixed picture aspect. The radius
                // attenuates tap displacement only, without a final crossfade.
                float distanceFromCenter = length(delta * float2(16.0 / 9.0, 1.0));
                float falloff = saturate(distanceFromCenter / max(0.001, _LustreHisuiLens.w));
                float2 stepUV = delta * (falloff * _LustreHisuiLens.z / 4.0);
                float4 sum = 0;
                [unroll] for (int i = 0; i < 4; i++)
                    sum += _MainTex.SampleLevel(sampler_linear_clamp,input.uv - i * stepUV,0);
                return sum * 0.25;
            }
            ENDHLSL
        }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ColorMask RGB
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment History
            float4 History(v2f_img input) : SV_Target
            {
                float sine, cosine;
                sincos(_LustreHisuiWarp.y,sine,cosine);
                #if UNITY_UV_STARTS_AT_TOP
                    sine = -sine;
                #endif
                float2 p = input.uv - 0.5;
                p = float2(dot(p,float2(cosine,sine)),dot(p,float2(-sine,cosine)));
                float2 uv = clamp(0.5 + p * _LustreHisuiWarp.z,0.005,0.995);
                float3 rgb = _MainTex.SampleLevel(sampler_linear_clamp,uv,0).rgb;
                // ha_feedback_effect offsets HSV additively, then scales
                // contrast about 0.5. Zero saturation offset is neutral.
                float4 g = _LustreHisuiGrade;
                float hi = max(rgb.r,max(rgb.g,rgb.b));
                float span = hi - min(rgb.r,min(rgb.g,rgb.b));
                float hue = hi == rgb.r ? rgb.g - rgb.b :
                    hi == rgb.g ? rgb.b - rgb.r + 2.0 * span : rgb.r - rgb.g + 4.0 * span;
                hue = hue / (6.0 * span + 1e-10) + g.x;
                float saturation = saturate(span / (hi + 1e-10) + g.y);
                float value = saturate(hi + g.z);
                float3 wheel = abs(frac(hue + float3(0,2.0/3.0,1.0/3.0)) * 6.0 - 3.0);
                rgb = value * lerp(1.0,saturate(wheel - 1.0),saturation);
                return float4((rgb - 0.5) * max(0.0,g.w) + 0.5,_LustreHisuiWarp.x);
            }
            ENDHLSL
        }
    }
}
