using System;
using System.Threading.Tasks;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace EffectsPlus;

/// <summary>Terrain: soft, by the map of <see cref="TerrainShade"/>. Detailed: near the camera also the game's own exact shadows.</summary>
public enum SmokeShadowQuality { Terrain, Detailed }

/// <summary>The grid of the map of the terrain: so many times wider than 160 m.</summary>
public enum TerrainShadowGrid { Low = 16, Medium = 8, High = 4, Ultra = 2 }

/// <summary>
/// Up to what height the terrain hides the sun, for each 320 m of the whole map or wider, for <c>TerrainShade.hlsl</c>. So all smoke has the terrain's
/// shadow at any distance for one look at a small picture, and its edges are soft. The game's own shadows end
/// 2 km from the camera, and are better up to there.
/// </summary>
internal static class TerrainShade
{
    private const int Rays = 8192, Strip = 256;
    private const float Cell = 160f;
    private const float Top = 10000f, Every = 0.5f;
    // The sun by 0.02 degrees: about 4 m of shadow height at 10 km behind a hill. Vector3.Angle can't tell so little.
    private const float Moved = 0.00035f;
    private static readonly int Picture = Shader.PropertyToID("_EffectsPlusShade"), Scale = Shader.PropertyToID("_EffectsPlusShadeScale"),
        Middle = Shader.PropertyToID("_Datum_OriginPosition"), Detailed = Shader.PropertyToID("_EffectsPlusShadeDetailed"),
        GridTimes = Shader.PropertyToID("_EffectsPlusShadeGrid");

    private static float[] Heights = { };
    private static ushort[] Halves = { };
    private static MapSettings _map;
    private static TerrainShadowGrid _grid;
    private static Texture2D _picture, _strip;
    private static Task _work;
    private static Vector3 _sun;
    private static float _cell, _next;
    private static float[] _tops, _nextTops, _mights, _nextMights, _peaks;
    private static Vector3 _checkedAt;
    // How much of the picture is sent, or -1.
    private static int _row = -1;
    private static int Size, _seen, _tries;
    private static bool _ready, _failed;
    private static volatile bool _peaked;
    private static volatile float _highest;

    /// <summary>Another one each time that the shadows are elsewhere at once, and not as the sun slowly moves.</summary>
    internal static int Jumps { get; private set; }

    /// <summary>No ground on the map is higher, and so no shadow of it. 0 while there is no map.</summary>
    internal static float Highest => _ready ? _highest : 0f;

    /// <summary>In each frame.</summary>
    internal static void Poll()
    {
        if (_failed) return;
        try
        {
            if (Haze.On || Plugin.On(Plugin.SmokeShadows) || Plugin.On(Plugin.FlareSmokeShadows) || Plugin.On(Plugin.HollowVortices) && Plugin.HollowVortexShadowQuality.Value != VortexShadowQuality.Off) Update();
            else if (_ready) Off();
        }
        catch (Exception ex)
        {
            _failed = true;
            Off();
            Plugin.Logger.LogWarning("Smoke stays without shadows of terrain. " + ex);
        }
    }

    /// <summary>How much of the sun gets to this place of the map past the terrain, as in <c>TerrainShade.hlsl</c>.</summary>
    internal static float Lit(Vector3 place)
    {
        if (!_ready) return 1f;
        float t = Mathf.Clamp01((place.y - At(_tops, place.x, place.z) + 20f) / 30f);
        return t * t * (3f - 2f * t);
    }

    /// <summary>How much of the ground around here is in the sun, from 9 places within 2 km.</summary>
    internal static float LitGround(Vector3 place)
    {
        if (!_ready) return 1f;
        float sum = 0f;
        for (int x = -1; x <= 1; x++)
        for (int z = -1; z <= 1; z++)
        {
            float east = place.x + x * 1500f, north = place.z + z * 1500f;
            sum += Lit(new Vector3(east, At(Heights, east, north), north));
        }
        return sum / 9f;
    }

    /// <summary>The same, but by a ray to the sun where the map is too coarse to tell, as at the edge of a shadow.</summary>
    internal static float LitByRay(Vector3 place) => _ready && Plugin.SmokeShadowQuality.Value == SmokeShadowQuality.Detailed && Unsure(place) ? Seen(Datum.originPosition + place) ? 1f : 0f : Lit(place);

    private static bool Unsure(Vector3 place)
    {
        return place.y > At(_tops, place.x, place.z) - 150f * (int)_grid && place.y < At(_mights, place.x, place.z);
    }

    private static bool Seen(Vector3 from) => !Physics.Raycast(from, _sun, 60000f, PhysicsLayers.StaticsMask, QueryTriggerInteraction.Ignore);

    private static float At(float[] of, float x, float z)
    {
        x = Mathf.Clamp(x / _cell + Size / 2 - 0.5f, 0f, Size - 1.001f);
        z = Mathf.Clamp(z / _cell + Size / 2 - 0.5f, 0f, Size - 1.001f);
        int i = (int)x, at = (int)z * Size + i;
        x -= i;
        z -= (int)z;
        return (of[at] * (1f - x) + of[at + 1] * x) * (1f - z) + (of[at + Size] * (1f - x) + of[at + Size + 1] * x) * z;
    }

