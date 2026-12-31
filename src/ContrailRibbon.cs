using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace EffectsPlus;

/// <summary>
/// The contrail of one engine. Its shape only changes when it gets a point, about once a second in straight flight:
/// the shader moves its end with the engine, and drifts, widens and fades the rest.
/// </summary>
internal sealed class ContrailRibbon
{
    private const float Often = 0.1f, Seldom = 1f, Turn = 2f;     // seconds between points, in a turn and straight on, and degrees
    private const float Fastest = 5000f;     // m/s: further than that is a jump
    private const float Far = 150f;     // metres between points at most, or it could not bend smoothly in the wind

    private static readonly int Head = Shader.PropertyToID("_Head"), HeadWay = Shader.PropertyToID("_HeadWay"), Width = Shader.PropertyToID("_Width"), Length = Shader.PropertyToID("_Length"), Lasts = Shader.PropertyToID("_Life"), Tint = Shader.PropertyToID("_Tint"), Slows = Shader.PropertyToID("_Slows");
    private static readonly List<Vector3> At = new(), Ways = new();
    private static readonly List<Vector4> Its = new();
    private static readonly List<Vector2> Alongs = new();
    private static readonly List<int> Faces = new();

    // Along: metres from where it began.
    private readonly List<(Vector3 At, float Born, float Thick, float Along)> _points = new();
    private readonly Mesh _mesh = new() { name = "EffectsPlus contrail", hideFlags = HideFlags.HideAndDontSave };
    private readonly MaterialPropertyBlock _block = new();
    private Vector3 _head;
    private float _headAt, _thick;
    private bool _ended;

    private readonly float _life, _slows;
    private readonly bool _afar;

    /// <param name="width">At the end, in metres.</param>
    /// <param name="life">In seconds.</param>
    /// <param name="slows">Over how many seconds the air stops what was as fast as the missile that shed it. With 0 it stays where it is left.</param>
    /// <param name="afar">Whether it is seen past the end of the view.</param>
    internal ContrailRibbon(float width, float life, Color tint, float slows, bool afar)
    {
        _afar = afar;
        _life = life;
        _slows = slows;
        _block.SetFloat(Slows, slows);
        _block.SetFloat(Width, width);
        _block.SetFloat(Lasts, life);
        // Each starts elsewhere in the picture.
        _block.SetVector(Tint, new Vector4(tint.r, tint.g, tint.b, 10f * Random.value));
    }

    internal int Points => _points.Count;

    /// <summary>The engine is here now, in the game's world. False if it cannot have flown there.</summary>
    internal bool Fly(Vector3 at, float thick, float now)
    {
        if (_points.Count == 0) Add(at, thick, now);
        else if ((at - _head).magnitude > 100f + Fastest * (now - _headAt)) return false;
        _head = at;
        _headAt = now;
        _thick = thick;
        (Vector3 last, float born, _, _) = _points[_points.Count - 1];
        bool turns = _points.Count > 1 && Vector3.Angle(at - last, last - _points[_points.Count - 2].At) > Turn;
        if (now - born > (turns ? Often : Seldom) || (now - born > Often && (at - last).sqrMagnitude > Far * Far)) Add(at, thick, now);
        return true;
    }

    /// <summary>No more comes out of the engine. What there is stays until it has faded.</summary>
    internal void End()
    {
        if (_ended) return;
        _ended = true;
        Add(_head, _thick, _headAt);
    }

    internal bool Gone(float now) => _ended && now - _headAt > _life;

    internal void Destroy() => Object.Destroy(_mesh);

    internal void Draw(Material material, Transform world)
    {
        Vector3 way = _head - _points[_points.Count - 1].At;
        _block.SetVector(Head, new Vector4(_head.x, _head.y, _head.z, _thick));
        _block.SetVector(HeadWay, way);
        _block.SetFloat(Length, _points[_points.Count - 1].Along + way.magnitude);
        Graphics.DrawMesh(_mesh, world.localToWorldMatrix, material, world.gameObject.layer, null, 0, _block, ShadowCastingMode.Off, false);
    }

    private void Add(Vector3 at, float thick, float now)
    {
        _points.Add((at, now, thick, _points.Count == 0 ? 0f : _points[_points.Count - 1].Along + (at - _points[_points.Count - 1].At).magnitude));
        int old = 0;
        while (old < _points.Count - 2 && now - _points[old + 1].Born > _life) old++;
        _points.RemoveRange(0, old);

        At.Clear(); Ways.Clear(); Its.Clear(); Alongs.Clear(); Faces.Clear();
        int count = _points.Count + (_ended ? 0 : 1);
        float fastest = 0f;
        for (int i = 0; i < count; i++)
        {
            // One more at the engine, which the shader moves.
            int here = Mathf.Min(i, _points.Count - 1);
            Vector3 way = (_points[Mathf.Min(here + 1, _points.Count - 1)].At - _points[Mathf.Max(here - 1, 0)].At).normalized;
            float speed = Speed(here);
            fastest = Mathf.Max(fastest, speed);
            for (int side = -1; side <= 1; side += 2)
            {
                At.Add(_points[here].At);
                Ways.Add(way);
                Its.Add(new Vector4(side, _points[here].Born, _points[here].Thick, i == here ? 0f : 1f));
                Alongs.Add(new Vector2(_points[here].Along, speed));
            }
            if (i == 0) continue;
            int first = 2 * i - 2;
            Faces.Add(first); Faces.Add(first + 1); Faces.Add(first + 2);
            Faces.Add(first + 2); Faces.Add(first + 1); Faces.Add(first + 3);
        }
        _mesh.Clear();
        _mesh.SetVertices(At);
        _mesh.SetNormals(Ways);
        _mesh.SetUVs(0, Its);
        _mesh.SetUVs(1, Alongs);
        _mesh.SetTriangles(Faces, 0);
        // The engine goes on from here until the next point.
        Bounds bounds = _mesh.bounds;
        if (!_ended) bounds.Expand(_points.Count < 2 ? 2f * Fastest : 200f + 4f * Seldom * (at - _points[_points.Count - 2].At).magnitude / Mathf.Max(now - _points[_points.Count - 2].Born, Often));
        else bounds.Expand(200f);
        // As far as the shader can take a point.
        bounds.Expand(2f * (TrailWind.Fastest * _life + fastest * _slows));
        _mesh.bounds = _afar ? NearbyFlare.Everywhere : bounds;
    }

    /// <summary>How fast it flew by a point, in m/s.</summary>
    private float Speed(int here)
    {
        int from = Mathf.Max(here - 1, 0), to = Mathf.Min(here + 1, _points.Count - 1);
        // The last one can come right after the one before.
        while (from > 0 && _points[to].Born - _points[from].Born < 0.05f) from--;
        float time = _points[to].Born - _points[from].Born;
        return time > 0f ? (_points[to].Along - _points[from].Along) / time : 0f;
    }
}
