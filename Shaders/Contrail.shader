// A contrail: a flat strip that faces the camera, and that drifts, widens and fades here by the age of each point. No shadows but the Earth's and no lamps,
// so that many long ones cost next to nothing. It has the picture and the wind of the game's smoke trails, as a missile's smoke goes over into it.
Shader "Hidden/EffectsPlus/Contrail"
{
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Cull Off ZWrite Off Blend One OneMinusSrcAlpha

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #pragma multi_compile _ FOG_EXP
            #include "UnityCG.cginc"
            #include "Clouds.hlsl"
            #include "Trail.hlsl"
            #include "Air.hlsl"
            // As in Haze.shader. 0 without the realistic sky.
            float4 _HazeAir;
            sampler2D _MainTex;
            // Where the engine is now and how thick it is there, and the way there from the last point.
            float4 _Head, _HeadWay, _Light, _SunLight;
            float _Now, _Life, _Width;
            // Over how many seconds the air stops what a missile sheds, or 0 for what stays where it is left.
            float _Slows;
            float4 _Tint;     // of the smoke in it, and in w where in the picture it starts
            // How long it is, and over how much of that it fades in and out at its ends, in metres.
            float _Length;
            static const float Fades = 300;
            // The wind of the mission and the eddies of its turbulence, in m/s, and which way the wind by height goes.
            float4 _Wind;
            float _WindWay;
            // its: which side, when it was left, how thick, and whether it is at the engine. along: in metres, and the speed there.
            struct A { float3 at : POSITION; float3 way : NORMAL; float4 its : TEXCOORD0; float2 along : TEXCOORD1; };
            struct V { float4 clip : SV_Position; float4 its : TEXCOORD0; float3 world : TEXCOORD1; float3 light : TEXCOORD2; float along : TEXCOORD3; };

            // Must stay the same as At in TrailWind.cs.
            float3 Wind(float3 at)
            {
                float high = pow(saturate((at.y - 300) / 10000), 0.7) * 32;
                float way = _WindWay + 0.8 * sin(at.y / 4000), fast = high * (1 + 0.25 * sin(at.y / 2600 + 0.6));
                float eddy = 0.12 * high + _Wind.w * lerp(0.2, 1, saturate(at.y / 6000)), curl = 0.4 * eddy, along = 0.8 * at.x + 0.6 * at.z, over = 0.8 * at.z - 0.6 * at.x;
                float across = eddy * (sin(along / 700 + at.y / 1500) + 0.6 * sin(along / 520 + 1.1)) + curl * sin(at.y / 330 + along / 410 + 1.7);
                float ahead = eddy * (sin(over / 760 - at.y / 1300 + 4) + 0.6 * sin(over / 560 + 2.6)) + curl * sin(at.y / 290 - over / 370 + 5.2);
                return float3(_Wind.x + sin(way) * fast + 0.8 * ahead - 0.6 * across, 0, _Wind.z + cos(way) * fast + 0.6 * ahead + 0.8 * across);
            }

            V Vert(A a)
            {
                V o;
                bool head = a.its.w > 0.5;
                float age = head ? 0 : _Now - a.its.y, thick = head ? _Head.w : a.its.z;
                float3 left = head ? _Head.xyz : a.at, way = head ? _HeadWay.xyz : a.way;
                if (!head)
                {
                    // The exhaust brings its own speed, which takes a moment to be gone.
                    float carried = age * age / (age + 2);
                    way = 80 * way + (Wind(left + 40 * way) - Wind(left - 40 * way)) * carried;
                    left += Wind(left) * carried;
                    // In along.y is how fast it flew there.
                    if (_Slows > 0) left += a.way * (a.along.y * _Slows * (1 - exp(-age / _Slows)));
                }
                float3 at = mul(unity_ObjectToWorld, float4(left, 1)).xyz, eye = at - _WorldSpaceCameraPos;
                float3 side = cross(way, eye);
                side /= max(length(side), 0.0001);
                // Wider in some places than in others.
                float uneven = 1 + 0.2 * sin(dot(a.at, float3(0.0031, 0.0023, 0.0037))) * saturate(age / 6);
                float half_ = 0.5 * _Width * uneven * (0.03 + 0.97 * pow(saturate(age / _Life), 0.8));
                // Never thinner than a pixel and a half, or it would break up far away. It is fainter instead, but less than by as much, as real ones show from afar.
                float least = 1.5 * length(eye) / (_ScreenParams.y * abs(UNITY_MATRIX_P._m11));
                thick *= sqrt(min(1, half_ / least));
                o.world = at + side * (a.its.x * max(half_, least));
                o.clip = PastEnd(mul(UNITY_MATRIX_VP, float4(o.world, 1)));
                float height = HeightOf(o.world), high = HighPart(height);
                o.light = _Light.rgb + _SunLight.rgb * LowLight(high) + 0.5 * high * HighSun(height);
                float fog = 1;
                #if defined(FOG_EXP)
                // They are so high up that most of the way there has little haze.
                fog = _HazeAir.x > 0 ? exp(-(AirWhole(AirBetween(HeightOf(_WorldSpaceCameraPos) * 0.001, height * 0.001)) * _HazeAir.x + _HazeAir.y) * length(eye) * 0.001) : saturate(exp2(-unity_FogParams.y * length(eye)));
                #endif
                o.its = float4(a.its.x, age, thick, fog);
                o.along = head ? _Length : a.along.x;
                return o;
            }

            float4 Frag(V i) : SV_Target
            {
                float across = 1 - i.its.x * i.its.x, age = i.its.y;
                // Vapour takes a moment to freeze, so there is a gap behind the engine. And it clears before the camera.
                // Repeats, whatever the picture is set to. As long as it is wide by the end.
                float2 uv = float2(i.along / (4 * _Width) + _Tint.w, 0.5 + 0.5 * i.its.x), other, dx = ddx(uv), dy = ddy(uv);
                float turn, uneven;
                TrailLooks(uv, other, turn, uneven);
                float puffs = lerp(tex2Dgrad(_MainTex, float2(frac(uv.x), uv.y), dx, dy).a, tex2Dgrad(_MainTex, float2(frac(other.x), other.y), dx, dy).a, turn) * uneven;
                float alpha = 0.9 * i.its.z * lerp(across * across, saturate(1.5 * puffs), smoothstep(0, 4, age)) * smoothstep(0.1, 0.5, age) * (1 - smoothstep(0.35, 1, age / _Life)) * smoothstep(4, 40, i.clip.w)
                    * smoothstep(0, Fades, i.along) * smoothstep(0, Fades, _Length - i.along);
                return float4(lerp(unity_FogColor.rgb, i.light * _Tint.rgb, i.its.w) * alpha, alpha) * ThroughClouds(ScreenOf(i.clip), i.world);
            }
            ENDHLSL
        }
    }
}
