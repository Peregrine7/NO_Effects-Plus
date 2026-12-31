using System;
using System.Collections.Generic;
using UnityEngine;

namespace EffectsPlus;

/// <summary>
/// For motion blur: how the game's smoke ribbons move, those of missiles and of wingtips. A point of one starts as fast as what left it
/// and is slowed by the air, so each part of a ribbon blurs by its own way. Only a flat shape along the points, which is not drawn itself.
/// </summary>
internal static class TrailMotion
{
    private const float Range = 4000f;
    private const float Joins = 1f / 30f;     // seconds of its flight behind a missile in which smoke goes from its speed to its own: as long as the blur, which would else reach over the missile
    private const float Apart = 0.05f;     // of how far away they are: closer points than that look like one
    private const int MostPoints = 3000;

    private static readonly List<(ParticleSystem System, ParticleSystemRenderer Drawn, Transform From)> Known = new();
    private static readonly List<(float Away, int Which)> Near = new();
    private static readonly List<Mesh> Shapes = new();
    private static readonly List<Vector3> At = new(), Moved = new();
    private static readonly List<Vector3> More = new();
    private static readonly List<int> Faces = new();
    private static ParticleSystem.Particle[] _points = new ParticleSystem.Particle[256];
    private static float[] _left = new float[256];
    private static int[] _order = new int[256];
    private static Vector3[] _places = new Vector3[256];

    /// <param name="from">What leaves the ribbon.</param>
    internal static void Add(ParticleSystem system, Transform from)
    {
        if (system == null || !system.trails.enabled || system.trails.mode != ParticleSystemTrailMode.Ribbon
            || !system.TryGetComponent(out ParticleSystemRenderer drawn)) return;
        foreach ((ParticleSystem known, _, _) in Known)
            if (known == system) return;
        Known.Add((system, drawn, from));
    }

    /// <summary>Adds the shape of each ribbon in view, the nearest first.</summary>
    internal static void Collect(Vector3 eye, List<(Mesh, Matrix4x4)> to)
    {
        if (Datum.origin == null) return;
        Known.RemoveAll(trail => trail.System == null || trail.Drawn == null);
        Near.Clear();
        for (int i = 0; i < Known.Count; i++)
        {
            ParticleSystemRenderer drawn = Known[i].Drawn;
            if (!drawn.enabled || drawn.forceRenderingOff || !drawn.isVisible || !drawn.gameObject.activeInHierarchy) continue;
            float away = Mathf.Sqrt(drawn.bounds.SqrDistance(eye));
            if (away < Range) Near.Add((away, i));
        }
        Near.Sort((a, b) => a.Away.CompareTo(b.Away));
        int points = 0, shapes = 0;
        foreach ((_, int which) in Near)
        {
            ParticleSystem system = Known[which].System;
            int count = system.particleCount;
            if (count < 2 || points + count > MostPoints) continue;
            points += count;
            if (shapes == Shapes.Count) Shapes.Add(null);
            // Unity may take it away with a scene.
            if (Shapes[shapes] == null)
            {
                Shapes[shapes] = new Mesh { name = "EffectsPlus trail motion", hideFlags = HideFlags.HideAndDontSave };
                Shapes[shapes].MarkDynamic();
            }
            if (!Shape(system, Known[which].From, count, eye, Shapes[shapes])) continue;
            to.Add((Shapes[shapes++], Matrix4x4.Translate(eye)));
        }
    }

