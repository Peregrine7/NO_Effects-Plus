using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace EffectsPlus;

/// <summary>
/// How far from the camera the game's own shadows reach. The game sets this back to about 2 km each time the chase or orbit view starts or ends,
/// and the shots of Nuclear Replay to 2 to 8 km in every frame. So this is looked at last, right before the cameras draw.
/// </summary>
internal static class ShadowDistance
{
    // What the game has by default. Its splits are shares of this.
    private const float Usual = 2000f;

    // What this mod has set, or 0, and what the game had last.
    private static float _set, _game;
    private static bool _on, _failed;

    /// <summary>
    /// How wide the picture of the shadows has to be for the third split to be as fine as the game's, which ends at its usual distance. Coarser ones are not only
    /// blurred: the renderer also moves shadows by 2.5 of their dots, so small ones go missing. 0 with the game's shadows off.
    /// </summary>
    /// <param name="quality">The game's setting, from 1 for 512 to 4 for 4096.</param>
    /// <param name="third">Where that split ends, in metres.</param>
    internal static int Dots(int quality, float third) => quality <= 0 ? 0 : Mathf.Min((256 << quality) * Mathf.NextPowerOfTwo(Mathf.CeilToInt(third / Usual - 0.01f)), 8192);

    internal static void Poll()
    {
        int wanted = Plugin.On(Plugin.TerrainShadows) ? Plugin.ShadowDistance.Value : 0;
        if (_failed || wanted <= 0 && _set == 0f) return;
        if (GraphicsSettings.currentRenderPipeline is not UniversalRenderPipelineAsset asset || PlayerSettings.graphics is not { } graphics) return;
        try
        {
            bool ours = asset.shadowDistance == _set;
            if (!ours) _game = asset.shadowDistance;
            if (wanted <= 0)
            {
                // Once, and again when Nuclear Replay puts back what it had found at the start of its shots.
                if (!_on && !ours) return;
                _on = false;
                // For its cascades. The view may have a distance of its own.
                graphics.SetShadowDistance(graphics.ShadowDistance);
                asset.shadowDistance = _game;
                GraphicsHelper.SetShadowQuality(graphics.ShadowQuality);
                return;
            }
            // The half tells it from any that the game sets.
            float far = Mathf.Max(wanted, 1000f) + 0.5f;
            _on = true;
            Vector2 near = graphics.Settings.cascade3Split * Usual;
            float third = Mathf.Sqrt(near.y * far);
            int dots = Dots(graphics.ShadowQuality, third);
            if (dots > 0 && asset.mainLightShadowmapResolution != dots) asset.mainLightShadowmapResolution = dots;
            if (asset.shadowDistance == far) return;
            // The nearest two end where the game's do, so shadows there stay as sharp. The other two share the rest evenly, by how many times further each reaches.
            // It has three by default, but in a picture with room for four.
            asset.shadowCascadeCount = 4;
            asset.cascade4Split = new Vector3(near.x, near.y, third) / far;
            asset.shadowDistance = _set = far;
        }
        catch (Exception ex)
        {
            _failed = true;
            Plugin.Logger.LogWarning("The game's own shadow distance stays. " + ex);
        }
    }
}
