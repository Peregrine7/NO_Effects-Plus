using System;
using System.IO;
using UnityEngine;

namespace EffectsPlus;

/// <summary>Gives the shaders <see cref="MieTable"/>, for clouds, haze and the sky.</summary>
internal static class RealMie
{
    private static readonly int Phases = Shader.PropertyToID("_AirPhases"), Used = Shader.PropertyToID("_AirMie");
    private static Texture2D _map;
    private static bool _failed;

    /// <summary>Whether it is on and there. Also tells the shaders.</summary>
    internal static bool On()
    {
        bool on = Plugin.On(Plugin.RealisticSky) && Plugin.RealMieScattering.Value && !_failed;
        if (on && _map == null)
        {
            try
            {
                using Stream file = typeof(RealMie).Assembly.GetManifestResourceStream("EffectsPlus.mie.bytes") ?? throw new InvalidOperationException("the table is not in the mod");
                MieTable.Load(file);
                _map = new Texture2D(MieTable.Angles, MieTable.Rows, TextureFormat.RGBAHalf, false, true) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                _map.LoadRawTextureData(MieTable.Phases);
                _map.Apply(false, true);
                Shader.SetGlobalTexture(Phases, _map);
            }
            catch (Exception ex)
            {
                on = false;
                _failed = true;
                Plugin.Logger.LogWarning("RealMieScattering does nothing. " + ex);
            }
        }
        Shader.SetGlobalFloat(Used, on ? 1f : 0f);
        return on;
    }
}
