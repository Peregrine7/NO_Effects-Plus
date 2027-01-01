using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using NuclearOption;
using NuclearOption.Effects.VolumetricClouds;
using UnityEngine;
using UnityEngine.Rendering;

namespace EffectsPlus;

/// <summary>
/// Sunlight and the sky from how light scatters in the air (<see cref="Atmosphere"/>), where the game has colours by the clock. The game's brightness of day and dusk stays:
/// its exposure, night vision and seekers go by that. With a Rayleigh, Mie or ozone other than the Earth's the light gets as much brighter or darker as it would.
/// </summary>
internal static class RealSky
{
    // The Earth's air at sea level, with the sun every 3 degrees from 18 below: how bright its sky is.
    private const float From = -18f, Every = 3f;
    private const int Heights = 37;
    private const float Reach = 80000f;
    private const float Ahead = 0.8f, Glare = 0.45f;
    // How much of the sky the sun covers, in steradians, and how far away the game puts it.
    private const float DiscSize = 6.8e-5f, DiscAway = 40000f;
    private static readonly Vector3 Bright = new(0.2126f, 0.7152f, 0.0722f);
    // Of haze that is set as blue as it can be. The same as in Haze.shader.
    private static readonly Vector3 Tint = new(0.935f, 1.006f, 1.136f);

    private static readonly int Sky = Shader.PropertyToID("_AirSky"), SunMap = Shader.PropertyToID("_AirSun"), MoreMap = Shader.PropertyToID("_AirMore"), Rayleigh = Shader.PropertyToID("_AirRayleigh"),
        Ozone = Shader.PropertyToID("_AirOzone"), HazeOf = Shader.PropertyToID("_AirHaze"), HazeAirOf = Shader.PropertyToID("_HazeAir"), HazeColors = Shader.PropertyToID("_AirHazeColors"), To = Shader.PropertyToID("_AirTo"), Dip = Shader.PropertyToID("_AirDip"), Looks = Shader.PropertyToID("_AirLook"), Cirrus = Shader.PropertyToID("_AirCirrus"), Cloudy = Shader.PropertyToID("_AirCloudy"), Photo = Shader.PropertyToID("_AirPhoto"),
        FogColor = Shader.PropertyToID("_FogColor"), Emission = Shader.PropertyToID("_EmissionColor");
    private static readonly AccessTools.FieldRef<LevelInfo, LevelInfo.SkyAnimData> Curves = AccessTools.FieldRefAccess<LevelInfo, LevelInfo.SkyAnimData>("skyAnimData");
    private static readonly AccessTools.FieldRef<LevelInfo, float> Ambient = AccessTools.FieldRefAccess<LevelInfo, float>("ambientIntensity");
    private static readonly AccessTools.FieldRef<LevelInfo, Color> ClearFog = AccessTools.FieldRefAccess<LevelInfo, Color>("volumetricClearFogColor");
    private static readonly AccessTools.FieldRef<LevelInfo, Material> Disc = AccessTools.FieldRefAccess<LevelInfo, Material>("sunMat");
    private static readonly AccessTools.FieldRef<ReflectionProbeManager, Light> ProbeLight = AccessTools.FieldRefAccess<ReflectionProbeManager, Light>("probeLight");

    // The Earth's, which how bright the game is goes by, and the one of the settings.
    private static Atmosphere _earth, _air;
    private static float[] _earthSky;
    private static float _earthSun;
    private static float[] _wanted = { };
    private static Task<Atmosphere> _making;

    private static Material _sky, _mapper, _game;
    private static RenderTexture _map;
    private static Texture2D _sunMap, _moreMap;
    private static Vector4 _mapped;

    // What Around was asked last, and said.
    private static Vector4 _asked;
    private static Atmosphere _askedOf;
    private static readonly Vector3[] Along = new Vector3[4], Near = new Vector3[4], Aloft = new Vector3[4];
    private static Vector3 _over;

