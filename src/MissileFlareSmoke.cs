using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EffectsPlus;

/// <summary>With the mod Better Flares: it draws the trails of some missiles, as if each were the smoke of a flare. It has no API, so by reflection.</summary>
internal static class MissileFlareSmoke
{
    // It has a flare leave less smoke for each metre the faster it goes, and a missile would leave hardly any. So it is told this speed, in m/s, at which a flare's trail is thick.
    private const float ToldSpeed = 120f;

    private sealed class Trail
    {
        internal TrailEmitter Emitter;
        internal Transform Nozzle, Missile;
        /// <summary>Where the smoke starts, in metres behind the nozzle: else it would cover the flame.</summary>
        internal float Behind;
        /// <summary>The game's own smoke, which is hidden for as long as Better Flares draws this one.</summary>
        internal readonly List<Renderer> Stock = new();
        internal Vector3 Last;
        internal int Id;
    }

    private static readonly List<Trail> Trails = new();
    private static readonly object[] BeginWith = new object[4], MoveWith = new object[5], One = new object[1], EndedWith = new object[2];
    private static FieldInfo _now, _look, _book, _heads, _headBuffer, _burning, _slotOf, _smokeMaterial, _place;
    private static MethodInfo _begin, _move, _end, _began, _ended;
    private static bool _works;

    internal static void Initialize(Harmony harmony)
    {
        Type driver = AccessTools.TypeByName("BetterFlares.FlareLook"), look = AccessTools.TypeByName("BetterFlares.IFlareLook"), ribbon = AccessTools.TypeByName("BetterFlares.RibbonLook"),
            book = AccessTools.TypeByName("BetterFlares.FlareBook");
        if (driver == null) return;
        if (look != null && ribbon != null && book != null)
        {
            _now = AccessTools.Field(driver, "now");
            _look = AccessTools.Field(driver, "look");
            _book = AccessTools.Field(driver, "book");
            _heads = AccessTools.Field(ribbon, "heads");
            _headBuffer = AccessTools.Field(ribbon, "headBuffer");
            _burning = AccessTools.Field(ribbon, "burning");
            _slotOf = AccessTools.Field(ribbon, "slotOf");
            _smokeMaterial = AccessTools.Field(ribbon, "smokeMaterial");
            _place = _heads?.FieldType.GetElementType() is { } head ? AccessTools.Field(head, "P") : null;
            _begin = AccessTools.Method(look, "Begin", new[] { typeof(Vector3), typeof(Vector3), typeof(float), typeof(float) });
            _move = AccessTools.Method(look, "Move", new[] { typeof(int), typeof(Vector3), typeof(Vector3), typeof(float), typeof(float) });
            _end = AccessTools.Method(look, "End", new[] { typeof(int) });
            _began = AccessTools.Method(book, "Began", new[] { typeof(int) });
            _ended = AccessTools.Method(book, "Ended", new[] { typeof(int), typeof(float) });
        }
        MethodInfo frame = AccessTools.Method(driver, "Frame", Type.EmptyTypes), stop = AccessTools.Method(driver, "Stop", Type.EmptyTypes), set = ribbon == null ? null : AccessTools.Method(ribbon, "Set");
        ParameterInfo[] takes = set?.GetParameters();
        if (_now == null || _look == null || _book?.FieldType != book || _headBuffer?.FieldType != typeof(ComputeBuffer) || _burning?.FieldType != typeof(List<int>) || _slotOf?.FieldType != typeof(Dictionary<int, int>)
            || _smokeMaterial?.FieldType != typeof(Material) || _place?.FieldType != typeof(Vector3) || _begin?.ReturnType != typeof(int) || _move == null || _end == null || _began == null || _ended == null
            || frame is not { IsStatic: true } || stop == null || takes.Length != 4 || takes[0].ParameterType != typeof(Material))
        {
            Plugin.Logger.LogWarning("Better Flares: not a version this mod knows, so the setting ManpadsFlareSmoke does nothing.");
            return;
        }
        // It runs this right after the camera has moved, and then draws.
        harmony.Patch(frame, prefix: new HarmonyMethod(typeof(MissileFlareSmoke), nameof(Follow)));
        harmony.Patch(stop, postfix: new HarmonyMethod(typeof(MissileFlareSmoke), nameof(Forget)));
        // Before FlareSmokeLight copies the flares.
        harmony.Patch(set, postfix: new HarmonyMethod(typeof(MissileFlareSmoke), nameof(HideFlames)) { priority = Priority.First });
        _works = true;
    }

