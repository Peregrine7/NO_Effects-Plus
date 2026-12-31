using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace EffectsPlus;

/// <summary>The game's map of its clouds' shadows, for what the processor lights. It is on the graphics card, so this has it from a moment ago.</summary>
// shortcut: only of the volumetric clouds, read the picture of the older ones too if someone flies without the new clouds.
internal static class CloudShadowMap
{
    private const float Every = 0.25f;
    private static float[] _map;
    private static int _wide, _high;
    private static Matrix4x4 _toMap, _wanted;
    private static bool _asked;
    private static float _askedAt = float.NegativeInfinity, _hasAt = float.NegativeInfinity;

    /// <summary>Asks for a new one, if it is time. For as long as someone uses it.</summary>
    internal static void Update()
    {
        LevelInfo level = NetworkSceneSingleton<LevelInfo>.i;
        float now = Time.unscaledTime;
        if (_asked || now - _askedAt < Every || level == null || !SystemInfo.supportsAsyncGPUReadback) return;
        _askedAt = now;
        Light sun = level.sun;
        if (sun == null || !sun.isActiveAndEnabled || sun.cookie is not RenderTexture map || !map.IsCreated() || !sun.TryGetComponent(out UniversalAdditionalLightData its)) return;
        Vector2 size = its.lightCookieSize, middle = its.lightCookieOffset;
        // From a place in the mission to one on the map, 0 to 1.
        _wanted = Matrix4x4.TRS(new Vector3(0.5f - middle.x / size.x, 0.5f - middle.y / size.y), Quaternion.identity, new Vector3(1f / size.x, 1f / size.y, 1f)) * sun.transform.worldToLocalMatrix * Matrix4x4.Translate(Datum.originPosition);
        _asked = true;
        AsyncGPUReadback.Request(map, 0, TextureFormat.RFloat, Got);
    }

    private static void Got(AsyncGPUReadbackRequest request)
    {
        _asked = false;
        if (request.hasError) return;
        NativeArray<float> data = request.GetData<float>();
        if (_map == null || _map.Length != data.Length) _map = new float[data.Length];
        data.CopyTo(_map);
        (_wide, _high, _toMap, _hasAt) = (request.width, request.height, _wanted, Time.unscaledTime);
    }

    /// <summary>How much of the sun gets past the clouds to this place in the mission.</summary>
    internal static float Lit(Vector3 place)
    {
        // None for a while: there are no such clouds, or no sun.
        if (_map == null || Time.unscaledTime - _hasAt > 5f) return 1f;
        Vector3 at = _toMap.MultiplyPoint3x4(place);
        float x = Mathf.Clamp(at.x * _wide - 0.5f, 0f, _wide - 1.001f), y = Mathf.Clamp(at.y * _high - 0.5f, 0f, _high - 1.001f);
        int i = (int)x, row = (int)y * _wide + i;
        x -= i;
        y -= (int)y;
        float lit = Mathf.Lerp(Mathf.Lerp(_map[row], _map[row + 1], x), Mathf.Lerp(_map[row + _wide], _map[row + _wide + 1], x), y);
        return Mathf.Lerp(Mathf.Clamp01(lit), 1f, HighSun.AboveClouds(place.y));
    }
}