    /// <summary>For <see cref="Haze"/>: how bright the model's light is, the most that haze may have, how much of it is day, and how much overcast darkens it.</summary>
    internal static Vector4 HazeLook { get; private set; }
    /// <summary>How many times as thick haze is as that of the air, what the inside of the game's older clouds adds per kilometre, and how blue it is.</summary>
    internal static Vector4 HazeAir { get; private set; }
    /// <summary>Without the realistic sky: the colour of the shade in the game's haze, as bright as that, and how much of that the light of the sky gives. Else 0.</summary>
    internal static Vector4 HazePlain { get; private set; }
    /// <summary>How much haze scatters straight on at this time of day.</summary>
    internal static float Forward { get; private set; }
    /// <summary>The colour of haze in front of the clouds.</summary>
    internal static Color CloudHaze { get; private set; }
    /// <summary>Whether the two above are of now.</summary>
    internal static bool Painted { get; private set; }

    private static bool _lit, _drawing, _probeToo;
    private static Vector3 _skyHue;
    private static float _day;
    private static Color _sun, _was, _set, _probeWas;
    private static float _thick, _thickSet;

    /// <summary>The game's sun as it is drawn. To all but the drawing it has the game's own colour, as seekers go by that.</summary>
    internal static Color SunColor(LevelInfo level, Light lamp) => _lit && lamp == level.sun ? _sun : lamp.color;

    /// <summary>What all of the air takes from a sun straight overhead, and the sun before that, next to the game's. False while the game's own sunlight is on.</summary>
    internal static bool HighSun(out Vector3 takes, out Vector3 sun)
    {
        takes = Vector3.zero;
        sun = Vector3.one;
        if (!_lit) return false;
        Vector3 left = Vector3.Max(Atmosphere.Color(_air.Sun(0f, 1f)), Vector3.one * 1e-4f);
        takes = new Vector3(-Mathf.Log(left.x / Atmosphere.Sunny.x), -Mathf.Log(left.y / Atmosphere.Sunny.y), -Mathf.Log(left.z / Atmosphere.Sunny.z));
        sun = Atmosphere.Sunny / _earthSun;
        return true;
    }

    internal static void Clouds(ref Color color)
    {
        if (_day > 0f) color = Hue(color, _skyHue, _day);
    }

    internal static void Update(LevelInfo level)
    {
        _lit = false;
        _day = 0f;
        Painted = false;
        if (!Plugin.On(Plugin.RealisticSky) || !Ready(level))
        {
            Restore();
            return;
        }
        Camera camera = level.GetCurrentCam();
        if (camera == null || level.sun == null || SceneSingleton<CameraStateManager>.i.IsUnderwater()) return;
        float metres = camera.transform.position.GlobalY(), height = Mathf.Clamp(metres / 1000f, 0.01f, Atmosphere.Thick - 1f);
        Vector3 to = -level.sun.transform.forward;
        // As bright as the game's at sea level under the real sky, with the sun 60 degrees up.
        Vector3 sun = Atmosphere.Color(_air.Sun(height, to.y)) / _earthSun, whole = sun;
        // The game puts the sun out as it sets at sea level. This is to it over the last two degrees, as high up it is still bright then.
        sun *= Mathf.SmoothStep(0f, 1f, to.y / 0.035f);
        _sun = Gamma(sun);
        _lit = true;
        Paint(level, camera.transform, metres, height, to, Atmosphere.Color(_air.Sun(Mathf.Max(height, 10f), to.y)) / _earthSun);
        DrawDisc(level, metres, to, whole);
    }

