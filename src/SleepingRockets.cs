using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EffectsPlus;

/// <summary>
/// The mod NO_Optimisation pauses the effects of aircraft far from the camera, and later plays all that played then. The rockets that help a C-75 to take off and to stop burn for
/// six seconds, and the game stops them once: if that is while they are paused, they would burn on for good after it. Here they go out again.
/// </summary>
[HarmonyPatch(typeof(MountedJATO), nameof(MountedJATO.Fire))]
internal static class SleepingRockets
{
    internal const string Guid = "Apul.NO_Optimisation";

    private static readonly AccessTools.FieldRef<MountedJATO, float> Burns = AccessTools.FieldRefAccess<MountedJATO, float>("burnTime"), Delay = AccessTools.FieldRefAccess<MountedJATO, float>("ignitionDelay");
    private static readonly AccessTools.FieldRef<MountedJATO, ParticleSystem[]> Fires = AccessTools.FieldRefAccess<MountedJATO, ParticleSystem[]>("particleSystems");
    private static readonly AccessTools.FieldRef<MountedJATO, AudioSource> Sound = AccessTools.FieldRefAccess<MountedJATO, AudioSource>("audioSource");
    // When each is out, by Time.time.
    private static readonly Dictionary<MountedJATO, float> Out = new();
    private static readonly List<MountedJATO> Gone = new();

    internal static void Initialize(Harmony harmony)
    {
        Type sleeps = AccessTools.TypeByName("NO_OPT.Client.ClientPresentationManager+PresentationState");
        if (sleeps != null && AccessTools.Method(sleeps, "Wake", Type.EmptyTypes) is { } wakes) harmony.Patch(wakes, postfix: new HarmonyMethod(typeof(SleepingRockets), nameof(Woke)));
    }

    private static void Prefix(bool ___fired, out bool __state) => __state = ___fired;

    private static void Postfix(MountedJATO __instance, bool __state)
    {
        if (!__state) Out[__instance] = Time.time + Delay(__instance) + Burns(__instance);
    }

    private static void Woke()
    {
        foreach (KeyValuePair<MountedJATO, float> rocket in Out)
        {
            if (rocket.Key == null) Gone.Add(rocket.Key);
            else if (Time.time >= rocket.Value) PutOut(rocket.Key);
        }
        foreach (MountedJATO rocket in Gone) Out.Remove(rocket);
        Gone.Clear();
    }

    private static void PutOut(MountedJATO rocket)
    {
        // Not the smoke that is left of one that went out as it should.
        foreach (ParticleSystem fire in Fires(rocket))
            if (fire != null && fire.isEmitting) fire.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        AudioSource sound = Sound(rocket);
        if (sound == null || !sound.enabled) return;
        sound.Stop();
        sound.enabled = false;
    }
}