    /// <summary>As a motor lights.</summary>
    /// <param name="behind">Where its flame ends, in metres from the nozzle.</param>
    /// <param name="nozzleSmoke">The motor's particles: those that are no fire get hidden with the trail.</param>
    internal static void On(Transform missile, float behind, ParticleSystem[] nozzleSmoke, TrailEmitter[] trails)
    {
        if (!_works || !BetterFlaresSmoke.Active) return;
        foreach (TrailEmitter emitter in trails)
        {
            if (emitter == null || MotorFire.Emits(emitter) is not { } nozzle || nozzle == null) continue;
            var trail = new Trail { Emitter = emitter, Nozzle = nozzle, Missile = missile, Behind = behind };
            if (MotorFire.Smoke(emitter) is { } smoke && smoke != null && smoke.TryGetComponent(out ParticleSystemRenderer drawn)) trail.Stock.Add(drawn);
            foreach (ParticleSystem each in nozzleSmoke)
                if (each != null && each.TryGetComponent(out ParticleSystemRenderer puffs) && FireColour.Of(puffs) == null) trail.Stock.Add(puffs);
            Trails.Add(trail);
        }
    }

    private static void Follow()
    {
        if (Trails.Count == 0) return;
        try
        {
            object driver = _now.GetValue(null), look = driver == null ? null : _look.GetValue(driver);
            float time = Time.deltaTime;
            for (int i = Trails.Count - 1; i >= 0; i--)
            {
                Trail trail = Trails[i];
                if (trail.Emitter == null || trail.Nozzle == null || trail.Missile == null || !trail.Emitter.isActiveAndEnabled)
                {
                    End(driver, look, trail);
                    Trails.RemoveAt(i);
                }
                else if (look != null && time > 0f) Move(driver, look, trail, time);
            }
        }
        catch (Exception ex)
        {
            _works = false;
            Forget();
            Trails.Clear();
            Plugin.Logger.LogWarning("Missiles keep the game's own smoke. " + ex);
        }
    }

    private static void Move(object driver, object look, Trail trail, float time)
    {
        Vector3 place = trail.Nozzle.GlobalPosition().AsVector3() - trail.Missile.forward * trail.Behind, way = place - trail.Last;
        trail.Last = place;
        if (trail.Id == 0)
        {
            if (!BetterFlaresSmoke.Active) return;
            BeginWith[0] = place;
            BeginWith[1] = trail.Missile.forward * ToldSpeed;
            BeginWith[2] = 0f;
            BeginWith[3] = UnityEngine.Random.value;
            int id = (int)_begin.Invoke(look, BeginWith);
            // It has no room for more.
            if (id <= 0) return;
            trail.Id = id;
            One[0] = id;
            _began.Invoke(_book.GetValue(driver), One);
            Show(trail, false);
            return;
        }
        // Further than any missile flies in a frame: the replay jumped. The next frame starts a new trail.
        if (way.sqrMagnitude > 200f * 200f)
        {
            End(driver, look, trail);
            return;
        }
        if (way.sqrMagnitude < 0.0001f) return;
        MoveWith[0] = trail.Id;
        MoveWith[1] = place;
        MoveWith[2] = way.normalized * ToldSpeed;
        // It leaves smoke by the root of this.
        float thick = MotorFire.Smoke(trail.Emitter) is { } smoke && smoke != null && smoke.TryGetComponent(out MissileTrail own) ? own.Thick : 1f;
        MoveWith[3] = thick * thick;
        MoveWith[4] = time;
        _move.Invoke(look, MoveWith);
    }

    /// <summary>What it has left stays in the air, for as long as the smoke of flares.</summary>
    private static void End(object driver, object look, Trail trail)
    {
        if (trail.Id == 0 || look == null) return;
        One[0] = trail.Id;
        _end.Invoke(look, One);
        EndedWith[0] = trail.Id;
        EndedWith[1] = Time.time;
        _ended.Invoke(_book.GetValue(driver), EndedWith);
        trail.Id = 0;
    }

    /// <summary>Better Flares has cleared all of its smoke.</summary>
    private static void Forget()
    {
        foreach (Trail trail in Trails)
        {
            if (trail.Id != 0) Show(trail, true);
            trail.Id = 0;
        }
    }

    private static void Show(Trail trail, bool stock)
    {
        foreach (Renderer drawn in trail.Stock)
            if (drawn != null) drawn.enabled = stock;
    }

    /// <summary>It draws a flare at the head of each trail, with sparks and light on other smoke. A missile has its own flame, so its flare goes far below the ground.</summary>
    private static void HideFlames(object __instance, Material __0)
    {
        if (!_works || Trails.Count == 0) return;
        try
        {
            // The first of several times in a frame.
            if (!ReferenceEquals(__0, _smokeMaterial.GetValue(__instance))) return;
            var slots = (Dictionary<int, int>)_slotOf.GetValue(__instance);
            var burning = (List<int>)_burning.GetValue(__instance);
            var heads = (Array)_heads.GetValue(__instance);
            foreach (Trail trail in Trails)
            {
                if (trail.Id == 0 || !slots.TryGetValue(trail.Id, out int slot) || burning.IndexOf(slot) is var at && at < 0) continue;
                object head = heads.GetValue(at);
                _place.SetValue(head, Vector3.down * 100000f);
                heads.SetValue(head, at);
                ((ComputeBuffer)_headBuffer.GetValue(__instance)).SetData(heads, at, at, 1);
            }
        }
        catch (Exception ex)
        {
            _works = false;
            Plugin.Logger.LogWarning("Missiles keep the game's own smoke. " + ex);
        }
    }
}
