using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using HarmonyLib;
using UnityEngine;

namespace EffectsPlus;

/// <summary>With the mod Better Flares: its smoke, lit by its flares, behind the flame, ball and sparks of this mod. It has no API, so by reflection.</summary>
internal static class BetterFlaresSmoke
{
    internal const string Guid = "local.betterflares";

    // How bright it draws its own flame, glare and sparks. What it lights the smoke with is another.
    private static readonly string[] Shines = { "CoreGain", "FlameGain", "GlowGain", "SparkGain" };

    // Above this, a flare's own light in its shader would end in an edge one can see, as that stops 30 m behind it.
    private const float Near = 50f;

    private static readonly Dictionary<FieldInfo, float> Own = new();
    private static PropertyInfo _active;
    private static FieldInfo _now, _look, _light;
    private static MethodInfo _stop;
    private static object _dimmed, _lit;
    private static float _ownLight, _times;
    private static Transform _raisedIn;
    private static bool _switched, _farFailed;
    private static FieldInfo _heads, _headBuffer, _smoke, _tint;
    private static int _headSize, _powerAt;

    internal static void Initialize(Harmony harmony)
    {
        Run(harmony);
        Type look = AccessTools.TypeByName("BetterFlares.FlareLook"), ribbon = AccessTools.TypeByName("BetterFlares.RibbonLook");
        if (look == null || ribbon == null) return;
        MethodInfo lit = AccessTools.Method(look, "Lit", new[] { typeof(LevelInfo) });
        if (lit != null) harmony.Patch(lit, prefix: new HarmonyMethod(typeof(BetterFlaresSmoke), nameof(NewSun)), finalizer: new HarmonyMethod(typeof(BetterFlaresSmoke), nameof(OldSun)));
        else Plugin.Logger.LogWarning("Better Flares: not a version this mod knows, so its smoke stays in the game's own sunlight.");
        _now = AccessTools.Field(look, "now");
        _look = AccessTools.Field(look, "look");
        _stop = AccessTools.Method(look, "Stop", Type.EmptyTypes);
        bool whole = _now != null && _look != null;
        foreach (string name in Shines)
        {
            FieldInfo shines = AccessTools.Field(ribbon, name);
            if (shines != null && shines.FieldType == typeof(float)) Own[shines] = 0f;
            else whole = false;
        }
        _light = AccessTools.Field(ribbon, "LightPower");
        if (_light?.FieldType != typeof(float))
        {
            _light = null;
            Plugin.Logger.LogWarning("Better Flares: not a version this mod knows, so the setting FlareSmokeLight does nothing.");
        }
        if (whole) _active = AccessTools.Property(look, "Active");
        Plugin.Logger.LogInfo(_active != null ? "Better Flares: its smoke, with this mod's flames." : "Better Flares: not a version this mod knows, so both draw their flares.");
        if (_light != null) Reach(harmony, ribbon);
    }

    // It asks the sun for its colour before anything is drawn, when that is still the game's: see RealSky.SunColor.
    private static void NewSun(out bool __state)
    {
        __state = !RealSky.Drawing;
        if (__state) RealSky.DrawStarts();
    }

    private static void OldSun(bool __state)
    {
        if (__state) RealSky.DrawEnds();
    }

    private static void Reach(Harmony harmony, Type ribbon)
    {
        _heads = AccessTools.Field(ribbon, "heads");
        _headBuffer = AccessTools.Field(ribbon, "headBuffer");
        _smoke = AccessTools.Field(ribbon, "smokeMaterial");
        _tint = AccessTools.Field(ribbon, "FlareTint");
        MethodInfo set = AccessTools.Method(ribbon, "Set");
        Type head = _heads?.FieldType.GetElementType();
        ParameterInfo[] takes = set?.GetParameters();
        if (head == null || AccessTools.Field(head, "Power")?.FieldType != typeof(float) || _headBuffer?.FieldType != typeof(ComputeBuffer) || _smoke?.FieldType != typeof(Material)
            || _tint?.FieldType != typeof(Color) || takes.Length != 4 || takes[0].ParameterType != typeof(Material) || takes[3].ParameterType != typeof(int))
        {
            Plugin.Logger.LogWarning("Better Flares: not a version this mod knows, so FlareSmokeLight does no more above 50.");
            return;
        }
        _headSize = Marshal.SizeOf(head);
        _powerAt = Marshal.OffsetOf(head, "Power").ToInt32();
        harmony.Patch(set, postfix: new HarmonyMethod(typeof(BetterFlaresSmoke), nameof(LightFar)));
    }

