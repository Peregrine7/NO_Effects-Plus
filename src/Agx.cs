using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering.Universal.Internal;

namespace EffectsPlus;

/// <summary>
/// AgX instead of ACES as the look of the whole picture. The game grades with a table of colours that its renderer makes for each camera, so this only changes the shader that makes it.
/// Where the game does not use ACES, that shader does the same as the game's.
/// </summary>
[HarmonyPatch(typeof(ColorGradingLutPass), "Render")]
internal static class Agx
{
    private static readonly int Contrast = Shader.PropertyToID("_AgxContrast");
    private static readonly AccessTools.FieldRef<ColorGradingLutPass, Material> Maker = AccessTools.FieldRefAccess<ColorGradingLutPass, Material>("m_LutBuilderHdr");
    private static Shader _game, _ours;

    [HarmonyPrefix]
    private static void Before(ColorGradingLutPass __instance) => Plugin.Run("AgX", () => Choose(Maker(__instance)));

    private static void Choose(Material maker)
    {
        // Night vision goes by the game's. An HDR screen needs what ours leaves out.
        bool on = Plugin.On(Plugin.AgxLook) && !NightVision() && !HDROutputSettings.main.active;
        if (maker == null || !on && maker.shader != _ours) return;
        if (on)
        {
            if (_ours == null) _ours = ModShaders.Material("AgxLut").shader;
            if (maker.shader != _ours)
            {
                _game = maker.shader;
                maker.shader = _ours;
            }
            maker.SetFloat(Contrast, Plugin.AgxContrast.Value);
        }
        else if (_game != null) maker.shader = _game;
    }

    // It puts its own look over the picture in place of the level's.
    private static bool NightVision()
    {
        LevelInfo level = NetworkSceneSingleton<LevelInfo>.i;
        return level != null && level.PostProcessing != null && !level.PostProcessing.enabled;
    }
}