    internal static void Update()
    {
        LevelInfo level = NetworkSceneSingleton<LevelInfo>.i;
        MapSettings loaded = level == null ? null : level.LoadedMapSettings;
        if (Datum.origin == null || loaded == null) return;
        Shader.SetGlobalFloat(Detailed, Plugin.SmokeShadowQuality.Value == SmokeShadowQuality.Detailed ? 1f : 0f);
        if (_map != loaded || _grid != Plugin.TerrainShadowGrid.Value)
        {
            if (_work is { IsCompleted: false }) return;
            _map = loaded;
            _grid = Plugin.TerrainShadowGrid.Value;
            float wide = Mathf.Max(loaded.MapSize.x, loaded.MapSize.y);
            Size = Mathf.Clamp(Mathf.RoundToInt(wide / Cell / (int)_grid), 2, 1024);
            _cell = wide / Size;
            if (Heights.Length != Size * Size)
            {
                Heights = new float[Size * Size];
                Halves = new ushort[Size * Size * 2];
                _tops = new float[Size * Size];
                _nextTops = new float[Size * Size];
                _mights = new float[Size * Size];
                _nextMights = new float[Size * Size];
                _peaks = new float[Size * Size];
            }
            _seen = _tries = 0;
            _row = -1;
            _checkedAt = Vector3.zero;
            _work = null;
            _next = 0f;
            Off();
        }
        if (_cell <= 0f) return;
        if (_seen < Heights.Length)
        {
            _peaked = false;
            Look();
            return;
        }
        if (_work is { IsCompleted: true })
        {
            Task done = _work;
            _work = null;
            if (done.IsFaulted) throw done.Exception.GetBaseException();
            _row = 0;
        }
        if (_row >= 0)
        {
            Show();
            if (_row >= 0) return;
            // By more than a degree at once, or for the first time.
            bool jumped = (_checkedAt - _sun).magnitude > 0.017f;
            _checkedAt = _sun;
            if (jumped)
            {
                Jumps++;
                Camera eye = Camera.main;
                if (eye != null) Check("around the camera", eye.transform.position - Datum.originPosition, 6000f);
                Check("on the map", Vector3.zero, 0.9f * _cell * Size);
            }
            if (!_ready) return;
        }
        if (_work != null || Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + Every;
        // Haze higher up is in the sun until some time after it has set down here.
        Light sun = Haze.On && level.sun != null && level.sun.transform.forward.y < 0.045f ? level.sun : level.GetActiveDirectLight();
        if (sun == null || (_sun + sun.transform.forward).magnitude < Moved && _ready) return;
        Vector3 toSun = _sun = -sun.transform.forward;
        float cell = _cell;
        float[] to = _nextTops, might = _nextMights, peaks = _peaks;
        int size = Size;
        _work = Task.Run(() =>
        {
            if (!_peaked)
            {
                Peaks(Heights, size, peaks);
                _highest = Mathf.Max(peaks);
            }
            _peaked = true;
            Reach(Heights, size, cell, toSun, to, Halves, 0);
            Reach(peaks, size, cell, toSun, might, Halves, 1);
        });
    }

    internal static void Off()
    {
        Shader.SetGlobalFloat(Scale, 0f);
        _ready = false;
        Jumps++;
        // So that it is back at once.
        _next = 0f;
    }

    // On the other processor cores, a few thousand places in each frame of the first second.
    private static void Look()
    {
        int count = Mathf.Min(Rays, Heights.Length - _seen);
        var rays = new NativeArray<RaycastCommand>(count, Allocator.TempJob);
        var hits = new NativeArray<RaycastHit>(count, Allocator.TempJob);
        try
        {
            Vector3 origin = Datum.originPosition;
            var what = new QueryParameters(PhysicsLayers.StaticsMask, false, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                int at = _seen + i;
                var from = new Vector3((at % Size + 0.5f - Size / 2) * _cell, Top, (at / Size + 0.5f - Size / 2) * _cell);
                rays[i] = new RaycastCommand(origin + from, Vector3.down, what, Top);
            }
            RaycastCommand.ScheduleBatch(rays, hits, 256).Complete();
            for (int i = 0; i < count; i++) Heights[_seen + i] = hits[i].distance > 0f ? Top - hits[i].distance : 0f;
            _seen += count;
        }
        finally
        {
            rays.Dispose();
            hits.Dispose();
        }
    }

    // A strip in each frame, as all of a fine map at once would hold the game up.
    private static void Show()
    {
        if (_picture == null || _picture.width != Size)
        {
            if (_picture != null) UnityEngine.Object.Destroy(_picture);
            if (_strip != null) UnityEngine.Object.Destroy(_strip);
            _picture = Picture2D(Size);
            _picture.Apply(false, true);
            _strip = Picture2D(Mathf.Min(Strip, Size));
        }
        int rows = Mathf.Min(_strip.height, Size - _row);
        if (rows < _strip.height) _row = Size - (rows = _strip.height);
        _strip.SetPixelData(Halves, 0, _row * Size * 2);
        _strip.Apply(false);
        Graphics.CopyTexture(_strip, 0, 0, 0, 0, Size, rows, _picture, 0, 0, 0, _row);
        _row += rows;
        if (_row < Size) return;
        _row = -1;
        Shader.SetGlobalTexture(Picture, _picture);
        Shader.SetGlobalFloat(GridTimes, (int)_grid);
        Shader.SetGlobalFloat(Scale, 1f / (_cell * Size));
        (_tops, _nextTops) = (_nextTops, _tops);
        (_mights, _nextMights) = (_nextMights, _mights);
        _ready = true;
    }

    private static Texture2D Picture2D(int rows) => new(Size, rows, TextureFormat.RGHalf, false, true)
    {
        name = "EffectsPlus terrain shade", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave
    };

    // Against real rays at a few places, for each new map and jump of the sun. If the ground isn't where it was seen, it is looked at again.
    private static void Check(string where, Vector3 middle, float wide)
    {
        const int places = 200;
        int ground = 0, dark = 0, wrongLit = 0, wrongDark = 0, sure = 0;
        for (int i = 1; i <= places; i++)
        {
            Vector3 origin = Datum.originPosition, place = new(middle.x + (i * 0.7548777f % 1f - 0.5f) * wide, 0f, middle.z + (i * 0.5698403f % 1f - 0.5f) * wide);
            place.y = Physics.Raycast(origin + place + Vector3.up * Top, Vector3.down, out RaycastHit hit, Top, PhysicsLayers.StaticsMask, QueryTriggerInteraction.Ignore) ? Top - hit.distance : 0f;
            if (Mathf.Abs(place.y - At(Heights, place.x, place.z)) < 150f * (int)_grid) ground++;
            // Half of them by the ground, half in the air.
            place.y += i % 2 == 0 ? 10f : 10f + i * 0.3247180f % 1f * 1500f;
            bool lit = Seen(origin + place);
            if (!lit) dark++;
            bool map = Lit(place) > 0.5f;
            if (map == lit) continue;
            if (map) wrongLit++;
            else wrongDark++;
            if (!Unsure(place)) sure++;
        }
        Plugin.Logger.LogInfo($"Shadows of terrain, sun at {Mathf.Asin(_sun.y) * Mathf.Rad2Deg:0.0} degrees: of {places} places {where} {dark} are in shadow by rays. The map alone has {wrongLit} wrongly lit and {wrongDark} wrongly dark, {sure} of them where it was sure. Ground {100 * ground / places}% as seen."
            + (((Vector3)Shader.GetGlobalVector(Middle) - Datum.originPosition).sqrMagnitude > 1f ? " The game's shaders have the map elsewhere!" : ""));
        if (ground >= places * 0.85f || _tries++ >= 3) return;
        _seen = 0;
        _checkedAt = Vector3.zero;
        Off();
    }

    // The highest that the ground may be around each place: a ridge between the places that were looked at is about as high as those beside it.
    private static void Peaks(float[] heights, int size, float[] to)
    {
        for (int z = 0; z < size; z++)
            for (int x = 0; x < size; x++)
            {
                float most = 0f;
                for (int b = Mathf.Max(z - 1, 0); b <= Mathf.Min(z + 1, size - 1); b++)
                    for (int a = Mathf.Max(x - 1, 0); a <= Mathf.Min(x + 1, size - 1); a++) most = Mathf.Max(most, heights[b * size + a]);
                to[z * size + x] = most + 15f;
            }
    }

    /// <summary>
    /// From the side of the map that is nearest to the sun, row by row: the shadow over a place comes down from the one before it, or
    /// starts at the ground there.
    /// </summary>
    internal static void Reach(float[] heights, int size, float cell, Vector3 toSun, float[] to, ushort[] halves, int part)
    {
        bool alongX = Mathf.Abs(toSun.x) >= Mathf.Abs(toSun.z);
        float ahead = alongX ? toSun.x : toSun.z, aside = alongX ? toSun.z : toSun.x;
        float flat = Mathf.Max(Mathf.Abs(ahead), 1e-4f), shift = aside / flat;
        float down = cell * Mathf.Max(toSun.y, 0.001f) / flat;
        int step = ahead >= 0f ? 1 : -1;
        var before = new float[size];
        var here = new float[size];
        for (int side = 0; side < size; side++) before[side] = -1000f;
        for (int n = 0; n < size; n++)
        {
            int row = step > 0 ? size - 1 - n : n;
            for (int side = 0; side < size; side++)
            {
                float from = Mathf.Clamp(side + shift, 0f, size - 1f);
                int low = Mathf.Min((int)from, size - 2);
                here[side] = Mathf.Max(Mathf.Lerp(before[low], before[low + 1], from - low) - down, -1000f);
                int at = alongX ? side * size + row : row * size + side;
                to[at] = here[side];
                halves[at * 2 + part] = Mathf.FloatToHalf(here[side]);
            }
            // What the next one gets: this shadow, or this ground if it is higher.
            for (int side = 0; side < size; side++) before[side] = Mathf.Max(here[side], heights[alongX ? side * size + row : row * size + side]);
        }
    }
}
