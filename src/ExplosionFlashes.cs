using System;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace EffectsPlus;

/// <summary>A short flash as something explodes, like that of a hit in space but weaker: white hot from explosives, and hardly any from fuel.</summary>
internal sealed class ExplosionFlashes : MonoBehaviour
{
    private const int Most = 48;
    private static readonly int Flash = Shader.PropertyToID("_Flash");
    private static readonly List<ExplosionFlashes> Now = new();
    private static Material _material;
    private static Mesh _quad;
    private static bool _failed;

    private Transform _its;
    private float _wide, _quick, _strength, _kelvins, _age;
    private MeshRenderer _drawn;
    private Light _light;
    private float _lit;
    private MaterialPropertyBlock _look;

    /// <summary>What flash one of the game's effects has, or null for none.</summary>
    /// <param name="name">Of the effect, as the game's files have it.</param>
    /// <param name="starts">How bright its light is at first, against its most. Explosives light up at once, and burning fuel only grows bright.</param>
    /// <param name="range">Of its light, in metres.</param>
    internal static (float kilos, float strength, float kelvins)? Of(string name, float starts, float range)
    {
        bool Is(string part) => name.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
        // Nuclear ones have a flash of their own. Those of the alien craft are not of this kind.
        if (Is("ufo") || Is("kt") || Is("Orbital") || Is("underwater")) return null;
        // Propellant and shells that go off one after the other.
        if (Is("AmmoCookoff") || Is("ammunitionBunker")) return (Mathf.Clamp(range / 10f, 50f, 1000f), 0.35f, 4500f);
        if (Is("fizzle")) return (Is("large") ? 50f : Is("medium") ? 10f : 2f, 0.2f, 4000f);
        if (Is("fireball") || Is("StorageTank") || Is("fuelTank") || starts < 0.5f) return (Mathf.Clamp(range / 10f, 50f, 500f), 0.05f, 2600f);
        const string Start = "explosion_";
        int at = name.IndexOf(Start, StringComparison.OrdinalIgnoreCase), end = name.IndexOf("kg", StringComparison.OrdinalIgnoreCase);
        if (at < 0 || end < at || !float.TryParse(name.Substring(at + Start.Length, end - at - Start.Length), NumberStyles.Float, CultureInfo.InvariantCulture, out float kilos)) return null;
        // Mostly a cloud of fuel that burns.
        return Is("thermobaric") ? (kilos, 0.25f, 3500f) : (kilos, 0.6f, 6500f);
    }

    /// <summary>None for this one, as it gets a look of its own.</summary>
    internal static void Skip(Transform its)
    {
        for (int i = Now.Count - 1; i >= 0; i--)
            if (Now[i]._its != null && Now[i]._its.IsChildOf(its)) Destroy(Now[i].gameObject);
    }

    private static void Add(Transform its, (float kilos, float strength, float kelvins) kind)
    {
        _material ??= ModShaders.Material("ExplosionFlash");
        var flash = new GameObject("EffectsPlus explosion flash").AddComponent<ExplosionFlashes>();
        float size = Mathf.Pow(kind.kilos, 1f / 3f);
        // Bright for a frame or two of film, and all gone in 0.08 to 0.2 seconds. The first frame always has all of it.
        (flash._its, flash._wide, flash._quick, flash._strength, flash._kelvins) = (its, 7f * size * Plugin.ExplosionFlashSize.Value, Mathf.Clamp(37f / size, 5f, 12f), kind.strength, kind.kelvins);
        flash._lit = size;
        Now.Add(flash);
    }

