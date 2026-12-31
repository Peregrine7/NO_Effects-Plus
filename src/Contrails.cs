using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace EffectsPlus;

/// <summary>
/// White trails behind jets, rockets and missiles that burn high up, where it is cold, and not where there is no air left to speak of.
/// The game has a switch for contrails too, but never sets the heights for it, so it leaves none.
/// </summary>
internal static class Contrails
{
    private const float Begins = 500f;     // metres above the set altitude until they are at their thickest
    private const float Thins = 20000f, Space = 30000f;     // the game's air is down to 7% and to under 1%
    private const float LookEach = 0.5f, Apart = 0.75f;
    private const float JetWidth = 110f, MissileWidth = 70f, BallisticWidth = 150f, ReentryWidth = 45f;     // at the end
    private const float ReentrySlows = 0.4f;     // seconds, as for the smoke of motors
    // shortcut: more engines than this at once leave none, raise it if a big battle needs it
    private const int Most = 200;

    private static readonly int Now = Shader.PropertyToID("_Now"), Wind = Shader.PropertyToID("_Wind"), WindWay = Shader.PropertyToID("_WindWay"), Lit = Shader.PropertyToID("_Light"), Sunlit = Shader.PropertyToID("_SunLight"), Picture = Shader.PropertyToID("_MainTex"), Base = Shader.PropertyToID("_BaseMap");
    private static readonly AccessTools.FieldRef<JetNozzle, Transform> Thrust = AccessTools.FieldRefAccess<JetNozzle, Transform>("thrustTransform");
    private static readonly AccessTools.FieldRef<JetNozzle, float> Ratio = AccessTools.FieldRefAccess<JetNozzle, float>("thrustRatio");
    private static readonly List<Flight> Flights = new();
    private static readonly HashSet<Unit> Flying = new();
    private static readonly List<ContrailRibbon> Ribbons = new();
    private static Material _material;
    private static Transform _world;
    private static float _lookAt;
    private static bool _high;

    private sealed class Flight
    {
        internal Unit Unit;
        internal JetNozzle[] Jets;
        // The nozzles of each contrail: those of a side are one.
        internal Transform[][] Nozzles;
        internal ContrailRibbon[] Ribbons;
        // Only of re-entry.
        internal float Slows;

        /// <summary>From 0 to 1. A missile's goes on with its smoke once the motor has burnt out.</summary>
        internal float Leaves => Unit == null ? 0f : Unit is Missile missile ? Mathf.Max(Thick(missile), Slows > 0f || missile.EngineOn() ? 0f : Contrails.Thick(Height(missile)) * MissileTrail.After(missile)) : Jets.Any(jet => jet != null && Ratio(jet) > 0.05f) ? Contrails.Thick(Height(Unit)) : 0f;
    }

    internal static void Poll()
    {
        Transform world = Datum.origin;
        bool high = Plugin.On(Plugin.Contrails), on = (high || Plugin.On(Plugin.ReentryGlow) && Plugin.ReentryTrail.Value || Ribbons.Count > 0 && Plugin.Enabled.Value) && world != null;
        bool ends = _high && !high;
        _high = high;
        if (!on || ends || world != _world || Replay.Seeking) Clear();
        _world = world;
        if (!on) return;
        float now = Time.time;
        if (Mathf.Abs(now - _lookAt) > LookEach)
        {
            _lookAt = now;
            foreach (Unit unit in UnitRegistry.allUnits)
                if (unit is Aircraft or Missile && !Flying.Contains(unit) && Ribbons.Count < Most && (unit is Missile missile ? Thick(missile) : Thick(Height(unit))) > 0f) Begin(unit);
        }
        for (int i = Flights.Count - 1; i >= 0; i--)
        {
            Flight flight = Flights[i];
            float thick = flight.Leaves;
            bool goes = thick > 0f;
            for (int side = 0; goes && side < flight.Ribbons.Length; side++) goes = Middle(flight.Nozzles[side], out Vector3 at) && flight.Ribbons[side].Fly(_world.InverseTransformPoint(at), thick, now);
            if (goes) continue;
            foreach (ContrailRibbon ribbon in flight.Ribbons) ribbon.End();
            Flights.RemoveAt(i);
            Flying.Remove(flight.Unit);
        }
        if (Ribbons.Count == 0) return;
        if (_material == null)
        {
            _material = ModShaders.Material("Contrail");
            Material smoke = FirePictures.Named("smokeRibbonScatter");
            _material.SetTexture(Picture, smoke != null ? smoke.GetTexture(Base) : Texture2D.whiteTexture);
        }
        WingtipVortex.Lights(out _, out Color sun, out Color sky, out Color ground);
        // As the flat smoke trails are lit.
        _material.SetVector(Lit, 0.5f * (sky + ground));
        _material.SetVector(Sunlit, 0.5f * sun);
        _material.SetVector(Wind, TrailWind.Mission);
        _material.SetFloat(WindWay, TrailWind.Way);
        _material.SetFloat(Now, now);
        for (int i = Ribbons.Count - 1; i >= 0; i--)
        {
            if (Ribbons[i].Points > 0 && !Ribbons[i].Gone(now)) Ribbons[i].Draw(_material, _world);
            else
            {
                Ribbons[i].Destroy();
                Ribbons.RemoveAt(i);
            }
        }
    }

