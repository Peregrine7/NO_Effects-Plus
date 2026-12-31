using System;
using HarmonyLib;
using UnityEngine;

namespace EffectsPlus;

/// <summary>
/// Nearby flares burn with a flame that the air pulls out and, most of them, a trail of white smoke, and leave the aircraft with sparks and light.
/// Those further off keep the game's look, in the flame's colour. Only what is seen: how they fly, how long they burn and what missiles make of them stays the game's.
/// </summary>
[HarmonyPatch(typeof(IRFlare), nameof(IRFlare.LaunchFlare))]
internal static class FlarePatches
{
    internal static Material Flame, Spark;
    private static bool _failed;

    /// <summary>What flares are drawn with.</summary>
    internal static Material Burns() => Flame != null ? Flame : Flame = ModShaders.Material("FlareFlame");

    // It makes the light and the ball brighter: they are measured, and coloured, as the game has them.
    [HarmonyBefore(BetterFlaresSmoke.Guid)]
    private static void Postfix(IRFlare __instance, Transform launchPoint, Light ___flareLight)
    {
        if (_failed) return;
        try
        {
            BetterFlaresSmoke.Dim(Plugin.On(Plugin.DetailedFlares));
            if (!Plugin.On(Plugin.DetailedFlares)) return;
            Burns();
            if (Spark == null) Spark = ModShaders.Material("FlareSpark");
            __instance.gameObject.AddComponent<NearbyFlare>().Begin(__instance);
            if (launchPoint == null || NearbyFlare.Away(launchPoint.position) > 200f) return;
            FlareLaunch launch = launchPoint.GetComponentInChildren<FlareLaunch>(true);
            if (launch == null) launch = FlareLaunch.At(launchPoint, __instance.gameObject.layer, Spark);
            // It is much nearer to the skin than the flare soon is.
            launch.Fire(___flareLight != null ? ___flareLight.intensity * 0.15f : 1f);
        }
        catch (Exception ex)
        {
            _failed = true;
            Plugin.Logger.LogWarning("Flares keep the game's own look. " + ex);
        }
    }
}

/// <summary>Better Flares makes a flare's light and ball brighter and larger, and has them fade as it burns. This mod's stay as they are.</summary>
[HarmonyPatch(typeof(IRFlare), "Update")]
[HarmonyAfter(BetterFlaresSmoke.Guid)]
internal static class FlareKeepsLookPatch
{
    private static void Postfix(IRFlare __instance)
    {
        if (BetterFlaresSmoke.Drawing && __instance.TryGetComponent(out NearbyFlare flare)) flare.KeepLook();
    }
}

/// <summary>Swaps one flare's glowing ball for the flame while the camera is near.</summary>
internal sealed class NearbyFlare : MonoBehaviour
{
    private const float Far = 300f, GlowFar = 1500f;

    private static readonly AccessTools.FieldRef<IRFlare, Vector3> Velocity = AccessTools.FieldRefAccess<IRFlare, Vector3>("velocity");
    private static readonly AccessTools.FieldRef<IRFlare, float> BurnTime = AccessTools.FieldRefAccess<IRFlare, float>("burnTime");
    private static readonly AccessTools.FieldRef<IRFlare, ParticleSystem> Ball = AccessTools.FieldRefAccess<IRFlare, ParticleSystem>("flareParticles");
    private static readonly AccessTools.FieldRef<IRFlare, ParticleSystem> Smoke = AccessTools.FieldRefAccess<IRFlare, ParticleSystem>("smokeParticles");
    private static readonly AccessTools.FieldRef<IRFlare, Light> StockLight = AccessTools.FieldRefAccess<IRFlare, Light>("flareLight");
    private static bool _told;

    private IRFlare _flare;
    private FlareFlame _flame;
    private FlareSmoke _smoke;
    private Renderer _ball;
    private Light _stock, _light;
    private ParticleSystem _shining;
    private float _bright, _stockBright, _stockRange, _ballSize;
    private float _age, _burn = 1f;

