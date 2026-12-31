using UnityEngine;

namespace EffectsPlus;

/// <summary>Keeps the thin sparks of motors at least as many pixels wide as the setting says. With 0 they have their real size, and vanish far away, but for a few.</summary>
internal sealed class FineSparks : MonoBehaviour
{
    /// <summary>In metres.</summary>
    internal const float Width = 0.012f;
    /// <summary>One in so many stays wide enough to see from afar.</summary>
    internal const int Every = 10;
    // In pixels. They are soft, so at just 1 they can fall between two.
    private const float Seen = 1.2f;
    private const int Most = 12000;
    private static readonly ParticleSystem.Particle[] All = new ParticleSystem.Particle[Most];
    private ParticleSystem _system;

    internal static ParticleSystem Make(Transform world, Material spark)
    {
        ParticleSystem system = TrailGlow.Sparks(world, spark);
        ParticleSystem.MainModule main = system.main;
        main.maxParticles = Most;
        system.gameObject.AddComponent<FineSparks>()._system = system;
        return system;
    }

    /// <summary>By which a spark keeps being one of those, or not.</summary>
    /// <param name="seen">It has to be one.</param>
    internal static uint Seed(bool seen) => (uint)(seen ? Every * Random.Range(1, 1000000) : Random.Range(1, 10000000));

    /// <summary>The least it is wide, in pixels.</summary>
    internal static float Least(uint seed, float all) => seed % Every == 0 ? Mathf.Max(all, Seen) : all;

    private void LateUpdate()
    {
        float least = Plugin.SparkMinPixels.Value;
        if (_system.particleCount == 0 || CameraStateManager.i == null || CameraStateManager.i.mainCamera == null) return;
        Camera camera = CameraStateManager.i.mainCamera;
        float pixel = 2f * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) / camera.pixelHeight;
        Vector3 eye = transform.InverseTransformPoint(camera.transform.position);
        int count = _system.GetParticles(All);
        for (int i = 0; i < count; i++)
        {
            All[i].startSize = Mathf.Max(Width, Least(All[i].randomSeed, least) * pixel * (All[i].position - eye).magnitude);
        }
        _system.SetParticles(All, count);
    }
}
