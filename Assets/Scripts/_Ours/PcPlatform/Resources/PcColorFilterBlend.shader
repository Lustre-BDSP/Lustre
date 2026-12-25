// Lustre: the battle colour filter (Dpr.Rendering.ColorFilter, shader Dpr/PostEffect/ColorFiler) as a blended full-screen
// draw. The game's filter samples the camera's picture and writes lerp(picture, _Color.rgb, _Color.a) back into it; on the
// PC the after-stack run made that a draw reading the very target it writes (undefined on Vulkan - AMD gave blocks of garbage
// colour in the battle sky). The same result from the blend unit: _Color drawn with SrcAlpha / OneMinusSrcAlpha over the
// picture, alpha left alone (the game's filter keeps the picture's alpha) - nothing is read from the screen.
Shader "Hidden/uDPR/ColorFilterBlend"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
    }
    SubShader
    {
        ZWrite Off ZTest Always Cull Off
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask RGB
        Pass
        {
            Name "ColorFilterBlend"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5      // SV_VertexID and integer bit operations
            float4 _Color;
            // one triangle covering the screen, from the vertex index (DrawProcedural, 3 vertices, no mesh or matrices)
            float4 Vert(uint id : SV_VertexID) : SV_POSITION
            {
                float2 p = float2((id << 1) & 2, id & 2);
                return float4(p * 2.0 - 1.0, 0.5, 1.0);
            }
            float4 Frag() : SV_Target
            {
                return _Color;
            }
            ENDHLSL
        }
    }
}
