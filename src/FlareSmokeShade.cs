using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EffectsPlus;

/// <summary>
/// The shadow of terrain on the smoke of Better Flares. That mod works out how much sun each stretch of smoke gets past other smoke,
/// and here it gets less by <see cref="TerrainShade"/>, like all other smoke. It has no API, so by reflection.
/// </summary>
internal static class FlareSmokeShade
{
    // More new smoke than this at once only gets the quick look.
    private const int Rays = 300;

    private static readonly string[] Names = { "mid", "before", "after", "owner", "sunSend", "slotToHead", "slotOf", "sunBuffer", "first", "count", "anchor", "drift" };
    private static readonly Type[] Types = { typeof(Vector3[]), typeof(int[]), typeof(int[]), typeof(int[]), typeof(Vector3[]), typeof(uint[]), typeof(Dictionary<int, int>),
        typeof(ComputeBuffer), typeof(int), typeof(int), typeof(Vector3), typeof(Vector3) };
    private static readonly FieldInfo[] Fields = new FieldInfo[Names.Length];
    private static readonly Dictionary<int, float> Newest = new();

    private static object _look;
    private static Vector3[] _mid, _send;
    private static int[] _before, _after, _owner;
    private static uint[] _heads;
    private static Dictionary<int, int> _slots;
    private static ComputeBuffer _buffer;
    private static float[] _lit;
    private static int _next, _jumps;
    private static bool _failed;

    internal static void Initialize(Harmony harmony)
    {
        Type look = AccessTools.TypeByName("BetterFlares.RibbonLook");
        if (look == null) return;
        MethodInfo shade = AccessTools.Method(look, "Shade", new[] { typeof(Vector3), typeof(int), typeof(float) });
        if (!Find(look) || shade == null)
        {
            Plugin.Logger.LogInfo("Better Flares: not a version this mod knows, so its smoke gets no shadows of terrain.");
            return;
        }
        harmony.Patch(shade, postfix: new HarmonyMethod(typeof(FlareSmokeShade), nameof(Shaded)));
    }

    internal static bool Find(Type look)
    {
        for (int i = 0; i < Names.Length; i++)
        {
            Fields[i] = AccessTools.Field(look, Names[i]);
            if (Fields[i] == null || Fields[i].FieldType != Types[i]) return false;
        }
        return true;
    }

    // It has just sent how much sun there is to the graphics card.
    internal static void Shaded(object __instance, int __1)
    {
        if (_failed) return;
        try
        {
            bool on = Plugin.On(Plugin.FlareSmokeShadows);
            if (!on) return;
            if (!ReferenceEquals(_look, __instance)) Start(__instance);
            CloudShadowMap.Update();
            Shade(__1);
        }
        catch (Exception ex)
        {
            _failed = true;
            Plugin.Logger.LogWarning("The smoke of Better Flares stays without shadows of terrain. " + ex);
        }
    }

    private static void Start(object look)
    {
        T Get<T>(int field) => (T)Fields[field].GetValue(look);
        _look = look;
        _mid = Get<Vector3[]>(0);
        _before = Get<int[]>(1);
        _after = Get<int[]>(2);
        _owner = Get<int[]>(3);
        _send = Get<Vector3[]>(4);
        _heads = Get<uint[]>(5);
        _slots = Get<Dictionary<int, int>>(6);
        _buffer = Get<ComputeBuffer>(7);
        _lit = new float[_mid.Length];
        // All of it is new.
        _jumps = -1;
    }

    private static void Shade(int burning)
    {
        int size = _mid.Length, first = (int)Fields[8].GetValue(_look), count = (int)Fields[9].GetValue(_look);
        Vector3 at = (Vector3)Fields[10].GetValue(_look) + (Vector3)Fields[11].GetValue(_look);
        // Only what is new: the sun hardly moves while smoke lasts. All of it when the sun jumped or the smoke was cleared.
        int fresh = (first + count - _next + size) % size;
        if (fresh > count || _jumps != TerrainShade.Jumps || Newest.Count > 4096)
        {
            fresh = count;
            Newest.Clear();
        }
        _jumps = TerrainShade.Jumps;
        _next = (first + count) % size;
        for (int k = count - fresh; k < count; k++)
        {
            int i = (first + k) % size;
            _lit[i] = fresh <= Rays ? TerrainShade.LitByRay(_mid[i] + at) : TerrainShade.Lit(_mid[i] + at);
            if (_owner[i] > 0) Newest[_owner[i]] = _lit[i] * CloudShadowMap.Lit(_mid[i] + at);
        }
        if (count == 0) return;
        int before = _send.Length - size, low = size, high = -1;
        for (int k = 0, i = first; k < count; k++, i = i + 1 == size ? 0 : i + 1)
        {
            int a = _before[i], b = _after[i];
            // Clouds drift, so their shadows are of now.
            float cloud = CloudShadowMap.Lit(_mid[i] + at), here = _lit[i], start = (a >= 0 ? (_lit[a] + here) * 0.5f : here) * cloud, end = (b >= 0 ? (_lit[b] + here) * 0.5f : here) * cloud;
            if (start >= 1f && end >= 1f) continue;
            _send[before + i].x *= start;
            _send[before + i].y *= end;
            low = Mathf.Min(low, i);
            high = Mathf.Max(high, i);
        }
        if (high >= low) _buffer.SetData(_send, before + low, before + low, high - low + 1);
        // The smoke right behind a flare is no stretch yet.
        bool any = false;
        foreach (KeyValuePair<int, int> trail in _slots)
        {
            uint head = _heads[trail.Value];
            if (head >= burning || !Newest.TryGetValue(trail.Key, out float lit) || lit >= 1f) continue;
            _send[head].x *= lit;
            _send[head].y *= lit;
            any = true;
        }
        if (any) _buffer.SetData(_send, 0, 0, burning);
    }
}