    /// <summary>Shadows in haze with the game's own sky.</summary>
    internal static void Plain(LevelInfo level)
    {
        Camera camera = level.GetCurrentCam();
        if (Plugin.On(Plugin.RealisticSky) || camera == null || level.sun == null || SceneSingleton<CameraStateManager>.i.IsUnderwater()) return;
        Vector3 to = -level.sun.transform.forward;
        if (!Haze.On) return;
        // Shadows in the game's own haze. Nothing of the game's changes.
        Color fog = RenderSettings.fogColor.linear, sky = RenderSettings.ambientSkyColor.linear;
        float mist = Mathf.Max(Light(fog), 1e-6f), share = mist / Mathf.Max(Light(sky), 1e-6f);
        // What haze in the shade gets from all around: half of it from the sides, where the game has little by sunset.
        float all = Light(sky) / 4f + Light(RenderSettings.ambientEquatorColor.linear) / 2f + Light(RenderSettings.ambientGroundColor.linear) / 4f;
        // Half of the way from the colour of the haze to that of the sky, as in the model of the air.
        HazePlain = new Vector4((fog.r + sky.r * share) / 2f, (fog.g + sky.g * share) / 2f, (fog.b + sky.b * share) / 2f, Mathf.Clamp(all / mist, 0.02f, 1f));
        // As the sun sets all of it gets into the shade, which the game's color is for from then on. So over the last degree the shadows go.
        // Under broken cloud the sun still gets through the gaps. Only where clouds close up is all of it one shade.
        float closed = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.7f, 1f, Overcast(level, camera.transform.position.GlobalY(), out _)));
        HazeLook = new Vector4(0f, 0f, Mathf.SmoothStep(0f, 1f, to.y / 0.02f) * (1f - closed), 1f);
        HazeAir = Vector4.zero;
        CloudHaze = RenderSettings.fogColor;
        if (Haze.Material != null) Haze.Material.SetVector(To, to);
        Painted = true;

        static float Light(Color color) => Vector3.Dot(new Vector3(color.r, color.g, color.b), Bright);
    }

    // Below that it is night, and the game's.
    private static float Day(Vector3 to) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-14f, -6f, Mathf.Asin(Mathf.Clamp(to.y, -1f, 1f)) * Mathf.Rad2Deg));

    /// <summary>How much of the light down here comes from clouds all over the sky.</summary>
    /// <param name="under">How far below the clouds this is, from 0 above them to 1.</param>
    private static float Overcast(LevelInfo level, float metres, out float under)
    {
        under = 0f;
        if (level.useVolumetricClouds)
        {
            var weather = level.GetVolumetricCloudWeather();
            under = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(level.cloudHeight, level.cloudHeight + weather.thickness, metres));
            return weather.atmosphereDesaturation * under;
        }
        if (level.conditions <= 0.6f) return 0f;
        under = Mathf.Clamp01((level.cloudHeight + 200f - metres) * 0.005f);
        return Mathf.Clamp01(under * (level.conditions + Mathf.InverseLerp(0.8f, 1f, level.conditions)));
    }

    // As bright as the model has it next to its sky, so a low sun is never darker than its glow. By day as the game has it, which is brighter still.
    private static void DrawDisc(LevelInfo level, float metres, Vector3 to, Vector3 sun)
    {
        Material disc = Disc(level);
        if (disc == null) return;
        float bright = Mathf.Max(1e6f * to.y, Scale(level, to) * _earthSun / DiscSize) * Clear(level, metres);
        sun *= bright;
        // What a picture in 16 bits can hold, in the same colour.
        sun *= Mathf.Min(1f, 60000f / Mathf.Max(sun.x, sun.y, sun.z, 1e-9f));
        // It is a thing 40 km away, which the fog takes light from. The air has done that already.
        if (RenderSettings.fog) sun *= Mathf.Exp(Mathf.Min(RenderSettings.fogDensity * DiscAway, 40f));
        disc.SetColor(Emission, new Color(sun.x, sun.y, sun.z));
        // The game takes it away as the sun sets at sea level. From higher up it still shows.
        level.sunObject.SetActive(Mathf.Max(sun.x, sun.y, sun.z) > 0.01f);
    }

    // From the model's light to the game's.
    private static float Scale(LevelInfo level, Vector3 to) => GameSky(level) / EarthSky(Mathf.Asin(Mathf.Clamp(to.y, -1f, 1f)) * Mathf.Rad2Deg) * Plugin.SkyBrightness.Value;

    // The game's older clouds are a layer over the whole sky, which hides the sun from below.
    private static float Clear(LevelInfo level, float metres) =>
        level.useVolumetricClouds || level.conditions <= 0.6f ? 1f : 1f - Mathf.Clamp01((level.cloudHeight + 200f - metres) * 0.01f);

    private static void Paint(LevelInfo level, Transform camera, float metres, float height, Vector3 to, Vector3 high)
    {
        float ahead = Forward, day = Day(to);
        // Again each 20 metres up or down.
        float clouds = Mathf.Round(level.cloudHeight / 100f) / 10f + 0.5f;
        var asked = new Vector4(to.x, to.y, to.z, height * 0.05f + ahead * 1000f + clouds * 0.05f);
        if (_askedOf != _air || (asked - _asked).sqrMagnitude > 1e-6f)
        {
            _air.Around(height, to, ahead, clouds, out _over, Along, Near, Aloft);
            _asked = asked;
            _askedOf = _air;
        }
        // The game does not set it each frame, so else it may be this one's from the last.
        if (RenderSettings.fogDensity != _thickSet) _thick = RenderSettings.fogDensity;
        // As thick as this air is. The game only adds what it has more of inside its older clouds.
        float more = Mathf.Max(0f, _thick - Mathf.Max(GameAssets.i.airDensityAltitude.Evaluate(metres * 0.001f) * 0.00014f * Curves(level).hazeAmount, 3E-05f)) * 1000f;
        Vector4 loses = _air.Loses(height) * Plugin.HazeAmount.Value + Vector4.one * more;
        float whole = Atmosphere.Whole(loses);
        HazeAir = new Vector4(Plugin.HazeAmount.Value, more, Plugin.HazeBlue.Value);
        HazePlain = Vector4.zero;
        // For contrails.
        Shader.SetGlobalVector(HazeAirOf, HazeAir);
        Shader.SetGlobalVector(Rayleigh, _air.Rayleigh);
        Shader.SetGlobalVector(HazeOf, new Vector4(_air.Mie, _air.Dust, _air.Sulfates, _air.Plants));
        Shader.SetGlobalVector(Ozone, _air.Ozone);
        Shader.SetGlobalVector(HazeColors, _air.HazeColors);
        RenderSettings.fogDensity = whole / 1000f;
        _thickSet = RenderSettings.fogDensity;
        float scale = Scale(level, to);
        _skyHue = _over;

        // Haze is lit as the air in front of the hills, not as the horizon behind them. All of it gets one colour, so that is of where the camera looks.
        // It takes the weather as it does in the game.
        // No brighter than the sky right above them, which it would stand out from, nor than the game's.
        Color game = GameFog(level, metres), plain = game.linear;
        float most = Vector3.Dot(new Vector3(plain.r, plain.g, plain.b), Bright) * Mathf.Max(Plugin.SkyBrightness.Value, 1f);
        most = Mathf.Min(most, Vector3.Dot(Atmosphere.Toward(Along, camera.forward, to), Bright) * scale);
        // Nor brighter than it would be to what is on the ground. After sunset the game's sky stays bright for longer than its ground, and haze that went by the sky looked as if it was still in the sun.
        Color ground = RenderSettings.ambientSkyColor.linear, night = (Curves(level).fogColorGround.Evaluate(0f) * 1.5f).linear;
        most = Mathf.Min(most, Mathf.Max(Vector3.Dot(new Vector3(ground.r, ground.g, ground.b), Bright) * Vector3.Dot(Atmosphere.Toward(Near, camera.forward, to), Bright) / Mathf.Max(Vector3.Dot(_over, Bright), 1e-9f),
            Vector3.Dot(new Vector3(night.r, night.g, night.b), Bright)));
        // With a low sun as without the setting, or haze looks sunlit after sunset.
        most *= Mathf.Lerp(1f, Plugin.HazeAlbedo.Value, Mathf.SmoothStep(0f, 1f, to.y / 0.17f));
        Color haze = Front(Near), toned = haze, aloft = Front(Aloft);
        float grey = Overcast(level, metres, out float under);
        Vector3 shade = _over;
        if (level.useVolumetricClouds)
        {
            var weather = level.GetVolumetricCloudWeather();
            shade = Atmosphere.Clouded(_over, Atmosphere.Color(_air.Sun(level.cloudHeight / 1000f, to.y)), Atmosphere.Covers(weather.baseCoverage) * Mathf.Clamp01(weather.densityMultiplier) * under);
            ClearFog(level) = haze;
            toned = Color.Lerp(haze, level.GetVolumetricHazeColor(weather), under);
            // The clouds ask for this.
            ClearFog(level) = aloft;
            aloft = Color.Lerp(aloft, level.GetVolumetricHazeColor(weather), under);
        }
        else if (level.conditions > 0.6f)
        {
            toned = haze * (1f - under * 0.25f);
            float all = toned.grayscale;
            toned = Color.Lerp(toned, new Color(all, all, all), grey);
        }
        toned.a = 1f;
        RenderSettings.fogColor = toned;
        CloudHaze = aloft;
        Color plainly = haze.linear, darker = toned.linear;
        HazeLook = new Vector4(scale, most, day * (1f - grey), Mathf.Clamp01(Vector3.Dot(new Vector3(darker.r, darker.g, darker.b), Bright) / Mathf.Max(Vector3.Dot(new Vector3(plainly.r, plainly.g, plainly.b), Bright), 1e-6f)));
        Painted = true;

        // As bright as the game's, as what is in the shade should be as easy to see.
        _day = day * (1f - grey);
        RenderSettings.ambientGroundColor = FromGround(level, camera.position, to, shade, _day);
        RenderSettings.ambientSkyColor = Hue(RenderSettings.ambientSkyColor, shade, _day);
        RenderSettings.ambientEquatorColor = Hue(RenderSettings.ambientEquatorColor, Along[0] + Along[1] + Along[2] + Along[3], _day);
        // Haze in the shade has the sky only above it, so half as much of that. No brighter either.
        var cloudy = new Vector3(1f + shade.x / Mathf.Max(_over.x, 1e-9f), 1f + shade.y / Mathf.Max(_over.y, 1e-9f), 1f + shade.z / Mathf.Max(_over.z, 1e-9f));
        cloudy *= Vector3.Dot(_over, Bright) / Mathf.Max(Vector3.Dot(Vector3.Scale(_over, cloudy), Bright), 1e-9f);

        if (_mapped != new Vector4(to.x, to.y, to.z, height) || !_map.IsCreated())
        {
            _mapped = new Vector4(to.x, to.y, to.z, height);
            Give(_mapper);
            Graphics.Blit(null, _map, _mapper);
        }
        Give(_sky);
        if (Haze.On && Haze.Material != null) Give(Haze.Material);
        _sky.SetColor(FogColor, toned);
        _sky.SetVector(Looks, new Vector4(scale, day, ahead, Mathf.Atan(metres / Reach)));
        // The game has them six times as bright as the sun.
        _sky.SetVector(Cirrus, high * 6f);
        if (RenderSettings.skybox == _sky) return;
        _game = RenderSettings.skybox;
        // Its pictures of high clouds, and what it only sets now and then.
        if (_game != null) _sky.CopyPropertiesFromMaterial(_game);
        Give(_sky);
        RenderSettings.skybox = _sky;

        // As bright as it may be, and by night the game's. Its own dusk is as bright as day for long, so that too.
        Color Front(Vector3[] light)
        {
            Vector3 its = Vector3.Scale(Atmosphere.Toward(light, camera.forward, to) * scale, Vector3.Lerp(Vector3.one, Tint, Plugin.HazeBlue.Value));
            its *= Mathf.Min(1f, most / Mathf.Max(Vector3.Dot(its, Bright), 1e-9f));
            Color mixed = Color.Lerp(game, Gamma(its), day), linear = mixed.linear;
            float has = Vector3.Dot(new Vector3(linear.r, linear.g, linear.b), Bright);
            return has <= most ? mixed : (linear * (most / has)).gamma;
        }

        void Give(Material material)
        {
            material.SetTexture(SunMap, _sunMap);
            material.SetTexture(MoreMap, _moreMap);
            material.SetTexture(Sky, _map);
            material.SetVector(Rayleigh, _air.Rayleigh);
            material.SetVector(HazeOf, new Vector4(_air.Mie, _air.Dust, _air.Sulfates, _air.Plants));
            material.SetVector(Ozone, _air.Ozone);
            material.SetVector(HazeColors, _air.HazeColors);
            material.SetVector(To, _mapped);
            material.SetFloat(Dip, Atmosphere.Dip(height));
            material.SetVector(Cloudy, cloudy);
        }
    }

    private static void Restore()
    {
        Shader.SetGlobalVector(HazeAirOf, Vector4.zero);
        if (_thickSet > 0f && RenderSettings.fogDensity == _thickSet) RenderSettings.fogDensity = _thick;
        _thickSet = 0f;
        if (_sky != null && RenderSettings.skybox == _sky && _game != null) RenderSettings.skybox = _game;
    }

    // The maps for these settings. They take a moment, so not while the game waits.
    private static bool Ready(LevelInfo level)
    {
        if (_making != null && _making.IsCompleted)
        {
            Atmosphere made = _making.Result;
            _making = null;
            _air = made;
            Upload(ref _sunMap, made.Sunlight, Atmosphere.SunWide, Atmosphere.SunHigh);
            Upload(ref _moreMap, made.More, Atmosphere.MoreWide, Atmosphere.MoreHigh);
            _mapped = Vector4.zero;
        }
        // How bright the Earth's own is goes by it as well.
        bool photo = Plugin.PhotoColors.Value;
        if (_making == null && photo != Atmosphere.Photo)
        {
            Atmosphere.Photo = photo;
            Shader.SetGlobalFloat(Photo, photo ? 1f : 0f);
            _earth = null;
            _wanted = new float[0];
        }
        // The game has no sun outside of a mission.
        float shift = level.sun == null ? 0f : Atmosphere.Shift(level.timeOfDay, Mathf.Asin(Mathf.Clamp(-level.sun.transform.forward.y, -1f, 1f)) * Mathf.Rad2Deg);
        float[] wanted = Atmosphere.Then(new[] { Plugin.RayleighScattering.Value, Plugin.MieAmount.Value, Plugin.OzoneAbsorption.Value, Plugin.HighDust.Value, Plugin.HighSulfates.Value, Plugin.PlantHaze.Value, Plugin.MieDirection.Value }, shift, Plugin.TimeOfDayVariation.Value);
        Forward = wanted[6];
        // The size of its droplets, by which haze also takes more or less of each colour from the sun.
        bool real = RealMie.On();
        float size = Mathf.Round(Forward * 100f) / 100f;
        wanted = wanted.Take(6).Append(real ? size : -1f).ToArray();
        if (_making == null && (_air == null || !wanted.SequenceEqual(_wanted)))
        {
            _wanted = wanted;
            _making = Task.Run(() =>
            {
                if (_earth == null)
                {
                    var earth = new Atmosphere(1f, 1f, 1f, 1f, 1f, 1f);
                    _earthSky = Skies(earth);
                    _earthSun = Vector3.Dot(Atmosphere.Color(earth.Sun(0f, 0.8660254f)), Bright);
                    _earth = earth;
                }
                return !real && wanted.Take(6).All(v => v == 1f) ? _earth : new Atmosphere(wanted[0], wanted[1], wanted[2], wanted[3], wanted[4], wanted[5], real ? MieTable.Color(size) : null);
            });
        }
        if (_air == null) return false;
        if (_sky == null)
        {
            _mapper = ModShaders.Material("SkyMap");
            _map = new RenderTexture(192, 128, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            _sky = ModShaders.Material("Sky");
        }
        return true;
    }

    internal static float[] Skies(Atmosphere earth)
    {
        var skies = new float[Heights];
        var along = new Vector3[4];
        for (int i = 0; i < Heights; i++)
        {
            float up = (From + Every * i) * Mathf.Deg2Rad;
            earth.Around(0f, new Vector3(0f, Mathf.Sin(up), Mathf.Cos(up)), Ahead, 2f, out Vector3 over, along, new Vector3[4], new Vector3[4]);
            // With a low sun the sky around it is so much brighter than the rest that it would be all white, so then the whole of it is darker, as in a photo of a sunset.
            float all = Vector3.Dot(over, Bright), glow = Vector3.Dot(along[0], Bright) * Glare;
            skies[i] = Mathf.Pow(all * all * all * all + glow * glow * glow * glow, 0.25f);
        }
        return skies;
    }

    private static float EarthSky(float degrees)
    {
        float at = Mathf.Clamp((degrees - From) / Every, 0f, Heights - 1.001f);
        int i = (int)at;
        return Mathf.Exp(Mathf.Lerp(Mathf.Log(_earthSky[i]), Mathf.Log(_earthSky[i + 1]), at - i));
    }

    // How bright the game's own sky is at sea level at this time, as Atmosphere.Around has it: from what its shader does, but for the light around the sun.
    private static float GameSky(LevelInfo level)
    {
        float hours = level.timeOfDay, light = Ambient(level), sum = 0f;
        Color fog = (Curves(level).fogColorGround.Evaluate(hours / 24f) * 1.6f).linear;
        float mist = Vector3.Dot(new Vector3(fog.r, fog.g, fog.b), Bright), blue = 2f * light * 0.2561f + 0.0081f;
        for (int e = 0; e < 4; e++)
        {
            float w = 1f - Mathf.Clamp01(2f * Mathf.Sqrt((e + 0.5f) / 4f));
            sum += Mathf.Lerp(blue, mist, w * w * w * w) / 4f;
        }
        return sum;
    }

    private static Color GameFog(LevelInfo level, float metres) =>
        Color.Lerp(Curves(level).fogColorGround.Evaluate(level.timeOfDay / 24f), Curves(level).fogColorAltitude.Evaluate(level.timeOfDay / 24f), (level.useVolumetricClouds ? metres : metres - level.cloudHeight) * 0.0002f)
        * Mathf.Lerp(1.2f, 1.6f, GameAssets.i.airDensityAltitude.Evaluate(metres * 0.001f) * 4f);

    // What soil and plants give back of the sunlight and the sky on them, which is what lights things from below. Never brighter than the game has it.
    private static Color FromGround(LevelInfo level, Vector3 camera, Vector3 to, Vector3 shade, float day)
    {
        Color sky = RenderSettings.ambientSkyColor.linear, sun = SunColor(level, level.sun).linear * (level.sun.intensity * Mathf.Max(to.y, 0f) * TerrainShade.LitGround(camera - Datum.originPosition));
        float all = Vector3.Dot(new Vector3(sky.r, sky.g, sky.b), Bright) / Mathf.Max(Vector3.Dot(shade, Bright), 1e-9f);
        Vector3 back = Vector3.Scale(shade * all + new Vector3(sun.r, sun.g, sun.b), new Vector3(0.13f, 0.1f, 0.065f));
        Color game = RenderSettings.ambientGroundColor, linear = game.linear;
        float bright = Vector3.Dot(back, Bright), most = Vector3.Dot(new Vector3(linear.r, linear.g, linear.b), Bright);
        return Color.Lerp(game, Gamma(back * Mathf.Min(1f, most / Mathf.Max(bright, 1e-9f))), day);
    }

    // As bright as this one, with the hue of that light.
    private static Color Hue(Color color, Vector3 light, float share)
    {
        Color linear = color.linear;
        var its = new Vector3(linear.r, linear.g, linear.b);
        float bright = Vector3.Dot(light, Bright);
        if (bright <= 1e-9f) return color;
        Color mixed = Gamma(Vector3.Lerp(its, light * (Vector3.Dot(its, Bright) / bright), share));
        mixed.a = color.a;
        return mixed;
    }

    private static Color Gamma(Vector3 linear) => new Color(linear.x, linear.y, linear.z).gamma;

    private static void Upload(ref Texture2D map, Vector4[] from, int wide, int high)
    {
        if (map == null) map = new Texture2D(wide, high, TextureFormat.RGBAFloat, false, true) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        var colors = new Color[from.Length];
        for (int i = 0; i < from.Length; i++) colors[i] = from[i];
        map.SetPixels(colors);
        map.Apply(false);
    }

    /// <summary>Right before the cameras draw.</summary>
    internal static void DrawStarts()
    {
        LevelInfo level = NetworkSceneSingleton<LevelInfo>.i;
        if (!_lit || _drawing || level == null || level.sun == null) return;
        // Else it is still ours, from a frame that broke off.
        if (level.sun.color != _set) _was = level.sun.color;
        level.sun.color = _sun;
        _set = level.sun.color;
        _drawing = true;
        Light probe = ReflectionProbeManager.i == null ? null : ProbeLight(ReflectionProbeManager.i);
        _probeToo = probe != null;
        if (!_probeToo) return;
        _probeWas = probe.color;
        probe.color = _sun;
    }

    /// <summary>For what asks the sun for its colour before that, to draw with.</summary>
    internal static bool Drawing => _drawing;

    /// <summary>Right after they drew.</summary>
    internal static void DrawEnds()
    {
        if (!_drawing) return;
        _drawing = false;
        LevelInfo level = NetworkSceneSingleton<LevelInfo>.i;
        if (level != null && level.sun != null) level.sun.color = _was;
        if (_probeToo && ReflectionProbeManager.i != null && ProbeLight(ReflectionProbeManager.i) is { } probe && probe != null) probe.color = _probeWas;
    }
}

