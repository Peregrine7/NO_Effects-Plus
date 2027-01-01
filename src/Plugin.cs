using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace EffectsPlus;

[BepInDependency(Replay.Guid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(BetterFlaresSmoke.Guid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(SleepingRockets.Guid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(SettingsMenu.Menu, BepInDependency.DependencyFlags.SoftDependency)]
[BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
public class Plugin : BaseUnityPlugin
{
    internal static new ManualLogSource Logger;

    public static ConfigEntry<bool> Enabled;
    /// <summary>Null without that mod.</summary>
    public static ConfigEntry<bool> BetterFlares;
    public static ConfigEntry<bool> DetailedFlares;
    public static ConfigEntry<bool> FlareSmokeFromFlame;
    /// <summary>Null without the mod Better Flares.</summary>
    public static ConfigEntry<float> FlareSmokeLight;
    public static ConfigEntry<bool> MotionBlur, CockpitMotionBlur;
    public static ConfigEntry<float> FlightMotionBlur;
    public static ConfigEntry<bool> MeasureCost;
    public static ConfigEntry<int> SmokeLamps;
    public static ConfigEntry<float> MotorSparks;
    public static ConfigEntry<int> SparkMultiplier;
    public static ConfigEntry<float> SparkMinPixels, NozzleGlowTime, SmokeAfterTime;
    public static ConfigEntry<bool> ReentryGlow, ReentryTrail, SpaceBlasts, SpaceHitBigger, SpaceByDay, ExplosionFlashes;
    public static ConfigEntry<float> ReentryTailLength, ReentryMinMach, SpaceBlastSize, ExplosionFlashStrength, ExplosionFlashSize, ExplosionFlashLight;
    public static ConfigEntry<int> SpaceBlastAltitude;
    public static ConfigEntry<SpaceExplosionRules> SpaceBlastChance, SpaceBlastTypes;
    public static ConfigEntry<int> HollowVortexRange;
    public static ConfigEntry<bool> DetailedRockets;
    public static ConfigEntry<bool> CustomMissileExhausts;
    public static ConfigEntry<float> MotorFlameBrightness;
    public static ConfigEntry<bool> HollowVortices;
    public static ConfigEntry<VortexShadowQuality> HollowVortexShadowQuality;
    public static ConfigEntry<bool> CloudShading;
    public static ConfigEntry<bool> CanopyGlass, BetterLens;
    public static ConfigEntry<float> CanopyStrength, CanopyScratches, CanopySmudges, LensDirtCockpit, LensDirtOutside;
    public static ConfigEntry<CloudShadingMethod> CloudShadingMethod;
    public static ConfigEntry<float> CloudShadingStrength, HazeAmount, HazeBlue, HazeAlbedo, HazeShadowStrength, HazeSunColor, ValleyFogAmount;
    public static ConfigEntry<bool> CloudShadowsOnlyDarken;
    public static ConfigEntry<bool> Contrails;
    public static ConfigEntry<int> ContrailAltitude;
    public static ConfigEntry<int> ContrailDuration;
    public static ConfigEntry<bool> TerrainShadows, LessBanding, BandingPrecision, BandingDither;
    public static ConfigEntry<bool> ShowExperimental, RealisticSky, EnvironmentLighting, SunBetweenClouds, PhotoColors, HazeShadows, AgxLook;
    public static ConfigEntry<bool> RealMieScattering;
    public static ConfigEntry<HazeShadowQuality> HazeShadowQuality;
    public static ConfigEntry<float> HazeGlow, HighDust, HighSulfates, PlantHaze;
    public static ConfigEntry<float> AgxContrast;
    public static ConfigEntry<float> RayleighScattering, MieAmount, MieDirection, OzoneAbsorption, SkyBrightness, TimeOfDayVariation;
    public static ConfigEntry<int> ShadowDistance;
    public static ConfigEntry<bool> SmokeShadows;
    public static ConfigEntry<SmokeShadowQuality> SmokeShadowQuality;
    public static ConfigEntry<TerrainShadowGrid> TerrainShadowGrid;
    public static ConfigEntry<bool> FlareSmokeShadows;

    private static readonly HashSet<string> Failed = new();
    private bool _measure;

    private void Awake()
    {
        Logger = base.Logger;
        // First, as the menu has the sections in the order they are made here.
        Enabled = SettingsMenu.Bind(Config,
            "Effects Plus",
            "Enabled",
            true,
            "Turns the whole mod on or off, without changing the settings below. Off: the game looks as it does without this mod. "
            + "Applies at once, except that flares, rockets and missiles already fired keep the look they have.", null, top: SettingsMenu.Whole);
        if (Chainloader.PluginInfos.ContainsKey(BetterFlaresSmoke.Guid))
            BetterFlares = SettingsMenu.Bind(Config,
                "Effects Plus",
                "BetterFlares",
                true,
                "Turns the whole mod Better Flares on or off, with its salvos, and leaves its own settings as they are. Works even while Enabled is off. "
                + "Applies to flares launched after a change.", null, top: SettingsMenu.Motors);
        bool on() => Enabled.Value;
        SettingsMenu.BindDark(Config);
        SettingsMenu.Bind(Config,
            "Effects Plus",
            "WholeModPresets",
            "",
            "Loads all settings of this mod at once, or saves yours under a name. Author's Pick is how the maker of the mod plays, and Defaults is as the mod comes. What you had is kept as Before last load. "
            + "Enabled, BetterFlares and what this menu shows stay as they are. Only works in the settings menu, so there is nothing to set here. Yours are files in BepInEx/config/EffectsPlus presets/Whole mod.",
            on, "Presets for the Whole Mod", top: SettingsMenu.Whole, draws: new LookPresetsMenu(LookPresets.OfAll(Config, Path.Combine(Paths.ConfigPath, "EffectsPlus presets", "Whole mod"))).Draw);
        DetailedFlares = SettingsMenu.Bind(Config,
            "Flares",
            "DetailedFlares",
            true,
            "Flares near the camera burn with a flame that streams back with their airspeed, and leave the aircraft "
            + "with small sparks and light. Looks only. Applies to flares launched after a change.", on, top: SettingsMenu.Motors);
        FlareSmokeFromFlame = SettingsMenu.Bind(Config,
            "Flares",
            "FlareSmokeFromFlame",
            true,
            "With DetailedFlares: most flares also have small puffs of the game's own smoke right behind the flame, where its trail "
            + "has not joined up yet. Applies to flares launched after a change.", () => Open(DetailedFlares));
        if (Chainloader.PluginInfos.ContainsKey(BetterFlaresSmoke.Guid))
            FlareSmokeLight = SettingsMenu.Bind(Config,
                "Flares",
                "FlareSmokeLight",
                10f,
                "With the mod Better Flares: how much of its smoke trail each flare lights. 1 is as that mod has it. More lights the trail further back, less only the smoke close to the flare, and 0 none. "
                    + "Above 50 it also gets brighter, and reaches past the 30 m that mod stops at: try 100 to 1000. It multiplies with that mod's own Brightness. Applies at once.", () => Open(BetterFlares), range: new AcceptableValueRange<float>(0f, 1000f));
        CustomMissileExhausts = MissileExhausts.Bind(Config, Chainloader.PluginInfos.ContainsKey(BetterFlaresSmoke.Guid));
        DetailedRockets = SettingsMenu.Bind(Config,
            "Rockets and missiles",
            "DetailedRockets",
            true,
            "Rocket pods throw fire and a cloud of smoke out of the back with each rocket. Looks only. Applies to what is fired after a change.", on, top: SettingsMenu.Motors);
        MotorFlameBrightness = SettingsMenu.Bind(Config,
            "Rockets and missiles",
            "MotorFlameBrightness",
            1f,
            "With CustomMissileExhausts: how bright the flames of missiles are near the camera. Further away they are the game's own. Applies at once.", () => Open(CustomMissileExhausts), range: new AcceptableValueRange<float>(0.1f, 5f));
        ReentryGlow = SettingsMenu.Bind(Config,
            "Ballistic re-entry",
            "ReentryGlow",
            true,
            "The air heats ballistic missiles as they come back down, from a dull red to white, with a tail of fire, embers and a long trail. Looks only: sensors do not see it. Applies at once.", on, "Re-entry Glow", top: SettingsMenu.Motors);
        ReentryMinMach = SettingsMenu.Bind(Config,
            "Ballistic re-entry",
            "ReentryMinMach",
            3.2f,
            "With ReentryGlow: missiles slower than this Mach number do not heat up, so they have no glow, tail, embers or re-entry trail. They heat up in full from 0.2 above it. Piledrivers come down at up to about Mach 3.9 and slower ones, such as the Tusko-B, stay cold. With 0 all heat up. Applies at once.", () => Open(ReentryGlow), "Re-entry Minimum Mach", range: new AcceptableValueRange<float>(0f, 6f));
        ReentryTailLength = SettingsMenu.Bind(Config,
            "Ballistic re-entry",
            "ReentryTailLength",
            338f,
            "With ReentryGlow: how long the tail of fire gets, in metres. It starts as the missile gets hot in the thicker air, and soon has this length, the same from any distance. With 0 there is none. Applies at once.", () => Open(ReentryGlow), "Re-entry Tail Length", range: new AcceptableValueRange<float>(0f, 1000f));
        ReentryTrail = SettingsMenu.Bind(Config,
            "Ballistic re-entry",
            "ReentryTrail",
            true,
            "With ReentryGlow: they also leave a long trail of smoke on the way down, which lasts a minute. Applies at once: what there is then fades.", () => Open(ReentryGlow), "Re-entry Trail");
        SpaceBlasts = SettingsMenu.Bind(Config,
            "Space explosions",
            "SpaceExplosions",
            true,
            "Explosions high up look as real ones do in space, instead of the game's fire, smoke and mushroom clouds: a hit is a short flash, and at night also a small, faint disc, a payload that goes off a flash and at night a faint bubble a few kilometres across, "
            + "and a nuclear explosion a white flash and then a huge blue ball that swells and fades for two minutes. SpaceExplosionChance says when, and SpaceExplosionTypes which. Looks only: damage stays the same. Applies to what explodes after a change.", on, "Space Explosions", top: SettingsMenu.Blasts);
        SpaceBlastChance = SettingsMenu.Bind(Config,
            "Space explosions",
            "SpaceExplosionChance",
            SpaceExplosionRules.Fun,
            "With SpaceExplosions: how high explosions have to be to look this way, never below SpaceExplosionAltitude. Fun: always from that height, and in the 2 km below it sometimes. "
            + "Realistic: only from 30 km up, and most hits are just a flash there, without a cloud or embers: 5% show more at 30 km, and evenly more the higher, to 60% from 70 km up. Lower down all is as in the game. Applies to what explodes after a change.", () => Open(SpaceBlasts), "Space Explosion Chance by Altitude");
        SpaceBlastTypes = SettingsMenu.Bind(Config,
            "Space explosions",
            "SpaceExplosionTypes",
            SpaceExplosionRules.Fun,
            "With SpaceExplosions: what a missile that is shot down shows. Fun: mostly the hit, but from 25 km up now and then its payload: 1% of the time there, 5% at 30 km, and 1% more for each km above that, to 30% from 55 km up. "
            + "That of a nuclear one does not go off, but some show as a nuclear explosion all the same: 0.5% at 70 km, 1% at 75 km and 3% from 80 km up. "
            + "Realistic: the hit, but from 40 km up now and then the payload: 1% of the time there, and evenly more the higher, to 50% from 75 km up. A nuclear one never shows more. With both, a nuclear weapon that goes off by itself, and is not shot down, shows the nuclear explosion above 60 km, and lower down is as in the game. Applies to what explodes after a change.", () => Open(SpaceBlasts), "Space Explosion Types");
        SpaceBlastSize = SettingsMenu.Bind(Config,
            "Space explosions",
            "SpaceExplosionSize",
            1f,
            "With SpaceExplosions: how big they get, times their usual size. Applies to what explodes after a change.", () => Open(SpaceBlasts), "Space Explosion Size", range: new AcceptableValueRange<float>(0.25f, 4f));
        SpaceHitBigger = SettingsMenu.Bind(Config,
            "Space explosions",
            "SpaceInterceptBigger",
            true,
            "With SpaceExplosions: an interceptor's hit gets a quarter as big as the payload of a ballistic missile, about 1.1 km across, instead of 160 m, so that at night its disc can be seen from the ground. Applies to what explodes after a change.", () => Open(SpaceBlasts), "Bigger Space Intercepts");
        SpaceByDay = SettingsMenu.Bind(Config,
            "Space explosions",
            "SpaceExplosionsByDay",
            true,
            "With SpaceExplosions: hits and payloads show all of their look by day too, brighter to stand out against the sky, with embers. Without it only their flash shows by day and at dusk. Applies to what explodes after a change.", () => Open(SpaceBlasts), "Space Explosions by Day");
        SpaceBlastAltitude = SettingsMenu.Bind(Config,
            "Space explosions",
            "SpaceExplosionAltitude",
            19390,
            "With SpaceExplosions: from how high above the sea explosions always look this way, in metres. With SpaceExplosionChance on Fun hits do so more and more often in the 2 km below that. On Realistic it is never lower than 30 km. The game has no air from 30 km up.", () => Open(SpaceBlasts), "Space Explosion Altitude", range: new AcceptableValueRange<int>(10000, 60000));
        ExplosionFlashes = SettingsMenu.Bind(Config,
            "Explosion flashes",
            "ExplosionFlashes",
            true,
            "Missiles, bombs, rockets and big shells that go off show a short, white hot flash that cools to orange, by how much explosive they carry. Ammunition that burns has a weaker one, and fuel hardly any. Hits of guns and nuclear explosions stay as they are. Looks only. Applies at once.", on, "Explosion Flashes", top: SettingsMenu.Blasts);
        ExplosionFlashStrength = SettingsMenu.Bind(Config,
            "Explosion flashes",
            "ExplosionFlashStrength",
            3.5f,
            "With ExplosionFlashes: how bright they are, times their usual brightness, by day 3.6 times as bright as at night, as the view is darker then. Applies at once.", () => Open(ExplosionFlashes), "Explosion Flash Strength", range: new AcceptableValueRange<float>(0f, 10f));
        ExplosionFlashSize = SettingsMenu.Bind(Config,
            "Explosion flashes",
            "ExplosionFlashSize",
            1f,
            "With ExplosionFlashes: how wide their glow is, times its usual width. Applies to what explodes after a change.", () => Open(ExplosionFlashes), "Explosion Flash Size", range: new AcceptableValueRange<float>(0.25f, 3f));
        ExplosionFlashLight = SettingsMenu.Bind(Config,
            "Explosion flashes",
            "ExplosionFlashLight",
            1f,
            "With ExplosionFlashes: how strongly they light up the ground, vehicles, aircraft and haze around them, times their usual light. With 0 they do not. Applies at once.", () => Open(ExplosionFlashes), "Explosion Flash Light on Surroundings", range: new AcceptableValueRange<float>(0f, 5f));
        HollowVortices = SettingsMenu.Bind(Config,
            "Wingtip vortices",
            "HollowVortices",
            true,
            "The trails from wingtips near the camera are hollow, twisting tubes of vapour, lit by the sun and sky, instead of the game's flat ribbons. Looks only.", on, top: SettingsMenu.Trails);
        HollowVortexShadowQuality = SettingsMenu.Bind(Config,
            "Wingtip vortices",
            "HollowVortexShadowQuality",
            VortexShadowQuality.Detailed,
            "With HollowVortices: how the tubes get darker in shadow. Terrain: the same soft shadows of terrain as on smoke, and those of clouds. "
            + "Detailed: near the camera also the game's own sharp shadows, with aircraft and buildings. Off: always lit. Applies at once.", () => Open(HollowVortices));
        Contrails = SettingsMenu.Bind(Config,
            "Contrails",
            "Contrails",
            true,
            "Jets, rockets and missiles leave white trails high up while their engines burn, until the air gets too thin: they fade out from 20 km and stop at 30 km. "
            + "The simplest trail there is, without shadows. Looks only: missiles and sensors do not see it. Applies at once.", on, top: SettingsMenu.Trails);
        ContrailAltitude = SettingsMenu.Bind(Config,
            "Contrails",
            "ContrailAltitude",
            6000,
            "With Contrails: from how high above the sea there are any, in metres. They are at their thickest 500 m above that. Applies at once.", () => Open(Contrails), range: new AcceptableValueRange<int>(0, 15000));
        ContrailDuration = SettingsMenu.Bind(Config,
            "Contrails",
            "ContrailDuration",
            40,
            "With Contrails: how long they last, in seconds. They widen and fade over that time. Applies at once.", () => Open(Contrails), range: new AcceptableValueRange<int>(5, 300));
        TerrainShadows = SettingsMenu.Bind(Config,
            "Shadows on terrain",
            "TerrainShadows",
            true,
            "Mountains and hills cast shadows on the terrain as far as ShadowDistance says. Off: as the game has it. Applies at once.", on, "Terrain Shadows", top: SettingsMenu.Light);
        ShadowDistance = SettingsMenu.Bind(Config,
            "Shadows on terrain",
            "ShadowDistance",
            50000,
            "With TerrainShadows: how far from the camera mountains and hills cast shadows on the terrain, in metres, in every view. Those of aircraft and buildings reach as far. 0: as the game has it, which is the distance in its graphics menu, "
                + "but about 2000 again after each chase or orbit view. Otherwise at least 1000. Shadows up to about 2 km stay at least as sharp as usual, and get coarser further away. For that the picture of the shadows gets 2 times as wide above about 10000, and 4 times above about 40000, up to 8192 dots. "
                + "Further costs frame rate and graphics memory. Applies at once.", () => Open(TerrainShadows), range: new AcceptableValueRange<int>(0, 50000));
        SmokeShadows = SettingsMenu.Bind(Config,
            "Shadows on smoke",
            "SmokeShadows",
            true,
            "Smoke and trails get darker in the shadow of terrain, which the game leaves out: those of missiles, rockets, flares, wingtips, "
            + "the speed of sound, fires, explosions and impacts. White trails also no longer glow at dusk and in shade. High above the clouds smoke stays in the sun after dusk, until the Earth is in the way. Thick puffs cost about as much to draw as with the game's own shader, and flat trails less. Applies at once.", on, top: SettingsMenu.Light);
        SmokeShadowQuality = SettingsMenu.Bind(Config,
            "Shadows on smoke",
            "SmokeShadowQuality",
            EffectsPlus.SmokeShadowQuality.Detailed,
            "With SmokeShadows or FlareSmokeShadows: how exact the shadows on smoke are. Terrain: soft ones from a coarse map of the terrain, at any distance. "
            + "Detailed: near the camera also the game's own exact shadows, as on wingtip vortices, wherever that map can't be sure and the corners of a puff differ. Smoke of shells that burst in the air is only looked at once for each corner. Applies at once.", () => Open(SmokeShadows) || BetterFlares != null && Open(BetterFlares) && On(FlareSmokeShadows));
        TerrainShadowGrid = SettingsMenu.Bind(Config,
            "Shadows on smoke",
            "TerrainShadowGrid",
            EffectsPlus.TerrainShadowGrid.Ultra,
            "The grid of that map of the terrain, for smoke and wingtip vortices. Ultra is a point each 320 m, High each 640 m, Medium each 1280 m and Low each 2560 m: wider is faster and less exact. "
            + "It matters most further than about 2 km from the camera, and with the Terrain quality. The game's own shadows near the camera have a grid of a few metres, which this leaves alone. "
            + "The map is made at the start of a mission and after a change here. Until it is ready smoke has no shadows of terrain.", () => Open(SmokeShadows) || Open(HazeShadows) || Open(HollowVortices) || BetterFlares != null && Open(BetterFlares) && On(FlareSmokeShadows));
        FlareSmokeShadows = SettingsMenu.Bind(Config,
            "Shadows on smoke",
            "FlareSmokeShadows",
            true,
            "With the mod Better Flares: its smoke gets darker in the shadow of terrain and of clouds, like all other smoke. Costs some processor time while there is flare smoke. Applies at once.", () => BetterFlares != null && On(BetterFlares), top: SettingsMenu.Light);

        LookPresets sky = LookPresets.OfSky(Config, Path.Combine(Paths.ConfigPath, "EffectsPlus presets"));
        SettingsMenu.Bind(Config,
            "Sky, haze and cloud presets",
            "Presets",
            "",
            "Saves the sliders of Sky and sunlight, Haze and Clouds under a name, and loads them again. Switches and quality stay as they are. Only works in the settings menu, so there is nothing to set here. "
            + "Each preset is a file in BepInEx/config/EffectsPlus presets, which others can put in theirs.", () => Sky() || Tried(CloudShading), draws: new LookPresetsMenu(sky).Draw);
        HazeShadows = SettingsMenu.Bind(Config,
            "Haze",
            "HazeShadows",
            true,
            "Haze is lit by where it is, instead of one color for all of it. Valleys in the shadow of mountains get dark haze while the air above them is still in the sun. Clouds get the same haze before them, and morning fog in valleys is lit the same way. Without RealisticSky it is the game's own haze that gets darker in the shade, and takes some of the color of sunlight towards the sun. How far you see stays the same. Costs some frame rate. Applies at once.", on, "Shadows in Haze", top: SettingsMenu.Light);
        HazeShadowQuality = SettingsMenu.Bind(Config,
            "Haze",
            "HazeShadowQuality",
            EffectsPlus.HazeShadowQuality.Full,
            "Terrain: mountains shade haze. Terrain + Clouds: clouds do too, and shafts of light show before the sky. Full: aircraft and buildings do too, shadows near the camera are sharper, and flares, fires and lamps light the haze around them. Each costs more than the one before. Applies at once.", () => Open(HazeShadows), "Haze Quality");
        HazeAmount = SettingsMenu.Bind(Config,
            "Haze",
            "HazeAmount",
            1f,
            "With RealisticSky: how thick haze is, times what the air of the settings under Sky and sunlight has. 1 is as in reality: clear air gives little haze, and more Mie Scattering or Plant Oil Haze gives more. 0.5 is half as thick, so that you see twice as far, and 2 twice as thick. Valley fog has its own setting. Applies at once.", Sky, "Haze Amount", range: new AcceptableValueRange<float>(0.1f, 4f));
        HazeBlue = SettingsMenu.Bind(Config,
            "Haze",
            "HazeBlue",
            1f,
            "With RealisticSky: how much haze leans to light blue instead of turning white things far away yellow. 0 is plain scattering, which takes the blue out of what is behind it. With 0.5 white stays about white by day, and with 1 it turns pale blue far away. Applies at once.", Sky, "Haze Blueness", range: new AcceptableValueRange<float>(0f, 1f));
        HazeAlbedo = SettingsMenu.Bind(Config,
            "Haze",
            "HazeAlbedo",
            1f,
            "With RealisticSky: how white haze is in daylight. The mod keeps haze from getting brighter than the sky behind it, which can leave white haze grey. Above 1 it may get that many times as bright, but never brighter than the light in the air makes it, and hills far away may stand out from the sky. Below 1 it is darker. Fades to 1 as the sun sets. Applies at once.", Sky, "Haze Whiteness (Albedo)", range: new AcceptableValueRange<float>(0.5f, 3f));
        HazeShadowStrength = SettingsMenu.Bind(Config,
            "Haze",
            "HazeShadowStrength",
            0.69f,
            "With HazeShadows: how dark haze and valley fog get in shadow. 0 is as if nothing shaded them, and 1 as dark as only the light of the sky leaves them. Applies at once.", () => Open(HazeShadows), "Haze Shadow Strength", range: new AcceptableValueRange<float>(0f, 1f));
        HazeSunColor = SettingsMenu.Bind(Config,
            "Haze",
            "HazeSunColor",
            0.38f,
            "With HazeShadows: how much valley fog, and haze without RealisticSky, takes the color of sunlight and gets brighter towards the sun. 0 keeps the game's color where the sun is on it, and 1 turns it orange with a low sun. Shadows stay the same. Applies at once.", () => Open(HazeShadows), "Sunlight Color in Haze", range: new AcceptableValueRange<float>(0f, 1f));
        ValleyFogAmount = SettingsMenu.Bind(Config,
            "Haze",
            "ValleyFogAmount",
            1f,
            "With HazeShadows: how thick the fog is that lies low from late evening to the morning, times the game's. 0 is none. Applies at once.", () => Open(HazeShadows), "Valley Fog Amount", range: new AcceptableValueRange<float>(0f, 4f));
        HazeGlow = SettingsMenu.Bind(Config,
            "Haze",
            "HazeGlow",
            1f,
            "Only with the Full quality, and grey without: how much flares, fires and lamps light the haze around them. 1 is as much as haze this thin really does, which is little. Applies at once.", () => Open(HazeShadows), "Glow Around Lights", range: new AcceptableValueRange<float>(0f, 20f), works: () => HazeShadowQuality.Value == EffectsPlus.HazeShadowQuality.Full);
        EnvironmentLighting = SettingsMenu.Bind(Config,
            "Environment lighting",
            "EnvironmentLighting",
            true,
            "How weather changes the light, each part with its own setting. For now that is FullSunBetweenClouds: sunlight in cloudy weather. Works with the game's own sky and with RealisticSky. Applies at once.", on, "Environment Lighting", top: SettingsMenu.Light);
        SunBetweenClouds = SettingsMenu.Bind(Config,
            "Environment lighting",
            "FullSunBetweenClouds",
            true,
            "With EnvironmentLighting: in cloudy weather sunlight is as strong as on a clear day wherever no cloud is in the way: in the gaps between clouds and above them. The game dims all of it, the more the lower the sun is. What is behind a cloud stays dark. Works with the game's sky and sunlight, and with its volumetric clouds. With the sun lower than 2.9 degrees it is as in the game. Applies at once.", () => Open(EnvironmentLighting), "Full Sunlight Between Clouds");
        LessBanding = SettingsMenu.Bind(Config,
            "Banding",
            "LessBanding",
            true,
            "Fewer visible steps in dark skies, smoke and other smooth shades. Applies at once.", on, "Less Banding", top: SettingsMenu.Picture);
        BandingPrecision = SettingsMenu.Bind(Config,
            "Banding",
            "HighColorPrecision",
            true,
            "With LessBanding: the game adds up its picture in 16 bits for each color instead of 11 or 10, which helps most where many faint layers of smoke and cloud overlap. Costs graphics memory, the more the higher the resolution and anti-aliasing, and some frame rate. Applies at once.", () => Open(LessBanding), "High Color Precision");
        BandingDither = SettingsMenu.Bind(Config,
            "Banding",
            "Dithering",
            true,
            "With LessBanding: very fine noise hides the last steps, which come from the 8 bits of the screen. Off: no such noise. Hardly costs anything. Applies at once.", () => Open(LessBanding), "Dithering");
        MotionBlur = SettingsMenu.Bind(Config,
            "Motion blur",
            "MotionBlur",
            true,
            "Motion blur in general, in flight and in replays. Off: there is none anywhere, whatever FlightMotionBlur and the Lens panel of Nuclear Replay say. Applies at once.", on, top: SettingsMenu.Picture);
        FlightMotionBlur = SettingsMenu.Bind(Config,
            "Motion blur",
            "FlightMotionBlur",
            0f,
            "Motion blur while playing, in the views from outside the aircraft, and from the cockpit with CockpitMotionBlur: the ground and other units streak by how they move on the screen, and what the camera follows stays sharp. "
                + "0 is off, and 1 as strong as 100% in the Lens panel of Nuclear Replay, which keeps its own setting. The cockpit and the HUD have none. Costs some frame rate. Applies at once.", () => Open(MotionBlur), range: new AcceptableValueRange<float>(0f, 1f));
        CockpitMotionBlur = SettingsMenu.Bind(Config,
            "Motion blur",
            "CockpitMotionBlur",
            true,
            "From the cockpit, the world outside also has motion blur, in flight by FlightMotionBlur and in replays by the Lens panel of Nuclear Replay. The cockpit, the scratches on its canopy and the HUD stay sharp. Off: none from the cockpit. Applies at once.", () => Open(MotionBlur));
        BetterLens = SettingsMenu.Bind(Config,
            "Lens",
            "BetterLens",
            true,
            "The game's own dirt on the lens can be turned down, and the glare of the sun and of large explosions behaves: mountains hide that of explosions, and the sun's fades behind a ridge where it went on and off at once. Applies at once.", on, "Better Lens Effects", top: SettingsMenu.Picture);
        LensDirtCockpit = SettingsMenu.Bind(Config,
            "Lens",
            "LensDirtCockpit",
            0f,
            "In the cockpit: how much of the game's lens dirt shows, the pale discs all over the screen near bright lights. There is no lens before a pilot's eyes. 1 is as in the game. Applies at once.", () => Open(BetterLens), "Lens Dirt in Cockpit", range: new AcceptableValueRange<float>(0f, 2f));
        LensDirtOutside = SettingsMenu.Bind(Config,
            "Lens",
            "LensDirtOutside",
            0.5f,
            "In the views from outside: how much of the game's lens dirt shows. 1 is as in the game. Applies at once.", () => Open(BetterLens), "Lens Dirt Outside", range: new AcceptableValueRange<float>(0f, 2f));
        CanopyGlass = SettingsMenu.Bind(Config,
            "Canopy glass",
            "CanopyGlass",
            true,
            "Looking out of the cockpit, the sun, explosions, flares and other bright lights shine on scratches and smudges in the canopy. Not on the instruments, and not with the canopy open. Applies at once.", on, "Scratched Canopy", top: SettingsMenu.Picture);
        CanopyStrength = SettingsMenu.Bind(Config,
            "Canopy glass",
            "CanopyStrength",
            2.67f,
            "How bright all of it is. 0 is clean glass. Applies at once.", () => Open(CanopyGlass), "Canopy Strength", range: new AcceptableValueRange<float>(0f, 4f));
        CanopyScratches = SettingsMenu.Bind(Config,
            "Canopy glass",
            "CanopyScratches",
            1.52f,
            "How much of it is scratches and specks: thin glints in rings around a light. Applies at once.", () => Open(CanopyGlass), "Scratch Amount", range: new AcceptableValueRange<float>(0f, 4f));
        CanopySmudges = SettingsMenu.Bind(Config,
            "Canopy glass",
            "CanopySmudges",
            1f,
            "How much of it is smudges: a soft, uneven glow around a light. Applies at once.", () => Open(CanopyGlass), "Smudge Amount", range: new AcceptableValueRange<float>(0f, 4f));
        MeasureCost = SettingsMenu.Bind(Config,
            "Performance",
            "MeasureCost",
            false,
            "Tick it to find out what costs frame rate in this view: for about a minute it turns off one effect, or hides one kind of smoke, at a time, and puts everything back. "
            + "Keep the view still, best in a paused replay. The result shows on the screen, and is in BepInEx/EffectsPlus-cost.txt.", null);
        SmokeLamps = SettingsMenu.Bind(Config,
            "Performance",
            "SmokeLamps",
            4,
            "With SmokeShadows: how many lights, such as fires, flares and motors, light each bit of smoke at most. The game has 4. Fewer is faster where fires burn in thick smoke. Applies at once.", () => Open(SmokeShadows), range: new AcceptableValueRange<int>(0, 4));
        MotorSparks = SettingsMenu.Bind(Config,
            "Performance",
            "MotorSparks",
            1f,
            "With CustomMissileExhausts: how many sparks motors throw, as a share of what their look has. Applies to what is fired after a change. With ReentryGlow: also how many embers come off ballistic missiles, at once.", () => Open(CustomMissileExhausts) || Open(ReentryGlow), range: new AcceptableValueRange<float>(0f, 1f));
        HollowVortexRange = SettingsMenu.Bind(Config,
            "Performance",
            "HollowVortexRange",
            300,
            "With HollowVortices: up to how many metres from the camera wingtip trails are hollow tubes. Further away they are the game's ribbons, which are faster. Applies at once.", () => Open(HollowVortices), range: new AcceptableValueRange<int>(60, 300));
        // Last, so that it is at the end of the switches and of the sections.
        ShowExperimental = SettingsMenu.Bind(Config,
            "Menu",
            "ShowExperimental",
            false,
            "Shows the effects that are not finished yet: Cloud Shading, AgX Instead of ACES, and Realistic Sky and Sunlight. Only shows or hides them in the menu, and does not turn them on or off.", on, "Unfinished Effects", top: SettingsMenu.Unfinished, draws: SettingsMenu.Experimental);
        CloudShading = SettingsMenu.Bind(Config,
            "Clouds",
            "CloudShading",
            false,
            "Experimental. Clouds are brighter on top and darker below and inside, where the game lights them about the same all over. Needs the game's volumetric clouds. Costs some frame rate where clouds fill the view. Applies at once.", () => on() && ShowExperimental.Value, "Cloud Shading", top: SettingsMenu.Unfinished);
        CloudShadingMethod = SettingsMenu.Bind(Config,
            "Clouds",
            "CloudShadingMethod",
            EffectsPlus.CloudShadingMethod.Both,
            "Surface: by which way the cloud faces. What faces up gets the light of the sky, what faces down that of the ground, and what faces the sun more of it. The fastest. "
            + "SelfShadows: by how much cloud is between a place and the sun, and the sky above it. Both: the two together, which costs the most. Applies at once.", () => Tried(CloudShading), "Cloud Shading Method");
        CloudShadingStrength = SettingsMenu.Bind(Config,
            "Clouds",
            "CloudShadingStrength",
            0.15f,
            "How strong that is. 0 is as in the game. More than 1 has darker bottoms and deeper shadows. Applies at once.", () => Tried(CloudShading), "Cloud Shading Strength", range: new AcceptableValueRange<float>(0f, 3f));
        CloudShadowsOnlyDarken = SettingsMenu.Bind(Config,
            "Clouds",
            "CloudShadowsOnlyDarken",
            true,
            "For testing, with the method SelfShadows or Both: sunlight in clouds never gets brighter than the game has it. Off: as the shadows come out, which is brighter where the game's one look towards the sun hit the thickest part of a cloud. Applies at once.",
            () => Tried(CloudShading) && CloudShadingMethod.Value != EffectsPlus.CloudShadingMethod.Surface, "Self Shadows Only Darken", advanced: true);
        AgxLook = SettingsMenu.Bind(Config,
            "Film look",
            "AgX",
            false,
            "Experimental. How bright colors fit on the screen: with AgX instead of the game's ACES. Bright fire and sunsets get paler, where ACES turns orange into yellow. Middle brightness stays as it was. Night vision and HDR screens keep ACES. Applies at once.", () => on() && ShowExperimental.Value, "AgX Instead of ACES", top: SettingsMenu.Unfinished);
        AgxContrast = SettingsMenu.Bind(Config,
            "Film look",
            "AgXContrast",
            1.02f,
            "With AgX: 1 is plain AgX, which is soft, with light shadows and pale colors. 1.35 is its look known as Punchy, close to the contrast of ACES. More has darker shadows and stronger colors. Applies at once.", () => Tried(AgxLook), "AgX Contrast", range: new AcceptableValueRange<float>(1f, 2f));
        RealisticSky = SettingsMenu.Bind(Config,
            "Sky and sunlight",
            "RealisticSky",
            false,
            "Experimental. The sky and the sunlight on everything come from a model of the atmosphere: how air, haze and ozone scatter and absorb sunlight on the way through a round Earth's air. It is brighter around the sun and the horizon, gets dark high up, and the shadow of the Earth rises in it at dusk. "
            + "Sunlight is warm white by day, gold and then red as the sun gets low, and whiter and stronger the higher you fly. Heat seekers see the same sun as before. Haze, ambient light and clouds take their color from the sky. Haze is as thick as before, and nights are the game's. Applies at once.", () => on() && ShowExperimental.Value, "Realistic Sky and Sunlight", top: SettingsMenu.Unfinished);
        RealMieScattering = SettingsMenu.Bind(Config,
            "Sky and sunlight",
            "RealMieScattering",
            true,
            "With RealisticSky: droplets scatter light as real ones do, by Mie's own formula, where the game and most others have a simple curve. Clouds get silver edges and a bright glow around the sun, and faint bows on the side away from it. Haze and the sky do the same with the size of droplets that MieDirection stands for, "
            + "and small ones take more blue light, so sunlight and low suns get redder. Applies within a moment.", Sky, "Real Mie Scattering");
        PhotoColors = SettingsMenu.Bind(Config,
            "Sky and sunlight",
            "PhotoColors",
            false,
            "With RealisticSky: sunlight, sky and haze have the green that a camera sees in them, measured from photographed skies. A blue sky gets 11 percent more green, so it no longer leans to purple, and sunlight at noon 3 percent. Off has the colors as calculated for the eye. Applies within a moment.", Sky, "Photo Colors");
        RayleighScattering = SettingsMenu.Bind(Config,
            "Sky and sunlight",
            "RayleighScattering",
            1f,
            "With RealisticSky: how much the air itself scatters, as a multiple of the real Earth's. It is what makes the sky blue and low suns red. 0 is as with no air. Applies within a moment.", Sky, "Rayleigh Scattering", range: new AcceptableValueRange<float>(0f, 5f));
        // Was MieScattering, of which 1 was four times as much.
        MieAmount = SettingsMenu.Bind(Config,
            "Sky and sunlight",
            "MieAmount",
            8.5f,
            "With RealisticSky: how much dust and haze there is in the air near the ground, as a multiple of a very clear day on the real Earth. 5 is an ordinary clear one, 15 is hazy, 50 is misty and 100 is fog. More gives a whiter sky, more glare around the sun and dimmer sunlight, and with RealisticSky you see less far. Applies within a moment.", Sky, "Mie Scattering", range: new AcceptableValueRange<float>(0f, 100f));
        OzoneAbsorption = SettingsMenu.Bind(Config,
            "Sky and sunlight",
            "OzoneAbsorption",
            1f,
            "With RealisticSky: how much ozone there is high up, as a multiple of the real Earth's. It takes orange and green light, most when the sun is low, which keeps the sky at dusk from turning yellow. Applies within a moment.", Sky, "Ozone Absorption", range: new AcceptableValueRange<float>(0f, 5f));
        HighDust = SettingsMenu.Bind(Config,
            "Sky and sunlight",
            "HighAltitudeDust",
            0f,
            "With RealisticSky: how much desert dust there is some 5 km up. It is coarse and takes blue light, so it makes the sky low down orange, red and brown when the sun is low. Hardly shows by day unless there is a lot. 0 is none. Applies within a moment.", Sky, "High Altitude Dust", range: new AcceptableValueRange<float>(0f, 10f));
        HighSulfates = SettingsMenu.Bind(Config,
            "Sky and sunlight",
            "HighAltitudeSulfates",
            0f,
            "With RealisticSky: how many fine droplets there are some 20 km up, as volcanoes leave them. They stay in the sun after it has set down here, which makes the pink and purple light after sunset. About 2 to 3 is as after a very large eruption. 0 is none. Applies within a moment.", Sky, "High Altitude Sulfates", range: new AcceptableValueRange<float>(0f, 10f));
        PlantHaze = SettingsMenu.Bind(Config,
            "Sky and sunlight",
            "PlantOilHaze",
            0.006f,
            "With RealisticSky: the haze over forests, as in the Blue Mountains of Australia. Oils of plants such as eucalyptus become droplets much finer than dust, which take blue light out of sunlight. They scatter mostly blue: far hills turn blue by day, and low suns and the sky around them redder. 1 is as over such a forest on a clear day, and 0 is none. With RealisticSky you see less far with more of them. Applies within a moment.", Sky, "Plant Oil Haze", range: new AcceptableValueRange<float>(0f, 10f));
        MieDirection = SettingsMenu.Bind(Config,
            "Sky and sunlight",
            "MieDirection",
            0.24f,
            "With RealisticSky: how much of the light that haze scatters goes on ahead, known as g. 0 spreads it over the whole sky, and close to 1 keeps it in a small, bright glow around the sun. Real haze has about 0.6 to 0.8. With RealMieScattering this is the size of its droplets, as larger ones send more of it on, up to about 0.86. Applies at once.", Sky, "Mie Direction (g)", range: new AcceptableValueRange<float>(0f, 0.95f));
        TimeOfDayVariation = SettingsMenu.Bind(Config,
            "Sky and sunlight",
            "TimeOfDayVariation",
            0f,
            "With RealisticSky: how much the air changes during the day. The other sliders are then for midday. With 1, haze is 1.65 times as thick at sunrise with some dust and sulfates high up, and 0.37 times at sunset with some sulfates, as measured from photographed skies. In between it changes with the height of the sun, from 30 degrees down. 0 is the same air all day. Applies within a moment.", Sky, "Time of Day Variation", range: new AcceptableValueRange<float>(0f, 2f));
        SkyBrightness = SettingsMenu.Bind(Config,
            "Sky and sunlight",
            "SkyBrightness",
            1f,
            "With RealisticSky: how bright the sky and haze are by day. This one is not part of the model, and only turns its picture up or down. 1 is as bright as the game's, and darker around sunset, as the sky by the sun would be all white otherwise. Applies at once.", Sky, "Sky Brightness", range: new AcceptableValueRange<float>(0.25f, 3f));
        // It is a button, so it never starts ticked.
        MeasureCost.Value = false;
        MeasureCost.SettingChanged += (_, _) => _measure |= MeasureCost.Value;
        SettingsMenu.Ready();

        var harmony = new Harmony(MyPluginInfo.PLUGIN_GUID);
        harmony.PatchAll();
        Run("sections in the settings menu", () => SettingsMenu.Initialize(harmony));
        Run("motion blur", ReplayBlur.Initialize);
        Run("haze", Haze.Initialize);
        Run("canopy", EffectsPlus.CanopyGlass.Initialize);
        gameObject.AddComponent<ContrailsLast>();
        UnityEngine.Rendering.RenderPipelineManager.beginContextRendering += (_, cameras) =>
        {
            Run("shadow distance", EffectsPlus.ShadowDistance.Poll);
            Run("less banding", () => Banding.Poll(cameras));
            Run("realistic sunlight", RealSky.DrawStarts);
        };
        UnityEngine.Rendering.RenderPipelineManager.endContextRendering += (_, _) => Run("the game's sunlight after drawing", RealSky.DrawEnds);
        Run("motion blur in replays", () => Replay.Initialize(harmony));
        Run("put out the rockets of a C-75 that was far away", () => SleepingRockets.Initialize(harmony));
        Run("use the smoke of Better Flares", () => BetterFlaresSmoke.Initialize(harmony));
        Run("give missiles the smoke of Better Flares", () => MissileFlareSmoke.Initialize(harmony));
        Run("shade the smoke of Better Flares", () => FlareSmokeShade.Initialize(harmony));
        Logger.LogInfo($"Plugin {MyPluginInfo.PLUGIN_GUID} is loaded!");
    }

    private void Update()
    {
        Run("light on the smoke of Better Flares", BetterFlaresSmoke.Light);
        Run("motion blur in flight", ReplayBlur.Fly);
        Run("glare", LensEffects.Poll);
        Run("shadows on smoke", EffectsPlus.SmokeShadows.Poll);
        Run("colors of motor smoke", SmokeTint.Poll);
        Run("settings in the menu", SettingsMenu.Poll);
        Run("shadows of terrain", TerrainShade.Poll);
        Run("sunlight high up", HighSun.Poll);
        Run("wind on trails", TrailWind.Poll);
        Run("smoke in a paused replay", PausedParticles.Poll);
        // Not while the menu draws, which is when it is ticked.
        if (_measure)
        {
            _measure = MeasureCost.Value = false;
            CostMeter.Begin(gameObject, Config);
        }
        // Smoke from another time.
        if (Enabled.Value && Replay.Seeking) Run("clear the smoke of Better Flares", BetterFlaresSmoke.Clear);
    }

    private static bool Open(ConfigEntry<bool> master) => SettingsMenu.Open(master);

    // Whether the settings of the sky show.
    private static bool Sky() => Tried(RealisticSky);

    // Whether the settings of one that is experimental show.
    private static bool Tried(ConfigEntry<bool> master) => Open(master) && ShowExperimental.Value;

    /// <summary>This setting is on, and so is the whole mod.</summary>
    internal static bool On(ConfigEntry<bool> setting) => Enabled.Value && setting.Value;

    // Most of it runs every frame, so only the first failure of each is logged.
    internal static void Run(string what, Action action)
    {
        long from = CostMeter.Counts ? Stopwatch.GetTimestamp() : 0L;
        try { action(); }
        catch (Exception ex) { if (Failed.Add(what)) Logger.LogWarning($"Failed: {what}: {ex}"); }
        if (from != 0L) CostMeter.Add(what, Stopwatch.GetTimestamp() - from);
    }
}
