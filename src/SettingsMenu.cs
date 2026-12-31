using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using UnityEngine;

namespace EffectsPlus;

/// <summary>How the settings show in Configuration Manager: the switches of whole effects first, and the rest only where it does something. The .cfg file always has all.</summary>
internal static class SettingsMenu
{
    // Configuration Manager finds this by the names of the class and its fields, and does not have to be there.
    private sealed class ConfigurationManagerAttributes
    {
        public string DispName, Category;
        public int? Order;
        public bool? Browsable, IsAdvanced, HideSettingName, HideDefaultButton;
        public Action<ConfigEntryBase> CustomDrawer;
    }

    internal const string Top = "Effects Plus";
    private const string Menu = "com.bepis.bepinex.configurationmanager";

    private static readonly List<(ConfigurationManagerAttributes Row, Func<bool> Shows)> Rows = new();
    // Of the switches that have settings: whether those show.
    private static readonly Dictionary<ConfigEntryBase, ConfigEntry<bool>> Details = new();
    private static int _order = 1000;
    private static bool _ready, _stale;

    /// <param name="shows">When it does something, and null for always.</param>
    /// <param name="shown">Its name in the menu, if not the key.</param>
    /// <param name="advanced">Only shows with "Advanced settings" ticked in the menu.</param>
    /// <param name="draws">Draws its row in the menu itself.</param>
    /// <param name="top">Shows it with the switches of whole effects. The .cfg file has it in its own section all the same.</param>
    internal static ConfigEntry<T> Bind<T>(ConfigFile config, string section, string key, T value, string text, Func<bool> shows, string shown = null, bool top = false, AcceptableValueBase range = null, bool advanced = false, Action<ConfigEntryBase> draws = null)
    {
        if (top && typeof(T) == typeof(bool)) draws ??= Switch;
        var row = new ConfigurationManagerAttributes { DispName = shown, Category = top ? Top : null, Order = _order--, IsAdvanced = advanced ? true : null, CustomDrawer = draws, HideSettingName = draws != null && !top ? true : null, HideDefaultButton = draws != null && !top ? true : null };
        Rows.Add((row, shows ?? (() => true)));
        ConfigEntry<T> entry = config.Bind(section, key, value, new ConfigDescription(text, range, row));
        entry.SettingChanged += (_, _) => Show();
        return entry;
    }

    /// <summary>Whether the settings of this switch show: it is on, and so is the tick for them beside it.</summary>
    internal static bool Open(ConfigEntry<bool> master)
    {
        if (!Details.TryGetValue(master, out ConfigEntry<bool> shows))
        {
            shows = master.ConfigFile.Bind("Menu", "Show" + master.Definition.Key, false,
                new ConfigDescription("The settings of " + master.Definition.Key + " show in the menu. Its own tick there is beside that switch.", null, new ConfigurationManagerAttributes { Browsable = false }));
            shows.SettingChanged += (_, _) => Show();
            Details[master] = shows;
        }
        return Plugin.On(master) && shows.Value;
    }

    // One row for a whole effect: on, and its settings.
    private static void Switch(ConfigEntryBase entry)
    {
        var master = (ConfigEntry<bool>)entry;
        bool on = GUILayout.Toggle(master.Value, master.Value ? "Enabled" : "Disabled", GUILayout.Width(90f));
        if (on != master.Value) master.Value = on;
        if (Details.TryGetValue(master, out ConfigEntry<bool> shows))
        {
            bool open = GUILayout.Toggle(shows.Value, "Show settings");
            if (open != shows.Value) shows.Value = open;
        }
        GUILayout.FlexibleSpace();
    }

    /// <summary>A button that shows or hides what is not finished yet.</summary>
    internal static void Experimental(ConfigEntryBase entry)
    {
        var shows = (ConfigEntry<bool>)entry;
        if (GUILayout.Button(shows.Value ? "Hide experimental" : "Show experimental", GUILayout.ExpandWidth(false))) shows.Value = !shows.Value;
        GUILayout.FlexibleSpace();
    }

    /// <summary>All settings are there now.</summary>
    internal static void Ready()
    {
        _ready = true;
        Show();
    }

    private static void Show()
    {
        if (!_ready) return;
        foreach ((ConfigurationManagerAttributes row, Func<bool> shows) in Rows)
        {
            bool now = shows();
            if (row.Browsable == now) continue;
            row.Browsable = now;
            _stale = true;
        }
    }

    /// <summary>The menu looks for its settings only as it opens. Not while it draws them, which is when they change.</summary>
    internal static void Poll()
    {
        if (!_stale) return;
        _stale = false;
        if (!Chainloader.PluginInfos.TryGetValue(Menu, out PluginInfo info) || info.Instance == null) return;
        Type menu = info.Instance.GetType();
        if (menu.GetProperty("DisplayingWindow")?.GetValue(info.Instance) is true) menu.GetMethod("BuildSettingList", Type.EmptyTypes)?.Invoke(info.Instance, null);
    }
}