    // Only now is the explosion where it belongs: the game first makes it, and then moves it there.
    private void LateUpdate()
    {
        if (_drawn == null)
        {
            // Hits of guns are used again and again, and their light only works once.
            if (_its == null || Datum.origin == null || _its.GetComponentInParent<ParticleEffectManager.PooledEffectReturner>() != null) { Destroy(gameObject); return; }
            transform.SetParent(Datum.origin, false);
            transform.position = _its.position;
            gameObject.AddComponent<MeshFilter>().sharedMesh = Quad();
            _drawn = gameObject.AddComponent<MeshRenderer>();
            _drawn.sharedMaterial = _material;
            _drawn.shadowCastingMode = ShadowCastingMode.Off;
            _drawn.receiveShadows = false;
            _look = new MaterialPropertyBlock();
            var lamp = new GameObject("light");
            lamp.transform.SetParent(transform, false);
            // Above the ground, or it only grazes it.
            lamp.transform.position = _its.position + Vector3.up * (1f + _lit);
            _light = lamp.AddComponent<Light>();
            _light.type = LightType.Point;
            _light.shadows = LightShadows.None;
            _light.color = ReentryHeat.Glowing(_kelvins).gamma;
            _light.range = Mathf.Min(300f * _lit, 3000f);
        }
        else _age += Time.deltaTime * _quick;
        if (_age > 1f || Replay.Seeking || !Plugin.On(Plugin.ExplosionFlashes)) { Destroy(gameObject); return; }
        // Glare takes up a part of the view and not of the ground: else that of a small rocket is lost in the game's own fireball. Only up to some way, and far off it gets dimmer.
        float away = NearbyFlare.Away(transform.position), wide = Mathf.Clamp(0.06f * away, _wide, 5f * _wide), dimmer = Mathf.Min(1f, 500f * _wide / Mathf.Max(away, 1f));
        _look.SetVector(Flash, new Vector4(wide, _age, _strength * SpaceBlasts.ByDay * dimmer * dimmer * Plugin.ExplosionFlashStrength.Value * Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0.7f, 1f, _age)), _kelvins));
        _drawn.SetPropertyBlock(_look);
        // By day twice that of the game's own for a small rocket, which is orange. Without the setting for how bright the flash itself is.
        _light.intensity = 6000f * _lit * (_strength / 0.6f) * SpaceBlasts.ByDay * Plugin.ExplosionFlashLight.Value * Mathf.Exp(-7f * _age) * (1f - _age);
        _light.enabled = _light.intensity > 1f;
        // The shader makes it as wide as it is.
        _drawn.bounds = new Bounds(transform.position, Vector3.one * (2f * wide));
    }

    private void OnDestroy() => Now.Remove(this);

    private static Mesh Quad() => _quad != null ? _quad : _quad = new Mesh
    {
        name = "EffectsPlus explosion flash",
        hideFlags = HideFlags.HideAndDontSave,
        vertices = new Vector3[] { new(-0.5f, -0.5f), new(0.5f, -0.5f), new(0.5f, 0.5f), new(-0.5f, 0.5f) },
        triangles = new[] { 0, 1, 2, 0, 2, 3 }
    };

    // Drawn once with no size as a mission starts, or the first explosion could stop the game for a moment. As in SpaceBlasts.
    [HarmonyPatch(typeof(LevelInfo), "Awake")]
    private static class Ready
    {
        private static void Postfix()
        {
            if (_failed || !Plugin.On(Plugin.ExplosionFlashes)) return;
            try
            {
                _material ??= ModShaders.Material("ExplosionFlash");
                var place = new GameObject("EffectsPlus explosion flash, getting ready");
                place.AddComponent<MeshFilter>().sharedMesh = Quad();
                var drawn = place.AddComponent<MeshRenderer>();
                drawn.sharedMaterial = _material;
                drawn.shadowCastingMode = ShadowCastingMode.Off;
                drawn.bounds = new Bounds(Vector3.zero, Vector3.one * 400000f);
                Destroy(place, 5f);
            }
            catch (Exception ex)
            {
                _failed = true;
                Plugin.Logger.LogWarning("Explosions have no flash. " + ex);
            }
        }
    }

    /// <summary>All explosions of the game have one of these for their light.</summary>
    [HarmonyPatch(typeof(LightAnimation), "OnEnable")]
    private static class Patch
    {
        private static void Postfix(LightAnimation __instance, Light ___animatedLight, AnimationCurve ___intensityCurve)
        {
            if (_failed || Now.Count >= Most || Datum.origin == null || Replay.Seeking || !Plugin.On(Plugin.ExplosionFlashes)) return;
            try
            {
                // The light is a part of the effect, or of what is left of a building.
                Transform its = __instance.transform;
                string name = its.name;
                for (Transform up = its.parent; up != null && up != Datum.origin; up = up.parent)
                {
                    if (!Effect(up.name)) continue;
                    (its, name) = (up, up.name);
                }
                float starts = ___intensityCurve == null || ___intensityCurve.length == 0 ? 1f : ___intensityCurve.Evaluate(0f);
                if (Of(name, starts, ___animatedLight != null ? ___animatedLight.range : 0f) is { } kind) Add(its, kind);
            }
            catch (Exception ex)
            {
                _failed = true;
                Plugin.Logger.LogWarning("Explosions have no flash. " + ex);
            }
        }

        private static bool Effect(string name)
        {
            foreach (string start in new[] { "explosion_", "fizzle_", "AmmoCookoff", "ammunitionBunker", "OrbitalRocket", "StorageTank", "fuelTank" })
                if (name.StartsWith(start, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
    }
}
