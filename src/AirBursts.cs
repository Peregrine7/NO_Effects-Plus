using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Pool;

namespace EffectsPlus;

/// <summary>
/// Shells that burst in the air leave puffs of 6 to 25 m for up to 25 seconds, and guns fire many. They hang still, so the light on
/// them is only worked out at their corners.
/// </summary>
[HarmonyPatch]
internal static class AirBursts
{
    private static readonly int Plain = Shader.PropertyToID("_EffectsPlusPlain");
    private static MaterialPropertyBlock _block;
    private static bool _failed;

    // The game makes each once, and then uses it again and again.
    private static MethodBase TargetMethod() => AccessTools.Constructor(AccessTools.Inner(typeof(ParticleEffectManager), "PrefabEffect"),
        new[] { typeof(GameObject), typeof(IObjectPool<>).MakeGenericType(AccessTools.Inner(typeof(ParticleEffectManager), "PrefabEffect")) });

    private static void Postfix(GameObject ___gameObject, ParticleSystem[] ___systems)
    {
        if (_failed || ___gameObject == null || !___gameObject.name.StartsWith("airburst", StringComparison.Ordinal)) return;
        try
        {
            _block ??= new MaterialPropertyBlock();
            _block.SetFloat(Plain, 1f);
            foreach (ParticleSystem system in ___systems)
                if (system.TryGetComponent(out ParticleSystemRenderer drawn) && drawn.sharedMaterial != null && drawn.sharedMaterial.name.IndexOf("smoke", StringComparison.Ordinal) >= 0) drawn.SetPropertyBlock(_block);
        }
        catch (Exception ex)
        {
            _failed = true;
            Plugin.Logger.LogWarning("The smoke of air bursts is drawn like all other smoke. " + ex);
        }
    }
}
