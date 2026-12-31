using UnityEngine;

namespace EffectsPlus;

/// <summary>
/// The wind that bends the contrails and the smoke of rockets and missiles. It is the wind of the mission, and on top of it one that is nothing near the ground, and gets stronger
/// and turns with height, as real ones do. So trails also bend in a mission without wind. Looks only: nothing flies any differently. The shader of the contrails has the same.
/// </summary>
internal static class TrailWind
{
    private const float Calm = 300f, Full = 10000f, Strongest = 32f;     // metres above the sea, and m/s
    private const float Still = 0.12f;     // how strong the eddies are for the wind by height, without turbulence
    private const float Rough = 9f;     // m/s that full turbulence adds to them
    /// <summary>What the wind by height reaches at most, for its strength, with its eddies.</summary>
    private const float Most = 1.3f + 2.9f * Still;

    /// <summary>The wind of the mission in m/s, and how strong its turbulence makes the eddies. The rest goes by height.</summary>
    internal static Vector4 Mission { get; private set; }

    /// <summary>Which way the wind by height goes to where it begins, in radians.</summary>
    internal static float Way { get; private set; } = 0.9f;

    internal static float Fastest => new Vector2(Mission.x, Mission.z).magnitude + Strongest * Most + 2.9f * Mission.w;

    internal static void Poll()
    {
        LevelInfo level = NetworkSceneSingleton<LevelInfo>.i;
        if (level == null) return;
        Vector3 wind = level.GetWind();
        Mission = new Vector4(wind.x, 0f, wind.z, Rough * Mathf.Clamp01(level.windTurbulence));
        // It goes on from the wind below.
        if (wind.x * wind.x + wind.z * wind.z > 1f) Way = Mathf.Atan2(wind.x, wind.z);
    }

    /// <summary>In m/s, at a place in the game's world. Must stay the same as Wind in Contrail.shader.</summary>
    internal static Vector3 At(Vector3 at)
    {
        float high = Mathf.Pow(Mathf.Clamp01((at.y - Calm) / Full), 0.7f) * Strongest;
        // Slow waves only, so that a trail bends in smooth curves: the shortest is some ten points of one long. Eddies are weak near the ground.
        float way = Way + 0.8f * Mathf.Sin(at.y / 4000f), fast = high * (1f + 0.25f * Mathf.Sin(at.y / 2600f + 0.6f));
        float eddy = Still * high + Mission.w * Mathf.Lerp(0.2f, 1f, Mathf.Clamp01(at.y / 6000f)), curl = 0.4f * eddy, along = 0.8f * at.x + 0.6f * at.z, over = 0.8f * at.z - 0.6f * at.x;
        // Level, and each wave only pushes across the way it runs: so they bend a trail, and never bunch it up into knots.
        float across = eddy * (Mathf.Sin(along / 700f + at.y / 1500f) + 0.6f * Mathf.Sin(along / 520f + 1.1f)) + curl * Mathf.Sin(at.y / 330f + along / 410f + 1.7f);
        float ahead = eddy * (Mathf.Sin(over / 760f - at.y / 1300f + 4f) + 0.6f * Mathf.Sin(over / 560f + 2.6f)) + curl * Mathf.Sin(at.y / 290f - over / 370f + 5.2f);
        return new Vector3(Mission.x + Mathf.Sin(way) * fast + 0.8f * ahead - 0.6f * across, 0f, Mission.z + Mathf.Cos(way) * fast + 0.6f * ahead + 0.8f * across);
    }
}
