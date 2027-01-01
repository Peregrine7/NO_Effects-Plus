using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;

namespace EffectsPlus;

/// <summary>Where the looks of all missiles come from. The four in the middle are in the order of MotorPreset.</summary>
public enum ExhaustLibrary
{
    /// <summary>For each missile one of the four below, by what it costs.</summary>
    Selected,
    /// <summary>As Selected, but without the looks that no real missile has.</summary>
    Authentic,
    ServiceIssue,
    PriceTag,
    ColdWar,
    SpaceProgram,
    /// <summary>By the settings for each type of missile.</summary>
    Custom
}

/// <summary>Where the looks of one type of missile come from. The first four are in the order of MotorPreset.</summary>
public enum TypeExhaust
{
    ServiceIssue,
    PriceTag,
    ColdWar,
    SpaceProgram,
    /// <summary>By the settings for each missile of the type.</summary>
    Custom
}

/// <summary>As MotorPreset and in its order, for the missiles that also have a look of their own.</summary>
public enum AgmExhaust
{
    ServiceIssue,
    PriceTag,
    ColdWar,
    SpaceProgram,
    /// <summary>Gold fire and a shower of sparks.</summary>
    Sparky
}

/// <summary>Which look each missile gets by the settings, and which of these settings the menu shows.</summary>
internal static class MissileExhausts
{
    private sealed class Missile
    {
        internal string Prefab, Name;
        /// <summary>In the library Selected: cheap ones burn dirty and the expensive ones clean, or for show.</summary>
        internal MotorPreset Selected;
        /// <summary>Whether it has the sparky look as well.</summary>
        internal bool Sparky;
        /// <summary>By its own setting.</summary>
        internal Func<MotorClass, MotorLook> Own;
    }

    private sealed class Type
    {
        internal MotorClass Class;
        internal string Name;
        internal Missile[] Missiles;
        /// <summary>Null for a type of one missile: that one's own setting is all it takes.</summary>
        internal ConfigEntry<TypeExhaust> Exhaust;
    }

    private const string Section = "Rockets and missiles";

    // By the names of the game's prefabs. Without the MLRS rocket, which looks the same in all libraries.
    private static readonly Type[] Types =
    {
        Of(MotorClass.SmallRocket, "Small rocket", ("Rocket1", "AGR-18 Lynchpin", MotorPreset.PriceTag)),
        Of(MotorClass.LargeRocket, "Large rocket", ("Rocket2", "AGR-24 Kingpin", MotorPreset.PriceTag)),
        Of(MotorClass.SmallAgm, "Small AGMs",
            ("Missile_G2G", "AT-145", MotorPreset.ServiceIssue), ("AGM1", "AGM-48", MotorPreset.ServiceIssue), ("AGM_scanner1", "Eyeball Mk.II", MotorPreset.ServiceIssue), ("AGM2", "ATP-1", MotorPreset.PriceTag)),
        Of(MotorClass.HeavyAgm, "Heavy AGM", ("AGM_heavy", "AGM-68", MotorPreset.SpaceProgram)),
        Of(MotorClass.HeatSeeker, "Heat seekers", ("SAM_IR1", "IRM-S1", MotorPreset.ColdWar), ("AAM3", "IRM-S2", MotorPreset.ServiceIssue), ("AAM1", "MMR-S3", MotorPreset.SpaceProgram)),
        Of(MotorClass.RadarAirToAir, "Radar air-to-air", ("AAM2", "AAM-29 Scythe", MotorPreset.PriceTag), ("ARH1", "NL-98", MotorPreset.SpaceProgram)),
        Of(MotorClass.RadarHunter, "Radar hunters and short SAM", ("SAM_Radar1", "RAM-45", MotorPreset.ColdWar), ("ARM2", "ARAD-45", MotorPreset.ServiceIssue), ("ARM1", "ARAD-116", MotorPreset.SpaceProgram)),
        // Both Piledrivers alike, so that the look does not tell which one is nuclear.
        Of(MotorClass.Ballistic, "Ballistic missiles",
            ("AShM3", "Tusko-B (HE)", MotorPreset.ServiceIssue), ("ballisticMissile1", "Piledriver TBM (HE)", MotorPreset.SpaceProgram), ("ballisticMissile1_tacNuke", "Piledriver TBM (20kt)", MotorPreset.SpaceProgram)),
        Of(MotorClass.HeavyMotor, "Heavy motors", ("SAM_Radar2", "StratoLance R9", MotorPreset.ServiceIssue), ("AIR-2_Genie", "AIR-2 Genie", MotorPreset.ColdWar)),
        // The rocket stage only.
        Of(MotorClass.ShipBooster, "Ship launch boosters", ("AShM2", "AGM-99 booster", MotorPreset.PriceTag), ("AShM1", "AShM-300 booster", MotorPreset.ServiceIssue))
    };

