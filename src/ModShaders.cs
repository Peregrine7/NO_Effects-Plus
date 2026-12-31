using System;
using System.IO;
using UnityEngine;

namespace EffectsPlus;

/// <summary>The mod's own shaders, built into it by scripts/build-shaders.ps1.</summary>
internal static class ModShaders
{
    private static Shader[] _all;

    /// <summary>A material with the shader of this name. Throws if it cannot be had here.</summary>
    internal static Material Material(string name)
    {
        _all ??= Load();
        Shader shader = Array.Find(_all, s => s.name == "Hidden/EffectsPlus/" + name);
        if (shader == null || !shader.isSupported) throw new InvalidOperationException($"the shader {name} does not run here");
        return new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
    }

    private static Shader[] Load()
    {
        using Stream file = typeof(ModShaders).Assembly.GetManifestResourceStream("EffectsPlus.shaders.bundle");
        if (file == null) throw new InvalidOperationException("the shaders are not in the mod");
        var bytes = new byte[file.Length];
        for (int at = 0, read; at < bytes.Length; at += read)
            if ((read = file.Read(bytes, at, bytes.Length - at)) == 0) throw new EndOfStreamException();
        AssetBundle bundle = AssetBundle.LoadFromMemory(bytes);
        if (bundle == null) throw new InvalidOperationException("the game cannot read the shaders");
        Shader[] all = bundle.LoadAllAssets<Shader>();
        bundle.Unload(false);
        return all;
    }
}
