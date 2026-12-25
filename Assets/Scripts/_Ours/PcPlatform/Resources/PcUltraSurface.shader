// PC platform layer: a battle surface of Ultra Sun drawn by its own combiner program (UltraSurfaces).
// The six stages of the 3DS's PICA200 read their inputs and operations from the material, so one shader runs every program.
Shader "Hidden/Lustre/UltraSurface"
{
    Properties
    {
        [HideInInspector] _PSource ("Source blend", Float) = 1
        [HideInInspector] _PTarget ("Target blend", Float) = 0
        [HideInInspector] _PDepth ("Depth write", Float) = 1
        [HideInInspector] _PCull ("Cull", Float) = 2
        [HideInInspector] _PStencil ("Stencil value", Float) = 0
        [HideInInspector] _PStencilTest ("Stencil test", Float) = 8
        [HideInInspector] _PStencilPass ("Stencil action", Float) = 0
        [HideInInspector] _PTex0 ("Unit 0", 2D) = "black" {}
        [HideInInspector] _PTex1 ("Unit 1", 2D) = "black" {}
        [HideInInspector] _PTex2 ("Unit 2", 2D) = "black" {}
        [HideInInspector] _PTables ("Light tables", 2D) = "black" {}
        _FixMultiplierColor ("Move tint", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Blend [_PSource] [_PTarget]
            ZTest LEqual ZWrite [_PDepth] Cull [_PCull]
            Stencil { Ref [_PStencil] Comp [_PStencilTest] Pass [_PStencilPass] }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "UnityCG.cginc"
            sampler2D _PTex0, _PTex1, _PTex2, _PTables;
            // Per stage: colour and alpha sources, colour and alpha operands / operations, scales, what goes to the buffer.
            float4 _PInputs[6], _PWork[6], _PConstant[6];
            float4 _PPlace0, _PPlace1, _PPlace2;    // scale, offset from the mesh's UVs
            float4 _PReads;                         // per unit: 0 the mesh's UVs, 1 the normal the camera sees, 2 its second UVs
            float4 _PEdge, _PEdgeOn;                // rim power, scale, highlight power, scale / from behind, highlight, rim, any
            float4 _PTableInput, _PTableScale;      // of shadow, highlight and light (red, green, blue)
            float4 _PLight;                         // towards the light; w: alpha at and below which nothing is drawn, or -1
            fixed4 _FixMultiplierColor;
            float _PcLinearTarget;
            struct Surface
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float3 view : TEXCOORD2;
                float4 edge : TEXCOORD3;
                float2 second : TEXCOORD4;
            };
            struct Mesh
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 texcoord : TEXCOORD0;
                float2 second : TEXCOORD1;
            };
            Surface Vertex(Mesh v)
            {
                Surface o;
                float3 p = mul(unity_ObjectToWorld,v.vertex).xyz;
                o.position = UnityWorldToClipPos(p);
                o.uv = float2(v.texcoord.x,1.0 - v.texcoord.y);
                o.second = float2(v.second.x,1.0 - v.second.y);
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.view = _WorldSpaceCameraPos.xyz - p;
                // The game's vertex program, in the camera's space, where the viewer is straight ahead.
                float3 n = normalize(mul((float3x3)UNITY_MATRIX_V,o.normal));
                float3 l = mul((float3x3)UNITY_MATRIX_V,_PLight.xyz);
                float behind = max(0.0,dot(n,-l)) * (0.5 + 0.5 * max(0.0,-l.z));
                float highlight = _PEdge.w * pow(clamp(dot(n,normalize(l + float3(0,0,1))),1e-6,1.0),_PEdge.z);
                float rim = _PEdge.y * pow(max(1.0 - saturate(n.z),1e-6),_PEdge.x);
                o.edge = _PEdgeOn.w > 0.5 ? float4(0.0,behind,highlight,rim) * float4(0.0,_PEdgeOn.xyz) : 1.0;
                return o;
            }
            float4 Unit(sampler2D image,Surface s,float4 place,float reads,float2 seen)
            {
                return tex2D(image,(reads < 0.5 ? s.uv : reads < 1.5 ? seen : s.second) * place.xy + place.zw);
            }
            float Digit(float packed,int n) { return floor(fmod(packed / pow(16.0,n) + 0.001,16.0)); }
            float4 Source(float s,float4 edge,float4 table2,float4 t0,float4 t1,float4 t2,float4 buffer,float4 constant,float4 previous)
            {
                return s < 0.5 ? edge : s < 1.5 ? 1.0 : s < 2.5 ? table2 : s < 3.5 ? t0 : s < 4.5 ? t1 : s < 5.5 ? t2 :
                    s > 14.5 ? previous : s > 13.5 ? constant : s > 12.5 ? buffer : 0.0;
            }
            float3 Colour(float4 v,float op)
            {
                float k = floor(op * 0.5 + 0.01);
                float3 c = k < 0.5 ? v.rgb : k < 1.5 ? v.aaa : k < 2.5 ? v.rrr : k < 4.5 ? v.ggg : v.bbb;
                return fmod(op + 0.01,2.0) > 0.5 ? 1.0 - c : c;
            }
            float Alpha(float4 v,float op)
            {
                float k = floor(op * 0.5 + 0.01);
                float c = k < 0.5 ? v.a : k < 1.5 ? v.r : k < 2.5 ? v.g : v.b;
                return fmod(op + 0.01,2.0) > 0.5 ? 1.0 - c : c;
            }
            float3 Combine(float mode,float3 a,float3 b,float3 c)
            {
                return mode < 0.5 ? a : mode < 1.5 ? a * b : mode < 2.5 ? a + b : mode < 3.5 ? a + b - 0.5 :
                    mode < 4.5 ? lerp(b,a,c) : mode < 5.5 ? a - b : mode < 8.5 ? a * b + c : min(a + b,1.0) * c;
            }
            float4 Fragment(Surface s) : SV_Target
            {
                float3 n = normalize(s.normal), l = _PLight.xyz, v = normalize(s.view);
                float2 seen = 0.5 + 0.5 * normalize(mul((float3x3)UNITY_MATRIX_V,n)).xy;
                float4 t0 = Unit(_PTex0,s,_PPlace0,_PReads.x,seen);
                float4 t1 = Unit(_PTex1,s,_PPlace1,_PReads.y,seen);
                float4 t2 = Unit(_PTex2,s,_PPlace2,_PReads.z,seen);
                // Light tables: the input is the angle to the viewer (2), to the light (3) or of the highlight (0).
                float3 facing = float3(dot(n,normalize(v + l)),dot(n,v),dot(n,l));
                float4 tables = float4(0,0,0,1);
                for (int c = 0; c < 3; c++)
                {
                    float at = _PTableInput[c] < 1.0 ? facing.x : _PTableInput[c] < 2.5 ? facing.y : facing.z;
                    tables[c] = min(tex2D(_PTables,float2(at * 0.5 + 0.501953125,0.5))[c] * _PTableScale[c],1.0);
                }
                float4 previous = s.edge, buffer = 0, pending = 0;
                for (int i = 0; i < 6; i++)
                {
                    float4 inputs = _PInputs[i], work = _PWork[i], k = _PConstant[i];
                    float3 a[3]; float w[3];
                    for (int j = 0; j < 3; j++)
                    {
                        a[j] = Colour(Source(Digit(inputs.x,j),s.edge,tables,t0,t1,t2,buffer,k,previous),Digit(inputs.z,j));
                        w[j] = Alpha(Source(Digit(inputs.y,j),s.edge,tables,t0,t1,t2,buffer,k,previous),Digit(inputs.w,j));
                    }
                    float2 scale = float2(exp2(Digit(work.z,0)),exp2(Digit(work.z,1)));
                    previous = saturate(float4(Combine(work.x,a[0],a[1],a[2]) * scale.x,
                        Combine(work.y,w[0],w[1],w[2]).x * scale.y));
                    buffer = pending;
                    if (Digit(work.w,0) > 0.5) pending.rgb = previous.rgb;
                    if (Digit(work.w,1) > 0.5) pending.a = previous.a;
                }
                if (previous.a <= _PLight.w) discard;
                previous.rgb = saturate(previous.rgb * _FixMultiplierColor.rgb);
                // The stages mix encoded colours, as the picture holds them unless a pass collects linear light.
                if (_PcLinearTarget > 0.5) previous.rgb = lerp(previous.rgb / 12.92,pow((previous.rgb + 0.055) / 1.055,2.4),step(0.04045,previous.rgb));
                return previous;
            }
            ENDHLSL
        }
    }
}