    private static ConfigEntry<bool> _on;
    private static ConfigEntry<ExhaustLibrary> _library;
    private static ConfigEntry<bool> _manpadsFlareSmoke;
    internal static ConfigEntry<bool> VanillaTrails;
    internal static ConfigEntry<float> SmokeSpeed;

    private static Type Of(MotorClass its, string name, params (string Prefab, string Name, MotorPreset Selected)[] missiles) =>
        new() { Class = its, Name = name, Missiles = missiles.Select(each => new Missile { Prefab = each.Prefab, Name = each.Name, Selected = each.Selected, Sparky = each.Prefab is "AGM1" or "AGM_heavy" }).ToArray() };

    /// <param name="betterFlares">Whether that mod is there.</param>
    /// <returns>Whether missiles get the mod's exhausts.</returns>
    internal static ConfigEntry<bool> Bind(ConfigFile config, bool betterFlares)
    {
        bool on() => SettingsMenu.Open(_on);
        void Own(Missile missile, string key, string shown, string text, Func<bool> shows)
        {
            if (missile.Sparky)
            {
                ConfigEntry<AgmExhaust> its = Row(key, shown, (AgmExhaust)missile.Selected, text + " Sparky: gold fire and a shower of sparks.", shows);
                missile.Own = type => its.Value == AgmExhaust.Sparky ? MotorLook.Sparky(type) : MotorLook.In((MotorPreset)its.Value, type);
                return;
            }
            ConfigEntry<MotorPreset> own = Row(key, shown, key switch { "Small rocket" => MotorPreset.ColdWar, "Tusko-B (HE)" => MotorPreset.SpaceProgram, _ => missile.Selected }, text, shows);
            missile.Own = type => MotorLook.In(own.Value, type);
        }
        bool custom() => on() && _library.Value == ExhaustLibrary.Custom;
        ConfigEntry<T> Row<T>(string key, string shown, T value, string text, Func<bool> shows, string top = null) => SettingsMenu.Bind(config, Section, key, value, text, shows, shown, top);

        _on = Row("CustomMissileExhausts", "Custom Missile Exhausts", true,
            "Rockets and missiles have detailed flames, sparks and smoke that suit their motors, instead of the game's red fire. Their flame lights the start of the smoke. "
            + "The Scimitar and jet engines always keep the game's own look. Missiles of other mods keep their own flames, and only get the smoke trail and the glow after burnout. Looks only. Applies to what is fired after a change.", () => Plugin.Enabled.Value, top: SettingsMenu.Motors);
        VanillaTrails = Row("VanillaTrails", "Vanilla Smoke Trails", false,
            "With CustomMissileExhausts: missiles keep the flames, light and sparks of the library, but leave smoke as big, thick and white as the game's own, so that it stands out as much. All smoke trails also glow at dusk and in shade again, as in the game. "
            + "Applies to what is fired after a change.", on);
        SmokeSpeed = SettingsMenu.Bind(config, Section, "ExhaustSmokeSpeed", 100f,
            "With CustomMissileExhausts: how fast motors blow their smoke backwards, in m/s, both the puffs at the nozzle and the trail. The air soon stops it. With 0 it stays where the missile left it. "
            + "The trail does not do it with VanillaTrails. The trail changes at once, the puffs with what is fired after a change.", on, "Exhaust Smoke Speed", range: new AcceptableValueRange<float>(0f, 200f));
        if (betterFlares)
            _manpadsFlareSmoke = Row("ManpadsFlareSmoke", "Better Flares Smoke on MANPADS", true,
                "With CustomMissileExhausts and the mod Better Flares: an IRM-S1 fired by the MANPADS emplacement leaves the simulated smoke that the flares of that mod do, which aircraft stir as they fly through it, instead of its trail. Those of aircraft, vehicles and ships don't. "
                + "It lasts and is as thick as that mod's Duration and Thickness say, and does not take the color of the library. Goes before VanillaTrails. Applies to what is fired after a change.", on);
        Plugin.SparkMultiplier = SettingsMenu.Bind(config, Section, "SparkMultiplier", 1,
            "With CustomMissileExhausts: 1, 2 or 4 times as many sparks from motors. Motors whose look has no sparks still throw none. Does not change the embers of ballistic missiles that come back down. Applies to what is fired after a change.",
            on, "Motor Spark Multiplier", range: new AcceptableValueList<int>(1, 2, 4));
        Plugin.SparkMinPixels = SettingsMenu.Bind(config, Section, "SparkMinPixels", 1f,
            "With CustomMissileExhausts: motor sparks are never drawn thinner than this many pixels. With 0 they have their real size, so they get thinner than a pixel and vanish further away, except for one in ten, which stay just wide enough to see up to 3 km. With 1 or more they stay visible from afar. Applies at once.",
            on, "Motor Spark Minimum Pixels", range: new AcceptableValueRange<float>(0f, 3f));
        Plugin.NozzleGlowTime = SettingsMenu.Bind(config, Section, "NozzleGlowTime", 1.55f,
            "With CustomMissileExhausts: how long nozzles glow after the motor has burnt out, times what suits the missile: 4 s for the smallest rocket, 9 s for the largest, and minutes for ballistic missiles, which still glow faintly as they come back down. With 0 they do not. Only shows from some 200 m away. Applies at once.",
            on, "Nozzle Glow Time", range: new AcceptableValueRange<float>(0f, 3f));
        Plugin.SmokeAfterTime = SettingsMenu.Bind(config, Section, "SmokeAfterTime", 1f,
            "With CustomMissileExhausts: how long missiles go on leaving smoke after the motor has burnt out, as thick as before until it sputters and stops in the last third, times what suits the missile: a few seconds longer than the nozzle glows, and none for ballistic missiles. With 0 the smoke ends with the motor. Not with VanillaTrails. Applies to what is fired after a change.",
            on, "Smoke After Burnout Time", range: new AcceptableValueRange<float>(0f, 3f));
        _library = Row("ExhaustLibrary", "Library", ExhaustLibrary.Authentic,
            "With CustomMissileExhausts: how motors burn. Selected: a mix of the four libraries by what each missile costs, dirty for cheap ones, and clean or showy for expensive ones. "
            + "Authentic: the same mix without the looks that no real missile has: Piledrivers burn gold with thick pale smoke, and what looks like a launch rocket or burns violet looks like a real motor. The AGM-48 and AGM-68 burn gold with a shower of sparks. "
            + "ServiceIssue: closest to the real motors. PriceTag: cheap types burn orange and dirty, expensive ones pale and clean. ColdWar: amber flames and thick smoke, black on the big missiles. "
            + "SpaceProgram: like launch rockets. Custom: choose for each type of missile, in the settings that then show below. "
            + "The AGR-24 Kingpin burns as the Lynchpin does, only larger. The MLRS rocket looks the same in all. Applies to what is fired after a change.", on);
        foreach (Type type in Types)
        {
            if (type.Missiles.Length == 1)
            {
                Missile only = type.Missiles[0];
                Own(only, type.Name, $"{type.Name} ({only.Name})", $"With ExhaustLibrary Custom: the library that the {only.Name} takes its look from.", custom);
                continue;
            }
            type.Exhaust = Row(type.Name, type.Name, type.Class switch { MotorClass.SmallAgm => TypeExhaust.ColdWar, MotorClass.Ballistic => TypeExhaust.Custom, _ => TypeExhaust.ServiceIssue },
                $"With ExhaustLibrary Custom: the library that these take their look from: {string.Join(", ", type.Missiles.Select(each => each.Name))}. Custom: choose for each of them, in the settings that then show below.", custom);
            foreach (Missile missile in type.Missiles)
                Own(missile, missile.Name, "      - " + missile.Name, $"With {type.Name} on Custom: the library that the {missile.Name} takes its look from.",
                    () => custom() && type.Exhaust.Value == TypeExhaust.Custom);
        }
        return _on;
    }

