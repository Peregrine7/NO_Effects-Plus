using UnityEngine;

namespace EffectsPlus;

/// <summary>Slows embers as the air does, keeps them big enough to see from wherever the camera is now, and drops them when a replay jumps.</summary>
internal sealed class Embers : MonoBehaviour
{
    /// <summary>What share of its speed the missile that the air slows most loses for each metre, where the air weighs 1 kg per cubic metre.</summary>
    internal static float Missile = 1e-4f;
    /// <summary>Not in space, where nothing slows them.</summary>
    internal bool Slowed;

    private static ParticleSystem.Particle[] _all = new ParticleSystem.Particle[256];
    private ParticleSystem _system;

    /// <summary>A seed for an ember, by which it always has the same size and is slowed the same.</summary>
    internal static uint Seed() => 1000u * (uint)Random.Range(1, 1000000) + (uint)Random.Range(1, 1000);

    /// <summary>The seed of the biggest piece of an intercept.</summary>
    internal const uint Chunk = 1000u;

    private static float Which(uint seed) => (seed % 1000u) / 999f;

    /// <summary>From 0 to 1, mostly small.</summary>
    internal static float Big(uint seed) => Mathf.Pow(1f - Which(seed), 3f);

    /// <summary>In metres. From far away never less than about a pixel.</summary>
    /// <param name="slowed">Of a re-entry, and not of an intercept.</param>
    /// <param name="away">In metres, nearer when zoomed in.</param>
    internal static float Size(uint seed, bool slowed, float away)
    {
        float pixel = 0.0008f * away, big = Big(seed);
        if (slowed) return Mathf.Max(Mathf.Lerp(0.05f, 0.3f, big), pixel * Mathf.Lerp(0.9f, 4f, big));
        return seed == Chunk ? Mathf.Max(0.8f, 3f * pixel) : Mathf.Max(Mathf.Lerp(0.16f, 0.22f, big), pixel * Mathf.Lerp(1f, 1.35f, big));
    }

    private void Awake()
    {
        _system = GetComponent<ParticleSystem>();
        // Else those past the end of the view, about 80 km, are not drawn at all. The shader keeps them in front of that, as it does the explosions.
        GetComponent<ParticleSystemRenderer>().bounds = NearbyFlare.Everywhere;
    }

    private void Update()
    {
        if (Replay.Seeking) _system.Clear();
        int many = _system.particleCount;
        if (many == 0) return;
        if (_all.Length < many) _all = new ParticleSystem.Particle[2 * many];
        many = _system.GetParticles(_all);
        // From the camera, in the same place as they are.
        Vector3 eye = _system.main.customSimulationSpace.InverseTransformPoint(CameraStateManager.i != null && CameraStateManager.i.mainCamera != null ? CameraStateManager.i.mainCamera.transform.position : Vector3.zero);
        float zoom = NearbyFlare.Zoom;
        for (int i = 0; i < many; i++)
        {
            uint seed = _all[i].randomSeed;
            _all[i].startSize = Size(seed, Slowed, zoom * Vector3.Distance(eye, _all[i].position));
            if (Slowed) _all[i].velocity *= Kept(LevelInfo.GetAirDensity(_all[i].position.y), _all[i].velocity.magnitude, Which(seed), Time.deltaTime);
        }
        _system.SetParticles(_all, many);
    }

    /// <summary>The share of its speed an ember still has after a time. They are small and light, so the air slows them from 1.5 to 4 times as much as the missile they come off.</summary>
    /// <param name="which">From 0 to 1, always the same for the same ember.</param>
    internal static float Kept(float air, float speed, float which, float time) => 1f / (1f + Missile * Mathf.Lerp(1.5f, 4f, which) * air * speed * time);
}
