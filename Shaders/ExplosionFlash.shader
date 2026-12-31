// The moment something explodes: a white hot point and ball with a tight orange glow and a wide, dim red one. As the flash of a hit in SpaceBlast, but near the ground.
Shader "Hidden/EffectsPlus/ExplosionFlash"
{
    SubShader
    {
        Tags { "Queue" = "Transparent+20" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        // What stands before it is looked up in the depth, or the ground it sits on would cut it in half.
        Cull Off ZWrite Off ZTest Always Blend One One

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #include "UnityCG.cginc"
            #include "Clouds.hlsl"
            sampler2D_float _CameraDepthTexture;
            float4 _Flash;      // how wide its glow is in metres, its age in seconds against that of a hit in space, how bright, and kelvins

            struct V { float4 clip : SV_Position; float2 at : TEXCOORD0; float3 middle : TEXCOORD1; };
            V Vert(float3 at : POSITION)
            {
                V o;
                o.middle = mul(unity_ObjectToWorld, float4(0, 0, 0, 1)).xyz;
                o.at = at.xy * 2;
                float4 seen = mul(UNITY_MATRIX_V, float4(o.middle, 1));
                seen.xy += o.at * _Flash.x;
                o.clip = mul(UNITY_MATRIX_P, seen);
                return o;
            }

            // The colour of a black body. As in ReentryHeat.
            float3 Glowing(float kelvins)
            {
                float cold = 1 / max(kelvins, 700) - 1 / 6504.0;
                float3 its = exp(-float3(23587, 26160, 30940) * cold);
                return its / max(its.r, max(its.g, its.b));
            }

            float4 Frag(V i) : SV_Target
            {
                float q = length(i.at), wide = _Flash.x, age = _Flash.y;
                clip(1 - q);
                float g = 1 - q, cooled = pow(1 + 10 * age, -1.0 / 3), hot = _Flash.w / 7000;
                float deep = -mul(UNITY_MATRIX_V, float4(i.middle, 1)).z, point_ = max(0.022, 0.0008 * deep / wide), by = q / point_;
                // The ball is what shows by day, when the glow is no brighter than sunlit ground. It fades out softly, or it looks like a white disc.
                float3 light = Glowing(_Flash.w * cooled) * (exp(-by * by) * 90 * exp(-age * 8) + exp(-q * 11) * 30 * exp(-age * 9))
                    + Glowing(lerp(1600, 3300, pow(g, 12)) * lerp(1, hot, 0.5) * cooled) * (pow(g, 18) * 8 * exp(-age * 7) + g * g * 0.35 * exp(-age * 5));
                // It is glare, so all of it is hidden as much as its middle is, looked up a little above the ground it sits on. From here to there in pixels, by how this changes between them.
                float2 each = float2(ddx(i.at.x), ddy(i.at.y)), up = mul((float3x3)UNITY_MATRIX_V, float3(0, 1, 0)).xy;
                float seen = 0;
                for (int k = 0; k < 6; k++)
                {
                    float2 to = up * (0.03 + 0.03 * (k / 2)) + float2(up.y, -up.x) * (k % 2 ? 0.03 : -0.03), screen = ScreenOf(float4(i.clip.xy + (to - i.at) / each, 0, 1));
                    // Past the edge of the picture nobody knows.
                    seen += any(screen != saturate(screen)) || LinearEyeDepth(tex2Dlod(_CameraDepthTexture, float4(screen, 0, 0)).r) > deep - 0.12 * wide;
                }
                light *= seen / 6 * ThroughClouds(ScreenOf(i.clip), i.middle);
                return float4(light * _Flash.z, 0);
            }
            ENDHLSL
        }
    }
}