    /// <param name="prefab">Of the missile, and null if it has none.</param>
    /// <returns>The MLRS rocket's look for that, and for what this mod does not know.</returns>
    internal static MotorLook Look(string prefab)
    {
        foreach (Type type in Types)
            foreach (Missile missile in type.Missiles)
                if (missile.Prefab == prefab) return Look(type, missile);
        return MotorLook.BigRocket;
    }

    /// <summary>For how many seconds its nozzle glows and its smoke goes on once the motor has burnt out: longer for more metal.</summary>
    /// <param name="prefab">Of the missile. What this mod does not know cools as the MLRS rocket does.</param>
    internal static (float Glows, float Smokes) After(string prefab) => After(Types.FirstOrDefault(type => type.Missiles.Any(missile => missile.Prefab == prefab))?.Class);

    /// <summary>A ballistic missile still glows a little some 200 s later, as it comes back down.</summary>
    internal static (float Glows, float Smokes) After(MotorClass? its) => its switch
    {
        MotorClass.SmallRocket => (4f, 6f),
        MotorClass.LargeRocket => (6f, 9f),
        MotorClass.SmallAgm or MotorClass.HeatSeeker => (5f, 7f),
        MotorClass.RadarAirToAir => (7f, 10f),
        MotorClass.HeavyMotor => (9f, 13f),
        MotorClass.Ballistic => (400f, 0f),
        _ => (8f, 11f)
    };

