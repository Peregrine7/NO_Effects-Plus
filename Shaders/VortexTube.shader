// A hollow tube of thin vapour. Its wall is brightest where one looks along it, which is at the edges.
Shader "Hidden/EffectsPlus/VortexTube"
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
            #pragma multi_compile_vertex _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_vertex _ _LIGHT_COOKIES
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LightCookie/LightCookie.hlsl"
            #include "TerrainShade.hlsl"
            #include "Clouds.hlsl"
            // 0: no shadows. 1: of terrain, as on the smoke. 2: also the game's own, which are sharper and have aircraft and buildings.
            float _Shadowed;
            float4 _ToSun, _Sun, _Sky, _Ground;
            float _Density;
            // uv: turns around, metres along. more: age from 0 to 1, how much there is, radius.
            struct A { float3 at : POSITION; float3 normal : NORMAL; float4 axis : TANGENT; float2 uv : TEXCOORD0; float3 more : TEXCOORD1; };
            struct V { float4 clip : SV_Position; float3 normal : NORMAL; float3 axis : TEXCOORD2; float2 uv : TEXCOORD0; float2 more : TEXCOORD1; float4 world : TEXCOORD3; };

            float Hash(float2 p) { p = frac(p * float2(0.1031, 0.1030)); p += dot(p, p.yx + 33.33); return frac((p.x + p.y) * p.x); }
            // Smooth, and the same again after this many around.
            float Noise(float2 p, float around)
            {
                float2 cell = floor(p), f = p - cell;
                f = f * f * (3 - 2 * f);
                float left = cell.x - around * floor(cell.x / around), right = left + 1 >= around ? 0 : left + 1;
                return lerp(lerp(Hash(float2(left, cell.y)), Hash(float2(right, cell.y)), f.x),
                    lerp(Hash(float2(left, cell.y + 1)), Hash(float2(right, cell.y + 1)), f.x), f.y);
            }

            // How much of the sun gets here past the terrain, aircraft and clouds. The tube is so thin that its corners are enough.
            float Lit(float3 at)
            {
                if (_Shadowed < 0.5) return 1;
                float lit = PastTerrain(at);
                #if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE)
                // The game's end some way from the camera.
                if (_Shadowed > 1.5) lit = lerp(MainLightRealtimeShadow(TransformWorldToShadowCoord(at)), lit, GetMainLightShadowFade(at));
                #endif
                #if defined(_LIGHT_COOKIES)
                float2 cloud = ComputeLightCookieUVDirectional(_MainLightWorldToLight, at, float4(1, 1, 0, 0), URP_TEXTURE_WRAP_MODE_NONE);
                float4 through = SAMPLE_TEXTURE2D_LOD(_MainLightCookieTexture, sampler_MainLightCookieTexture, cloud, 0);
                if (IsMainLightCookieEnabled()) lit *= IsMainLightCookieTextureRGBFormat() ? dot(through.rgb, float3(0.2126, 0.7152, 0.0722)) : IsMainLightCookieTextureAlphaFormat() ? through.a : through.r;
                #endif
                return lit;
            }

            V Vert(A a)
            {
                V o;
                // Lumps, more of them the older it is.
                a.at += a.normal * (a.more.z * 1.3 * sqrt(a.more.x) * (Noise(float2(a.uv.x * 3, a.uv.y * 0.8 + a.more.x * 2 + 40), 3) - 0.5));
                o.world.xyz = TransformObjectToWorld(a.at);
                o.world.w = Lit(o.world.xyz);
                o.clip = TransformWorldToHClip(o.world.xyz);
                o.normal = TransformObjectToWorldDir(a.normal);
                o.axis = TransformObjectToWorldDir(a.axis.xyz);
                o.uv = a.uv;
                o.more = a.more.xy;
                return o;
            }

            float4 Frag(V i) : SV_Target
            {
                float3 look = normalize(i.world.xyz - _WorldSpaceCameraPos), axis = normalize(i.axis), normal = normalize(i.normal);
                float along = dot(look, axis), slant = sqrt(max(1 - along * along, 1e-4));
                // How far this ray passes from the middle: 0, to 1 at the edge.
                float inward = abs(dot(look - along * axis, normal)) / slant, off2 = saturate(1 - inward * inward);
                // Through this half of the tube, with most vapour at four fifths of the way out.
                float depth = 0, half_ = sqrt(1 - off2);
                for (int k = 0; k < 8; k++)
                {
                    float t = half_ * (k + 0.5) / 8, r = (sqrt(off2 + t * t) - 0.8) / 0.1;
                    depth += exp(-r * r);
                }
                depth *= half_ / 8 / max(slant, 0.45);

                // Wisps wind around it, and are stirred up as it ages. It thins out, and never tears.
                float age = i.more.x, turn = i.uv.x + i.uv.y * 0.45;
                float stir = (Noise(float2(i.uv.x * 3, i.uv.y * 0.8 + age * 3), 3) - 0.5) * age;
                turn += 0.5 * stir;
                float s = i.uv.y + 1.6 * stir;
                float wisps = 0.5 * Noise(float2(turn * 4, s * 0.45), 4) + 0.3 * Noise(float2(turn * 9, s * 1.5 + 7), 9) + 0.2 * Noise(float2(turn * 17, s * 3.7 + 3), 17);
                depth *= 0.35 + 1.4 * smoothstep(0.15, 0.85, wisps);
                // Not a white wall for who flies into it.
                depth *= saturate(distance(i.world.xyz, _WorldSpaceCameraPos) / 3);
                float alpha = 1 - exp(-depth * i.more.y * _Density);

                // Thin vapour lets the sun through, most of it straight on. The sky and the ground light it from their own sides.
                // By the side of the tube one sees, which its near and its far wall share, as they are drawn in no order.
                float3 across = cross(axis, look) / slant, face = across * dot(normal, across);
                float ahead = dot(look, _ToSun.xyz);
                float sun = 0.55 + 0.25 * dot(face, _ToSun.xyz) + 0.9 * pow(saturate(ahead), 6);
                float3 light = _Sun.rgb * sun * 0.6 * i.world.w + lerp(_Ground.rgb, _Sky.rgb, 0.5 + 0.5 * face.y);
                return float4(light * 0.85 * alpha, alpha) * ThroughClouds(ScreenOf(i.clip), i.world.xyz);
            }
            ENDHLSL
        }
    }
}
