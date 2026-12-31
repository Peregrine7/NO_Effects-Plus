using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EffectsPlus;

/// <summary>What the Nuclear Replay mod is doing. It is found by name: without it, or should it change, no replay is ever running.</summary>
internal static class Replay
{
    internal const string Guid = "talamander.nuclearreplay.player";

    // An aircraft takes a moment to get from where it spawned to where it was.
    private const float JumpSettles = 2f;

    private static FieldInfo _instance, _server, _seeking;
    private static PropertyInfo _clock;
    private static float _jumpedAt = float.NegativeInfinity;

    private static object Now => _instance?.GetValue(null) is { } replay && _server.GetValue(replay) != null ? replay : null;

    internal static bool Running => Now != null;

    /// <summary>The mod is there, but not whether a replay is running. That may have its own motion blur then.</summary>
    internal static bool Unknown { get; private set; }

    /// <summary>The time in the recording, as its events have it.</summary>
    internal static double Clock => Now is { } replay && _clock?.GetValue(_server.GetValue(replay)) is double clock ? clock : 0;

    internal static bool Seeking => Now is { } replay && _seeking?.GetValue(replay) is true;

    /// <summary>The replay is on its way to another time, or has only just got there.</summary>
    internal static bool Jumping
    {
        get
        {
            if (!Running) return false;
            if (Seeking) _jumpedAt = Time.unscaledTime;
            return Time.unscaledTime - _jumpedAt < JumpSettles;
        }
    }

    internal static void Initialize(Harmony harmony)
    {
        Type plugin = AccessTools.TypeByName("NuclearReplay.Playback.ReplayPlugin");
        if (plugin == null) return;
        FieldInfo instance = AccessTools.Field(plugin, "Instance");
        _server = AccessTools.Field(plugin, "server");
        _seeking = AccessTools.Field(plugin, "startSeeking");
        if (instance == null || _server == null)
        {
            Unknown = true;
            Plugin.Logger.LogWarning("This version of Nuclear Replay is not supported, so it keeps its own motion blur, and there is none in flight.");
            return;
        }
        _instance = instance;
        _clock = AccessTools.Property(_server.FieldType, "Clock");
        SpaceBlastLog.Initialize(harmony, plugin);
        ReplayBlur.InitializeReplay(harmony);
    }
}
