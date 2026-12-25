// National Dex mod: what surrounds the platform behind a distortion rift (NatDex.RiftSky). Unlit. NOT shipped code; everything here is ours.
// The sources it follows: Platinum's cobalt void with ragged wisps of cloud turning in
// rings; the film's sky like light on the bottom of a pool, in indigo, teal and violet, and its mirrored world.
// First pass: the sky, a dome around the camera seen from inside, drawn behind everything. It reads one small tiling picture made at run time
// (RiftSky.Noise: two clouds, the borders of cells, single specks) and the place outside (RiftOutside), five or six samples a pixel.
//  _Look 0 the whirl, 1 the net of light, 2 the whirl in the violet grey of the tear. _Simple 1: one layer of cloud (weak cards, phones).
//  _Weave the place outside in the whirl: how strong, how far wound up at the eye (radians), how much smaller than it is, how blue.
//  _Place which way of it hangs beside the eye (part of a turn), how high above the eye its horizon is (radians); the same two for
//  whoever stands near the tear, with the feet for the horizon. _Who their feet below the horizon (radians), how much smaller, whether there is anybody.
Shader "Udpr/RiftSky"
{
    Properties
    {
        _Noise ("Noise", 2D) = "gray" {}
        _Outside ("Outside", 2D) = "gray" {}
        _Tint ("Light from outside", Color) = (1, 1, 1, 1)
        _Look ("Look", Float) = 0
        _Still ("Movement", Range(0, 1)) = 1
        _Simple ("Simple", Float) = 0
        _Later ("Seconds later (tests)", Float) = 0
        _Weave ("Place outside", Vector) = (0, 3, 2.2, 0.25)
        _Place ("Its direction, its horizon", Vector) = (0, 0.14, 0, 0.14)
        _Who ("Whoever stands there", Vector) = (0, 2.2, 0, 0)
        _Middle ("Middle of the ground", Vector) = (0, 0, 0, 0)
        _Axis ("Middle of the whirl", Vector) = (0, -0.19, -0.98, 0)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            ZWrite Off
            Cull Front
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float4 pos : POSITION; };
            struct Varyings { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };

            TEXTURE2D(_Noise); SAMPLER(sampler_Noise);
            TEXTURE2D(_Outside); SAMPLER(sampler_Outside);
            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                float4 _Axis, _Weave, _Place, _Who, _Middle;
                float _Look, _Still, _Simple, _Later;
            CBUFFER_END

            Varyings vert(Attributes i)
            {
                Varyings o;
                // (the sky goes with whichever camera draws it)
                float3 at = _WorldSpaceCameraPos + i.pos.xyz * 50;
                o.pos = TransformWorldToHClip(at);
                o.dir = at - _WorldSpaceCameraPos;
                #if UNITY_REVERSED_Z
                    o.pos.z = o.pos.w * 1e-6;
                #else
                    o.pos.z = o.pos.w * (1 - 1e-6);
                #endif
                return o;
            }

            half4 N(float2 uv) { return SAMPLE_TEXTURE2D(_Noise, sampler_Noise, uv); }
            half4 N2(float2 uv, float2 dx, float2 dy) { return SAMPLE_TEXTURE2D_GRAD(_Noise, sampler_Noise, uv, dx, dy); }

            // The place outside at p (angles beside and above the eye), turned round it by turn; alpha multiplied in.
            half4 Hung(float2 p, float turn, float r, half c, half bend, float g, float t)
            {
                float sn, cs; sincos(turn, sn, cs);
                float2 q = float2(p.x * cs - p.y * sn, p.x * sn + p.y * cs);
                // (the most there is to see is a little beside the eye on the right, whoever stands near the tear on the left, or the same again when
                // nobody does; behind the player each side goes on mirrored, and over the eye and behind they melt into each other)
                float beside = abs(q.x);
                beside = min(beside, 3.1415927 - beside);
                half right = smoothstep(-0.10, 0.10, sin(q.x));
                float2 small = float2(_Weave.z, _Who.y);
                // (above the horizon there, or above the feet of whoever stands there; radians)
                float2 above = small * (_Place.yw - abs(q.y) - 0.12 * (1 - cos(beside))) + (c - 0.5) * 0.008;
                float2 high = above + float2(0, _Who.x);
                float2 way = _Place.xz + (beside - 0.36) * small / 6.2831853 + 0.004 * sin(t * 0.05);
                float up = lerp(above.y * (1 + 2 * _Who.z), above.x, right);
                g *= lerp(small.y, small.x, right);
                float2 gx = float2(g / 6.2831853, 0), gy = float2(0, g / 3.1415927);
                half4 seen = lerp(SAMPLE_TEXTURE2D_GRAD(_Outside, sampler_Outside, float2(way.y, 0.5 + high.y / 3.1415927), gx, gy),
                    SAMPLE_TEXTURE2D_GRAD(_Outside, sampler_Outside, float2(way.x, 0.5 + high.x / 3.1415927), gx, gy), right);
                half there = saturate(seen.a * 1.3 - 0.15) * smoothstep(-0.13, 0.02, up + bend * 0.2) * smoothstep(0, 0.05, abs(q.y)) * (q.y < 0 ? 0.32 : 1);
                return half4(seen.rgb * there, there);
            }

            // The place where the tear was opened, in the whirl: its trees and roofs and rocks and whoever stands there hang in from above, upside down,
            // and stand faintly mirrored below. Far from the eye they are as they are, and hang still; towards it the whirl winds them up into its own
            // streaks and takes these along, slowly. Only things: what is sky there is the whirl here. The
            // ground they stand on dissolves in the clouds, without an edge.
            half3 Woven(half3 col, half c, float3 d, half bend, float t)
            {
                float3 axis = _Axis.xyz, side = normalize(cross(float3(0, 1, 0), axis)), beside = cross(axis, side);
                float2 p = float2(atan2(dot(d, side), dot(d, axis)), asin(clamp(dot(d, beside), -1, 1)));
                float r = length(p * float2(1, 1.6)), wound = exp(-pow(r / 0.11, 1.5));
                float g = length(fwidth(d)) * (1 + 2 * _Weave.y * wound);
                float turn = -_Weave.y * wound;
                half4 seen = lerp(Hung(p, turn - 6.2831853 * frac(t / 52), r, c, bend, g, t), Hung(p, turn, r, c, bend, g, t), smoothstep(0.08, 0.18, r));
                seen.rgb /= max(seen.a, 1e-3);
                half there = seen.a * _Weave.x * smoothstep(0.03, 0.13, r) * (1 - 0.25 * smoothstep(0.55, 0.62, c));
                half light = dot(seen.rgb, half3(0.25, 0.6, 0.15));
                half3 place = lerp(seen.rgb, light * half3(0.22, 0.62, 1.9), lerp(_Weave.w, 1, 0.6 * exp(-r * r * 12.8))) * 1.3 / (1 + light);
                return lerp(col, place * (1.4 + 0.6 * dot(col, half3(0.2, 0.5, 0.3))) + col * 0.12, there);
            }

            // The cloud at an angle (whole turns) and a distance (octaves) from the eye, after t seconds, at so many turns a second.
            // (All offsets in time stay between 0 and 1: the same after an hour, or a day.)
            half Cloud(float a, float l, float t, float speed, float g, out half bend)
            {
                const float Drawn = 0.05;                                       // octaves a second towards the eye
                a -= frac(t * (speed + 0.4 * Drawn));
                float2 dx = float2(g, 0), dy = float2(0, g);
                float4 inward = frac(t * Drawn * float4(0.8, 0.62, 1.5, 1.3));
                float2 uv = float2(a * 2 + l * 0.8 + inward.x, l * 0.62 + inward.y);
                bend = 0;
                if (_Simple < 0.5) bend = N2(float2(a + l * 0.35 + 0.1 + frac(t * Drawn * 0.35), l * 0.45 + frac(t * Drawn * 0.45)), dx, dy).g - 0.5;
                half c = N2(uv + float2(0, bend * 0.30), dx, dy).r;
                if (_Simple < 0.5) c = c * 0.64 + N2(float2(uv.x * 3, l * 1.5 + inward.z + 0.4), dx * 3, dy * 3).g * 0.36;
                return c + 0.08 * sin((a * 2 + l * 1.3 + inward.w) * 6.2831853);
            }

            // Torn wisps of cloud turning around one place (_Axis): in the field just above the platform's far rim, in the battle above the
            // horizon behind the opponent. The whole sky is this whirl: its arms run on past every edge of the picture, wider and calmer the farther
            // out, all the way round to the point behind (tan of half the angle: a spiral on the ball, with no seam and no end).
            half3 Void(float3 d, float3 nearer, float t, half pale)
            {
                float3 axis = _Axis.xyz, side = normalize(cross(float3(0, 1, 0), axis)), beside = cross(axis, side);
                float ahead = clamp(dot(d, axis), -1, 1);
                float th = acos(ahead);                                     // 0 in the eye
                float2 round = float2(dot(d, side), dot(d, beside));
                float a = atan2(round.y, round.x) / 6.2831853;
                float k = 2 * tan(min(th, 3.13) * 0.5);
                float l = log2((k + 0.10) / (1 + 0.05 * k));
                // (the angle has a seam: whole turns only, and the mip level by hand)
                float g = length(fwidth(d)) * max(0.32 / max(sin(th), 0.01), 1.15 * (1 + 0.25 * k * k) / (k + 0.10));
                // It turns the way its arms trail, and everything is drawn in along them: once in 26 seconds at the eye, in 48 around it, in 95 outside.
                // Speeds that change with the distance would wind it up without end; so these are three whirls inside each other, each of one speed, that
                // pass into each other over a wide band.
                half bend, c;
                if (_Simple > 0.5) c = Cloud(a, l, t, 1.0 / 50, g, bend);
                else
                {
                    float x = clamp(log2(th * 11.459 + 1e-4) / 1.35, 0, 1.9999);                  // (0 up to 5 degrees, 1 at 13, 2 from 32 on)
                    half part = x - floor(x), bend1;
                    part = part * part * (3 - 2 * part);
                    c = Cloud(a, l, t, x < 1 ? 1.0 / 26 : 1.0 / 48, g, bend);
                    half c1 = Cloud(a, l, t, x < 1 ? 1.0 / 48 : 1.0 / 95, g, bend1);
                    bend = lerp(bend, bend1, part);
                    c = 0.5 + (lerp(c, c1, part) - 0.5) * (1 + 1.4 * part * (1 - part));              // (two pictures on top of each other are paler than one)
                }
                half outside = smoothstep(0.4, 1.4, th), soft = 0.02 + 0.05 * outside;
                const half3 deep = half3(0.008, 0.010, 0.12);
                half3 col = lerp(half3(0.010, 0.026, 0.27), deep, 0.45 * smoothstep(0.6, 2.6, th));
                half low = 0.515 - 0.05 * outside, crest = 0.597 - 0.025 * outside;
                col = lerp(col, half3(0.012, 0.075, 0.46), smoothstep(low - soft, low + soft, c) * 0.85);
                col = lerp(col, half3(0.025, 0.19, 0.70), smoothstep(crest - soft, crest + soft, c) * (1 - 0.32 * smoothstep(0.5, 2.2, th)) * 0.85);
                col = lerp(col, deep * 0.6, smoothstep(0.44, 0.44 - 2 * soft, c) * (0.55 - 0.28 * outside));
                half eye = 1 - smoothstep(0.02, 0.42, th);
                col += half3(0.22, 0.40, 0.80) * eye * eye * 0.7;
                // (the mirror: the murky violet grey of the tear)
                half grey = dot(col, half3(0.25, 0.55, 0.2));
                col = lerp(col, grey * half3(1.25, 1.2, 1.7) + half3(0.022, 0.020, 0.045), pale) * _Tint.rgb;
                return _Weave.x > 0 ? Woven(col, c, nearer, bend, t) : col;
            }

            // The net of light on the bottom of a pool: the borders between the cells of two drifting pictures. Laid flat around an axis
            // down and ahead; the half behind it is its mirror picture, so nothing is squeezed at the height of the eyes.
            half3 Pool(float3 d, float t)
            {
                const float3 axis = float3(0, -0.7071, -0.7071), beside = float3(0, 0.7071, -0.7071);
                float2 uv = float2(d.x, dot(d, beside)) / (1 + abs(dot(d, axis))) * 1.9;
                half4 b = N(uv * 0.6 + float2(t * 0.004, 0));
                float2 bend = (b.rg - 0.5) * 0.22;
                half2 n = 1 - saturate(half2(N(uv + bend + t * float2(0.010, 0.004)).b, N(uv * 1.37 + float2(-bend.y, bend.x) + t * float2(-0.008, 0.009) + 0.37).b) * 1.5);
                n = n * n * n;
                half net = min(n.x * 0.75 + n.y * 0.55 + n.x * n.y * 1.2, 1.6) * (0.25 + 0.75 * smoothstep(0.35, 0.62, b.r));
                half4 far = N(uv * 0.31 + 0.11);
                half teal = smoothstep(0.38, 0.62, far.r), violet = smoothstep(0.42, 0.66, far.g);
                half3 col = lerp(lerp(half3(0.012, 0.019, 0.14), half3(0.007, 0.10, 0.16), teal), half3(0.085, 0.028, 0.20), violet);
                col *= 1.5 - 0.45 * smoothstep(-0.3, 0.8, d.y);
                return col + lerp(half3(0.16, 0.46, 0.56), half3(0.42, 0.34, 0.72), violet) * net * 0.85;
            }

            // Where a look from the camera meets a ball of this size around the middle of the ground: walking to the left shows a little more of the
            // left side. (Only level: how high the camera stands goes with the Pokemon's size.)
            float3 OnBall(float3 look, float size)
            {
                float3 from = _WorldSpaceCameraPos - _Middle.xyz;
                from.y = 0;
                float b = dot(from, look);
                return (from + look * (sqrt(max(b * b + size * size - dot(from, from), 0)) - b)) / size;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float t = (_Time.y + _Later) * _Still;
                float3 look = normalize(i.dir), d = OnBall(look, 125), nearer = OnBall(look, 90);
                half3 col = _Look > 0.5 && _Look < 1.5 ? Pool(d, t) * _Tint.rgb : Void(d, nearer, t, _Look > 1.5 ? 0.85 : 0);
                if (_Simple < 0.5)
                {
                    // a few soft specks of light, at two depths
                    float2 q = d.xz / (abs(d.y) + 0.8);
                    half s = N(q * 1.7 + t * 0.0015).a, far = N(q * 2.9 + 0.3).a;
                    col += (smoothstep(0.93, 1.0, s) * 0.55 + smoothstep(0.95, 1.0, far) * 0.3) * half3(0.7, 0.85, 1);
                }
                return half4(col, 1);
            }
            ENDHLSL
        }

        // One of the four pictures of the place outside, laid on the round one (NatDex.RiftOutside).
        Pass
        {
            ZWrite Off ZTest Always Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_Outside); SAMPLER(sampler_Outside);
            float4 _FaceRight, _FaceAhead;
            float _FaceTan;
            struct Varyings { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings vert(uint id : SV_VertexID)
            {
                Varyings o;
                o.uv = float2((id << 1) & 2, id & 2);
                o.pos = float4(o.uv * 2 - 1, 0, 1);
            #if UNITY_UV_STARTS_AT_TOP
                o.pos.y = -o.pos.y;
            #endif
                return o;
            }
            float4 frag(Varyings i) : SV_Target
            {
                float a = i.uv.x * 6.2831853, e = (i.uv.y - 0.5) * 3.1415927;
                float3 d = float3(sin(a) * cos(e), sin(e), cos(a) * cos(e));
                float ahead = dot(d, _FaceAhead.xyz);
                float2 at = float2(dot(d, _FaceRight.xyz), d.y) / (max(ahead, 1e-4) * _FaceTan);
                clip(ahead - 1e-3);
                clip(1 - max(abs(at.x), abs(at.y)));
                return SAMPLE_TEXTURE2D_LOD(_Outside, sampler_Outside, at * 0.5 + 0.5, 0);
            }
            ENDHLSL
        }
    }
}
