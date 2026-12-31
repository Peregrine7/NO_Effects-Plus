using System;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using EffectsPlus;

// Run with: dotnet run --project tests/LookPresets.Tests
internal static class Program
{
    private static void Main()
    {
        string root = Path.Combine(Path.GetTempPath(), "LookPresets" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            // BepInEx reads its own settings from there before anything else.
            typeof(Paths).GetProperty("BepInExConfigPath").GetSetMethod(true).Invoke(null, new object[] { Path.Combine(root, "BepInEx.cfg") });
            Run(root);
            Whole(root);
            Console.WriteLine("All passed");
        }
        finally { Directory.Delete(root, true); }
    }

    private static void Run(string root)
    {
        var config = new ConfigFile(Path.Combine(root, "a.cfg"), true);
        ConfigEntry<float> haze = config.Bind("Haze", "HazeAmount", 1f, new ConfigDescription("", new AcceptableValueRange<float>(0.1f, 4f))), mie = config.Bind("Sky and sunlight", "MieAmount", 1f), other = config.Bind("Film look", "AgXContrast", 1.35f);
        ConfigEntry<bool> on = config.Bind("Haze", "HazeShadows", true);
        string folder = Path.Combine(root, "presets");
        var presets = LookPresets.OfSky(config, folder);
        Is(presets.Names().Length == 0, "none without a folder");

        (haze.Value, mie.Value) = (2.5f, 0.3f);
        presets.Save("Foggy dawn");
        (haze.Value, mie.Value, other.Value, on.Value) = (0.5f, 3f, 2f, false);
        presets.Load("Foggy dawn");
        Is(haze.Value == 2.5f && mie.Value == 0.3f, "sliders come back");
        Is(other.Value == 2f && !on.Value, "switches and other sections stay");
        Is(config.SaveOnConfigSet && File.ReadAllText(config.ConfigFilePath).Contains("HazeAmount = 2.5"), "written to the settings");

        Is(presets.Names().SequenceEqual(new[] { LookPresets.Before, "Foggy dawn" }), "the unsaved look is kept");
        presets.Load(LookPresets.Before);
        Is(haze.Value == 0.5f && mie.Value == 3f, "and comes back");
        presets.Save("Clear");
        presets.Load("Foggy dawn");
        presets.Load("Clear");
        Is(File.ReadAllText(Path.Combine(folder, LookPresets.Before + ".txt")).Contains("0.5"), "a saved look does not take its place");

        File.WriteAllText(Path.Combine(folder, "Shared.txt"), "HazeAmount = 99\nnonsense\nNoSuchSetting = 1");
        presets.Load("Shared");
        Is(haze.Value == 4f && mie.Value == 1f, "out of range is limited, missing is the default");

        ConfigEntry<float> blue = config.Bind("Haze", "HazeBlue", 1f);
        presets.Load("Foggy dawn");
        Is(blue.Value == 0.5f, "a preset from before HazeBlue keeps how it looked");

        Is(LookPresets.Clean(" ..\\a/b:c. ") == "abc" && LookPresets.Clean(null) == "" && LookPresets.Clean("..") == "", "names cannot leave the folder");
        presets.Delete("Shared");
        Is(!presets.Names().Contains("Shared"), "deleted");
    }

    private enum Grid { High, Medium }

    private static void Whole(string root)
    {
        var config = new ConfigFile(Path.Combine(root, "b.cfg"), true);
        ConfigEntry<bool> mod = config.Bind("Effects Plus", "Enabled", true), shows = config.Bind("Menu", "ShowContrails", false), agx = config.Bind("Film look", "AgX", true);
        ConfigEntry<int> shadows = config.Bind("Shadows on terrain", "ShadowDistance", 0);
        ConfigEntry<Grid> grid = config.Bind("Shadows on smoke", "TerrainShadowGrid", Grid.High);
        ConfigEntry<float> newer = config.Bind("Haze", "NotInThePreset", 0.5f);
        config.Bind("Effects Plus", "WholeModPresets", "");
        const string pick = "Author's Pick";
        LookPresets all = LookPresets.OfAll(config, Path.Combine(root, "whole"));
        Is(all.Names().SequenceEqual(new[] { pick, "Defaults" }) && all.Own(pick) && !all.Own("Mine"), "two come with the mod");
        (mod.Value, shows.Value, newer.Value) = (false, true, 0.9f);
        all.Load(pick);
        Is(shadows.Value == 50000 && grid.Value == Grid.Medium && !agx.Value && newer.Value == 0.5f, "all kinds of settings, and the default for what it lacks");
        Is(!mod.Value && shows.Value, "not whether the mod is on, nor the menu");
        all.Load("Defaults");
        Is(shadows.Value == 0 && grid.Value == Grid.High && agx.Value, "the defaults");
        all.Load(LookPresets.Before);
        Is(newer.Value == 0.9f && shadows.Value == 0, "what was there first is kept, as the others come with the mod");
    }

    private static void Is(bool good, string what)
    {
        if (!good) throw new Exception("Failed: " + what);
    }
}
