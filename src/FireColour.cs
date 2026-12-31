using System.Collections.Generic;
using UnityEngine;

namespace EffectsPlus;

/// <summary>The game's fire is a deep red that the camera's bloom spreads. This gives it another colour, about as large and as bright.</summary>
internal static class FireColour
{
    private static readonly int Emission = Shader.PropertyToID("_EmissionColor");
    // Smoke has some too, but only fire has this much.
    private const float Shining = 5f;
    private static readonly Dictionary<(Material, Color), Material> Made = new();

    /// <summary>Red to crimson, and not amber, blue or purple.</summary>
    internal static bool IsRed(Color colour) => colour.g < colour.r * 0.4f && colour.b < colour.r * 0.6f;

    internal static bool IsRed(Renderer drawn) =>
        drawn.sharedMaterial != null && drawn.sharedMaterial.HasProperty(Emission) && IsRed(drawn.sharedMaterial.GetColor(Emission));

    /// <summary>The colour that this fire shines in, or null for what does not shine.</summary>
    internal static Color? Of(Renderer drawn)
    {
        Material fire = drawn.sharedMaterial;
        if (fire == null || !fire.HasProperty(Emission)) return null;
        Color shines = fire.GetColor(Emission);
        return shines.maxColorComponent < Shining ? null : (shines / shines.maxColorComponent).gamma;
    }

    internal static void Set(Renderer drawn, Color colour)
    {
        Material stock = drawn.sharedMaterial;
        if (stock == null || Made.ContainsValue(stock) || !stock.HasProperty(Emission)) return;
        float bright = stock.GetColor(Emission).maxColorComponent;
        if (bright < Shining) return;
        if (!Made.TryGetValue((stock, colour), out Material made))
        {
            Made[(stock, colour)] = made = new Material(stock) { name = "EffectsPlus " + stock.name };
            // The eye takes red for darker, so less of a paler colour looks as large.
            made.SetColor(Emission, new Color(colour.r, colour.g, colour.b) * (bright * 0.85f));
        }
        drawn.sharedMaterial = made;
    }

    internal static void Set(Light light, Color colour)
    {
        if (light.color == colour) return;
        // As bright as it was, but a dark colour gives less light.
        Color full = colour / Mathf.Max(colour.maxColorComponent, 0.01f);
        light.intensity *= Mathf.Min(1f, light.color.linear.grayscale / full.linear.grayscale);
        light.color = colour;
    }
}
