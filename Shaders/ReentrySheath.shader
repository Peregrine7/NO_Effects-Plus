// The hot air around what falls through the atmosphere, on tubes around it as the game's afterburners have. As a black body shines at the temperature it has there:
// hottest at the nose, and what streams off is cooler, as the sides get only a few percent of the heat of the nose.
Shader "Hidden/EffectsPlus/ReentrySheath"
{
    SubShader
    {
        Tags { "Queue" = "Transparent+19" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Cull Off ZWrite Off Blend One OneMinusSrcAlpha

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #include "UnityCG.cginc"
            #include "Clouds.hlsl"
            sampler2D _Noise;       // the game's cloud picture
            float4 _Heat;           // kelvins at the nose, how strong, how many metres long, and a seed

            struct A { float3 at : POSITION; float shell : TEXCOORD0; };
            struct V { float4 clip : SV_Position; float3 world : TEXCOORD0; float3 out_ : TEXCOORD1; float4 its : TEXCOORD2; };
            V Vert(A a)
            {
                V o;
                float2 round_ = normalize(a.at.xy + 1e-6);
                o.world = mul(unity_ObjectToWorld, float4(a.at, 1)).xyz;
                o.out_ = mul((float3x3)unity_ObjectToWorld, float3(round_, 0));
                o.its = float4(round_, a.at.z, a.shell);
                o.clip = mul(UNITY_MATRIX_VP, float4(o.world, 1));
                return o;
            }

            // Its colour, and how bright it looks: far less apart than in truth, or only the nose would show.
            float3 BlackBody(float kelvins)
            {
                float3 c = exp(-float3(23587, 26160, 30940) * (1 / kelvins - 1 / 6504.0));
                return c / max(c.r, c.b) * pow(dot(c, float3(0.2126, 0.7152, 0.0722)) / 0.041, 0.2);
            }
            float Noise(float2 uv) { return saturate((tex2D(_Noise, uv).g - 0.386) * 2.6 + 0.5); }

            float4 Frag(V i) : SV_Target
            {
                float s = i.its.z, shell = i.its.w, z = s * _Heat.z, seed = _Heat.w + shell * 0.37;
                float flow = _Time.y * (2.6 + 0.7 * shell);
                // Long streaks that stream back, by two ways around it, so that there is no seam.
                float n = 0.5 * Noise(float2(i.its.x * 0.16 + seed, z * 0.028 - flow)) + 0.5 * Noise(float2(i.its.y * 0.16 + seed + 0.5, z * 0.028 - flow * 1.13));
                n = 0.68 * n + 0.32 * Noise(float2((i.its.x + i.its.y) * 0.45 + seed, z * 0.09 - flow * 2.1));
                // Whole near the nose, and torn to tongues further back.
                float there = smoothstep(lerp(0.05, 0.52, sqrt(s)), lerp(0.7, 0.8, s), n) * smoothstep(0, 0.03, s) * (1 - smoothstep(0.45, 1, s + 0.25 * (0.5 - n)));
                float3 look = normalize(_WorldSpaceCameraPos - i.world);
                float facing = abs(dot(normalize(i.out_), look));
                // One looks through more of it at its sides, but its very edge is soft.
                there *= smoothstep(0, 0.35, facing) * min(1 / max(facing, 0.35), 2.2);
                float kelvins = _Heat.x * lerp(0.92, 0.46, smoothstep(0, 0.6, s)) * (0.86 + 0.24 * n) * (1 - 0.08 * shell);
                float3 light = BlackBody(max(kelvins, 700)) * there * _Heat.y * (1 - 0.25 * shell);
                return float4(light, min(there * 0.3, dot(light, float3(0.2126, 0.7152, 0.0722)) / 4)) * ThroughClouds(ScreenOf(i.clip), i.world);
            }
            ENDHLSL
        }
    }
}
