// Lustre, URP: the Brightness and Reduce Flashing options (PcPlatform.PcScreenAdjust), drawn on a 3D stack's finished picture after
// the game's image effects (PcImageEffects). Source = Blitter's _BlitTexture.
//   pass 0 Mean     into a 1x1 texture: the picture's mean luminance (8 x 8 samples) -> g; the limited mean -> r: above
//                   _PcFloor the previous frame's limited mean (_PcHistory, r) may rise at most _PcRise this frame (a bright flash
//                   is held back); below it, and for darker frames, the picture passes (fades from black are not slowed)
//   pass 1 Apply    out = (source x min(1, limited / mean)) ^ _PcExponent  (exponent 1 and factor 1 = the picture unchanged)
Shader "Hidden/uDPR/ScreenAdjust"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
        TEXTURE2D(_PcHistory);
        TEXTURE2D(_PcMean);
        float _PcRise;
        float _PcExponent;
        float _PcLimit;
        float _PcFloor;
        float Luma(float3 c) { return dot(saturate(c), float3(0.2126, 0.7152, 0.0722)); }
        ENDHLSL
        Pass
        {
            Name "Mean"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(Varyings input) : SV_Target
            {
                float sum = 0;
                [unroll] for (int y = 0; y < 8; y++)
                    [unroll] for (int x = 0; x < 8; x++)
                        sum += Luma(SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, float2((x + 0.5) / 8.0, (y + 0.5) / 8.0), 3).rgb);
                float mean = sum / 64.0;
                // (_PcRise 1000: no history yet - a new 1x1 texture's contents are undefined, so it is not read: the mean passes)
                float limited = mean;
                if (_PcLimit > 0.5 && mean > _PcFloor && _PcRise < 999.0)
                {
                    float prev = SAMPLE_TEXTURE2D(_PcHistory, sampler_PointClamp, float2(0.5, 0.5)).r;
                    limited = min(mean, max(_PcFloor, prev + _PcRise));
                }
                return float4(limited, mean, 0, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "Apply"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(Varyings input) : SV_Target
            {
                float4 s = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, input.texcoord.xy);
                float factor = 1.0;
                if (_PcLimit > 0.5)
                {
                    float2 m = SAMPLE_TEXTURE2D(_PcMean, sampler_PointClamp, float2(0.5, 0.5)).rg;
                    factor = m.g > 0.001 ? min(1.0, m.r / m.g) : 1.0;
                }
                float3 c = max(s.rgb * factor, 0);
                if (_PcExponent != 1.0)
                    c = pow(c, _PcExponent);
                return float4(c, s.a);
            }
            ENDHLSL
        }
    }
}
