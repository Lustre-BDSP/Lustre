// PC platform layer: Shield's premultiplied M_Mask blend around the selected geometry.
Shader "Hidden/Lustre/GalarBackdrop"
{
    Properties { _GalarTint ("Backdrop colour", Vector) = (0,0,0,0) }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Backdrop"
            // PcGalarBackdrop marks the selected battlers with bit 0x40 (their own
            // programs, so every pixel they drew and no other). The mark is
            // cleared here: the later fire and smoke masks compare the low bits.
            Stencil { Ref 64 ReadMask 64 WriteMask 64 Comp NotEqual Pass Keep Fail Zero ZFail Keep }
            ZTest Always ZWrite Off Cull Off Blend Off
            ColorMask RGB
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Screen
            #pragma fragment Tint
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D_FLOAT(_GalarScene);
            float4 _GalarTint;
            float4 Screen(uint id : SV_VertexID) : SV_POSITION { return GetFullScreenTriangleVertexPosition(id); }
            float4 Tint(float4 p : SV_POSITION) : SV_Target
            {
                // M_Mask writes saturate(colour)*saturate(alpha) and alpha over the
                // scene before Shield's display transfer (gamma 2.2), so it blends
                // linear light. BDSP's picture is display encoded here.
                float3 scene=pow(max(LOAD_TEXTURE2D(_GalarScene,int2(p.xy)).rgb,0),2.2);
                float3 light=lerp(scene,saturate(_GalarTint.rgb),saturate(_GalarTint.a));
                return float4(pow(light,1/2.2),1);
            }
            ENDHLSL
        }
    }
}
