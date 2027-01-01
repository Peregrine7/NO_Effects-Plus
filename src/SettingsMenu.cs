using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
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

    private const string Top = "Main switches";
    internal const string Menu = "com.bepis.bepinex.configurationmanager";

    // The headings that the main switches stand under, in this order. Those of the whole mod have none.
    internal const string Whole = "", Motors = "Flares, rockets and missiles", Blasts = "Explosions", Trails = "Trails", Light = "Shadows and light", Picture = "Camera and picture", Unfinished = "Experimental";
    private static readonly string[] Groups = { Whole, Motors, Blasts, Trails, Light, Picture, Unfinished };

    private static readonly List<(ConfigurationManagerAttributes Row, Func<bool> Shows, ConfigEntryBase Entry, string Group)> Rows = new();
    // The first switch that shows under each heading, which draws it.
    private static readonly Dictionary<ConfigEntryBase, string> Headings = new();
    // The names of sections as they are given to the menu. Each is a string of its own, so that a section of another mod with the same name is not taken for it.
    private static readonly Dictionary<string, string> Sections = new();
    // Of settings that may show without doing anything: when they do. Else they are grey.
    private static readonly Dictionary<ConfigEntryBase, Func<bool>> Working = new();
    private static ConfigEntry<bool> _dark;
    private static Texture2D _band, _back;
    private static GUIStyle _bandStyle, _headingStyle;
    // Of the switches that have settings: whether those show.
    private static readonly Dictionary<ConfigEntryBase, ConfigEntry<bool>> Details = new();
    private static int _order = 10000;
    private static float _nameWidth = 260f;
    private static bool _ready, _stale;

    /// <param name="shows">When it does something, and null for always.</param>
    /// <param name="works">When it can be changed, if it shows without that too. Grey otherwise.</param>
    /// <param name="shown">Its name in the menu, if not the key.</param>
    /// <param name="advanced">Only shows with "Advanced settings" ticked in the menu.</param>
    /// <param name="draws">Draws its row in the menu itself.</param>
    /// <param name="top">Shows it with the switches of whole effects, under this heading. The .cfg file has it in its own section all the same.</param>
    internal static ConfigEntry<T> Bind<T>(ConfigFile config, string section, string key, T value, string text, Func<bool> shows, string shown = null, string top = null, AcceptableValueBase range = null, bool advanced = false, Action<ConfigEntryBase> draws = null, Func<bool> works = null)
    {
        if (top != null)
        {
            Action<ConfigEntryBase> value_ = draws ?? Switch;
            var name = new GUIContent(shown ?? key, text);
            draws = its => Main(its, name, value_);
        }
        else if (!Sections.ContainsKey(section)) Sections[section] = new string(section.ToCharArray());
        int order = _order-- - 1000 * (top == null ? 0 : Array.IndexOf(Groups, top));
        var row = new ConfigurationManagerAttributes { DispName = shown, Category = top != null ? Top : Sections[section], Order = order, IsAdvanced = advanced ? true : null, CustomDrawer = draws, HideSettingName = draws != null ? true : null, HideDefaultButton = draws != null && top == null ? true : null };
        ConfigEntry<T> entry = config.Bind(section, key, value, new ConfigDescription(text, range, row));
        Rows.Add((row, shows ?? (() => true), entry, top));
        if (works != null) Working[entry] = works;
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

    // A row of the main switches. The menu has begun a row already, so a heading goes between that and a new one.
    private static void Main(ConfigEntryBase entry, GUIContent name, Action<ConfigEntryBase> value)
    {
        if (Headings.TryGetValue(entry, out string heading))
        {
            _headingStyle ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, fontSize = 14, margin = new RectOffset(4, 4, 12, 2) };
            GUILayout.EndHorizontal();
            GUILayout.Label(heading, _headingStyle);
            GUILayout.BeginHorizontal();
        }
        GUILayout.Label(name, GUILayout.Width(_nameWidth));
        value(entry);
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
        foreach ((ConfigurationManagerAttributes row, Func<bool> shows, _, _) in Rows)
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
        Headings.Clear();
        foreach ((ConfigurationManagerAttributes row, _, ConfigEntryBase entry, string group) in Rows)
            if (row.Browsable == true && !string.IsNullOrEmpty(group) && !Headings.ContainsValue(group)) Headings[entry] = group;
        if (!Chainloader.PluginInfos.TryGetValue(Menu, out PluginInfo info) || info.Instance == null) return;
        Type menu = info.Instance.GetType();
        // As wide as the names of all other settings.
        if (AccessTools.Property(menu, "LeftColumnWidth")?.GetValue(info.Instance) is int wide && wide > 0) _nameWidth = wide;
        if (menu.GetProperty("DisplayingWindow")?.GetValue(info.Instance) is true) menu.GetMethod("BuildSettingList", Type.EmptyTypes)?.Invoke(info.Instance, null);
    }

    /// <summary>A switch for the background of the whole menu, which is light grey behind white text.</summary>
    internal static void BindDark(ConfigFile config) => _dark = Bind(config, "Menu", "DarkMenu", true,
        "Makes the background of this settings menu dark, so that its white text is easy to read. That is for the settings of all mods, as they share it. Applies at once.", null, "Dark Settings Menu", Whole);

    /// <summary>Puts a dark band behind the names of this mod's sections in the menu, and a dark background behind all of it.</summary>
    internal static void Initialize(Harmony harmony)
    {
        if (!Chainloader.PluginInfos.TryGetValue(Menu, out PluginInfo info) || info.Instance == null) return;
        Type fields = info.Instance.GetType().Assembly.GetType("ConfigurationManager.SettingFieldDrawer");
        MethodInfo header = fields == null ? null : AccessTools.Method(fields, "DrawCategoryHeader", new[] { typeof(string) });
        if (header != null) harmony.Patch(header, new HarmonyMethod(typeof(SettingsMenu), nameof(Header)));
        MethodInfo window = AccessTools.Method(info.Instance.GetType(), "SettingsWindow", new[] { typeof(int) });
        if (window != null) harmony.Patch(window, new HarmonyMethod(typeof(SettingsMenu), nameof(Background)));
        MethodInfo row = AccessTools.Method(info.Instance.GetType(), "DrawSingleSetting");
        if (row != null) harmony.Patch(row, new HarmonyMethod(typeof(SettingsMenu), nameof(Dim)), finalizer: new HarmonyMethod(typeof(SettingsMenu), nameof(Undim)));
    }

    private static void Dim(object __0, out bool __state)
    {
        __state = GUI.enabled && AccessTools.Property(__0.GetType(), "Entry")?.GetValue(__0) is ConfigEntryBase entry && Working.TryGetValue(entry, out Func<bool> works) && !works();
        if (__state) GUI.enabled = false;
    }

    // Only after a grey row: an open list turns off the rows after it, which lie behind it and would take its clicks.
    private static void Undim(bool __state)
    {
        if (__state) GUI.enabled = true;
    }

    // The window is see-through once it was moved. This also covers its title, so that is drawn again. What is past its edge is cut off.
    private static void Background()
    {
        if (!_dark.Value || Event.current.type != EventType.Repaint) return;
        GUI.DrawTexture(new Rect(0f, 0f, 10000f, 10000f), _back ??= Plain(0.32f));
        GUI.Label(new Rect(8f, 0f, 400f, 22f), "Plugin / mod settings");
    }

    private static bool Header(string __0)
    {
        if (__0 == null || !Sections.TryGetValue(__0, out string ours) || !ReferenceEquals(ours, __0)) return true;
        _bandStyle ??= new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = 14, stretchWidth = true, padding = new RectOffset(6, 6, 5, 5), margin = new RectOffset(0, 0, 14, 6),
            normal = new GUIStyleState { background = _band ??= Plain(0.1f), textColor = Color.white }
        };
        GUILayout.Label(__0, _bandStyle);
        return false;
    }

    private static Texture2D Plain(float grey)
    {
        var made = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
        made.SetPixel(0, 0, new Color(grey, grey, grey, 1f));
        made.Apply();
        return made;
    }
}
