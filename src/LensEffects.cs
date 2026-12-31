using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace EffectsPlus;

/// <summary>The game's own dirt on the lens, and the glare of the sun and of large explosions.</summary>
internal static class LensEffects
{
    private struct Had
    {
        internal bool Hides;
        internal float Radius;
        internal uint Looks;
        internal TextureCurve Left;
    }

    // What the game had, to put back.
    private static readonly Dictionary<LensFlareComponentSRP, Had> Glares = new();
    private static readonly Dictionary<Bloom, (float Was, float Set)> Dirt = new();
    // Of a fireball on the ground half is always hidden, which should not dim it.
    private static TextureCurve _most;
    private static bool _on;

    /// <summary>For when the setting changes while there are some.</summary>
    internal static void Poll()
    {
        bool on = Plugin.On(Plugin.BetterLens);
        if (on == _on) return;
        _on = on;
        var gone = new List<LensFlareComponentSRP>();
        foreach (LensFlareComponentSRP glare in Glares.Keys)
            if (glare == null) gone.Add(glare);
            else Choose(glare);
        foreach (LensFlareComponentSRP glare in gone) Glares.Remove(glare);
    }

    private static void Choose(LensFlareComponentSRP glare)
    {
        Had had = Glares[glare];
        bool sun = glare.TryGetComponent(out Light light) && light.type == LightType.Directional;
        // The game looks at one point of the sun, so its glare goes on and off at once. Twice its size fades.
        glare.occlusionRadius = _on && sun ? 2f : had.Radius;
        glare.sampleCount = _on ? 32u : had.Looks;
        // That of large explosions shows through mountains in the game.
        glare.useOcclusion = _on || had.Hides;
        glare.occlusionRemapCurve = _on && !sun ? _most ??= new TextureCurve(new[] { new Keyframe(0f, 0f, 2.5f, 2.5f), new Keyframe(0.4f, 1f, 2.5f, 0f), new Keyframe(1f, 1f, 0f, 0f) }, 1f, false, new Vector2(0f, 1f)) : had.Left;
    }

    [HarmonyPatch(typeof(LensFlareComponentSRP), "OnEnable")]
    private static class Starts
    {
        private static void Postfix(LensFlareComponentSRP __instance) => Plugin.Run("glare", () =>
        {
            if (!Glares.ContainsKey(__instance))
                Glares[__instance] = new Had { Hides = __instance.useOcclusion, Radius = __instance.occlusionRadius, Looks = __instance.sampleCount, Left = __instance.occlusionRemapCurve };
            _on = Plugin.On(Plugin.BetterLens);
            Choose(__instance);
        });
    }

    [HarmonyPatch]
    private static class Drawn
    {
        private static MethodBase TargetMethod() => AccessTools.Method(typeof(UniversalRenderPipeline), "UpdateVolumeFramework");

        // It has just worked out the look of this camera's picture.
        private static void Postfix() => Plugin.Run("lens dirt", () =>
        {
            Bloom bloom = VolumeManager.instance.stack?.GetComponent<Bloom>();
            if (bloom == null) return;
            float now = bloom.dirtIntensity.value;
            // Some cameras keep theirs from the frame before, with ours in it.
            if (Dirt.TryGetValue(bloom, out (float Was, float Set) last) && now == last.Set) now = last.Was;
            float much = !Plugin.On(Plugin.BetterLens) ? 1f : CameraStateManager.cameraMode == CameraMode.cockpit ? Plugin.LensDirtCockpit.Value : Plugin.LensDirtOutside.Value;
            Dirt[bloom] = (now, now * much);
            bloom.dirtIntensity.value = now * much;
        });
    }
}
