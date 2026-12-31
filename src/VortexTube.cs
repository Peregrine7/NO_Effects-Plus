using System.Collections.Generic;
using UnityEngine;

namespace EffectsPlus;

/// <summary>The mesh of a wingtip vortex: a tube along the points of the game's trail.</summary>
internal sealed class VortexTube
{
    private const int Sides = 14, Rings = 48;

    private const float Forms = 0.5f;     // metres

    internal readonly Mesh Mesh = new() { name = "EffectsPlus vortex", hideFlags = HideFlags.HideAndDontSave };
    private readonly List<Vector3> _at = new(), _normals = new(), _path = new(), _rings = new(), _moved = new(), _more = new();
    private readonly List<Vector4> _axes = new();
    private readonly List<Vector2> _uv = new();
    private readonly List<int> _faces = new();

    private static readonly Vector2[] Around = Circle();

    internal VortexTube() => Mesh.MarkDynamic();

    private static Vector2[] Circle()
    {
        var circle = new Vector2[Sides + 1];
        for (int k = 0; k <= Sides; k++) circle[k] = new Vector2(Mathf.Cos(k * 2f * Mathf.PI / Sides), Mathf.Sin(k * 2f * Mathf.PI / Sides));
        return circle;
    }

    /// <summary>How wide it is, in metres from the middle, at an age from 0 to 1.</summary>
    internal static float Radius(float age) => 0.07f + 0.17f * (1f - Mathf.Exp(-6f * age)) + 0.16f * age;

    /// <param name="points">From the newest, at the wingtip, to the oldest.</param>
    /// <param name="ages">From 0 to 1.</param>
    /// <param name="much">How much vapour there is at each.</param>
    /// <param name="places">Where each is in the pattern, in metres, which stays the same for as long as it lasts.</param>
    /// <param name="moved">How far each has come since the last frame, for motion blur.</param>
    internal void Build(List<Vector3> points, List<float> ages, List<float> much, List<float> places, List<Vector3> moved)
    {
        _at.Clear(); _normals.Clear(); _more.Clear(); _axes.Clear(); _uv.Clear(); _faces.Clear(); _path.Clear(); _rings.Clear(); _moved.Clear();
        int count = points.Count;
        // The game pushes each point aside at random, which would put kinks in it. The first stays at the wingtip.
        int widest = Mathf.Max(1, Mathf.RoundToInt(count * 0.08f));
        for (int i = 0; i < count; i++)
        {
            int reach = Mathf.Min(widest, Mathf.Min(i, count - 1 - i));
            Vector3 sum = Vector3.zero;
            float all = 0f;
            for (int k = -reach; k <= reach; k++)
            {
                float weight = reach + 1 - Mathf.Abs(k);
                sum += points[i + k] * weight;
                all += weight;
            }
            _path.Add(sum / all);
        }
        // Most aircraft leave few points: a curve through them.
        int parts = Mathf.Max(1, Mathf.CeilToInt(Rings / (float)(count - 1)));
        for (int i = 0; i < count - 1; i++)
            for (int k = 0; k < parts; k++) _rings.Add(Between(i, (float)k / parts));
        _rings.Add(_path[count - 1]);
        count = _rings.Count;
        // The older, the more it wanders, in slow bends and quicker wobbles that go on changing.
        for (int i = 1; i < count; i++)
        {
            float age = Of(ages, i, parts), place = Of(places, i, parts);
            _rings[i] += age * (0.75f * Wander(place * 0.28f, age * 0.7f) + 0.35f * Wander(place * 0.9f + 50f, age * 1.6f));
        }

        Vector3 side = Vector3.zero;
        float along = 0f;
        for (int i = 0; i < count; i++)
        {
            Vector3 axis = (_rings[Mathf.Min(i + 1, count - 1)] - _rings[Mathf.Max(i - 1, 0)]).normalized;
            if (axis == Vector3.zero) axis = Vector3.forward;
            // Carried along from ring to ring, so that the tube does not twist where it bends.
            side = i == 0 ? Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right) : Vector3.ProjectOnPlane(side, axis);
            if (side.sqrMagnitude < 1e-6f) side = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right);
            side.Normalize();
            Vector3 up = Vector3.Cross(axis, side);
            float age = Of(ages, i, parts), vapour = Of(much, i, parts), place = Of(places, i, parts), radius = Radius(age);
            // It forms out of nothing behind the wingtip.
            if (i > 0) along += (_rings[i] - _rings[i - 1]).magnitude;
            float formed = Mathf.SmoothStep(0f, 1f, along / Forms);
            vapour *= formed;
            radius *= Mathf.Lerp(0.3f, 1f, formed);
            Vector3 came = Of(moved, i, parts);
            for (int k = 0; k <= Sides; k++)
            {
                Vector3 normal = side * Around[k].x + up * Around[k].y;
                _at.Add(_rings[i] + normal * radius);
                _normals.Add(normal);
                _axes.Add(axis);
                _uv.Add(new Vector2((float)k / Sides, place));
                _more.Add(new Vector3(age, vapour, radius));
                _moved.Add(came);
                if (i == 0 || k == 0) continue;
                int here = _at.Count - 1, before = here - Sides - 1;
                _faces.Add(before - 1); _faces.Add(before); _faces.Add(here);
                _faces.Add(before - 1); _faces.Add(here); _faces.Add(here - 1);
            }
        }
        Mesh.Clear();
        Mesh.SetVertices(_at);
        Mesh.SetNormals(_normals);
        Mesh.SetTangents(_axes);
        Mesh.SetUVs(0, _uv);
        Mesh.SetUVs(1, _more);
        Mesh.SetUVs(2, _moved);
        Mesh.SetTriangles(_faces, 0);
    }

    private static float Of(List<float> values, int ring, int parts)
    {
        int at = ring / parts;
        return at >= values.Count - 1 ? values[values.Count - 1] : Mathf.Lerp(values[at], values[at + 1], ring % parts / (float)parts);
    }

    private static Vector3 Of(List<Vector3> values, int ring, int parts)
    {
        int at = ring / parts;
        return at >= values.Count - 1 ? values[values.Count - 1] : Vector3.Lerp(values[at], values[at + 1], ring % parts / (float)parts);
    }

    private static Vector3 Wander(float place, float time) => new(
        Mathf.PerlinNoise(place, time + 3.1f) - 0.5f, Mathf.PerlinNoise(place, time + 27.4f) - 0.5f, Mathf.PerlinNoise(place, time + 51.7f) - 0.5f);

    // A Catmull-Rom curve.
    private Vector3 Between(int i, float t)
    {
        Vector3 b = _path[i], c = _path[i + 1], a = i > 0 ? _path[i - 1] : b + b - c, d = i + 2 < _path.Count ? _path[i + 2] : c + c - b;
        return b + 0.5f * t * (c - a + t * (2f * a - 5f * b + 4f * c - d + t * (3f * (b - c) + d - a)));
    }
}
