using HarmonyLib;
using UnityEngine;

namespace EffectsPlus;

/// <summary>
/// The game moves its whole world now and then, to keep the camera near its middle. Unity only finds out where smoke went as time passes, so in a
/// paused replay it still takes it to be where it was, and leaves out trails and puffs in plain view. Here it is told at once.
/// </summary>
[HarmonyPatch(typeof(Datum), nameof(Datum.AfterOriginShift))]
internal static class PausedParticles
{
    private static ParticleSystem.Particle[] _particles = new ParticleSystem.Particle[256];
    private static bool _moved;
    private static int _movedIn;

    private static void Postfix()
    {
        _moved = true;
        _movedIn = Time.frameCount;
        Poll();
    }

    /// <summary>Also when it is paused right after the move.</summary>
    internal static void Poll()
    {
        if (!_moved) return;
        if (Time.deltaTime > 0f)
        {
            // Keeps it for one more frame, which may be the first of a pause.
            if (Time.frameCount > _movedIn + 1) _moved = false;
            return;
        }
        _moved = false;
        if (!Plugin.Enabled.Value) return;
        foreach (ParticleSystem system in Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None))
        {
            int count = system.particleCount;
            if (count == 0) continue;
            if (_particles.Length < count) _particles = new ParticleSystem.Particle[count * 2];
            // The same ones again: that alone has Unity look where they are.
            system.SetParticles(_particles, system.GetParticles(_particles));
        }
    }
}
