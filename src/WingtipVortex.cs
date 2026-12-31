using System;
using System.Collections.Generic;
using EffectsPlus;
using UnityEngine;
using UnityEngine.Rendering;

namespace EffectsPlus;

/// <summary>As <c>VortexTube.shader</c> has them.</summary>
public enum VortexShadowQuality { Off, Terrain, Detailed }

/// <summary>Draws one wingtip's trail as a hollow tube while the camera is near, along the points the game leaves for its own.</summary>
[DefaultExecutionOrder(10000)] // once the aircraft is where it is drawn
internal sealed class WingtipVortex : MonoBehaviour
{
    private const float Fades = 50f;
    private const float Density = 1.15f, PatternSpeed = 29f, Gap = 60f;
    // The game leaves a point each 0.12 s for most aircraft, and each 0.24 s below 50 frames a second in a replay. Faster than any aircraft, in m/s.
    private const float Fresh = 0.3f, Fastest = 1000f;
    // Clear a while before the game takes a point away, and with it the tube up to the next, which is a tenth of a second for most.
    private const float Gone = 0.88f;
    private static readonly int ToSun = Shader.PropertyToID("_ToSun"), Sun = Shader.PropertyToID("_Sun"), Sky = Shader.PropertyToID("_Sky"),
        Ground = Shader.PropertyToID("_Ground"), Thick = Shader.PropertyToID("_Density"), Shadowed = Shader.PropertyToID("_Shadowed");
    private static readonly Vector3[] Ways = { Vector3.up, Vector3.down };
    private static readonly Color[] Around = new Color[2];
    private static readonly List<Vector3> Points = new(), Moved = new();
    private static readonly List<(Mesh, Matrix4x4)> Tubes = new();
    private static readonly List<float> Ages = new(), Much = new(), Places = new();
    private static readonly Comparison<ParticleSystem.Particle> NewestFirst = (a, b) => b.remainingLifetime.CompareTo(a.remainingLifetime);
    private static readonly List<ParticleSystem.Particle> Sorted = new();
    private static ParticleSystem.Particle[] _particles = new ParticleSystem.Particle[128];
    private static Material _material;
    private static int _litAt = -1, _drawnAt = -1;
    private static bool _failed;

    private ParticleSystem _trail;
    private ParticleSystemRenderer _stock;
    private ParticleSystemCullingMode _culling;
    private MaterialPropertyBlock _block;
    private VortexTube _tube;
    private bool _instead;
    private Vector3 _tip, _origin;
    private int _seenAt = -1;

    /// <summary>What is drawn in this frame.</summary>
    internal static IReadOnlyList<(Mesh, Matrix4x4)> Drawn
    {
        get
        {
            if (_drawnAt != Time.frameCount) Tubes.Clear();
            return Tubes;
        }
    }

    internal static void On(ParticleSystem trail)
    {
        if (_failed || trail == null) return;
        TrailMotion.Add(trail, trail.transform);
        if (trail.TryGetComponent(out WingtipVortex _) || !trail.TryGetComponent(out ParticleSystemRenderer stock)) return;
        WingtipVortex vortex = trail.gameObject.AddComponent<WingtipVortex>();
        vortex._trail = trail;
        vortex._stock = stock;
        vortex._culling = trail.main.cullingMode;
    }

    private void LateUpdate()
    {
        if (_failed || _trail == null || _stock == null) return;
        try
        {
            float away = Plugin.On(Plugin.HollowVortices) ? NearbyFlare.Away(transform.position) : float.MaxValue;
            // Between the two both are there.
            float far = Plugin.HollowVortexRange.Value;
            Replace(away < far - Fades);
            if (away < far && Datum.origin != null && Gather()) Draw(Mathf.InverseLerp(far, far - Fades, away));
        }
        catch (Exception ex)
        {
            _failed = true;
            Replace(false);
            Plugin.Logger.LogWarning("Back to the game's wingtip trails. " + ex);
        }
    }

    private void OnDisable()
    {
        if (_trail != null && _stock != null) Replace(false);
    }

    private void OnDestroy()
    {
        if (_tube != null) Destroy(_tube.Mesh);
    }

    private void Replace(bool instead)
    {
        if (_instead == instead) return;
        _instead = instead;
        _stock.forceRenderingOff = instead;
        // The game's points go on while nothing of its own shows them.
        ParticleSystem.MainModule main = _trail.main;
        main.cullingMode = instead ? ParticleSystemCullingMode.AlwaysSimulate : _culling;
    }