[HarmonyPatch(typeof(LevelInfo))]
internal static class RealSkyPatches
{
    // Each frame, but not under water. After Nuclear Replay, which has its own time of day.
    [HarmonyPostfix, HarmonyPriority(Priority.Last), HarmonyPatch("UpdateTimeOfDayLighting")]
    private static void Lit(LevelInfo __instance)
    {
        Plugin.Run("realistic sky and sunlight", () => RealSky.Update(__instance));
        // Always after that, which starts anew. Not as a patch of its own with a priority of -1: Harmony takes that for none given, and runs it first.
        Plugin.Run("haze shadows with the game's sky", () => RealSky.Plain(__instance));
    }

    [HarmonyPostfix, HarmonyPatch(nameof(LevelInfo.GetCloudAmbientColor))]
    private static void Clouds(ref Color __result) => RealSky.Clouds(ref __result);
}

/// <summary>
/// The lower the sun, the more the game mixes its map of cloud shadows with one value for all of it, which is no sun at all from half cover on: at 5 degrees that takes half of the sunlight in the gaps between clouds and above them.
/// With <see cref="Plugin.SunBetweenClouds"/> only what is behind a cloud loses it.
/// </summary>
[HarmonyPatch(typeof(VolumetricCloudFeature), "ApplyShadowComputeParameters")]
internal static class CloudShadowPatch
{
    private static readonly int Even = Shader.PropertyToID("_VC_ShadowHorizonFactor"), Steps = Shader.PropertyToID("_VC_ShadowSteps");

    // The map is drawn right after this.
    private static void Postfix(CommandBuffer command, Vector3 lightDirection, VolumetricCloudSettings ___cloudSettings, VolumetricCloudQualitySettings ___qualitySettings)
    {
        if (!Plugin.On(Plugin.EnvironmentLighting) || !Plugin.SunBetweenClouds.Value) return;
        // Below that height, 2.9 degrees, the game has no map but only the one value. This is to it over the last degree and a half.
        Vector3 to = lightDirection;
        float least = Mathf.Sin(___cloudSettings.minShadowLightElevation * Mathf.Deg2Rad);
        command.SetComputeFloatParam(___cloudSettings.shadowComputeShader, Even, Mathf.InverseLerp(least * 1.5f, least, to.y));
        // The way through the clouds is longer then, and the game looks as few times along it.
        command.SetComputeIntParam(___cloudSettings.shadowComputeShader, Steps, Mathf.RoundToInt(___qualitySettings.shadowSteps * Mathf.Clamp(0.5f / Mathf.Max(to.y, 0.01f), 1f, 3f)));
    }
}
