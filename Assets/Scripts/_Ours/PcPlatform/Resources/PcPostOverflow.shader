// Lustre, URP: the part of the picture above 1 before URP's post-processing, added back after it (PcPlatform.PcPostOverflow).
// URP's post-processing (UberPost, LDR colour grading) clamps the picture to 1. The game renders in gamma colour space into a
// float buffer and its additive effects (a hit's glow and sparks) go above 1 there; the game's own bloom, after the camera
// stack, turns that into their halo. When the upscale's post-processing runs after the effects (PcUpscaling), the clamp took
// it away. Blit source: the picture just before post-processing (render resolution: the overflow taken per texel, then
// filtered bilinear); drawn additively over the post-processed picture.
Shader "Hidden/uDPR/PostOverflow"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off
        Pass
        {
            Name "Overflow"
            Blend One One
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            half3 Over(float2 uv)
            {
                return max(SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_PointClamp, uv, 0).rgb - 1.0, 0.0);
            }
            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.texcoord.xy;
                float4 ts = _BlitTexture_TexelSize;
                if (ts.z <= 0.0)
                {
                    // (no texel size bound: the filtered picture's overflow, as before)
                    half3 c = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).rgb;
                    return half4(max(c - 1.0, 0.0), 0.0);
                }
                // the overflow of each of the four source texels, then filtered (bilinear): filtering first lost the part of a
                // bright texel's overflow that its dark neighbour averaged away (between 0 and 2: 0 instead of 0.5). The same at
                // texel centres.
                float2 p = uv * ts.zw - 0.5;
                float2 f = frac(p);
                float2 b = (floor(p) + 0.5) * ts.xy;
                half3 o00 = Over(b), o10 = Over(b + float2(ts.x, 0.0)), o01 = Over(b + float2(0.0, ts.y)), o11 = Over(b + ts.xy);
                return half4(lerp(lerp(o00, o10, f.x), lerp(o01, o11, f.x), f.y), 0.0);
            }
            ENDHLSL
        }
    }
}