    /// <summary>From 0 to 1, by the height above the sea in metres.</summary>
    internal static float Thick(float height) => !_high ? 0f :
        Mathf.Clamp01((height - Plugin.ContrailAltitude.Value) / Begins) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Thins, Space, height)));

    /// <summary>High up while its motor burns, and wherever it glows as it comes back down.</summary>
    private static float Thick(Missile missile) => Mathf.Max(missile.EngineOn() ? Thick(Height(missile)) : 0f, ReentryHeat.Trail(missile));

    /// <summary>How thick a contrail this leaves now. Its smoke is that much less.</summary>
    internal static float Of(Unit unit) => unit != null && _world != null && Flying.Contains(unit) ? Thick(Height(unit)) : 0f;

    /// <summary>In metres, for a missile's by its age as a part of how long it lasts. As in Contrail.shader.</summary>
    internal static float Width(float age, bool ballistic) => (ballistic ? BallisticWidth : MissileWidth) * (0.03f + 0.97f * Mathf.Pow(Mathf.Clamp01(age), 0.8f));

    /// <summary>In seconds: at least as long as the smoke that goes over into it.</summary>
    internal static float LifeOf(float smoke) => Mathf.Max(Plugin.ContrailDuration.Value, smoke);

    private static float Height(Unit unit) => unit == null ? 0f : _world.InverseTransformPoint(unit.transform.position).y;

    private static void Begin(Unit unit)
    {
        var flight = new Flight { Unit = unit };
        float width = JetWidth, life = Plugin.ContrailDuration.Value, slows = 0f;
        bool afar = false;
        Color tint = Color.white;
        if (unit is Missile missile)
        {
            flight.Nozzles = new[] { new[] { unit.transform } };
            width = MissileWidth;
            if (!missile.EngineOn()) (width, life, tint, slows, afar) = (ReentryWidth, ReentryHeat.TrailLife, new Color(0.7f, 0.66f, 0.62f), ReentrySlows, true);
            else
                foreach (TrailEmitter from in unit.GetComponentsInChildren<TrailEmitter>())
                {
                    if (!from.enabled || MotorFire.Smoke(from) is not { } smoke || smoke == null) continue;
                    // It would have two trails.
                    if (!smoke.TryGetComponent(out MissileTrail trail)) return;
                    (width, life, tint, afar) = (trail.Ballistic ? BallisticWidth : MissileWidth, LifeOf(trail.Life), trail.Tint, trail.Ballistic);
                }
        }
        else
        {
            // Parts with physics of their own are not under the aircraft: those of the one the player flies, and of others near the camera.
            flight.Jets = unit.partLookup.Where(part => part != null && !part.IsDetached()).SelectMany(part => part.GetComponentsInChildren<JetNozzle>()).Concat(unit.GetComponentsInChildren<JetNozzle>()).Distinct().ToArray();
            Transform[] all = flight.Jets.Select(jet => Thrust(jet)).Where(nozzle => nozzle != null).ToArray();
            if (all.Length == 0) return;
            float Side(Transform nozzle) => unit.transform.InverseTransformPoint(nozzle.position).x;
            Transform[] left = all.Where(nozzle => Side(nozzle) < -Apart).ToArray(), right = all.Where(nozzle => Side(nozzle) > Apart).ToArray();
            flight.Nozzles = left.Length > 0 && right.Length > 0 ? new[] { left, right } : new[] { all };
        }
        flight.Slows = slows;
        if (flight.Leaves <= 0f) return;
        flight.Ribbons = flight.Nozzles.Select(_ => new ContrailRibbon(width, life, tint, slows, afar)).ToArray();
        Ribbons.AddRange(flight.Ribbons);
        Flights.Add(flight);
        Flying.Add(unit);
    }

    private static bool Middle(Transform[] nozzles, out Vector3 at)
    {
        at = Vector3.zero;
        foreach (Transform nozzle in nozzles)
        {
            // Shot off.
            if (nozzle == null) return false;
            at += nozzle.position / nozzles.Length;
        }
        return true;
    }

    /// <summary>A trail for what is no aircraft or missile. Whoever asks for it has to move it on, for as long as it is there, and end it. Null if there are too many.</summary>
    internal static ContrailRibbon Leave(float width, float life, Color tint)
    {
        if (Ribbons.Count >= Most || Datum.origin == null) return null;
        // Else it takes the world for a new one, and clears them all.
        _world = Datum.origin;
        var ribbon = new ContrailRibbon(width, life, tint, 0f, false);
        Ribbons.Add(ribbon);
        return ribbon;
    }

    internal static bool Has(ContrailRibbon ribbon) => Ribbons.Contains(ribbon);

    private static void Clear()
    {
        foreach (ContrailRibbon ribbon in Ribbons) ribbon.Destroy();
        Ribbons.Clear();
        Flights.Clear();
        Flying.Clear();
    }
}

/// <summary>After the game moves its world to stay near the camera, which it does in LateUpdate. Else they are drawn more than a kilometre off for that frame.</summary>
[DefaultExecutionOrder(10000)]
internal sealed class ContrailsLast : MonoBehaviour
{
    private void LateUpdate() => Plugin.Run("contrails", Contrails.Poll);
}
