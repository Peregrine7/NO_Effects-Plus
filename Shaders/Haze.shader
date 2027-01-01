// Haze by distance, height and direction, in place of the one colour that the game gives all of it, and in the shadow of mountains. See Haze.cs.
// Only its light and colour: how thick it is on the whole stays the game's. Rays and orientation as in ReplayMotionBlur.shader, so nothing has to be flipped.
Shader "Hidden/EffectsPlus/Haze"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always Blend Off

        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "TerrainShade.hlsl"
        #include "Air.hlsl"
        #include "FogAlone.hlsl"

        Texture2D<float> _HazeDepth;
        Texture2D _HazeLit, _HazeScene;
        float4x4 _HazeTurn;
        // Width and height, and of the small picture. The projection's x and y scale, near and far.
        float4 _HazeSize, _HazeLens;
        // How bright the model's light is here, the most that haze may have, how much of it is day, and how much overcast darkens it.
        float4 _HazeLook;
        // Its g, 1 for clouds too and 2 for what is near and lamps as well, how many lamps, and how strong they are.
        float4 _HazeMore;
        // Where and how far, and what light at one metre.
        float4 _HazeLamps[16], _HazeLampLight[16];
        // How many times as thick haze is as that of the air, what the inside of the game's older clouds adds per kilometre, and how blue it is.
        float4 _HazeAir;
        // What sunlit clouds make of the color of the light of the sky.
        float4 _AirCloudy;
        // How dark shadows are.
        float _HazeShaded;
        float4 _EffectsPlusCloudTop;
        // Without the realistic sky haze has the game's one color. This is the color of its shade, as bright as that, and how much of that the light of the sky gives, or 0 with the realistic sky.
        float4 _HazePlain;
        float4 _VC_CloudViewportSize;

        float4 Full(uint id : SV_VertexID) : SV_Position { return float4(id == 1 ? 3 : -1, id == 2 ? 3 : -1, 0.5, 1); }

        float Distance(float2 pixel)
        {
            float device = _HazeDepth.Load(int3(pixel, 0));
            #if !UNITY_REVERSED_Z
            device = 1 - device;
            #endif
            return _HazeLens.z * _HazeLens.w / (_HazeLens.z + device * (_HazeLens.w - _HazeLens.z));
        }

        // As how far it is in the small picture.
        #define SKY 65000
        // The game's sky writes a depth of 5e-7, as if it were land 74 km away: see PastEnd in Clouds.hlsl. The mod's own writes none.
        bool IsSky(float z) { return z > _HazeLens.z * _HazeLens.w / (_HazeLens.z + 1e-6 * (_HazeLens.w - _HazeLens.z)); }

        // One metre ahead of the camera, not along the ray.
        float3 Way(float2 screen) { return mul((float3x3)_HazeTurn, float3((screen * 2 - 1) / _HazeLens.xy, 1)); }

        // The sea is see-through to the game and so not in the picture of how far things are, which has what is under it.
        float ToSea(float z, float3 way)
        {
            float high = HeightOf(_WorldSpaceCameraPos);
            return high > 0 && way.y < 0 ? min(z, high / -way.y) : z;
        }

        // The game's fog, FOG_EXP: the logarithm of what is left per metre.
        float Thick() { return unity_FogParams.y * 0.69314718; }

        float PastClouds(float3 at)
        {
            #if defined(_LIGHT_COOKIES)
            if (IsMainLightCookieEnabled())
            {
                float2 cloud = ComputeLightCookieUVDirectional(_MainLightWorldToLight, at, float4(1, 1, 0, 0), URP_TEXTURE_WRAP_MODE_NONE);
                float4 through = SAMPLE_TEXTURE2D_LOD(_MainLightCookieTexture, sampler_MainLightCookieTexture, cloud, 0);
                float lit = IsMainLightCookieTextureRGBFormat() ? dot(through.rgb, float3(0.2126, 0.7152, 0.0722)) : IsMainLightCookieTextureAlphaFormat() ? through.a : through.r;
                // The picture is of the shadow on the ground. Above the clouds there is none.
                return lerp(lit, 1, _EffectsPlusCloudTop.y * smoothstep(_EffectsPlusCloudTop.x - 1500, _EffectsPlusCloudTop.x, HeightOf(at)));
            }
            #endif
            return 1;
        }

        // How much of the sun gets here past mountains, and with all of it past clouds and what is near too.
        float PastAll(float3 world, bool all)
        {
            if (!all) return PastTerrain(world);
            #if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE)
            [branch] if (_HazeMore.y > 1.5) return PastTerrainNearby(world) * PastClouds(world);
            #endif
            return PastTerrain(world) * PastClouds(world);
        }

        // What the haze up to this far ahead takes, by how high up it is all along the way there: the logarithm of what is left.
        float4 Takes(float3 way, float z)
        {
            float h = HeightOf(_WorldSpaceCameraPos) * 0.001;
            return (AirBetween(h, h + way.y * z * 0.001) * _HazeAir.x + _HazeAir.y) * (length(way) * z * 0.001);
        }

        // What is left of light from behind it, next to what the game leaves, which has the same haze everywhere. Blue goes first. No more than four times, as so little of it is left far away that its steps would show.
        // Haze is not as bright as it would be, so what it adds does not make up for that blue, and white far away turned yellow. The bluer haze is set, the more evenly it takes all colors.
        float3 Through(float4 takes, float z) { return lerp(AirColor(exp(min(Thick() * z - takes, 1.386))) / AIR_SUNNY, exp(min(Thick() * z - AirWhole(takes), 1.386)), _HazeAir.z); }

        // As bright as without. The same as Tint in RealSky.cs.
        float3 Bluer(float3 haze) { return haze * lerp(1, float3(0.935, 1.006, 1.136), _HazeAir.z); }

        // The light of the haze up to this far ahead: of the sky, and of the sun with and without shadows, which has to be made this much darker.
        void HazeLight(float3 way, float z, float2 pixel, int steps, bool all, out float3 blue, out float3 light, out float3 clear, out float most)
        {
            float len = length(way), c = dot(way / len, _AirTo.xyz), h0 = max(_AirTo.w, 0.01), whole = max(AirWhole(Takes(way, z)), 1e-6), last = 0;
            float even = 3 / (16 * PI_) * (1 + c * c), part = max(1 - exp(-whole), 1e-6);
            float jitter = frac(52.9829189 * frac(dot(floor(pixel), float2(0.06711056, 0.00583715))));
            float4 lit = 0, open = 0, shade = 0, left = 1, haze0 = HazePhase(c, _HazeMore.x);
            for (int i = 0; i < steps; i++)
            {
                // Each stands for about as much haze.
                float next = z * saturate(-log(max(1 - part * (i + 1) / steps, 1e-7)) / whole), there = (last + next) / 2, step = (next - last) * len * 0.001;
                float h = max(HeightOf(_WorldSpaceCameraPos + way * there) * 0.001, 0), up = ((EARTH + h0) * _AirTo.y + there * len * 0.001 * c) / (EARTH + h);
                float4 air, haze, lost;
                AirAt(h, air, haze, lost);
                // What each wavelength gets in this part of the way, of what there is in the end: blue the most of it nearby.
                float4 then = left * exp(-(lost * _HazeAir.x + _HazeAir.y) * step), gets = (left - then) / max(lost * part, 1e-9), sun = AirSun(h, up) * (air * even + haze * haze0) * gets;
                left = then;
                lit += sun * lerp(1, PastAll(_WorldSpaceCameraPos + way * lerp(last, next, jitter), all), _HazeShaded);
                last = next;
                open += sun;
                shade += AirMore(h, up) * (air + haze) * gets;
            }
            const float3 bright = float3(0.2126, 0.7152, 0.0722);
            blue = AirColor(shade) * _AirCloudy.rgb * _HazeLook.x;
            light = AirColor(lit) * _HazeLook.x;
            clear = AirColor(open) * _HazeLook.x;
            // The sun gets what the light of the sky leaves, by how bright it would be without shadows, so that shade before the sun is no darker than elsewhere.
            blue *= min(1, _HazeLook.y / max(dot(blue, bright), 1e-6));
            most = max(_HazeLook.y - dot(blue, bright), 0) / max(dot(clear, bright), 1e-6);
            // At most 1, without an edge where it gets there.
            most /= pow(1 + most * most * most * most, 0.25);
        }

        // How much of the game's own haze up to this far ahead is in the sun. That near the ground counts the most, a third for each 600 m up: else haze far away looked sunlit from up high, over ground in the shade.
        float Sunlit(float3 way, float z, float2 pixel, int steps, bool all)
        {
            // Both get less by the same factor for each metre, so the steps can be where the most of it is. Less than none is more with each metre, looking down.
            float whole = max(Thick() * z + way.y * z / 600, -60);
            if (abs(whole) < 0.001) whole = 0.001;
            float part = 1 - exp(-whole), last = 0, lit = 0;
            float jitter = frac(52.9829189 * frac(dot(floor(pixel), float2(0.06711056, 0.00583715))));
            for (int i = 0; i < steps; i++)
            {
                float next = z * saturate(-log(max(1 - part * (i + 1) / steps, 1e-7)) / whole);
                lit += PastAll(_WorldSpaceCameraPos + way * lerp(last, next, jitter), all);
                last = next;
            }
            return lerp(1, lit / steps, _HazeShaded);
        }

        // Set by the user, 0 to 1.
        float _HazeSunColor;

        // The game's haze of this color with so much of it in the sun. Towards the sun it takes up to half of its color from sunlight there and gets up to a quarter brighter, as haze scatters most light straight on.
        // Shade leaves it half of its light, by the model of the air, which is that of the sky and so the same towards the sun. No more than the sky gives, as the game's haze is some 5 times as bright as that by sunset.
        float3 Shaded(float3 haze, float3 shade, float3 way, float sunlit)
        {
            const float3 bright = float3(0.2126, 0.7152, 0.0722);
            float towards = smoothstep(0.3, 1, dot(normalize(way), _AirTo.xyz)), sun = dot(_MainLightColor.rgb, bright);
            float3 lit = sun > 0.0001 ? lerp(haze, _MainLightColor.rgb * (dot(haze, bright) * 1.5 / sun), 0.5 * _HazeSunColor * towards) : haze;
            return lerp(min(shade * min(0.5, _HazePlain.w), haze), lit, sunlit);
        }

        // What has so much of the game's haze before it, with that in this light instead. Clouds that are shaded darker may have less of it left than that. Then all of what is there changes:
        // to take away more than there is ran out of red first, and then green, which left dark clouds teal and purple at sunset.
        float3 Relit(float3 seen, float amount, float3 haze)
        {
            float3 game = unity_FogColor.rgb;
            return seen + min(seen, game * amount) * (haze / max(game, 0.00001) - 1);
        }

        // The game's valley fog, as its clouds have it: how thick, how high up from the clouds' origin, and over how much height it thins out; from where to where it ends far away; its one color.
        float4 _HazeSkyHue, _VC_FogParams, _VC_WeatherHazeDistances, _VC_WeatherHazeColor, _VC_OriginOffset;
        // Which of it to light: 0 all, 1 only what the game works out for each pixel, 2 only what is in the picture of its clouds.
        float _HazeFogWhich, _VC_MaxDistance;

        bool FogSkipped(float3 way, float far)
        {
            return _HazeFogWhich > 0 && FogAlone(way.y, min(far, _VC_MaxDistance), _WorldSpaceCameraPos.y - _VC_OriginOffset.y, _VC_FogParams.x, _VC_CloudViewportSize.xy, _HazeSize.xy) != (_HazeFogWhich < 1.5);
        }

        // From where to where a ray is in it, in metres.
        float2 FogPart(float3 way, float far)
        {
            float under = _VC_OriginOffset.y + _VC_FogParams.y - _WorldSpaceCameraPos.y, cross = under / (abs(way.y) < 0.00001 ? 0.00001 : way.y);
            float2 part = under > 0 ? float2(0, way.y > 0 ? cross : far) : float2(way.y < 0 ? cross : far, far);
            return min(part, min(far, _VC_WeatherHazeDistances.y));
        }

        // How much there is above a depth in it, for a ray straight down.
        float FogAbove(float deep) { return deep <= 0 ? 0 : deep < 1 ? deep * deep * deep * (1 - deep * 0.5) : deep - 0.5; }

        // How much of the light of a ray the game's fog took.
        float FogAmount(float3 way, float2 part)
        {
            float top = _VC_OriginOffset.y + _VC_FogParams.y, a = (top - _WorldSpaceCameraPos.y - way.y * part.x) / _VC_FogParams.z, b = (top - _WorldSpaceCameraPos.y - way.y * part.y) / _VC_FogParams.z, over = b - a;
            float thick = abs(over) < 0.001 ? smoothstep(0, 1, (a + b) * 0.5) : (FogAbove(b) - FogAbove(a)) / over;
            return 1 - exp(-thick * _VC_FogParams.x * (part.y - part.x) * (1 - smoothstep(_VC_WeatherHazeDistances.x, _VC_WeatherHazeDistances.y, (part.x + part.y) * 0.5)));
        }
        ENDHLSL

        Pass    // 0: how the haze up to each pixel is lit, at half the size
        {
            HLSLPROGRAM
            #pragma vertex Full
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _LIGHT_COOKIES

            float4 Frag(float4 at : SV_Position) : SV_Target
            {
                float3 way = Way(at.xy / _HazeSize.zw);
                float z = ToSea(Distance(at.xy * _HazeSize.xy / _HazeSize.zw), way);
                bool sky = IsSky(z), all = _HazeMore.y > 0.5;
                // Shadows in the haze before the sky only with all of it.
                if (sky && !all) return float4(0, 0, 0, SKY);
                [branch] if (_HazePlain.w > 0)
                {
                    // Before the sky only up to 3 km high, as its picture gets clear above the horizon too.
                    float until = !sky ? z : way.y > 0 ? min(40000, max(3000 - HeightOf(_WorldSpaceCameraPos), 0) / way.y) : 40000;
                    float sunlit = Sunlit(way, until, at.xy, _HazeMore.y > 1.5 ? 20 : 12, all);
                    // The sky has its own glow around the sun. It only loses what shade takes of the game's color, as less of the sun's would leave it teal.
                    float3 loses = (unity_FogColor.rgb - Shaded(unity_FogColor.rgb, _HazePlain.rgb, way, 0)) * ((1 - sunlit) * (1 - exp(-Thick() * until)) * 0.5);
                    // Far away the same goes for the sea, or the horizon would be a hard line.
                    return sky ? float4(loses, SKY) : float4(lerp(Shaded(unity_FogColor.rgb, _HazePlain.rgb, way, sunlit), unity_FogColor.rgb - loses, smoothstep(40000, 65000, z)), min(z, 60000));
                }
                float3 blue, light, clear;
                float most, part = 1 - exp(-AirWhole(Takes(way, 40000)));
                HazeLight(way, sky ? 40000 : z, at.xy, _HazeMore.y > 1.5 ? 20 : 12, all, blue, light, clear, most);
                // Of the sky, only what the shadows take: the rest is in its picture. A part of it is behind this haze.
                return sky ? float4((clear - light) * most * part * 0.5, SKY) : float4(Bluer(blue + light * most), min(z, 60000));
            }
            ENDHLSL
        }

        Pass    // 1: the picture with that haze in place of the game's
        {
            HLSLPROGRAM
            #pragma vertex Full
            #pragma fragment Frag

            float4 Frag(float4 at : SV_Position) : SV_Target
            {
                float4 scene = _HazeScene.Load(int3(at.xy, 0));
                float3 way = Way(at.xy / _HazeSize.xy);
                float z = ToSea(Distance(at.xy), way), k = Thick(), amount = 1 - exp(-k * z);
                bool sky = IsSky(z);
                float len = length(way), far = z * len;
                float4 takes = Takes(way, z);
                way /= len;
                // The sun is a thing 40 km away to the game. Its light has been through all the air already.
                bool sun = abs(far - 40000) < 500 && dot(way, _AirTo.xyz) > 0.9998;
                [branch] if (!sun && _HazeLook.z > 0 && amount > 0.002 && (!sky || _HazeMore.y > 0.5))
                {
                    // From the small picture: only from what is about as far away.
                    float2 small = at.xy * _HazeSize.zw / _HazeSize.xy - 0.5;
                    int2 low = (int2)round(small);
                    float4 sum = 0;
                    for (int y = -1; y <= 1; y++)
                    for (int x = -1; x <= 1; x++)
                    {
                        int2 p = clamp(low + int2(x, y), 0, (int2)_HazeSize.zw - 1);
                        float4 its = _HazeLit.Load(int3(p, 0));
                        // The sky has light of its own there, or none.
                        if ((its.a > 62000) != sky) continue;
                        float2 off = abs(p - small);
                        float w = max(0, 1.6 - off.x) * max(0, 1.6 - off.y) / (0.02 + (sky ? 0 : abs(its.a - min(z, 60000)) / min(z, 60000)));
                        sum += float4(its.rgb, 1) * w;
                    }
                    // With nothing of its kind around, the game's.
                    float3 haze = sum.a > 0 ? sum.rgb / sum.a : sky ? 0 : unity_FogColor.rgb;
                    scene.rgb = sky ? max(scene.rgb - haze * _HazeLook.z, 0) : lerp(scene.rgb, _HazePlain.w > 0 ? Relit(scene.rgb, amount, haze)
                        : max(scene.rgb - unity_FogColor.rgb * amount, 0) * Through(takes, z) + haze * (_HazeLook.w * (1 - exp(-AirWhole(takes)))), _HazeLook.z);
                }
                return scene;
            }
            ENDHLSL
        }

        Pass    // 2: a copy
        {
            HLSLPROGRAM
            #pragma vertex Full
            #pragma fragment Frag
            float4 Frag(float4 at : SV_Position) : SV_Target { return _HazeScene.Load(int3(at.xy, 0)); }
            ENDHLSL
        }

        Pass    // 3: how valley fog is lit up to each pixel, with the haze before it, at half the size
        {
            HLSLPROGRAM
            #pragma vertex Full
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _LIGHT_COOKIES

            // The game draws this fog over its haze, as if there were none before it. So shade in it far away was as dark as nearby, with sunlit haze on the way there.
            float3 Before(float3 fog, float3 way, float z, float2 pixel, bool all)
            {
                float much = 1 - exp(-Thick() * z);
                [branch] if (_HazeLook.z <= 0 || much < 0.02) return fog;
                int steps = _HazeMore.y > 1.5 ? 12 : 8;
                float3 haze;
                [branch] if (_HazePlain.w > 0) haze = Shaded(_VC_WeatherHazeColor.rgb, _HazePlain.rgb, way, Sunlit(way, z, pixel, steps, all));
                else
                {
                    float3 blue, light, clear;
                    float most;
                    HazeLight(way, z, pixel, steps, all, blue, light, clear, most);
                    haze = Bluer(blue + light * most) * _HazeLook.w;
                    much = 1 - exp(-AirWhole(Takes(way, z)));
                }
                return lerp(fog, haze, much * _HazeLook.z);
            }

            float4 Frag(float4 at : SV_Position) : SV_Target
            {
                float z = Distance(at.xy * _HazeSize.xy / _HazeSize.zw);
                float3 way = Way(at.xy / _HazeSize.zw);
                float len = length(way), h0 = max(_AirTo.w, 0.01);
                way /= len;
                if (_VC_FogParams.x <= 0 || FogSkipped(way, z * len)) return float4(0, 0, 0, -1);
                // Under the sea there is none to light.
                float2 part = FogPart(way, IsSky(z) && way.y >= 0 ? 1e6 : ToSea(z, way * len) * len);
                if (part.y <= part.x) return float4(_VC_WeatherHazeColor.rgb, min(z, 65000));
                bool all = _HazeMore.y > 0.5;
                float c = dot(way, _AirTo.xyz), left = 1, sum = 0, past = 0, middle = 0, jitter = frac(52.9829189 * frac(dot(floor(at.xy), float2(0.06711056, 0.00583715))));
                float4 lit = 0, open = 0, shade = 0, forward = _AirMie > 0.5 ? AirDroplets(c, AIR_CLOUD) : HazePhase(c, _HazeMore.x);
                // From in it closer together where it begins, as most of what is seen is there. From above it gets thicker on the way, so there they are even, or the edges of shadows got teeth.
                float closer = part.x > 0 ? 1 : 2;
                for (int i = 0; i < 20; i++)
                {
                    float2 x = pow(float2(i, i + 1) / 20, closer);
                    float t = lerp(part.x, part.y, pow((i + jitter) / 20, closer)), step = (part.y - part.x) * (x.y - x.x);
                    float3 world = _WorldSpaceCameraPos + way * t;
                    float gone = exp(-step * _VC_FogParams.x * smoothstep(0, 1, (_VC_OriginOffset.y + _VC_FogParams.y - world.y) / _VC_FogParams.z)), much = left * (1 - gone);
                    left *= gone;
                    sum += much;
                    middle += t * much;
                    float h = max(HeightOf(world) * 0.001, 0), up = ((EARTH + h0) * _AirTo.y + t * 0.001 * c) / (EARTH + h);
                    // Droplets this big scatter all colors alike.
                    float4 sun = AirSun(h, up) * (forward * much);
                    float here = lerp(1, PastAll(world, all), _HazeShaded);
                    past += here * much;
                    lit += sun * here;
                    open += sun;
                    shade += AirMore(h, up) * much;
                }
                sum = max(sum, 1e-6);
                middle /= sum * len;
                // As bright as haze may be: see the first pass.
                const float3 bright = float3(0.2126, 0.7152, 0.0722);
                if (_HazePlain.w > 0)
                    return float4(Before(lerp(_VC_WeatherHazeColor.rgb, Shaded(_VC_WeatherHazeColor.rgb, _HazeSkyHue.rgb * dot(_VC_WeatherHazeColor.rgb, bright), way, past / sum), _HazeLook.z), way * len, middle, at.xy, all), min(z, 65000));
                float3 blue = AirColor(shade / sum) * _HazeLook.x, light = AirColor(lit / sum) * _HazeLook.x, clear = AirColor(open / sum) * _HazeLook.x;
                // Droplets lie under the open sky, so in the shade they have its color.
                blue = _HazeSkyHue.rgb * dot(blue, bright);
                blue *= min(1, _HazeLook.y / max(dot(blue, bright), 1e-6));
                float most = min(1, max(_HazeLook.y - dot(blue, bright), 0) / max(dot(clear, bright), 1e-6));
                return float4(Before(lerp(_VC_WeatherHazeColor.rgb, (blue + light * most) * _HazeLook.w, _HazeLook.z), way * len, middle, at.xy, all), min(z, 65000));
            }
            ENDHLSL
        }

        Pass    // 4: the picture with valley fog in that light in place of its one color
        {
            HLSLPROGRAM
            #pragma vertex Full
            #pragma fragment Frag
            // What the clouds alone leave of what is behind them, if the game drew its fog there. Its picture of the clouds has fog in it too.
            Texture2D<float> _FogClouds;
            // The size of that as 0 to 1, and 1 if there is one.
            float4 _FogCloudsPart;
            float _VC_HasCloudTransmittance;

            float4 Frag(float4 at : SV_Position) : SV_Target
            {
                float4 scene = _HazeScene.Load(int3(at.xy, 0));
                float z = Distance(at.xy);
                float3 way = Way(at.xy / _HazeSize.xy);
                float len = length(way);
                way /= len;
                float2 part = FogPart(way, IsSky(z) ? 1e6 : z * len);
                [branch] if (part.y <= part.x || FogSkipped(way, z * len)) return scene;
                float amount = FogAmount(way, part);
                [branch] if (amount < 0.002) return scene;
                float2 small = at.xy * _HazeSize.zw / _HazeSize.xy - 0.5;
                int2 low = (int2)round(small);
                float4 sum = 0;
                for (int y = -1; y <= 1; y++)
                for (int x = -1; x <= 1; x++)
                {
                    int2 p = clamp(low + int2(x, y), 0, (int2)_HazeSize.zw - 1);
                    float4 its = _HazeLit.Load(int3(p, 0));
                    if (its.a < 0) continue;
                    float2 off = abs(p - small);
                    sum += float4(its.rgb, 1) * (max(0, 1.6 - off.x) * max(0, 1.6 - off.y) / (0.02 + abs(its.a - min(z, 65000)) / min(z, 65000)));
                }
                if (sum.a <= 0) return scene;
                // From above the clouds, those hide it.
                float seen = _VC_HasCloudTransmittance < 0.5 ? 1 : _FogClouds.SampleLevel(sampler_LinearClamp, at.xy / _HazeSize.xy * _FogCloudsPart.xy, 0);
                return float4(max(scene.rgb + (sum.rgb / sum.a - _VC_WeatherHazeColor.rgb) * (amount * seen), 0), scene.a);
            }
            ENDHLSL
        }

        Pass    // 5: how the haze before each part of the clouds is lit
        {
            HLSLPROGRAM
            #pragma vertex Full
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            // How many kilometres ahead they are, and how much of the picture they are: see CloudShade.shader.
            Texture2D<float2> _HazeCloudsFar;

            float4 Frag(float4 at : SV_Position) : SV_Target
            {
                float z = _HazeCloudsFar.Load(int3(at.xy, 0)).x * 1000;
                [branch] if (z <= 0) return 0;
                bool all = _HazeMore.y > 0.5;
                [branch] if (_HazePlain.w > 0)
                {
                    float3 way = Way(at.xy * _VC_CloudViewportSize.zw);
                    return float4(Shaded(unity_FogColor.rgb, _HazePlain.rgb, way, Sunlit(way, z, at.xy, _HazeMore.y > 1.5 ? 20 : 12, all)), 1);
                }
                float3 blue, light, clear;
                float most;
                HazeLight(Way(at.xy * _VC_CloudViewportSize.zw), z, at.xy, _HazeMore.y > 1.5 ? 20 : 12, all, blue, light, clear, most);
                return float4(Bluer(blue + light * most), 1);
            }
            ENDHLSL
        }

        Pass    // 6: the game's picture of its clouds with that haze, the same as on the ground, in place of its one color
        {
            HLSLPROGRAM
            #pragma vertex Full
            #pragma fragment Frag
            Texture2D _HazeClouds, _HazeCloudsLit;
            Texture2D<float2> _HazeCloudsFar;

            float4 Frag(float4 at : SV_Position) : SV_Target
            {
                float4 clouds = _HazeClouds.Load(int3(at.xy, 0));
                float2 far = _HazeCloudsFar.Load(int3(at.xy, 0));
                [branch] if (far.x <= 0 || clouds.a < 0.002) return clouds;
                // Each pixel looked at other places along its way, which shows as dots in a picture this small. So of those around it that are about as far away.
                float4 sum = 0;
                float all = 0;
                for (int y = -2; y <= 2; y++)
                for (int x = -2; x <= 2; x++)
                {
                    int3 p = int3(clamp((int2)at.xy + int2(x, y), 0, (int2)_VC_CloudViewportSize.xy - 1), 0);
                    float its = _HazeCloudsFar.Load(p).x, w = its <= 0 ? 0 : max(0, 1 - 3 * abs(its - far.x) / far.x);
                    sum += float4(_HazeCloudsLit.Load(p).rgb, its) * w;
                    all += w;
                }
                sum /= all;
                float z = sum.a * 1000, covers = min(far.y, clouds.a), amount = (1 - exp(-Thick() * z)) * covers;
                if (_HazePlain.w > 0) return float4(lerp(clouds.rgb, Relit(clouds.rgb, amount, sum.rgb), _HazeLook.z), clouds.a);
                float4 takes = Takes(Way(at.xy * _VC_CloudViewportSize.zw), z);
                return float4(lerp(clouds.rgb, max(clouds.rgb - unity_FogColor.rgb * amount, 0) * Through(takes, z) + sum.rgb * (_HazeLook.w * covers * (1 - exp(-AirWhole(takes)))), _HazeLook.z), clouds.a);
            }
            ENDHLSL
        }

        Pass    // 7: the game's picture of its clouds with the valley fog in it in that light. Before the game stretches it over the screen, as along hills that fits no one pixel
        {
            HLSLPROGRAM
            #pragma vertex Full
            #pragma fragment Frag
            Texture2D _HazeClouds, _HazeCloudsLit;

            float4 Frag(float4 at : SV_Position) : SV_Target
            {
                float4 clouds = _HazeClouds.Load(int3(at.xy, 0));
                [branch] if (_VC_FogParams.x <= 0) return clouds;
                // The very place the game looked at for this pixel.
                float z = Distance(at.xy * _HazeSize.xy / _HazeSize.zw);
                float3 way = Way(at.xy / _HazeSize.zw);
                float len = length(way);
                way /= len;
                float2 part = FogPart(way, IsSky(z) ? 1e6 : z * len);
                [branch] if (part.y <= part.x || FogSkipped(way, z * len)) return clouds;
                float amount = FogAmount(way, part);
                [branch] if (amount < 0.002) return clouds;
                float4 sum = 0;
                for (int y = -1; y <= 1; y++)
                for (int x = -1; x <= 1; x++)
                {
                    float4 its = _HazeCloudsLit.Load(int3(clamp((int2)at.xy + int2(x, y), 0, (int2)_HazeSize.zw - 1), 0));
                    if (its.a >= 0) sum += float4(its.rgb, 1) / (0.02 + abs(its.a - min(z, 65000)) / min(z, 65000));
                }
                if (sum.a <= 0) return clouds;
                // From above the clouds, those hide some of it.
                if (_WorldSpaceCameraPos.y > _VC_OriginOffset.y) amount *= saturate((1 - clouds.a) / (1 - amount));
                float3 game = _VC_WeatherHazeColor.rgb;
                return float4(clouds.rgb + min(clouds.rgb, game * amount) * (sum.rgb / sum.a / max(game, 0.00001) - 1), clouds.a);
            }
            ENDHLSL
        }

        Pass    // 8: the light of lamps in haze, after the game's clouds and valley fog, which hide that which is behind them
        {
            Blend One One
            ColorMask RGB
            HLSLPROGRAM
            #pragma vertex Full
            #pragma fragment Frag
            Texture2D _HazeGlowClouds;
            Texture2D<float> _VC_CloudTransmittance;
            // The size of both as 0 to 1, and 1 if there are clouds.
            float4 _HazeGlowPart;
            float _VC_HasCloudTransmittance;

            float4 Frag(float4 at : SV_Position) : SV_Target
            {
                float3 way = Way(at.xy / _HazeSize.xy), glow = 0;
                float z = ToSea(Distance(at.xy), way), k = Thick(), len = length(way), far = z * len;
                way /= len;
                // Where clouds may begin, and what they leave of what is behind them.
                float start = 1000000, leaves = 1;
                float2 fog = 0;
                [branch] if (_HazeGlowPart.z > 0)
                {
                    float high = _WorldSpaceCameraPos.y - _VC_OriginOffset.y, through = 1;
                    if (high < 0) start = way.y > 0.00001 ? -high / way.y : start;
                    else if (high > _VC_Thickness) start = way.y < -0.00001 ? (_VC_Thickness - high) / way.y : start;
                    else start = 0;
                    [branch] if (_VC_FogParams.x > 0)
                    {
                        fog = FogPart(way, IsSky(z) ? 1e6 : far);
                        if (fog.y > fog.x) through = 1 - FogAmount(way, fog);
                    }
                    float2 uv = at.xy / _HazeSize.xy * _HazeGlowPart.xy;
                    if (_VC_HasCloudTransmittance > 0.5) leaves = _VC_CloudTransmittance.SampleLevel(sampler_LinearClamp, uv, 0);
                    else if (!FogAlone(way.y, min(far, _VC_MaxDistance), high, _VC_FogParams.x, _VC_CloudViewportSize.xy, _HazeSize.xy))
                        leaves = saturate((1 - _HazeGlowClouds.SampleLevel(sampler_LinearClamp, uv, 0).a) / max(through, 0.001));
                }
                // Lamps, flares and fires light the haze around them: all of it along the ray at once, so there is no noise.
                [loop] for (int n = 0; n < (int)_HazeMore.z; n++)
                {
                    float3 to = _HazeLamps[n].xyz - _WorldSpaceCameraPos;
                    float range = _HazeLamps[n].w, b = dot(to, way), side = dot(to, to) - b * b;
                    if (side >= range * range) continue;
                    float half_ = sqrt(range * range - side), from = max(b - half_, 0), until = min(b + half_, far);
                    if (until <= from) continue;
                    float near = clamp(b, from, until), seen = lerp(1, leaves, smoothstep(start, start + 1500, near));
                    if (near > fog.x && fog.y > fog.x) seen *= 1 - FogAmount(way, float2(fog.x, min(near, fog.y)));
                    float s = sqrt(max(side, 1)), edge = 1 - side / (range * range);
                    glow += _HazeLampLight[n].rgb * ((atan((until - b) / s) - atan((from - b) / s)) / s * edge * edge * seen * exp(-k * max(b, 0)));
                }
                return float4(glow * (k * 0.25 * _HazeMore.w), 0);
            }
            ENDHLSL
        }
    }
}
