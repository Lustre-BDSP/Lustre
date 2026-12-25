// National Dex mod: a distortion rift (NatDex.RiftTear). Unlit, transparent, both sides. A torn opening in space (the
// user's reference 2026-11-28 is for the SHAPE only: one tall crack with sharp, irregular teeth) with the DISTORTION
// WORLD inside: a dark void with slow murky teal-grey / purple fog (domain-warped noise), faint drifting specks and a
// slight wavering; only a thin faint purple glow at the torn edges, a faint haze outside; no red, no bright rim.
//  _Glow 0 = the opening: vertex colour alpha 0 on the middle line, 1 at the edge; uv = position in metres.
//  _Glow 1 = the haze: alpha 1 at the edge, 0 outside.
// _Open fades it in / out.
Shader "Udpr/RiftTear"
{
    Properties
    {
        _Void ("Void", Color) = (0.06, 0.06, 0.09, 1)
        _FogA ("Fog teal-grey", Color) = (0.34, 0.48, 0.52, 1)
        _FogB ("Fog purple", Color) = (0.50, 0.28, 0.68, 1)
        _Edge ("Edge glow", Color) = (0.55, 0.32, 0.85, 1)
        _Open ("Open", Range(0, 1)) = 1
        _Glow ("Haze only", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float4 pos : POSITION; float2 uv : TEXCOORD0; float4 col : COLOR; };
            struct Varyings { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float edge : TEXCOORD1; };

            CBUFFER_START(UnityPerMaterial)
                half4 _Void, _FogA, _FogB, _Edge;
                float _Open, _Glow;
            CBUFFER_END

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.pos = TransformObjectToHClip(i.pos.xyz);
                o.uv = i.uv;
                o.edge = i.col.a;
                return o;
            }

            float hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                float a = hash(i), b = hash(i + float2(1, 0)), c = hash(i + float2(0, 1)), d = hash(i + float2(1, 1));
                float2 u = f * f * (3 - 2 * f);
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }
            float fbm(float2 p)
            {
                float v = 0, a = 0.5;
                for (int k = 0; k < 4; k++) { v += a * noise(p); p = p * 2.03 + 11.7; a *= 0.5; }
                return v;
            }
            // faint specks of debris drifting slowly upward
            float specks(float2 p, float t)
            {
                p.y -= t * 0.08;
                float2 c = floor(p), f = frac(p) - 0.5;
                float h = hash(c);
                if (h < 0.9) return 0;
                float2 off = float2(hash(c + 7.1), hash(c + 3.3)) - 0.5;
                return smoothstep(0.09, 0.0, length(f - off * 0.6)) * (0.5 + 0.5 * h);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float t = _Time.y;
                float2 p = i.uv;
                if (_Glow > 0.5)
                {
                    float w = 0.7 + 0.3 * noise(float2(p.y * 3 + t * 0.4, t * 0.2));
                    return half4(_Edge.rgb, 0.22 * i.edge * i.edge * w * _Open);
                }
                // the Distortion World: a wavering, domain-warped murky fog over a dark void
                float2 q = p + 0.04 * float2(sin(p.y * 3 + t * 0.8), sin(p.x * 4 - t * 0.6));
                float2 w = float2(fbm(q * 1.3 + t * 0.03), fbm(q * 1.3 - t * 0.025 + 5.2));
                float a = fbm(q * 1.6 + w * 1.8 + float2(t * 0.02, -t * 0.015));
                float b = fbm(q * 2.4 - w * 1.2 + 9.1);
                half3 col = _Void.rgb;
                col = lerp(col, _FogA.rgb, smoothstep(0.32, 0.75, a) * 0.9);
                col = lerp(col, _FogB.rgb, smoothstep(0.38, 0.8, b) * 0.85);
                col += specks(p * 7, t) * half3(0.7, 0.65, 0.8) * 0.7;
                // the torn edge: a thin faint purple glow
                float e = smoothstep(0.82, 1.0, i.edge);
                col = lerp(col, _Edge.rgb * (0.75 + 0.25 * noise(float2(p.y * 18, t * 2))), e * 0.8);
                return half4(col, 0.97 * _Open);
            }
            ENDHLSL
        }
    }
}
