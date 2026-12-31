// The sky, from how sunlight scatters in the air: SkyMap.shader. In place of the game's own, which gets its numbers by name, so those here have the same ones.
// By night, and for its thin high clouds, it is as the game's.
Shader "Hidden/EffectsPlus/Sky"
{
    Properties
    {
        _AmbientIntensity ("", Float) = 0
        _FogColor ("", Color) = (0, 0, 0, 0)
        [HDR] _SkyColorBright ("", Color) = (0.09, 0.27, 0.61, 0)
        [HDR] _SkyColorDark ("", Color) = (0.008, 0.008, 0.012, 0)
        _CloudOcclusion ("", Float) = 0
        _Conditions ("", Float) = 0
        _CirrusLayerHeight ("", Float) = 10000
        _CameraPosition ("", Vector) = (0, 0, 0, 0)
        _SampleTexture2D_28e1c94502d34861923c9d1d4d4af81b_Texture_1_Texture2D ("", 2D) = "black" {}
        _SampleTexture2D_6a21b1efe24b4ee78cac3dae35b93db9_Texture_1_Texture2D ("", 2D) = "black" {}
        _SampleTexture2D_fa091e4516e6432ebd0a9df0d19ee1ba_Texture_1_Texture2D ("", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #include "UnityCG.cginc"
            #include "Air.hlsl"

            float _AmbientIntensity, _CloudOcclusion, _Conditions, _CirrusLayerHeight;
            float4 _FogColor, _SkyColorBright, _SkyColorDark, _CameraPosition;
            sampler2D _SampleTexture2D_28e1c94502d34861923c9d1d4d4af81b_Texture_1_Texture2D, _SampleTexture2D_6a21b1efe24b4ee78cac3dae35b93db9_Texture_1_Texture2D,
                _SampleTexture2D_fa091e4516e6432ebd0a9df0d19ee1ba_Texture_1_Texture2D;
            sampler2D _AirSky;
            // How bright, how much of it is day, how much haze scatters straight on, and how far down the ground is drawn.
            float4 _AirLook;
            float4 _AirCirrus;

            struct v2f { float4 pos : SV_POSITION; float3 way : TEXCOORD0; };

            v2f Vert(float4 vertex : POSITION)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(vertex);
                o.way = mul((float3x3)unity_ObjectToWorld, vertex.xyz);
                return o;
            }

            float4 Frag(v2f i) : SV_Target
            {
                float3 way = normalize(i.way);
                float high = asin(clamp(way.y, -1, 1)), over = saturate((high + _AirDip) / (PI_ / 2 + _AirDip));
                float2 flat = way.xz / max(length(way.xz), 1e-5), sun = _AirTo.xz / max(length(_AirTo.xz), 1e-5);
                float2 at = AirTexel(float2(acos(clamp(dot(flat, sun), -1, 1)) / PI_, sqrt(over)), float2(96, 128));
                at.x *= 0.5;
                float3 day = AirColor(tex2Dlod(_AirSky, float4(at, 0, 0)) + tex2Dlod(_AirSky, float4(at.x + 0.5, at.y, 0, 0)) * HazePhase(dot(way, _AirTo.xyz), _AirLook.z));
                float3 night = lerp(2 * _AmbientIntensity * _SkyColorBright.rgb + _SkyColorDark.rgb, _FogColor.rgb, pow(1 - saturate(2 * over), 4));
                float3 color = lerp(night, day * _AirLook.x, _AirLook.y);

                // The game's thin high clouds.
                float up = _CirrusLayerHeight - _CameraPosition.y;
                float2 there = way.xz / (abs(way.y) * 0.9 + 0.1) * abs(up) * 1e-4 + _CameraPosition.xz * 1e-4;
                float thin = tex2D(_SampleTexture2D_6a21b1efe24b4ee78cac3dae35b93db9_Texture_1_Texture2D, there * 0.51 + _Time.y * float2(-0.0021, 0.0012)).x * 2
                    + tex2D(_SampleTexture2D_28e1c94502d34861923c9d1d4d4af81b_Texture_1_Texture2D, there * 0.61 + _Time.y * 0.0012).x - 1;
                thin = clamp(thin * (0.5 + 0.5 * tex2D(_SampleTexture2D_fa091e4516e6432ebd0a9df0d19ee1ba_Texture_1_Texture2D, there * 0.25).x), 0, 3);
                thin *= saturate(up * 1e-4 - 0.2) * _AmbientIntensity * 0.5;
                float clear = 1 - saturate(2 * way.y);
                color = lerp(color, _AirCirrus.rgb, saturate(thin * thin * (_Conditions * 1.8 + 0.1)) * (1 - clear * clear * clear * clear));

                color = lerp(color, _FogColor.rgb, _CloudOcclusion);
                // Below the horizon, to the haze over what the camera still draws.
                return float4(lerp(color, _FogColor.rgb, smoothstep(0, 1, (-_AirDip - high) / max(_AirLook.w - _AirDip, 0.01))), 1);
            }
            ENDHLSL
        }
    }
}
