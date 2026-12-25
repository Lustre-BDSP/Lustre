// Lustre, URP: destination = source + _PcAddScale x addend (rgba, one draw, float maths) - PcPlatform.PcEffectFrame.BlitAddScaled.
// Used by the game's depth of field switched Off in Options: the picture keeps the composite's time-of-day haze term
// (a scaled add of the stronger-blurred copy) without the focus blur. Source = Blitter's _BlitTexture; addend sampled at the same
// texture coordinate, bilinear, clamped.
Shader "Hidden/uDPR/AddScaled"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off
        Pass
        {
            Name "AddScaled"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            TEXTURE2D(_PcAddend);
            float _PcAddScale;
            float4 Frag(Varyings input) : SV_Target
            {
                float4 s = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, input.texcoord.xy);
                float4 a = SAMPLE_TEXTURE2D(_PcAddend, sampler_LinearClamp, input.texcoord.xy);
                return s + _PcAddScale * a;
            }
            ENDHLSL
        }
    }
}
