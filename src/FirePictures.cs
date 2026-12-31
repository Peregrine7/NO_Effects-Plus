using UnityEngine;

namespace EffectsPlus;

/// <summary>Materials that show fire and smoke in the shapes of the game's own pictures.</summary>
internal static class FirePictures
{
    private static readonly int Map = Shader.PropertyToID("_BaseMap"), Ragged = Shader.PropertyToID("_Ragged"), Gain = Shader.PropertyToID("_Gain");
    private static Material _burst, _cloud, _ribbon;
    private static int _sheet;

    /// <summary>Of the game's explosions, which are 8 by 8 pictures, or else of the rocket's own fire.</summary>
    internal static Material Burst(Material rocket, out int sheet)
    {
        if (_burst == null)
        {
            Material fireball = Named("fire_billowy");
            _sheet = fireball != null ? 8 : 1;
            _burst = Shaped((fireball != null ? fireball : rocket).GetTexture(Map), 1f, fireball != null ? 1.6f : 2f);
        }
        sheet = _sheet;
        return _burst;
    }

    /// <summary>A ragged cloud, or else the rocket's own smoke.</summary>
    internal static Material Cloud(Material rocket)
    {
        if (_cloud == null) _cloud = Named("smoke_midground_turbulent");
        return _cloud != null ? _cloud : rocket;
    }

    /// <summary>Light on the game's smoke ribbon.</summary>
    internal static Material Ribbon(Material smoke)
    {
        // All of the game's trails have the same picture.
        if (_ribbon == null) _ribbon = Shaped(smoke.GetTexture(Map), 0f, 1.2f);
        return _ribbon;
    }

    private static Material Shaped(Texture picture, float ragged, float gain)
    {
        Material made = ModShaders.Material("Fire");
        made.mainTexture = picture;
        made.SetFloat(Ragged, ragged);
        made.SetFloat(Gain, gain);
        return made;
    }

    internal static Material Named(string name)
    {
        foreach (Material material in Resources.FindObjectsOfTypeAll<Material>())
            if (material.name == name && material.HasProperty(Map) && material.GetTexture(Map) != null) return material;
        return null;
    }
}
