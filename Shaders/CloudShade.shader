// Shades the game's clouds after it drew them, before they go on the picture: see CloudShading.cs. It looks up the same clouds again, works out how the game lit them and how they should be lit, and
// changes the picture by the difference. All else in it, as haze and light of explosions, stays.
Shader "Hidden/EffectsPlus/CloudShade"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always Blend Off

        Pass
        {
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Full
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "CloudField.hlsl"
            #include "Air.hlsl"

            Texture2D _CloudShadeFrom;
            Texture2D<float> _CameraDepthTexture;
            float4x4 unity_MatrixInvVP;
            float4 _ZBufferParams, _ScreenSize;
            float3 _WorldSpaceCameraPos;
            // 1 for the direction of the surface, 1 for shadows or 2 if they may be brighter than the game's, how strong, and how many looks towards the sun.
            float4 _CloudShadeHow;
            float4 unity_FogParams;
            // The palette: light of the sky from above, the sides and below, in parts of what the game has everywhere.
            float4 _CloudShadeUp, _CloudShadeSide, _CloudShadeDown;

            float4 Full(uint id : SV_VertexID) : SV_Position { return float4(id == 1 ? 3 : -1, id == 2 ? 3 : -1, 0.5, 1); }

            // How much cloud there is that way, by looks that get further apart.
            float Past(float3 at, float3 way, float far, int looks, float mip)
            {
                float sum = 0, from = 0;
                for (int i = 1; i <= looks; i++)
                {
                    float to = far * (i * i) / (looks * looks);
                    sum += CloudDensity(at + way * (from + to) * 0.5, mip) * (to - from);
                    from = to;
                }
                return sum * _VC_Extinction;
            }

            // How much light gets through a cloud after many turns, which is far more than goes straight on. In a real cloud it is about 0.1, but the game's are several times thinner than those.
            float Through(float past) { return 1 / (1 + 0.3 * _CloudShadeHow.z * past); }

            // Sunlight in the cloud, as CloudSun, but with a colour that goes by the angle.
            float3 SunIn(float3 phase, float past, float shape) { return CloudSun(0, past, shape) + (_VC_HasDirectLight >= 0.5 ? phase * exp(-past) : 0); }

            // Adds what this place looks like as the game lights it, and as it should.
            void Light(float3 at, float mip, float3 way, float t, float phase, float3 droplets, float weight, inout float3 was, inout float3 now)
            {
                float shape = CloudShape(at, mip);
                float3 sky = _VC_AmbientColor.rgb, sun = _VC_LightColor.rgb;
                float gamePast = GameShadow(at);
                float3 gameSun = SunIn(droplets, gamePast, shape), plain = sun * gameSun + sky;
                was += weight * (sun * CloudSun(phase, gamePast, shape) + sky);
                [branch] if (_CloudShadeHow.z <= 0) { now += weight * plain; return; }
                float3 fromUp = _CloudShadeUp.rgb, fromDown = _CloudShadeDown.rgb;
                float3 sunNow = gameSun;
                if (_CloudShadeHow.y > 0)
                {
                    float up = _VC_Thickness - at.y;
                    float past = Past(at, _VC_LightDirection.xyz, min(max(at.y * _VC_SunLayerDistanceParams.x + _VC_SunLayerDistanceParams.y, 0), 4000), (int)_CloudShadeHow.w, mip);
                    // Only ever more shadow: the game's one look can land in the thickest part.
                    sunNow = SunIn(droplets, past, shape);
                    if (_CloudShadeHow.y < 1.5) sunNow = min(gameSun, sunNow);
                    fromUp *= Through(Past(at, float3(0, 1, 0), min(up, 4000), 3, mip));
                    fromDown *= Through(Past(at, float3(0, -1, 0), min(at.y, 2000), 2, mip));
                }
                float3 skyNow = fromUp + fromDown;
                if (_CloudShadeHow.x > 0)
                {
                    // Out of the cloud is where it gets thinner.
                    float wide = max(150, t * 0.01);
                    const float2 k = float2(1, -1);
                    float3 n = -(k.xyy * CloudShape(at + k.xyy * wide, mip) + k.yyx * CloudShape(at + k.yyx * wide, mip) + k.yxy * CloudShape(at + k.yxy * wide, mip) + k.xxx * CloudShape(at + k.xxx * wide, mip));
                    float size = length(n), sure = saturate(size * 4) * min(_CloudShadeHow.z, 1.5);
                    n /= max(size, 0.0001);
                    // Up gets the light from above, down that from below, and the sides half of each and some of their own color.
                    float3 facing = fromUp * (1 + n.y) + fromDown * (1 - n.y) + (_CloudShadeSide.rgb - 0.5 * (_CloudShadeUp.rgb + _CloudShadeDown.rgb)) * (1 - n.y * n.y);
                    skyNow = max(lerp(skyNow, facing, sure), 0);
                    sunNow *= max(1 + 0.6 * sure * dot(n, _VC_LightDirection.xyz), 0);
                }
                now += weight * lerp(plain, sun * sunNow + sky * skyNow, saturate(_CloudShadeHow.z));
            }

            // Also how many kilometres ahead the clouds are, and how much of the picture they are.
            float4 Frag(float4 pixel : SV_Position, out float2 far : SV_Target1) : SV_Target0
            {
                far = 0;
                float4 cloud = _CloudShadeFrom.Load(int3(pixel.xy, 0));
                if (cloud.a < 0.004) return cloud;
                float2 uv = pixel.xy * _VC_CloudViewportSize.zw, clip = uv * 2 - 1;
                #if UNITY_UV_STARTS_AT_TOP
                clip.y = -clip.y;
                #endif
                float4 end = mul(unity_MatrixInvVP, float4(clip, 0.5, 1));
                float3 way = normalize(end.xyz / end.w - _WorldSpaceCameraPos), eye = _WorldSpaceCameraPos - _VC_OriginOffset.xyz;
                float4 middle = mul(unity_MatrixInvVP, float4(0, 0, 0.5, 1));
                float3 ahead = normalize(middle.xyz / middle.w - _WorldSpaceCameraPos);
                // Through the layer of clouds, up to the ground.
                float a = -eye.y / way.y, b = (_VC_Thickness - eye.y) / way.y;
                float device = _CameraDepthTexture.Load(int3(min(uv * _ScreenSize.xy, _ScreenSize.xy - 1), 0)), z = 1 / (_ZBufferParams.z * device + _ZBufferParams.w);
                float from = max(min(a, b), 0), until = min(max(a, b), _VC_MaxDistance);
                #if UNITY_REVERSED_Z
                bool open = device <= 0;
                #else
                bool open = device >= 1;
                #endif
                if (!open) until = min(until, z / max(dot(way, ahead), 0.01));
                if (from >= until) return cloud;

                float jitter = frac(52.9829189 * frac(dot(floor(pixel.xy), float2(0.06711056, 0.00583715))));
                float phase = CloudPhase(dot(way, _VC_LightDirection.xyz)), left = 1, t = from;
                // Droplets send most of the light almost straight on, which makes the thin edges of a cloud before the sun shine, and some of it right back.
                float3 droplets = _AirMie > 0.5 ? AirColor(AirDroplets(dot(way, _VC_LightDirection.xyz), AIR_CLOUD)) / AIR_SUNNY : phase;
                bool shades = _CloudShadeHow.z > 0 || _AirMie > 0.5;
                float3 was = 0, now = 0;
                float3 lastAt = 0;
                // The game has put haze before them.
                float seen = 0, lastMip = 0, clear = 0, fog = max(unity_FogParams.y * 0.69314718, 1e-7) * dot(way, ahead);
                int fine = 0;
                [loop] for (int i = 0; i < 112 && t < until && left > 0.1; i++)
                {
                    // Long steps up to a cloud, and short ones in it.
                    float step = max(fine > 0 ? 50 : 120, t * (fine > 0 ? 0.008 : 0.03));
                    float3 at = eye + way * (t + step * jitter);
                    float mip = clamp(log2(max(t, 1) / 20000), 0, 2), dense = CloudDensity(at, mip);
                    if (dense <= 0.001) { fine--; t += step; continue; }
                    // A long step may have gone past the edge: back, and in again by short ones.
                    if (fine <= 0) { fine = 8; t = max(t - step * 0.5, from); continue; }
                    fine = 8;
                    float gone = exp(-dense * _VC_Extinction * step), weight = left * (1 - gone);
                    left *= gone;
                    clear += weight * exp(-fog * (t + step * 0.5));
                    t += step;
                    if (!shades) continue;

                    // Lit once per tenth of what is seen, not at each step.
                    seen += weight;
                    lastAt = at;
                    lastMip = mip;
                    if (seen < 0.1 && left > 0.1) continue;
                    Light(at, mip, way, max(t, 1), phase, droplets, seen, was, now);
                    seen = 0;
                }
                if (seen > 0) Light(lastAt, lastMip, way, max(t, 1), phase, droplets, seen, was, now);
                if (left > 0.999) return cloud;
                clear = max(clear / (1 - left), 1e-30);
                // As if all of it was where there is as much haze before it. What is behind the last look is part of it too.
                far = float2(-log(clear) / fog * dot(way, ahead) / 1000, left > 0.1 ? 1 - left : 1);
                if (!shades) return cloud;
                // The rest of the cloud is as the part that was looked at.
                float rest = clamp(cloud.a / max(1 - left, 0.01), 1, 1.5) * clear;
                was *= rest;
                now *= rest;
                // Never more than there is: what is not of the sun and sky in the picture stays.
                float3 ours = min(cloud.rgb, was);
                return float4(cloud.rgb + ours * (now / max(was, 0.00001) - 1), cloud.a);
            }
            ENDHLSL
        }
    }
}