    // Relative to the eye. False if there is nothing left of it.
    private static bool Shape(ParticleSystem system, Transform from, int count, Vector3 eye, Mesh mesh)
    {
        if (count > _points.Length)
        {
            _points = new ParticleSystem.Particle[count * 2];
            _left = new float[count * 2];
            _order = new int[count * 2];
            _places = new Vector3[count * 2];
        }
        count = system.GetParticles(_points);
        for (int i = 0; i < count; i++)
        {
            _left[i] = _points[i].remainingLifetime;
            _order[i] = i;
        }
        Array.Sort(_left, _order, 0, count);
        Transform space = system.main.simulationSpace switch
        {
            ParticleSystemSimulationSpace.Local => system.transform,
            ParticleSystemSimulationSpace.Custom => system.main.customSimulationSpace,
            _ => null
        };
        Matrix4x4 world = space == null ? Matrix4x4.identity : space.localToWorldMatrix;
        for (int i = 0; i < count; i++) _places[i] = world.MultiplyPoint3x4(_points[_order[i]].position) - eye;
        float time = Time.deltaTime, half = 0.5f * system.trails.widthOverTrailMultiplier;
        if (from != null)
        {
            // The newest points leave a missile as fast as it flies, and can be ahead of it for a moment. It would be blurred as its smoke is.
            Vector3 leaves = from.position - eye, ahead = world.MultiplyVector(_points[_order[count - 1]].velocity).normalized;
            int all = count;
            while (count > 0 && Vector3.Dot(_places[count - 1] - leaves, ahead) > 0f) count--;
            // The oldest of those ends it at the nozzle.
            if (count < all) _places[count++] = leaves;
            if (count < 2) return false;
        }
        At.Clear(); Moved.Clear(); More.Clear(); Faces.Clear();
        Vector3 last = Vector3.positiveInfinity;
        for (int i = 0; i < count; i++)
        {
            if (i < count - 1 && (_places[i] - last).sqrMagnitude < Apart * Apart * _places[i].sqrMagnitude) continue;
            last = _places[i];
            ref ParticleSystem.Particle point = ref _points[_order[i]];
            Vector3 at = _places[i], along = _places[Mathf.Min(i + 1, count - 1)] - _places[Mathf.Max(i - 1, 0)], way = world.MultiplyVector(point.velocity) * time;
            float size = point.GetCurrentSize(system), age = Mathf.Clamp01(1f - point.remainingLifetime / Mathf.Max(point.startLifetime, 0.01f)), thick = point.startColor.a / 255f * (1f - age);
            // The points of a missile are up to 200 m apart. Only its newest is as fast as it is, and not all of the smoke up to the one before.
            if (from != null && i == count - 1 && At.Count > 0)
            {
                float whole = Vector3.Distance(at, _last), joins = world.MultiplyVector(point.velocity).magnitude * Joins;
                if (joins < whole)
                {
                    float there = 1f - joins / whole;
                    Edge(Vector3.Lerp(_last, at, there), along, half * Mathf.Lerp(_lastSize, size, there), _lastWay, Mathf.Lerp(_lastAge, age, there), Mathf.Lerp(_lastThick, thick, there));
                }
            }
            Edge(at, along, half * size, way, age, thick);
            (_last, _lastWay, _lastSize, _lastAge, _lastThick) = (at, way, size, age, thick);
        }
        mesh.Clear();
        mesh.SetVertices(At);
        mesh.SetUVs(1, More);
        mesh.SetUVs(2, Moved);
        mesh.SetTriangles(Faces, 0);
        return true;
    }

    private static Vector3 _last, _lastWay;
    private static float _lastSize, _lastAge, _lastThick;

    // From one side of the ribbon to the other here, and what is between that and the one before. The shader takes 1 to 3 for how far across it is.
    private static void Edge(Vector3 at, Vector3 along, float half, Vector3 way, float age, float thick)
    {
        Vector3 side = Vector3.Cross(along, at).normalized * half;
        At.Add(at - side);
        At.Add(at + side);
        Moved.Add(way);
        Moved.Add(way);
        More.Add(new Vector3(age, thick, 1f));
        More.Add(new Vector3(age, thick, 3f));
        int here = At.Count - 2;
        if (here == 0) return;
        Faces.Add(here - 2); Faces.Add(here - 1); Faces.Add(here);
        Faces.Add(here); Faces.Add(here - 1); Faces.Add(here + 1);
    }
}
