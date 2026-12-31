using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace EffectsPlus;

/// <summary>
/// The game's sun sets for all heights at once. Here smoke and contrails above all mountains and clouds are lit by whether the Earth is in
/// the way, for <c>HighSun.hlsl</c>. That takes a few numbers a frame, and no look at the maps of terrain and clouds.
/// </summary>
internal static class HighSun
{
    private const float Earth = 6371000f, Above = 200f, Over = 2000f;
    // What air above the sea takes from the light of a sun straight overhead. Blue the most.
    private static readonly Vector3 Air = new(0.05f, 0.1f, 0.24f);
    private static readonly int High = Shader.PropertyToID("_EffectsPlusHigh"), HighAir = Shader.PropertyToID("_EffectsPlusHighAir"),
        Sun = Shader.PropertyToID("_EffectsPlusHighSun"), To = Shader.PropertyToID("_EffectsPlusHighTo"), Clouds = Shader.PropertyToID("_EffectsPlusCloudTop");
    private static readonly AccessTools.FieldRef<LevelInfo, LevelInfo.SkyAnimData> Sky = AccessTools.FieldRefAccess<LevelInfo, LevelInfo.SkyAnimData>("skyAnimData");

    private static float _cloudTop = 1e6f;

    /// <summary>1 for what is above the clouds, whose shadows are on the ground. As PastClouds in Haze.shader.</summary>
    internal static float AboveClouds(float height) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(_cloudTop - 1500f, _cloudTop, height));

    internal static void Poll()
    {
        LevelInfo level = NetworkSceneSingleton<LevelInfo>.i;
        if (!Plugin.Enabled.Value || level == null || level.sun == null || Sky(level)?.sunColor == null)
        {
            Shader.SetGlobalVector(High, Vector4.zero);
            Shader.SetGlobalVector(Clouds, Vector4.zero);
            return;
        }
        float clouds = level.cloudHeight + (level.useVolumetricClouds ? level.GetVolumetricCloudWeather().thickness : 1000f) + Above;
        _cloudTop = clouds;
        Shader.SetGlobalVector(Clouds, new Vector4(clouds, 1f, 0f, 0f));
        Vector3 to = -level.sun.transform.forward;
        Passes(to.y, out float cos, out float drop, out float air);
        Shader.SetGlobalVector(High, new Vector4(Mathf.Max(clouds, TerrainShade.Highest + Above), 1f / Over, cos, drop));
        Light lit = level.GetActiveDirectLight();
        // The same air as the sunlight on everything else, when that is ours.
        if (!RealSky.HighSun(out Vector3 takes, out Vector3 whole)) takes = Air;
        Shader.SetGlobalVector(HighAir, new Vector4(takes.x * air, takes.y * air, takes.z * air, lit != null && lit != level.sun ? 1f : 0f));
        // The colour of noon, as the air makes the rest of it.
        Color sun = Sky(level).sunColor.Evaluate(0.5f).linear * level.sun.intensity * new Color(whole.x, whole.y, whole.z);
        if (level.sun.useColorTemperature && GraphicsSettings.lightsUseColorTemperature) sun *= Mathf.CorrelatedColorTemperatureToRGB(level.sun.colorTemperature);
        Shader.SetGlobalVector(Sun, sun);
        Shader.SetGlobalVector(To, to);
    }

    /// <summary>The light to a place passed the Earth at its height * cos - drop, in metres.</summary>
    /// <param name="up">Of the way to the sun: the sine of how high it stands.</param>
    /// <param name="air">How many times as much air as straight up is in the way of light that passes at sea level.</param>
    internal static void Passes(float up, out float cos, out float drop, out float air)
    {
        float below = Mathf.Max(-up, 0f);
        cos = Mathf.Sqrt(Mathf.Max(1f - below * below, 0f));
        // As 1 - cos, which floats are too coarse for.
        drop = Earth * below * below / (1f + cos);
        // 38 times at the horizon, and twice that for light that came down to there and went up again.
        air = 1f / (Mathf.Max(up, 0f) + 0.0264f) * (1f + Mathf.SmoothStep(0f, 1f, below / 0.03f));
    }
}
