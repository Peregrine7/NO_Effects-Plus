using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Configuration;

namespace EffectsPlus;

/// <summary>Settings by name: one small text file for each, to share as well.</summary>
internal sealed class LookPresets
{
    /// <summary>What the look from before a load is kept as, if no preset has it.</summary>
    internal const string Before = "Before last load";
    private static readonly string[] Looks = { "Sky and sunlight", "Haze", "Clouds" };
    // Whether the mod runs, what it measures and what the menu shows are no part of how the game looks.
    private static readonly string[] Never = { "Enabled", "BetterFlares", "MeasureCost" };

    private readonly ConfigFile _config;
    private readonly string _folder;

    private readonly Func<ConfigEntryBase, bool> _covers;
    // In the mod itself, by name.
    private readonly Dictionary<string, string[]> _own = new(StringComparer.OrdinalIgnoreCase);

    private LookPresets(ConfigFile config, string folder, Func<ConfigEntryBase, bool> covers) => (_config, _folder, _covers) = (config, folder, covers);

    /// <summary>Of the sky, haze and clouds. Only sliders, as switches and quality are for the computer and not for the look.</summary>
    internal static LookPresets OfSky(ConfigFile config, string folder) => new(config, folder, e => e.SettingType == typeof(float) && Looks.Contains(e.Definition.Section));

    /// <summary>Of the whole mod.</summary>
    internal static LookPresets OfAll(ConfigFile config, string folder)
    {
        var all = new LookPresets(config, folder, e => e.SettingType != typeof(string) && e.Definition.Section != "Menu" && !Never.Contains(e.Definition.Key));
        using var its = new StreamReader(typeof(LookPresets).Assembly.GetManifestResourceStream("EffectsPlus.AuthorsPick.txt"));
        all._own["Author's Pick"] = its.ReadToEnd().Split('\n');
        all._own["Defaults"] = Array.Empty<string>();
        return all;
    }

    /// <summary>Whether it comes with the mod, and so can't be changed or deleted.</summary>
    internal bool Own(string name) => _own.ContainsKey(name);

    private IEnumerable<ConfigEntryBase> Sliders => _config.Select(e => e.Value).Where(_covers);

    internal string[] Names() => _own.Keys.Concat(Directory.Exists(_folder) ? Directory.GetFiles(_folder, "*.txt").Select(Path.GetFileNameWithoutExtension).Where(n => !Own(n)).OrderBy(n => n, StringComparer.OrdinalIgnoreCase) : Enumerable.Empty<string>()).ToArray();

    /// <summary>The name as a file can have it, or nothing.</summary>
    internal static string Clean(string name) => string.Concat((name ?? "").Split(Path.GetInvalidFileNameChars())).Trim(' ', '.');

    internal void Save(string name)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllLines(At(name), Sliders.Select(s => s.Definition.Key + " = " + s.GetSerializedValue()));
    }

    internal void Load(string name)
    {
        Dictionary<string, string> its = Read(name);
        if (name != Before && !Names().Any(n => Same(Read(n)))) Save(Before);
        // Not a write to the disk for each.
        bool saves = _config.SaveOnConfigSet;
        _config.SaveOnConfigSet = false;
        try
        {
            // One from before a setting was there had it at its default.
            foreach (ConfigEntryBase slider in Sliders.ToArray())
                if (its.TryGetValue(slider.Definition.Key, out string value)) slider.SetSerializedValue(value);
                else slider.BoxedValue = slider.DefaultValue;
        }
        finally
        {
            _config.SaveOnConfigSet = saves;
            _config.Save();
        }
    }

    internal void Delete(string name) => File.Delete(At(name));

    private bool Same(Dictionary<string, string> its) => Sliders.All(s => (its.TryGetValue(s.Definition.Key, out string value) ? value : TomlTypeConverter.ConvertToString(s.DefaultValue, s.SettingType)) == s.GetSerializedValue());

    private Dictionary<string, string> Read(string name)
    {
        var its = new Dictionary<string, string>();
        foreach (string line in _own.TryGetValue(name, out string[] own) ? own : File.ReadAllLines(At(name)))
        {
            int at = line.IndexOf('=');
            if (at > 0) its[line.Substring(0, at).Trim()] = line.Substring(at + 1).Trim();
        }
        // Presets from before this setting were made with haze this blue, and its default is another now.
        if (its.Count > 0 && !its.ContainsKey("HazeBlue")) its["HazeBlue"] = "0.5";
        return its;
    }

    private string At(string name) => Path.Combine(_folder, name + ".txt");
}