    // The points relative to the wingtip. False if there is nothing to see.
    private bool Gather()
    {
        int count = _trail.particleCount;
        if (count < 3) return false;
        if (count > _particles.Length) _particles = new ParticleSystem.Particle[count * 2];
        count = _trail.GetParticles(_particles);
        Sorted.Clear();
        for (int i = 0; i < count; i++) Sorted.Add(_particles[i]);
        Sorted.Sort(NewestFirst);
        Points.Clear(); Ages.Clear(); Much.Clear(); Places.Clear(); Moved.Clear();
        Transform world = Datum.origin;
        Vector3 tip = transform.position, back = world.TransformPoint(Sorted[count - 1].position) - tip;
        float now = Time.time % 1000f, most = 0f, since = 0f;
        Vector3 came = tip - _tip - (world.position - _origin);
        bool known = _seenAt == Time.frameCount - 1 && came.sqrMagnitude < Gap * Gap;
        _tip = tip;
        _origin = world.position;
        _seenAt = Time.frameCount;
        bool leaving = Sorted[0].startLifetime - Sorted[0].remainingLifetime < Fresh;
        foreach (ParticleSystem.Particle particle in Sorted)
        {
            float life = Mathf.Max(particle.startLifetime, 0.01f), age = Mathf.Clamp01(1f - particle.remainingLifetime / life);
            Vector3 at = world.TransformPoint(particle.position) - tip, flew = world.TransformVector(particle.velocity) * Time.deltaTime;
            if (Points.Count == 0 && leaving)
            {
                // It starts at the wingtip, wherever the newest points are, which can be ahead of it: they leave it as fast as it flies.
                if (Vector3.Dot(at, back) <= 0f) continue;
                Points.Add(Vector3.zero);
                Ages.Add(0f);
                Much.Add(particle.startColor.a / 255f);
                Places.Add(now * PatternSpeed);
                Moved.Add(known ? came : flew);
            }
            float much = particle.startColor.a / 255f * Mathf.Pow(Mathf.Clamp01(1f - age / Gone), 1.2f);
            // The replay jumped. By the time between the two, as fast aircraft leave points far apart.
            if (Points.Count > 0)
            {
                float gap = Mathf.Max(Gap, Fastest * Mathf.Min(age * life - since, Fresh));
                if ((at - Points[Points.Count - 1]).sqrMagnitude > gap * gap) much = Much[Points.Count - 1] = 0f;
            }
            since = age * life;
            Points.Add(at);
            Ages.Add(age);
            Much.Add(much);
            Places.Add((now - age * life) * PatternSpeed);
            Moved.Add(flew);
            most = Mathf.Max(most, much);
        }
        return Points.Count >= 3 && most > 0.01f;
    }

    private void Draw(float shown)
    {
        if (_material == null) _material = ModShaders.Material("VortexTube");
        Light();
        _tube ??= new VortexTube();
        _tube.Build(Points, Ages, Much, Places, Moved);
        _block ??= new MaterialPropertyBlock();
        _block.SetFloat(Thick, Density * shown);
        Matrix4x4 at = Matrix4x4.Translate(transform.position);
        if (_drawnAt != Time.frameCount) Tubes.Clear();
        _drawnAt = Time.frameCount;
        Tubes.Add((_tube.Mesh, at));
        Graphics.DrawMesh(_tube.Mesh, at, _material, gameObject.layer, null, 0, _block, ShadowCastingMode.Off, false);
    }

    // The game's own sun or moon, and the light of its sky.
    private static void Light()
    {
        if (_litAt == Time.frameCount) return;
        _litAt = Time.frameCount;
        Lights(out Vector3 to, out Color sun, out Color sky, out Color ground);
        _material.SetFloat(Shadowed, (float)Plugin.HollowVortexShadowQuality.Value);
        _material.SetVector(ToSun, to);
        _material.SetVector(Sun, sun);
        _material.SetVector(Sky, sky);
        _material.SetVector(Ground, ground);
    }

    internal static void Lights(out Vector3 to, out Color sun, out Color sky, out Color ground)
    {
        LevelInfo level = NetworkSceneSingleton<LevelInfo>.i;
        Light lamp = level == null ? null : level.GetActiveDirectLight();
        to = lamp == null ? Vector3.up : -lamp.transform.forward;
        sun = Color.black;
        if (lamp != null && lamp.isActiveAndEnabled)
        {
            sun = RealSky.SunColor(level, lamp).linear * (lamp.intensity * Mathf.InverseLerp(-0.02f, 0.05f, to.y));
            if (lamp.useColorTemperature && GraphicsSettings.lightsUseColorTemperature) sun *= Mathf.CorrelatedColorTemperatureToRGB(lamp.colorTemperature);
        }
        RenderSettings.ambientProbe.Evaluate(Ways, Around);
        bool probe = Around[0].maxColorComponent > 1e-4f;
        sky = probe ? Around[0] : RenderSettings.ambientSkyColor.linear;
        ground = probe ? Around[1] : RenderSettings.ambientGroundColor.linear;
    }
}
