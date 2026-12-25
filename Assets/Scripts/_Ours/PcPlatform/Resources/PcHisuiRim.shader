// PC platform layer: Legends Arceus character light override.
Shader "Hidden/Lustre/HisuiRim"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+1" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZTest LEqual ZWrite Off Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vertex
            #pragma fragment Rim
            #include "UnityCG.cginc"
            float4 _EdgeColor, _HisuiTint;
            float _EdgePower, _PcLinearTarget;
            struct Surface
            {
                float4 position : SV_POSITION;
                float3 view : TEXCOORD0;
                float3 normal : TEXCOORD1;
            };
            Surface Vertex(appdata_base v)
            {
                Surface o;
                float3 p = mul(unity_ObjectToWorld,v.vertex).xyz;
                o.view = _WorldSpaceCameraPos.xyz - p;
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.position = UnityWorldToClipPos(p + normalize(o.view) * 0.001);
                return o;
            }
            float4 Rim(Surface s) : SV_Target
            {
                // ha_light selects the packed override only for positive power.
                if ((_EdgePower <= 0.0 || _EdgeColor.a <= 0.0) && _HisuiTint.a <= 0.0) return 0;
                float facing = clamp(dot(normalize(s.normal),normalize(s.view)),0.00001,1.0);
                float opacity = _EdgePower > 0.0 ? _EdgeColor.a * pow(1.0 - facing,_EdgePower) : 0.0;
                // ha_light composites the object tint after the rim. Combine
                // both into a single premultiplied pass before encoding.
                float3 light = lerp(_EdgeColor.rgb * opacity,_HisuiTint.rgb,_HisuiTint.a);
                opacity = lerp(opacity,1.0,_HisuiTint.a);
                if (_PcLinearTarget < 0.5)
                {
                    light = saturate(light);
                    light = lerp(12.92 * light,1.055 * pow(light,1.0/2.4) - 0.055,step(0.0031308,light));
                }
                return float4(light,opacity);
            }
            ENDHLSL
        }
    }
}
