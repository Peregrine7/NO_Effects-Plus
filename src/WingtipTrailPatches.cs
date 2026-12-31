using HarmonyLib;
using UnityEngine;

namespace EffectsPlus;

/// <summary>
/// Below 50 frames a second some frames have two physics steps. The second finds an aircraft that is placed once a frame, as in a replay,
/// metres ahead of where it is drawn, and a point of the wingtip trail laid there folds the trail back on itself. So only the first lays any.
/// </summary>
[HarmonyPatch(typeof(VaporEffect), "FixedUpdate")]
internal static class WingtipTrailPatches
{
    private static int _frame = -1;
    private static double _first;

    private static bool Prefix(Aircraft ___aircraft)
    {
        if (!Plugin.Enabled.Value) return true;
        if (Time.frameCount != _frame)
        {
            _frame = Time.frameCount;
            _first = Time.fixedTimeAsDouble;
        }
        return Time.fixedTimeAsDouble == _first || ___aircraft == null || ___aircraft.LocalSim;
    }
}

/// <summary>The smoke of missiles and rockets, for motion blur.</summary>
[HarmonyPatch(typeof(TrailEmitter), "OnEnable")]
internal static class SmokeTrailPatch
{
    private static void Postfix(ParticleSystem ___trailSystem, Transform ___emitTransform) => TrailMotion.Add(___trailSystem, ___emitTransform);
}

/// <summary>Wingtip trails, and not the vapour over wings or contrails.</summary>
[HarmonyPatch(typeof(VaporEffect), "OnEnable")]
internal static class WingtipVortexPatch
{
    private static void Postfix(VaporEmitter[] ___emitters)
    {
        foreach (VaporEmitter emitter in ___emitters)
            if (emitter?.particles != null && emitter.particles.name.StartsWith("wingtipvortex", System.StringComparison.OrdinalIgnoreCase)) WingtipVortex.On(emitter.particles);
    }
}
