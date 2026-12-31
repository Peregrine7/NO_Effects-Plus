// A burning flare seen from nearby: a white-hot head, and a flame that the air pulls out behind it.
// One quad facing the camera, for the head and the glow around it, and one along the airflow. That one is flat, so it goes
// as the camera looks along it, and leaves the ball. Sizes are in metres.
Shader "Hidden/EffectsPlus/FlareFlame"
{
    SubShader
    {
        Tags { "Queue" = "Transparent+20" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Cull Off ZWrite Off Blend One OneMinusSrcAlpha

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #include "UnityCG.cginc"
            #include "Clouds.hlsl"

            float4 _FlareTail;      // the way the air blows, as long as the flame; and how much of the flame shows
            float4 _FlareHead;      // how much brighter than its fire, and wider than the flame, the ball is
            float4 _FlareState;     // half width, age, strength, seed

            float4 _FlareTint;      // another colour than that of a flare, and 1 if there is one

            static const float Trail = 4;   // sparks and a thread of glow go on behind the flame, for this many times its length

            struct V { float4 clip : SV_Position; float3 at : TEXCOORD0; float side : TEXCOORD1; float3 world : TEXCOORD2; };

            V Vert(float3 corner : POSITION)
            {
                float3 head = mul(unity_ObjectToWorld, float4(0, 0, 0, 1)).xyz;
                float3 view = normalize(_WorldSpaceCameraPos - head);
                float size = _FlareState.x, reach = length(_FlareTail.xyz);
                float3 along = _FlareTail.xyz / max(reach, 1e-3), across = cross(along, view);
                float side = smoothstep(0.12, 0.45, length(across));
                across = dot(across, across) > 1e-4 ? normalize(across) : normalize(cross(view, float3(0.3, 1, 0.2)));
                V o;
                o.side = side;
                float3 world;
                if (corner.z < 0.5)
                {
                    o.at = float3(corner.x * size * 2.5, lerp(-size * 1.5, reach * Trail, corner.y), 0);
                    world = head + across * o.at.x + along * o.at.y;
                }
                else
                {
                    float3 up = cross(view, across);
                    size *= _FlareHead.y;
                    o.at = float3(corner.x, corner.y * 2 - 1, 1) * float3(size * 6, size * 6, 1);
                    world = head + across * o.at.x + up * o.at.y;
                }
                o.clip = PastEnd(mul(UNITY_MATRIX_VP, float4(world, 1)));
                o.world = world;
                return o;
            }

            float Hash(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y);
            }
            float Rough(float2 p) { return Noise(p) * 0.55 + Noise(p * 2.1 + 7) * 0.3 + Noise(p * 4.3 + 19) * 0.15; }

            float3 Heat(float t)    // 0 a dull red, 1 white
            {
                float3 c = lerp(float3(0.9, 0.12, 0.02), float3(1.6, 0.55, 0.12), saturate(t * 2.5));
                c = lerp(c, float3(4, 2.4, 0.9), saturate(t * 2.5 - 0.9));
                c = lerp(c, float3(9, 8, 6), saturate(t * 2.5 - 1.5));
                return lerp(c, lerp(_FlareTint.rgb, 1, 0.6 * saturate(t * 2.5 - 1.5)) * dot(c, float3(0.2126, 0.7152, 0.0722)), _FlareTint.w);
            }

            // Fire hides no more of what is behind it than it makes up for with its own light, up to a sky this bright. Else its
            // faint edges are a grey rim before a cloud in the sun. As bright as the eye sees it: orange is mostly red, and
            // looks darker than its red alone.
            static const float Sky = 8;
            float4 Fire(float3 light, float cover) { return float4(light, min(cover, dot(light, float3(0.2126, 0.7152, 0.0722)) / Sky)); }

            float4 Flame(V i)
            {
                float size = _FlareState.x, age = _FlareState.y, strength = _FlareState.z, seed = _FlareState.w * 57;
                float reach = length(_FlareTail.xyz);
                if (i.at.z > 0.5)
                {
                    float r = length(i.at.xy) / (size * _FlareHead.y);
                    float glow = saturate(1 - r / 6); glow *= glow * glow;
                    // Round, but not perfectly.
                    float2 way = i.at.xy / max(length(i.at.xy), 1e-4);
                    float ball = saturate((1.15 + 0.3 * (Rough(way * 1.3 + seed + age * 9) - 0.5) - r) * 3.5);
                    float4 fire = Fire(Heat(ball) * ball * _FlareHead.x, ball);
                    return float4(lerp(float3(1, 0.6, 0.16), _FlareTint.rgb, _FlareTint.w) * glow * 0.9 + fire.rgb, fire.a) * strength;
                }
                float along = i.at.y, s = saturate(along / reach);
                float flow = along - age * reach * 7;
                float rough = Rough(float2(i.at.x / size * 0.9 + seed, flow / (size * 3)));
                float bend = (Noise(float2(seed + 3, flow / (size * 6))) - 0.5) * size * 0.9 * smoothstep(0.3, 1, s);
                // White-hot, as wide as the ball and narrower from there, and then a thin wisp with gaps.
                float head = sqrt(saturate((along + size) / size));
                float body = 1 - smoothstep(0.3, 0.68, s);
                float width = size * head * lerp(1.5, 0.42, smoothstep(0, 0.7, s)) * lerp(1, 0.62 + 0.76 * rough, saturate(s * 2.5));
                float inside = saturate(1 - abs(i.at.x + bend) / width);
                float wisp = lerp(smoothstep(0.3, 0.6, rough) * 0.9, 1, body) * (1 - smoothstep(0.7, 1, s));
                float alpha = saturate(inside * 2.6) * wisp;
                float3 light = Heat(saturate(inside * 2.4) * lerp(0.42, 1, body)) * alpha;

                float t = saturate(along / (reach * Trail)), behind = saturate(s * 4);
                float thread = saturate(1 - abs(i.at.x + bend) / (size * lerp(0.35, 0.6, t))) * behind * pow(1 - t, 1.5) * (0.35 + 0.65 * rough) * 0.8;
                light += float3(1.5, 0.58, 0.12) * thread * (1 - alpha);
                alpha = max(alpha, thread);
                // Sparks: thin streaks along the air, further out the further back.
                float2 cell = float2(i.at.x / (size * 0.13), flow / (reach * 0.6));
                cell.y += Hash(float2(floor(cell.x), seed)) * 7;
                float2 id = floor(cell), at = frac(cell) - 0.5;
                float chance = Hash(id * 0.37 + seed), longs = 0.12 + 0.33 * Hash(id * 0.71 + 5);
                float spark = step(0.9, chance) * saturate(1.3 - abs(at.x) * 2.6) * saturate((longs - abs(at.y)) * 12)
                    * step(abs(i.at.x), size * (0.5 + 2 * sqrt(t))) * behind * pow(1 - t, 0.8);
                light += lerp(float3(3, 1.4, 0.4), float3(5, 3.9, 2.4), Hash(id + 11)) * spark;
                alpha = max(alpha, spark);
                // This is drawn after the ball, and would hide a brighter one.
                float clear = 1 - saturate((1.6 - length(i.at.xy) / (size * _FlareHead.y)) * 3.5) * (1 - 1 / _FlareHead.x);
                return Fire(light, alpha) * strength * i.side * _FlareTail.w * clear;
            }

            float4 Frag(V i) : SV_Target { return Flame(i) * ThroughClouds(ScreenOf(i.clip), i.world); }
            ENDHLSL
        }
    }
}
