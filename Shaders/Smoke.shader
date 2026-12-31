// The game's smoke, behind the game's volumetric clouds as there, and with the shadows that the game leaves out.
// The game's lights each pixel as a surface with reflections. Smoke has none to speak of. And most of a puff's square is empty, which this does not light.
// Some of the game's smoke shines in white by a set amount for the time of day, in shade and after sunset too. Here never more than its light.
// It takes the place of the game's shader on the game's materials, so everything here has the names that those have.
Shader "Hidden/EffectsPlus/Smoke"
{
    Properties
    {
        _BaseMap ("Picture", 2D) = "white" {}
        _BaseColor ("Colour", Color) = (1, 1, 1, 1)
        _Cutoff ("", Float) = 0.5
        _Smoothness ("", Float) = 0
        _Metallic ("", Float) = 0
        _MetallicGlossMap ("", 2D) = "white" {}
        _BumpScale ("", Float) = 1
        _BumpMap ("", 2D) = "bump" {}
        [HDR] _EmissionColor ("", Color) = (0, 0, 0, 0)
        _EmissionMap ("", 2D) = "white" {}
        _Surface ("", Float) = 1
        _Blend ("", Float) = 0
        _SrcBlend ("", Float) = 5
        _DstBlend ("", Float) = 10
        _SrcBlendAlpha ("", Float) = 1
        _DstBlendAlpha ("", Float) = 10
        _ZWrite ("", Float) = 0
        _Cull ("", Float) = 2
        _SoftParticleFadeParams ("", Vector) = (0, 0, 0, 0)
        _CameraFadeParams ("", Vector) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend [_SrcBlend] [_DstBlend], [_SrcBlendAlpha] [_DstBlendAlpha]
            ZWrite [_ZWrite]
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            // The game's materials turn these on. All of its smoke has soft edges.
            #pragma multi_compile_local _ _NORMALMAP
            #pragma multi_compile_local _ _FADING_ON
            #pragma multi_compile_local_fragment _ _EMISSION
            #define _SOFTPARTICLES_ON
            #define _SURFACE_TYPE_TRANSPARENT
            // And Unity these.
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_vertex _ _LIGHT_COOKIES
            #pragma multi_compile _ FOG_EXP
            #define _ADDITIONAL_LIGHTS

            #include "Packages/com.unity.render-pipelines.universal/Shaders/Particles/ParticlesLitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/Particles/ParticlesLitForwardPass.hlsl"
            #include "TerrainShade.hlsl"
            #include "Clouds.hlsl"
            #include "Trail.hlsl"

            Texture2D _VC_CloudTexture;
            float _Blend, _SrcBlend;
            // How many lamps light each pixel at most.
            float _EffectsPlusSmokeLamps;
            // 1 for puffs that hang still and are many: only lit at their corners.
            float _EffectsPlusPlain;
            // 1 for the picture of a trail.
            float _EffectsPlusTrail;
            // 1 for the setting VanillaTrails.
            float _EffectsPlusTrailGlow;

            struct V
            {
                VaryingsParticle its;
                // Of the sun, or of the sun and sky together where there is no relief to light.
                half3 light : TEXCOORD10;
                #if defined(_NORMALMAP)
                // How far above the shadows of terrain: the map of those is so coarse that this is as good as a look at it for each pixel.
                // And how much sun there is past it and what is near.
                float3 above : TEXCOORD11;
                // Of the sun above all mountains and clouds.
                half3 high : TEXCOORD12;
                #endif
            };

            float PastGround(float3 at, float2 above)
            {
                #if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE)
                return PastTerrainNearby(at, above);
                #else
                return PastTerrain(above);
                #endif
            }

            // These are wide, so only looked up at the corners.
            float PastClouds(float3 at)
            {
                float lit = 1;
                #if defined(_LIGHT_COOKIES)
                if (IsMainLightCookieEnabled())
                {
                    float2 cloud = ComputeLightCookieUVDirectional(_MainLightWorldToLight, at, float4(1, 1, 0, 0), URP_TEXTURE_WRAP_MODE_NONE);
                    float4 through = SAMPLE_TEXTURE2D_LOD(_MainLightCookieTexture, sampler_MainLightCookieTexture, cloud, 0);
                    lit *= IsMainLightCookieTextureRGBFormat() ? dot(through.rgb, float3(0.2126, 0.7152, 0.0722)) : IsMainLightCookieTextureAlphaFormat() ? through.a : through.r;
                }
                #endif
                return lit;
            }

            half3 Sky() { return max(half3(unity_SHAr.w, unity_SHAg.w, unity_SHAb.w) + half3(unity_SHBr.z, unity_SHBg.z, unity_SHBb.z) / 3, 0); }

            V Vert(AttributesParticle a)
            {
                V o = (V)0;
                o.its = ParticlesLitVertex(a);
                o.its.clipPos = PastEnd(o.its.clipPos);
                // Its soft edges go by this one: else the empty sky would be a wall there.
                o.its.projectedPosition.z = o.its.clipPos.z;
                Light sun = GetMainLight();
                float3 at = o.its.positionWS.xyz, above = float3(1000000, 1000000, 1);
                float height = HeightOf(at), high = HighPart(height);
                o.light = sun.color * (sun.distanceAttenuation * LowLight(high));
                // Above all mountains and clouds no map has to be looked at.
                UNITY_BRANCH if (high < 1)
                {
                    o.light *= lerp(PastClouds(at), 1, high);
                    above.xy = AboveShade(at);
                    above.z = PastGround(at, above.xy);
                }
                half3 up = 0;
                UNITY_BRANCH if (high > 0) up = high * HighSun(height);
                #if defined(_NORMALMAP)
                o.above = above;
                o.high = up;
                #else
                o.light = o.light * above.z + up;
                // A flat trail is not lit by how it is turned: it always faces the camera, so it would get lighter and darker as that looks around.
                o.light = 0.5 * o.light + Sky();
                #endif
                return o;
            }

            half4 Lit(V i, SurfaceData surface)
            {
                InputData at;
                InitializeInputData(i.its, surface.normalTS, at);
                half3 light = i.light;
                // The light that smoke spreads is half of the sun and sky that get to it. By day in the sun that is more than the game's.
                half3 spread = light - 0.5 * Sky();
                #if defined(_NORMALMAP)
                // A puff may be so big that its upper corners are in the sun, while what is seen of it isn't. So for each pixel, but only where the corners differ.
                half lit = i.above.z;
                UNITY_BRANCH if (_EffectsPlusPlain < 0.5 && abs(lit - 0.5) < 0.498) lit = PastGround(at.positionWS, i.above.xy);
                light *= lit;
                spread = 0.5 * (light + i.high + Sky());
                // As the game has it: a puff looks like a ball.
                light = light * saturate(dot(at.normalWS, _MainLightPosition.xyz)) + i.high * saturate(dot(at.normalWS, _EffectsPlusHighTo.xyz)) + at.bakedGI;
                #endif
                uint lamps = _EffectsPlusPlain > 0.5 ? 0 : min(GetAdditionalLightsCount(), (uint)_EffectsPlusSmokeLamps);
                for (uint n = 0; n < lamps; n++)
                {
                    Light lamp = GetAdditionalLight(n, at.positionWS);
                    // The game has a second sun, only for its reflections. It has no shadows, so it would light smoke in the shade.
                    if (_AdditionalLightsPosition[GetPerObjectLightIndex(n)].w == 0 && dot(lamp.direction, _MainLightPosition.xyz) > 0.99) continue;
                    light += lamp.color * (lamp.distanceAttenuation * saturate(dot(at.normalWS, lamp.direction)));
                }
                // Above the brightest noon it is fire.
                // Coloured smoke has its colour in both, and must not get whiter here.
                half3 glow = Max3(_EmissionColor.r, _EmissionColor.g, _EmissionColor.b) > 2 ? 1 : min(1, spread * _BaseColor.rgb / max(_EmissionColor.rgb, 0.0001));
                #if !defined(_NORMALMAP)
                // All of the game's own glow, so that trails stand out at dusk and in shade as there.
                if (_EffectsPlusTrailGlow > 0.5) glow = 1;
                #endif
                half4 colour = half4(surface.albedo * light + surface.emission * glow, surface.alpha);
                colour.rgb = MixFog(colour.rgb, at.fogCoord);
                return colour;
            }

            half4 Frag(V i) : SV_Target
            {
                ParticleParams particle;
                InitParticleParams(i.its, particle);
                SurfaceData surface;
                InitializeParticleLitSurfaceData(particle, surface);
                #if !defined(_NORMALMAP)
                UNITY_BRANCH if (_EffectsPlusTrail > 0.5 && _EffectsPlusTrailGlow < 0.5)
                {
                    float turn, thick;
                    float2 uv = particle.uv;
                    TrailLooks(uv, particle.uv, turn, thick);
                    SurfaceData again;
                    InitializeParticleLitSurfaceData(particle, again);
                    surface.alpha = saturate(lerp(surface.alpha, again.alpha, turn) * thick);
                }
                #endif
                // Nothing to see here: over half of most puffs. 5 is SrcAlpha.
                UNITY_BRANCH if (_SrcBlend == 5 && surface.alpha < 0.002) return 0;
                float2 screen = ScreenOf(i.its.clipPos);
                float through = ThroughClouds(screen, i.its.positionWS.xyz);
                clip(through - 0.008);
                half4 colour = Lit(i, surface);
                if (through >= 0.9999) return colour;
                if (_Blend >= 2.5) colour.rgb = lerp(1, colour.rgb, through);
                else if (_Blend >= 1.5) colour.rgb *= through;
                else
                {
                    float4 cloud = _VC_CloudTexture.SampleLevel(sampler_LinearClamp, screen, 0);
                    float part = cloud.a > 0.00001 ? min((1 - through) / saturate(cloud.a), 1) : 0;
                    colour.rgb = colour.rgb * through + cloud.rgb * part * (_Blend >= 0.5 ? colour.a : 1);
                }
                return colour;
            }
            ENDHLSL
        }
    }
}
