using System;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;

namespace EffectsPlus;

/// <summary>The presets as Configuration Manager shows them: a name to save as, and all there are.</summary>
internal sealed class LookPresetsMenu
{
    private readonly LookPresets _presets;
    private string _name = "", _sure, _said = "";
    private string[] _names = { };
    private float _next;

    internal LookPresetsMenu(LookPresets presets) => _presets = presets;

    internal void Draw(ConfigEntryBase _)
    {
        LookPresets presets = _presets;
        // Also what was put in the folder by hand. Only as a new drawing starts, as each has to have the same rows throughout.
        if (Event.current.type == EventType.Layout && Time.unscaledTime >= _next)
        {
            _next = Time.unscaledTime + 1f;
            Try(() => _names = presets.Names());
        }
        Action does = null;
        GUILayout.BeginVertical();
        GUILayout.BeginHorizontal();
        _name = GUILayout.TextField(_name, 40, GUILayout.ExpandWidth(true));
        string clean = LookPresets.Clean(_name);
        bool there = _names.Contains(clean, StringComparer.OrdinalIgnoreCase);
        if (GUILayout.Button(there ? "Overwrite" : "Save", GUILayout.Width(80f)))
            does = () =>
            {
                if (clean.Length == 0) { _said = "Type a name first."; return; }
                if (presets.Own(clean)) { _said = clean + " comes with the mod. Type another name."; return; }
                presets.Save(clean);
                _said = "Saved " + clean + ".";
            };
        GUILayout.EndHorizontal();
        foreach (string name in _names)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(name, GUILayout.ExpandWidth(true));
            if (GUILayout.Button("Load", GUILayout.Width(60f)))
                does = () =>
                {
                    presets.Load(name);
                    _name = name == LookPresets.Before || presets.Own(name) ? "" : name;
                    _said = "Loaded " + name + ".";
                };
            if (!presets.Own(name) && GUILayout.Button(_sure == name ? "Sure?" : "Delete", GUILayout.Width(60f)))
            {
                if (_sure == name) does = () => { presets.Delete(name); _said = "Deleted " + name + "."; };
                else _sure = name;
            }
            GUILayout.EndHorizontal();
        }
        GUILayout.Label(_said);
        GUILayout.EndVertical();
        if (does == null) return;
        _sure = null;
        _next = 0f;
        Try(does);
    }

    private void Try(Action does)
    {
        try { does(); }
        catch (Exception ex)
        {
            _said = "That did not work: " + ex.Message;
            Plugin.Logger.LogWarning(ex);
        }
    }
}