    /// <summary>Whether another mod brought it: none of the game's has this name.</summary>
    internal static bool IsModded(string prefab) => prefab != "Rocket_MLRS1" && !MotorLook.IsStock(prefab) && !Types.Any(type => type.Missiles.Any(missile => missile.Prefab == prefab));

    internal static bool IsBallistic(string prefab) => Types.Any(type => type.Class == MotorClass.Ballistic && type.Missiles.Any(missile => missile.Prefab == prefab));

    /// <summary>Whether Better Flares draws the smoke of a missile that this fired. Aircraft, vehicles and ships fire the same one as the MANPADS, and theirs keep the usual trail.</summary>
    internal static bool FlareSmoke(Unit owner) => _manpadsFlareSmoke is { Value: true } && owner != null && owner.definition != null && owner.definition.jsonKey == "Emplacement1_MANPADS";

    /// <summary>Of the rocket stage that throws a cruise missile off a ship.</summary>
    internal static MotorLook Booster(string prefab)
    {
        Type boosters = Types.First(type => type.Class == MotorClass.ShipBooster);
        return Look(boosters, boosters.Missiles.FirstOrDefault(each => each.Prefab == prefab) ?? boosters.Missiles[0]);
    }

    private static MotorLook Look(Type type, Missile missile) => _library.Value switch
    {
        ExhaustLibrary.Selected => MotorLook.In(missile.Selected, type.Class),
        ExhaustLibrary.Authentic when missile.Sparky => MotorLook.Sparky(type.Class),
        ExhaustLibrary.Authentic when type.Class == MotorClass.Ballistic && missile.Selected == MotorPreset.SpaceProgram => MotorLook.SolidBallistic,
        ExhaustLibrary.Authentic => MotorLook.In((type.Class, missile.Selected) switch
        {
            // Those of launch rockets, and the violet of the radar missiles in PriceTag.
            (_, MotorPreset.SpaceProgram) or (MotorClass.RadarAirToAir, _) => MotorPreset.ServiceIssue,
            _ => missile.Selected
        }, type.Class),
        ExhaustLibrary.Custom => type.Exhaust == null || type.Exhaust.Value == TypeExhaust.Custom ? missile.Own(type.Class) : MotorLook.In((MotorPreset)type.Exhaust.Value, type.Class),
        ExhaustLibrary whole => MotorLook.In((MotorPreset)(whole - ExhaustLibrary.ServiceIssue), type.Class)
    };
}
