// PC platform layer: Shield battle zoom for coincident camera origins.
Shader "Hidden/Lustre/GalarRadial"
{
    Properties { _MainTex ("Scene", 2D) = "white" {} }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            ZTest Always ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment Zoom
            #include "UnityCG.cginc"
            Texture2D<float4> _MainTex;
            SamplerState sampler_linear_clamp;
            float4 _LustreGalarZoom;

            float4 Zoom(v2f_img input) : SV_Target
            {
                float2 center = _LustreGalarZoom.xy;
                #if UNITY_UV_STARTS_AT_TOP
                    center.y = -center.y;
                #endif
                float2 ndc = input.uv * 2.0 - 1.0;
                float2 delta = (center - ndc) * _LustreGalarZoom.z;
                int taps = (int)_LustreGalarZoom.w;
                float4 sum = 0;
                [loop] for (int i = 0; i < taps; i++)
                {
                    // Perspective tap bounds preserve direction at the screen edge.
                    float2 p = ndc + delta * i;
                    p /= max(1.0, max(abs(p.x), abs(p.y)));
                    sum += _MainTex.SampleLevel(sampler_linear_clamp, p * 0.5 + 0.5, 0);
                }
                return sum / taps;
            }
            ENDHLSL
        }
    }
}