    internal void Begin(IRFlare flare)
    {
        _flare = flare;
        _flame = new FlareFlame(transform, FlarePatches.Flame);
        // Most smoke, some more than others.
        float thick = UnityEngine.Random.Range(-0.2f, 1f);
        if (!BetterFlaresSmoke.Active && Datum.origin != null && Smoke(flare) is { } smoke && smoke != null && smoke.gameObject != gameObject)
            _smoke = new FlareSmoke(smoke, Datum.origin, FlarePatches.Spark, thick > 0f && Plugin.FlareSmokeFromFlame.Value ? Mathf.Lerp(0.45f, 1f, thick) : 0f);
        ParticleSystem ball = Ball(flare);
        _ball = ball == null ? null : ball.GetComponent<Renderer>();
        _shining = ball;
        if (ball != null) _ballSize = ball.main.startSizeMultiplier;
        // White-hot to amber, as the flame is.
        if (_ball != null) FireColour.Set(_ball, new Color(1f, 0.756f, 0.422f));
        // The ball can carry a light of its own, that goes out with it. So the flame brings one, as bright as the brightest.
        _stock = StockLight(flare);
        Light carried = ball != null && ball.lights.enabled ? ball.lights.light : null;
        Light model = carried != null && (_stock == null || carried.intensity * ball.lights.intensityMultiplier > _stock.intensity) ? carried : _stock;
        if (!_told)
        {
            _told = true;
            Plugin.Logger.LogInfo($"Flares: nearby ones have a flame. Their light: {Told(_stock)}; carried by the ball: {Told(carried)}.");
        }
        if (model == null) return;
        _bright = model == carried ? carried.intensity * ball.lights.intensityMultiplier : model.intensity;
        var lit = new GameObject("EffectsPlus flare light") { layer = gameObject.layer };
        lit.transform.SetParent(transform, false);
        _light = lit.AddComponent<Light>();
        _light.type = LightType.Point;
        _light.color = FlareLaunch.Amber;
        // Amber looks brighter than red of the same strength.
        _bright *= Mathf.Min(1f, model.color.linear.grayscale / FlareLaunch.Amber.linear.grayscale);
        if (model == _stock)
        {
            _stock.color = FlareLaunch.Amber;
            _stock.intensity = _bright;
        }
        if (_stock != null)
        {
            _stockBright = _stock.intensity;
            _stockRange = _stock.range;
        }
        _light.range = Mathf.Max(model.range, 15f);
        _light.shadows = LightShadows.None;
        _light.enabled = false;
    }

    /// <summary>The game itself never changes these as it burns.</summary>
    internal void KeepLook()
    {
        if (_shining != null)
        {
            ParticleSystem.MainModule main = _shining.main;
            main.startSizeMultiplier = _ballSize;
        }
        if (_stock == null || _light == null) return;
        _stock.intensity = _stockBright;
        _stock.range = _stockRange;
        _stock.color = FlareLaunch.Amber;
    }

    private void LateUpdate()
    {
        if (_flare == null) return;
        _age += Time.deltaTime;
        if (BurnTime(_flare) <= 0f) _burn = Mathf.MoveTowards(_burn, 0f, Time.deltaTime / 0.4f);
        float away = Away(transform.position);
        bool flame = away < Far;
        Vector3 wind = NetworkSceneSingleton<LevelInfo>.i == null ? Vector3.zero : NetworkSceneSingleton<LevelInfo>.i.GetWind(transform.GlobalPosition());
        _flame.Show(Velocity(_flare) - wind, _age, flame ? _burn : 0f, away, Mathf.InverseLerp(Far, Far - 50f, away));
        if (away < GlowFar && _burn > 0.5f) _smoke?.Leave(transform.position, Velocity(_flare), flame);
        if (_ball != null) _ball.enabled = !flame;
        if (_light == null) return;
        if (_stock != null) _stock.enabled = !flame && BurnTime(_flare) > 0f;
        _light.enabled = flame && _burn > 0f;
        _light.intensity = _bright * _burn * (0.85f + 0.3f * Mathf.PerlinNoise(_age * 18f, 0.5f));
    }

    private void OnDestroy() => _smoke?.End(_flare == null || BurnTime(_flare) > 0f);

    private static string Told(Light light) => light == null ? "none" : $"{light.type}, {light.intensity:0.##} over {light.range:0} m, {light.color}";

    /// <summary>How far away it looks, in metres: zooming in brings it nearer.</summary>
    internal static float Away(Vector3 place)
    {
        CameraStateManager cameras = CameraStateManager.i;
        if (cameras == null || cameras.mainCamera == null) return float.MaxValue;
        Camera camera = cameras.mainCamera;
        return Vector3.Distance(camera.transform.position, place) * Zoom;
    }

    /// <summary>How far away it is, in metres, whatever the zoom.</summary>
    internal static float Metres(Vector3 place) => Away(place) / Zoom;

    /// <summary>As large as this Unity takes it to be in view from anywhere, and not only up to the end of the view, some 80 km away. The shader has to keep it before that as well.</summary>
    internal static readonly Bounds Everywhere = new(Vector3.zero, Vector3.one * 400000f);

    /// <summary>Still draws it past the end of the view. Only from where it matters, some cameras end at 30 km.</summary>
    internal static void SeenFromAfar(Renderer drawn)
    {
        if (Metres(drawn.transform.position) > 20000f) drawn.bounds = Everywhere;
    }

    /// <summary>1 at a field of view of 60 degrees, and less when zoomed in.</summary>
    internal static float Zoom => CameraStateManager.i is { } cameras && cameras != null && cameras.mainCamera != null ? Mathf.Tan(cameras.mainCamera.fieldOfView * Mathf.Deg2Rad * 0.5f) / 0.577f : 1f;
}
