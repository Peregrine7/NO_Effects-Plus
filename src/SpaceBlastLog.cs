using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using NuclearOption.Networking;
using UnityEngine;

namespace EffectsPlus;

/// <summary>All that chance decided of one explosion in space. In a recording, one is a line of JSON among the replay mod's own events, which it leaves alone.</summary>
internal sealed class SpaceBlastLook
{
    private const string Its = "effectsplus_space_explosion";

    [JsonProperty("event")] public string Event = Its;
    /// <summary>The missile that explodes, by its persistent ID, which is the same in the replay.</summary>
    [JsonProperty("missile")] public uint Missile;
    /// <summary>Null for as the game has it.</summary>
    [JsonProperty("kind"), JsonConverter(typeof(StringEnumConverter))] public SpaceBlasts.Kind? Kind;
    [JsonProperty("form")] public int Form;
    [JsonProperty("chunk")] public bool Chunk;
    [JsonProperty("flash")] public bool Flash;
    [JsonProperty("seed")] public float Seed;
    [JsonProperty("size")] public float Size = 1f;
    [JsonIgnore] public double At;

    internal string Write() => JsonConvert.SerializeObject(this);

    /// <summary>Null for any other event, and for a look that this version does not have.</summary>
    internal static SpaceBlastLook Read(double at, string json)
    {
        if (json == null || !json.Contains(Its)) return null;
        try
        {
            var look = JsonConvert.DeserializeObject<SpaceBlastLook>(json);
            if (look?.Event != Its || !SpaceBlasts.Has(look)) return null;
            look.At = at;
            return look;
        }
        catch (JsonException) { return null; }
    }
}

/// <summary>With the mod Nuclear Replay: which look each explosion in space got goes into its recordings, and shows again in the replay.</summary>
internal static class SpaceBlastLog
{
    private static readonly Dictionary<uint, List<SpaceBlastLook>> Recorded = new();
    private static object _writer, _loadedFrom;
    private static MethodInfo _write;
    private static bool _warned;

    internal static void Initialize(Harmony harmony, Type replay)
    {
        Type writer = AccessTools.TypeByName("NuclearReplay.Demo.DemoWriter");
        _write = writer == null ? null : AccessTools.Method(writer, "Annotation", new[] { typeof(double), typeof(double), typeof(string) });
        ConstructorInfo starts = writer == null ? null : AccessTools.Constructor(writer, new[] { typeof(string), typeof(string), typeof(long) });
        MethodInfo opens = AccessTools.Method(replay, "LearnPlayers");
        if (_write == null || starts == null || opens == null)
        {
            Plugin.Logger.LogWarning("This version of Nuclear Replay is not supported, so explosions in space may look different in a replay.");
            return;
        }
        harmony.Patch(starts, postfix: new HarmonyMethod(typeof(SpaceBlastLog), nameof(Starts)));
        harmony.Patch(opens, postfix: new HarmonyMethod(typeof(SpaceBlastLog), nameof(Opens)));
    }

    // It takes no more once its recording has ended.
    private static void Starts(object __instance) => _writer = __instance;

    // Also comes again whenever the replay jumps back.
    private static void Opens(object[] __args)
    {
        if (__args[0] == _loadedFrom) return;
        _loadedFrom = __args[0];
        Recorded.Clear();
        try { foreach (SpaceBlastLook look in Read(_loadedFrom)) Remember(look); }
        catch (Exception ex) { Plugin.Logger.LogWarning("Explosions in space may look different in this replay. " + ex); }
    }

    private static void Remember(SpaceBlastLook look)
    {
        if (!Recorded.TryGetValue(look.Missile, out List<SpaceBlastLook> same)) Recorded[look.Missile] = same = new List<SpaceBlastLook>();
        same.Add(look);
    }

    internal static IEnumerable<SpaceBlastLook> Read(object demo)
    {
        FieldInfo kind = null, time = null;
        PropertyInfo text = null;
        foreach (object record in (IEnumerable)AccessTools.Property(demo.GetType(), "Records").GetValue(demo))
        {
            kind ??= AccessTools.Field(record.GetType(), "Kind");
            time ??= AccessTools.Field(record.GetType(), "Time");
            text ??= AccessTools.Property(record.GetType(), "Text");
            const byte Annotation = 2;
            if ((byte)kind.GetValue(record) == Annotation && SpaceBlastLook.Read((double)time.GetValue(record), (string)text.GetValue(record)) is { } look) yield return look;
        }
    }

    /// <summary>How it looked in flight, or null if that is not known, as without a replay.</summary>
    internal static SpaceBlastLook Of(Rigidbody rb)
    {
        if (Recorded.Count == 0 || rb == null || !Replay.Running || !rb.TryGetComponent(out Missile missile) || !Recorded.TryGetValue(missile.persistentID.Id, out List<SpaceBlastLook> same)) return null;
        // A recording can go on into the next mission, which counts its missiles from the start again.
        double now = Replay.Clock;
        SpaceBlastLook nearest = same[0];
        foreach (SpaceBlastLook look in same)
            if (Math.Abs(look.At - now) < Math.Abs(nearest.At - now)) nearest = look;
        return nearest;
    }

    internal static void Add(Missile missile, SpaceBlastLook look)
    {
        if (_writer == null || missile == null || missile.persistentID.NotValid || Replay.Running) return;
        try
        {
            look.Missile = missile.persistentID.Id;
            NetworkManagerNuclearOption manager = NetworkManagerNuclearOption.i;
            double net = manager == null ? 0 : manager.Server.Active ? manager.Server.World.Time.Time : manager.Client.Active ? manager.Client.World.Time.Time : 0;
            _write.Invoke(_writer, new object[] { Time.unscaledTimeAsDouble, net, look.Write() });
        }
        catch (Exception ex)
        {
            if (!_warned) Plugin.Logger.LogWarning("An explosion in space is not in the recording. " + ex);
            _warned = true;
        }
    }
}
