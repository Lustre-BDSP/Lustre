// Lustre, URP: a picture without what is no number: a texel with an infinite or invalid channel becomes black, every other one stays bit
// for bit - PcPlatform.PcEffectFrame.Finite. One such pixel would fill the bloom's small levels and come back as a white box.
Shader "Hidden/uDPR/Finite"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off
        Pass
        {
            Name "Finite"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma disable_fastmath
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            float4 Frag(Varyings input) : SV_Target
            {
                float4 c = LOAD_TEXTURE2D_X(_BlitTexture, uint2(input.positionCS.xy));
                // (all exponent bits set: infinite or no number, whatever a compiler makes of isnan)
                return any((asuint(c) & 0x7F800000u) == 0x7F800000u) ? float4(0.0, 0.0, 0.0, 0.0) : c;
            }
            ENDHLSL
        }
    }
}
