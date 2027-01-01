// The flame of a rocket motor, summed up through its depth, so that it looks as full from behind as from the side.
// Drawn on a box from the nozzle (z = 0) back, wider than the flame. Lengths are in nozzle radii, of which a flame is 40 long.
Shader "Hidden/EffectsPlus/MotorFlame"
{
    Properties
    {
        _Noise ("The game's cloud picture", 2D) = "gray" {}
    }
    SubShader
    {
        Tags { "Queue" = "Transparent+20" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        // The far sides, so that it is still there for a camera inside. What stands before them is looked up in the depth.
        Cull Front ZWrite Off ZTest Always Blend One OneMinusSrcAlpha

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #include "UnityCG.cginc"
            #include "Clouds.hlsl"
            sampler2D _Noise;
            sampler2D_float _CameraDepthTexture;
            float4 _Nozzle, _Body, _Tail;   // the colour along the flame
            float4 _Diamond;                // of the middle of the shock diamonds, and in w how strong these are
            float4 _Shape;                  // clean (1) or full of burning metal (0), how ragged, nozzle radius in metres, seed
            float _Strength;

            static const float Wide = 3, Long = 44;    // of the box: MotorFlame.cs has the same
            static const int Steps = 28;

            struct V { float4 clip : SV_Position; float3 world : TEXCOORD0; };
            V Vert(float3 at : POSITION) { V o; o.clip = PastEnd(UnityObjectToClipPos(at)); o.world = mul(unity_ObjectToWorld, float4(at, 1)).xyz; return o; }

            // The picture has an average of 0.386 and little contrast.
            float Noise(float2 uv, float lod) { return (tex2Dlod(_Noise, float4(uv, 0, lod)).g - 0.386) * 1.54 + 0.5; }

            // At p, what it shines and in w how much it hides, each for one nozzle radius of the way.
            float4 At(float3 p, float lod)
            {
                float a = p.z / 40, clean = _Shape.x;
                float w = p.z / 3.6 - 0.3, wave = cos(6.2832 * w), fades = exp(-max(w, 0) * 0.28);
                // It swells and narrows with the shocks.
                float radius = (1 + 0.56 * sqrt(a)) * (1 - (0.13 * clean + 0.05) * wave * fades);
                float u = length(p.xy) / radius;
                if (u > 1.4) return 0;

                float flow = _Time.y * 4.5;
                float2 side = p.xy * 0.0917 + _Shape.w;
                float n = 0.38 * Noise(float2(side.x + 0.13, p.z * 0.0321 - frac(flow)), lod) + 0.38 * Noise(float2(side.y + 0.61, p.z * 0.0321 - frac(flow * 1.07)), lod)
                    + 0.24 * Noise(float2((side.x + side.y) * 2.3, p.z * 0.0825 - frac(flow * 1.6)), lod + 1.2);
                n = saturate((n - 0.5) * 2.1 + 0.5);

                float ragged = _Shape.y * (0.22 + 1.1 * saturate(a * 1.7));
                float body = smoothstep(0, 0.42, 1 - u - ragged * (n - 0.32) * 1.35) * smoothstep(0, 0.35, 1.02 - a - 0.55 * (1 - n) * saturate(a * 2));
                // Deeper than it is to look: this bright, the camera makes it paler.
                float3 nozzle = pow(max(_Nozzle.rgb, 1e-4), 1.3);
                float3 colour = lerp(lerp(_Nozzle.rgb, _Body.rgb, smoothstep(0.06, 0.32, a)), _Tail.rgb, smoothstep(0.5, 0.95, a));
                colour = lerp(pow(max(colour, 1e-4), 1.3), nozzle, smoothstep(0.55, 0.95, u) * (1 - smoothstep(0.25, 0.6, a)));

                float3 light = colour * (body * (0.22 + 2.1 * n * n) * (1 - 0.55 * saturate(a)));
                // Burning metal is white-hot in the middle.
                float core = saturate(1 - u * (1.05 + a * 1.3)) * saturate(1 - a * 1.5);
                light += lerp(float3(1, 0.9, 0.7), colour, 0.6) * (pow(core, 1.6) * (1 - clean) * body * 3.2);

                if (_Diamond.w > 0)
                {
                    // Cones, brightest at their skin, in the colour of the flame around them.
                    float i = floor(w), f = w - i;
                    float wide = 0.012 + (f < 0.16 ? 0.62 * smoothstep(0, 0.16, f) : 0.62 * pow(saturate(1 - (f - 0.16) / 0.62), 1.25));
                    float r = u / wide, r4 = r * r * r * r, skin = (r - 0.85) / 0.22;
                    float cone = (0.35 * exp(-min(r4, 40)) + 0.65 * exp(-min(skin * skin, 40))) * (1 - smoothstep(0.5, 0.8, f)) * smoothstep(0, 0.05, f);
                    cone *= i < 0 ? 0 : pow(saturate(1 - i / 8), 1.2);
                    light *= 1 - 0.68 * _Diamond.w * fades * smoothstep(-0.2, 0.9, -wave);
                    light += ((0.35 * nozzle + 0.65 * colour) * 0.86 + _Diamond.rgb * (0.14 * exp(-min(3 * r * r, 40)))) * (cone * (0.5 + n) * 1.9 * _Diamond.w);
                }
                return float4(light, body * lerp(0.5, 0.12, clean));
            }

            float4 Frag(V i) : SV_Target
            {
                float3 eye = _WorldSpaceCameraPos, look = i.world - eye;
                float far = length(look);
                look /= far;
                // In the box's own space, but still along the way in metres.
                // From right by the flame and not from the camera: 100 km away that is not exact enough.
                float ahead = dot(mul(unity_ObjectToWorld, float4(0, 0, 0.5, 1)).xyz - eye, look);
                float3 from = mul(unity_WorldToObject, float4(eye + look * ahead, 1)).xyz, way = mul((float3x3)unity_WorldToObject, look);

                // From where to where it is in the tube.
                float square = max(dot(way.xy, way.xy), 1e-9), middle = dot(from.xy, way.xy), root = middle * middle - square * (dot(from.xy, from.xy) - 1);
                clip(root);
                root = sqrt(root);
                float ends = abs(way.z) < 1e-6 ? 1e-6 : way.z;
                float2 cap = float2(-from.z, 1 - from.z) / ends;
                float2 screen = ScreenOf(i.clip);
                float depth = tex2Dlod(_CameraDepthTexture, float4(screen, 0, 0)).r, solid = LinearEyeDepth(depth) / max(dot(look, -UNITY_MATRIX_V[2].xyz), 0.05);
                #if defined(UNITY_REVERSED_Z)
                // Nothing there: the sky has no end.
                if (depth <= SkyDepth) solid = 1e7;
                #endif
                float start = max(ahead + max((-middle - root) / square, min(cap.x, cap.y)), 0), end = min(ahead + min((-middle + root) / square, max(cap.x, cap.y)), solid);
                clip(end - start - 1e-4);

                // As fine as the pixels are here.
                float pixel = 2 / (abs(UNITY_MATRIX_P[1][1]) * _ScaledScreenParams.y);
                float lod = max(0, log2(max(start, 0.1) * pixel * 0.0917 * 1024 / _Shape.z));
                float hop = (end - start) / Steps, radii = hop / _Shape.z;
                // Each pixel starts elsewhere in its first step, or the steps would show.
                float at = start + hop * frac(52.9829189 * frac(dot(floor(i.clip.xy), float2(0.06711056, 0.00583715))));
                float3 light = 0;
                float through = 1;
                for (int k = 0; k < Steps; k++, at += hop)
                {
                    float3 p = from + way * (at - ahead);
                    float4 here = At(float3(p.xy * Wide, saturate(p.z) * Long), lod);
                    light += here.rgb * (through * radii);
                    through *= exp(-here.w * radii);
                }
                light *= _Strength;
                // It hides no more than it makes up for with its own light, or its faint edges would be a grey rim.
                float hides = min(1 - through, max(light.r, max(light.g, light.b)) / 2);
                return float4(light, hides) * ThroughClouds(screen, i.world);
            }
            ENDHLSL
        }
    }
}