    // It has just sent its flares to the graphics card. Its shader lights smoke by other flares at any distance, so each flare goes in once more, unseen, as another one.
    // shortcut: twice the flares to light each piece of smoke by, only copy those near the camera if big salvos get slow.
    private static void LightFar(object __instance, Material __0, int __3)
    {
        float times = Times;
        if (_farFailed || times <= Near || __3 == 0) return;
        try
        {
            if (!ReferenceEquals(__0, _smoke.GetValue(__instance))) return;
            Array heads = (Array)_heads.GetValue(__instance);
            int copies = Mathf.Min(__3, heads.Length - __3);
            if (copies <= 0) return;
            Array.Copy(heads, 0, heads, __3, copies);
            GCHandle pin = GCHandle.Alloc(heads, GCHandleType.Pinned);
            try
            {
                float[] power = new float[1];
                for (int i = 0; i < copies; i++)
                {
                    IntPtr at = pin.AddrOfPinnedObject() + (__3 + i) * _headSize + _powerAt;
                    Marshal.Copy(at, power, 0, 1);
                    power[0] *= times / Near - 1f;
                    Marshal.Copy(power, 0, at, 1);
                }
            }
            finally
            {
                pin.Free();
            }
            ((ComputeBuffer)_headBuffer.GetValue(__instance)).SetData(heads, __3, __3, copies);
            __0.SetInt("_HeadCount", __3 + copies);
            // Its shader has a limit to how bright this gets, times this colour.
            __0.SetVector("_FlareTint", (Vector4)(Color)_tint.GetValue(__instance) * Mathf.Sqrt(times / Near));
        }
        catch (Exception ex)
        {
            _farFailed = true;
            Plugin.Logger.LogWarning("FlareSmokeLight does no more above 50. " + ex);
        }
    }

    // What it does as a flare or a salvo is launched. Without that it leaves a flare alone, and what is in the air already ends as usual.
    private static void Run(Harmony harmony)
    {
        if (Plugin.BetterFlares == null) return;
        MethodInfo[] launches =
        {
            AccessTools.Method("BetterFlares.FlareBurnPatch:Postfix"), AccessTools.Method("BetterFlares.FlareLook:Launched"), AccessTools.Method("BetterFlares.AngelWingsPatch:Applies")
        };
        if (Array.IndexOf(launches, null) >= 0)
        {
            Plugin.Logger.LogWarning("Better Flares: not a version this mod knows, so the setting BetterFlares does nothing.");
            return;
        }
        foreach (MethodInfo launch in launches) harmony.Patch(launch, prefix: new HarmonyMethod(typeof(BetterFlaresSmoke), nameof(IsOn)));
        _switched = true;
    }

    // As a prefix: false skips it.
    private static bool IsOn() => !_switched || Plugin.BetterFlares.Value;

    /// <summary>It draws the smoke of the flares launched now.</summary>
    internal static bool Active => IsOn() && Drawing;

    /// <summary>It draws the smoke of the flares launched before it was turned off, if it was.</summary>
    internal static bool Drawing => _active?.GetValue(null) is true;

    /// <summary>Hides its flames for this mod's, or gives them back.</summary>
    internal static void Dim(bool dim)
    {
        if (!Active) return;
        if (Plugin.Enabled.Value) RaiseRibbons();
        object look = _look.GetValue(_now.GetValue(null));
        if (look == null || !look.GetType().Name.Equals("RibbonLook", StringComparison.Ordinal) || dim == ReferenceEquals(look, _dimmed)) return;
        foreach (FieldInfo shines in new List<FieldInfo>(Own.Keys))
        {
            if (dim) Own[shines] = (float)shines.GetValue(look);
            shines.SetValue(look, dim ? 0f : Own[shines]);
        }
        _dimmed = dim ? look : null;
    }

    private static float Times => Plugin.Enabled.Value && Plugin.FlareSmokeLight != null ? Plugin.FlareSmokeLight.Value : 1f;

    /// <summary>Follows the setting for how strongly flares light its smoke. Its shader fades that by distance and caps it near the flare, so more reaches further back. Above <see cref="Near"/> the rest is up to LightFar.</summary>
    internal static void Light()
    {
        if (_light == null || Plugin.FlareSmokeLight == null || !Drawing) return;
        object look = _look.GetValue(_now.GetValue(null));
        if (!_light.DeclaringType.IsInstanceOfType(look)) return;
        if (!ReferenceEquals(look, _lit))
        {
            _lit = look;
            _ownLight = (float)_light.GetValue(look);
            _times = 1f;
        }
        float times = Mathf.Min(Times, Near);
        if (times == _times) return;
        _light.SetValue(look, _ownLight * times);
        _times = times;
    }

    /// <summary>The game draws its smoke ribbons before all other smoke, so this one would cover those in front of it too. Once for each mission.</summary>
    private static void RaiseRibbons()
    {
        if (Datum.origin == null || _raisedIn == Datum.origin) return;
        _raisedIn = Datum.origin;
        foreach (Material ribbon in Resources.FindObjectsOfTypeAll<Material>())
            if (ribbon.renderQueue == 2999 && (ribbon.name.IndexOf("Ribbon", StringComparison.Ordinal) >= 0 || ribbon.name == RocketSmoke.Name)) ribbon.renderQueue = 3000;
    }

    /// <summary>As the replay jumps: else the smoke from before stays in the air.</summary>
    internal static void Clear()
    {
        if (Drawing) _stop?.Invoke(_now.GetValue(null), null);
    }
}
