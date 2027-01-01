// Clouds along the edges of hills and what else is before them, which the game draws on its own: see CloudShading.cs.
Shader "Hidden/EffectsPlus/CloudEdge"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always

        // The game stretches its small picture of the clouds over the screen by the four of its pixels around each of the screen's. Along a hill some of those are of the hill, with no clouds before it, and still count, so the bright
        // sky behind the clouds shows as a line on top of the hill. Where none of them fits at all it draws the clouds anew, without any of this mod's changes. These two passes put it right: what gets brighter, then what gets darker.
        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
        #include "FogAlone.hlsl"
        Texture2D<float> _CameraDepthTexture;
        // The game's small picture of its clouds, and this mod's.
        Texture2D _CloudShadeGame, _CloudShadeOurs;
        float4x4 unity_MatrixInvVP;
        float4 _ZBufferParams, _ProjectionParams, _ScreenSize, _VC_CloudViewportSize, _VC_CameraViewportSize, _VC_OriginOffset, _VC_FogParams, _VC_WeatherHazeColor;
        // What the clouds alone leave of what is behind them, if the game puts its fog there for each pixel.
        Texture2D<float> _VC_CloudTransmittance;
        float3 _WorldSpaceCameraPos;
        float _VC_MaxDistance, _VC_HasCloudTransmittance;

        float4 EdgeFull(uint id : SV_VertexID) : SV_Position { return float4(id == 1 ? 3 : -1, id == 2 ? 3 : -1, 0.5, 1); }

        float Device(int2 small) { return _CameraDepthTexture.Load(int3(min((small + 0.5) * _VC_CloudViewportSize.zw * _ScreenSize.xy, _ScreenSize.xy - 1), 0)); }

        // A pixel of a small picture. With fog for each pixel, that which is in the picture too does not count.
        float4 Pic(Texture2D from, int2 p)
        {
            float4 its = from.Load(int3(p, 0));
            if (_VC_HasCloudTransmittance < 0.5) return its;
            float covers = 1 - _VC_CloudTransmittance.Load(int3(p, 0));
            return float4(its.rgb + _VC_WeatherHazeColor.rgb * (covers - its.a), covers);
        }

        // As the game has it: how far ahead, but nothing further than its clouds.
        float4 Ahead(float4 device, float most)
        {
            float4 z = 1 / (_ZBufferParams.z * device + _ZBufferParams.w);
            return lerp(min(z, most), most, smoothstep(0.9, 1, z * _ProjectionParams.w));
        }

        // What the game put on this pixel out of the small picture, if it did not draw it anew. False where all is of one distance, which is right as it is.
        bool AlongEdge(float2 pixel, out float2 at, out float here, out float most, out bool anew, out float4 game)
        {
            float2 uv = pixel * _VC_CameraViewportSize.zw;
            at = uv * _VC_CloudViewportSize.xy - 0.5;
            float2 part = frac(at), clip = uv * 2 - 1;
            int2 low = (int2)floor(at), last = (int2)_VC_CloudViewportSize.xy - 1;
            int2 a = clamp(low, 0, last), b = clamp(low + int2(1, 0), 0, last), c = clamp(low + int2(0, 1), 0, last), d = clamp(low + 1, 0, last);
            float its = _CameraDepthTexture.Load(int3(min(uv * _ScreenSize.xy, _ScreenSize.xy - 1), 0));
            float4 around = float4(Device(a), Device(b), Device(c), Device(d));
            here = most = 0;
            anew = false;
            game = 0;
            // The same size is not small.
            if (all(around == its) || all(_VC_CloudViewportSize.xy == _VC_CameraViewportSize.xy)) return false;
            #if UNITY_UV_STARTS_AT_TOP
            clip.y = -clip.y;
            #endif
            float4 end = mul(unity_MatrixInvVP, float4(clip, 0.5, 1)), middle = mul(unity_MatrixInvVP, float4(0, 0, 0.5, 1));
            most = _VC_MaxDistance * max(dot(normalize(end.xyz / end.w - _WorldSpaceCameraPos), normalize(middle.xyz / middle.w - _WorldSpaceCameraPos)), 0.01);
            here = Ahead(its, most).x;
            // There the game has no use for its small picture, so all is right as it is.
            float3 way = end.xyz / end.w - _WorldSpaceCameraPos;
            float far = min(here / max(dot(normalize(way), normalize(middle.xyz / middle.w - _WorldSpaceCameraPos)), 0.01), _VC_MaxDistance);
            if (_VC_HasCloudTransmittance < 0.5 && FogAlone(normalize(way).y, far, _WorldSpaceCameraPos.y - _VC_OriginOffset.y, _VC_FogParams.x, _VC_CloudViewportSize.xy, _VC_CameraViewportSize.xy)) return false;
            float4 off = abs(Ahead(around, most) - here) / max(here, 1), share = float4((1 - part.x) * (1 - part.y), part.x * (1 - part.y), (1 - part.x) * part.y, part.x * part.y), counts = share * max(0, 1 - off);
            float all_ = dot(counts, 1);
            if (all_ <= 0.00001)
            {
                anew = its == 0 || any(around == 0) || abs(Ahead(dot(around, share), most).x - here) > max(here, 1);
                counts = share;
                all_ = 1;
            }
            game = (Pic(_CloudShadeOurs, a) * counts.x + Pic(_CloudShadeOurs, b) * counts.y + Pic(_CloudShadeOurs, c) * counts.z + Pic(_CloudShadeOurs, d) * counts.w) / all_;
            return any(off > 0.1);
        }

        // What to add to the pixel, and how much to leave of it first.
        float4 Edge(float2 pixel)
        {
            float2 at;
            float here, most;
            bool anew;
            float4 game;
            if (!AlongEdge(pixel, at, here, most, anew, game)) discard;
            int2 low = (int2)floor(at), last = (int2)_VC_CloudViewportSize.xy - 1;
            // Only those that are about as far away.
            float4 ours = 0;
            float3 change = 0;
            float sum = 0;
            for (int y = -2; y <= 3; y++)
            for (int x = -2; x <= 3; x++)
            {
                int2 p = clamp(low + int2(x, y), 0, last);
                float2 off = p - at;
                float near = 0.1 + dot(off, off), w = max(0, 1 - 10 * abs(Ahead(Device(p), most).x - here) / max(here, 1)) / (near * near);
                float4 its = Pic(_CloudShadeOurs, p);
                ours += its * w;
                change += (its.rgb - Pic(_CloudShadeGame, p).rgb) * w;
                sum += w;
            }
            if (sum <= 0.00001) discard;
            if (anew) return float4(change / sum, 1);
            ours /= sum;
            // With next to nothing left of what is behind, it can not be told from the clouds.
            float leave = min((1 - ours.a) / max(1 - game.a, 0.02), 50);
            return float4(ours.rgb - game.rgb * leave, leave);
        }
        ENDHLSL

        Pass
        {
            Blend One SrcAlpha
            ColorMask RGB
            HLSLPROGRAM
            #pragma vertex EdgeFull
            #pragma fragment Frag
            float4 Frag(float4 at : SV_Position) : SV_Target { return max(Edge(at.xy), 0); }
            ENDHLSL
        }

        Pass
        {
            Blend One One
            BlendOp RevSub
            ColorMask RGB
            HLSLPROGRAM
            #pragma vertex EdgeFull
            #pragma fragment Frag
            float4 Frag(float4 at : SV_Position) : SV_Target { return float4(max(-Edge(at.xy).rgb, 0), 0); }
            ENDHLSL
        }
    }
}
