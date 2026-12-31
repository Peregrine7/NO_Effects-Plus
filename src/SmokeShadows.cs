using System;
using UnityEngine;

namespace EffectsPlus;

/// <summary>
/// The game's smoke gets no shadows of terrain, and its shader has no such version that also has soft edges. So the
/// smoke's materials get a shader that is as good as the same but for the shadows, and the game's back when it is off.
/// </summary>
internal static class SmokeShadows
{
    private const string NoShadows = "_RECEIVE_SHADOWS_OFF", Soft = "_SOFTPARTICLES_ON", Clear = "_SURFACE_TYPE_TRANSPARENT";

    // What the mod's shader leaves out, as none of the game's smoke has it.
    private static readonly string[] Others = { "_FLIPBOOKBLENDING_ON", "_DISTORTION_ON", "_METALLICSPECGLOSSMAP", "_ALPHATEST_ON", "_ALPHAPREMULTIPLY_ON",
        "_ALPHAMODULATE_ON", "_COLOROVERLAY_ON", "_COLORCOLOR_ON", "_COLORADDSUBDIFF_ON" };

    private static readonly int Trail = Shader.PropertyToID("_EffectsPlusTrail"), Glow = Shader.PropertyToID("_EffectsPlusTrailGlow"), Lamps = Shader.PropertyToID("_EffectsPlusSmokeLamps");
    private static Shader _game, _shadowed;
    private static MapSettings _doneIn;
    private static int _jumps;
    private static bool _on, _failed;

    /// <summary>Follows the setting at once, and looks again in each mission.</summary>
    internal static void Poll()
    {
        Shader.SetGlobalFloat(Glow, Plugin.On(Plugin.CustomMissileExhausts) && MissileExhausts.VanillaTrails.Value ? 1f : 0f);
        Shader.SetGlobalFloat(Lamps, Plugin.SmokeLamps.Value);
        bool on = Plugin.On(Plugin.SmokeShadows) && !_failed;
        // Some smoke comes with the map.
        LevelInfo level = NetworkSceneSingleton<LevelInfo>.i;
        MapSettings map = level == null ? null : level.LoadedMapSettings;
        if (on == _on && (!on || _doneIn == map && _jumps == TerrainShade.Jumps) || on && map == null) return;
        _on = on;
        _doneIn = map;
        // And looks again when the time is changed.
        _jumps = TerrainShade.Jumps;
        try
        {
            Set(on);
        }
        catch (Exception ex)
        {
            _failed = true;
            Plugin.Logger.LogWarning("The game's smoke stays without shadows. " + ex);
        }
    }

    internal static void Set(bool on)
    {
        if (on && _shadowed == null) _shadowed = ModShaders.Material("Smoke").shader;
        if (!on && _game == null) return;
        int count = 0;
        foreach (Material smoke in Resources.FindObjectsOfTypeAll<Material>())
        {
            // Copies made in the meantime have the mod's shader too.
            if (on ? !IsSmoke(smoke) : smoke.shader != _shadowed) continue;
            int queue = smoke.renderQueue;
            if (on) _game = smoke.shader;
            smoke.shader = on ? _shadowed : _game;
            if (on) smoke.SetFloat(Trail, smoke.name.Contains("smokeRibbon") ? 1f : 0f);
            if (!on)
            {
                smoke.EnableKeyword(NoShadows);
                smoke.EnableKeyword(Soft);
                smoke.EnableKeyword(Clear);
            }
            smoke.renderQueue = queue;
            count++;
        }
        if (count > 0) Plugin.Logger.LogInfo($"Shadows on smoke {(on ? "on" : "off")}: {count} materials.");
    }

    private static bool IsSmoke(Material material) =>
        material.shader != null && material.shader.name.EndsWith("Particles/Lit", StringComparison.Ordinal) && material.IsKeywordEnabled(NoShadows)
        && material.IsKeywordEnabled(Soft) && material.IsKeywordEnabled(Clear) && !Array.Exists(Others, material.IsKeywordEnabled);
}
