using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EffectsPlus;

/// <summary>Rockets from a pod leave fire and a cloud of smoke behind it. Only what is seen.</summary>
[HarmonyPatch(typeof(MountedMissile), nameof(MountedMissile.Fire))]
internal static class RocketPatches
{
    private static bool _failed;

    /// <summary>The game's rockets, for aircraft and on trucks, and none of its missiles.</summary>
    internal static bool IsRocket(WeaponInfo info) =>
        info != null && info.weaponPrefab != null && info.weaponPrefab.name.StartsWith("Rocket", StringComparison.Ordinal) && !MissileExhausts.IsModded(info.weaponPrefab.name);

    private static void Prefix(bool ___fired, out bool __state) => __state = ___fired;

    private static void Postfix(MountedMissile __instance, Vector3 inheritedVelocity, bool __state)
    {
        if (__state || _failed || !Plugin.On(Plugin.DetailedRockets) || !IsRocket(__instance.info)) return;
        try
        {
            Transform rocket = __instance.transform, pod = rocket.parent, prefab = __instance.info.weaponPrefab.transform;
            // As the replay jumps, it fires all that was fired until then.
            if (pod == null || Replay.Jumping || NearbyFlare.Away(rocket.position) > 3000f) return;
            Light flame = prefab.GetComponentInChildren<Light>(true);
            Vector3 nozzle = rocket.TransformPoint(flame != null ? prefab.InverseTransformPoint(flame.transform.position) : Vector3.back), back = -rocket.forward;
            // By its weight, from the 11 kg of the smaller one.
            float size = Mathf.Clamp(Mathf.Pow(__instance.info.massPerRound / 11f, 1f / 3f), 0.8f, 2f);
            RocketBackblast blast = pod.GetComponentInChildren<RocketBackblast>(true);
            if (blast == null)
            {
                Material own = flame == null ? null : flame.GetComponent<ParticleSystemRenderer>()?.sharedMaterial;
                blast = RocketBackblast.At(pod, FirePictures.Burst(own, out int sheet), sheet);
            }
            MotorLook look = Plugin.On(Plugin.CustomMissileExhausts) ? MissileExhausts.Look(prefab.name) : MotorLook.BigRocket;
            blast.Fire(nozzle, back, size, look);
            TrailEmitter trail = prefab.GetComponentInChildren<TrailEmitter>(true);
            if (trail == null || Datum.origin == null) return;
            var smoke = trail.GetComponent<ParticleSystemRenderer>();
            RocketSmoke.Leave(Datum.origin, FirePictures.Cloud(smoke.sharedMaterial), smoke.trailMaterial, nozzle, back, inheritedVelocity, size, look);
        }
        catch (Exception ex)
        {
            _failed = true;
            Plugin.Logger.LogWarning("Rocket pods keep the game's own look. " + ex);
        }
    }
}

/// <summary>The motors of missiles and rockets burn, light their smoke and throw sparks as the library has it. The big rockets keep the game's flame, in amber where it is red. Those of other mods keep all but their smoke trail, and glow once they have burnt out.</summary>
internal static class MotorFire
{
    internal static readonly AccessTools.FieldRef<TrailEmitter, Transform> Emits = AccessTools.FieldRefAccess<TrailEmitter, Transform>("emitTransform");
    internal static readonly AccessTools.FieldRef<TrailEmitter, ParticleSystem> Smoke = AccessTools.FieldRefAccess<TrailEmitter, ParticleSystem>("trailSystem");
    internal static readonly AccessTools.FieldRef<TrailEmitter, float> Opacity = AccessTools.FieldRefAccess<TrailEmitter, float>("opacity"), Counter = AccessTools.FieldRefAccess<TrailEmitter, float>("emitCounter"), Segment = AccessTools.FieldRefAccess<TrailEmitter, float>("segmentLength"),
        Lasts = AccessTools.FieldRefAccess<TrailEmitter, float>("emitLifetime");
    private static bool _told;

    /// <param name="body">What the motor is in.</param>
    /// <param name="unit">Whose contrail its smoke goes over into.</param>
    /// <param name="turns">Whether the game turns the flame as the motor steers.</param>
    /// <param name="after">For how many seconds the nozzle glows and smokes once the motor has burnt out.</param>
    /// <param name="modded">Of another mod: its fire, light and sparks stay as they are.</param>
    internal static void Light(MotorLook look, Transform body, Unit unit, bool ballistic, Vector3 back, ParticleSystem[] fires, TrailEmitter[] trails, Light[] lights, float thrust, bool turns, float burns, (float Glows, float Smokes) after, bool modded)
    {
        try
        {
            if (MissileExhausts.VanillaTrails.Value) look = look.InGameSmoke();
            bool preset = look != MotorLook.BigRocket;
            float end = End(body, back);
            Color? shines = null;
            float reach = 0f;
            Vector3? burnt = null;
            var puffs = new List<ParticleSystem>();
            foreach (ParticleSystem fire in fires)
            {
                if (fire == null || !fire.TryGetComponent(out ParticleSystemRenderer drawn)) continue;
                if (modded)
                {
                    bool burning = FireColour.Of(drawn) != null;
                    if (burning) burnt ??= fire.transform.position;
                    // By its name too, or a faint flame would count as smoke.
                    if (burning || fire.name != "smokeParticles") continue;
                }
                if (FireColour.IsRed(drawn)) FireColour.Set(drawn, RocketBackblast.Flame(look));
                if (FireColour.Of(drawn) is not { } colour)
                {
                    // Smoke by the nozzle.
                    // It starts as fast as the missile, and passes one that slows down or is held back: smoke ahead of its nose.
                    ParticleSystem.InheritVelocityModule takes = fire.inheritVelocity;
                    takes.enabled = false;
                    // The game blows that of most missiles back this fast, but not of all. The ribbon has its own.
                    if (thrust > 0f && fire.name == "smokeParticles")
                    {
                        ParticleSystem.MainModule main = fire.main;
                        // The game lets the others end by themselves.
                        if (main.loop) puffs.Add(fire);
                        main.startSpeed = MissileExhausts.SmokeSpeed.Value;
                        // The flame may hang on it.
                        if (!modded) fire.transform.position = Nozzle(fire.transform.position);
                        Backwards(fire, back, turns && fire.transform.parent != body);
                    }
                    if (preset && thrust > 0f && SmokeTint.Set(drawn, look.SmokeColour)) Thin(fire, look.Smoke);
                    continue;
                }
                if (shines == null) HotNozzle.On(body, unit, Nozzle(fire.transform.position), back, thrust, burns, after.Glows);
                shines ??= colour;
                if (preset && MotorFlame.On(fire, Nozzle(fire.transform.position), turns ? null : back, look, thrust, burns)) reach = Mathf.Max(reach, 0.7f * MotorFlame.LengthOf(thrust));
            }
            if (modded)
            {
                foreach (TrailEmitter trail in trails)
                    if (trail != null && Emits(trail) != null) burnt ??= Emits(trail).position;
                if (burnt != null) HotNozzle.On(body, unit, Nozzle(burnt.Value), back, thrust, burns, after.Glows);
            }
            else
                foreach (Light light in lights)
                    if (light != null && FireColour.IsRed(light.color)) FireColour.Set(light, look.Light);
            if (shines == null && !modded || Datum.origin == null) return;
            bool trailed = modded || LightSmoke(back, Nozzle, fires, trails, preset ? look.Light : shines ?? default, reach, burns, look, preset, turns ? body : null);
            // The first stage of the StratoLance R9 has no trail, but sparks all the same.
            foreach (ParticleSystem fire in fires)
            {
                if (trailed || !preset || fire == null || !fire.TryGetComponent(out ParticleSystemRenderer drawn) || FireColour.Of(drawn) == null) continue;
                TrailGlow.On(body, Nozzle(fire.transform.position), back, null, default, 0f, 0f, 0f, burns, look);
                break;
            }
            if (MissileExhausts.VanillaTrails.Value) return;
            foreach (TrailEmitter trail in trails)
            {
                if (trail == null || Smoke(trail) is not { } smoke || smoke == null || Emits(trail) == null) continue;
                if (modded) TrailGlow.Narrow(smoke, true);
                MissileTrail.On(trail, body, Nozzle(Emits(trail).position), unit, ballistic, look, burns, after.Smokes * Plugin.SmokeAfterTime.Value, puffs.ToArray());
            }

            // Behind the middle of what the game has there.
            Vector3 Nozzle(Vector3 stock)
            {
                float off = end - Vector3.Dot(stock - body.position, back);
                // It starts elsewhere for a reason, as with a stage that is still to drop off.
                return Mathf.Abs(off) < 4f ? stock + back * off : stock;
            }
        }
        catch (Exception ex)
        {
            Failed(body, ex);
        }
    }

    /// <summary>Only this one, as it may be of another mod and built otherwise. Told once.</summary>
    internal static void Failed(Transform its, Exception ex)
    {
        if (_told) return;
        _told = true;
        Plugin.Logger.LogWarning($"{(its != null ? its.name : "A missile")} keeps the game's own look, as may others. {ex}");
    }

    /// <summary>The name of its prefab, or null. Missiles of other mods may have none.</summary>
    internal static string Prefab(Missile missile)
    {
        WeaponInfo info = missile != null ? missile.GetWeaponInfo() : null;
        return info != null && info.weaponPrefab != null ? info.weaponPrefab.name : null;
    }

    /// <summary>How far what flies reaches this way from its own place, in metres.</summary>
    internal static float End(Transform body, Vector3 way)
    {
        float end = float.NegativeInfinity;
        foreach (MeshFilter part in body.GetComponentsInChildren<MeshFilter>())
        {
            // Without what this mod draws.
            if (part.sharedMesh == null || part.name.StartsWith("EffectsPlus", StringComparison.Ordinal)) continue;
            Bounds its = part.sharedMesh.bounds;
            Transform at = part.transform;
            Vector3 half = its.extents;
            float reach = Mathf.Abs(Vector3.Dot(at.TransformVector(new Vector3(half.x, 0f, 0f)), way)) + Mathf.Abs(Vector3.Dot(at.TransformVector(new Vector3(0f, half.y, 0f)), way))
                + Mathf.Abs(Vector3.Dot(at.TransformVector(new Vector3(0f, 0f, half.z)), way));
            end = Mathf.Max(end, Vector3.Dot(at.TransformPoint(its.center) - body.position, way) + reach);
        }
        return end;
    }

    /// <summary>Those of the IRM-S1 and one more come out of a ball, slowly. As fast as the others they would fly off to all sides, like sparks: so they get the narrow cone of the others.</summary>
    /// <param name="flips">The game turns each part of a motor that steers by itself, and so what hangs on the flame, as in the MMR-S3, twice: it points ahead.</param>
    private static void Backwards(ParticleSystem puffs, Vector3 back, bool flips)
    {
        ParticleSystem.ShapeModule shape = puffs.shape;
        if (shape.enabled && flips) shape.rotation = new Vector3(0f, 180f, 0f);
        if (!shape.enabled || shape.shapeType == ParticleSystemShapeType.Cone) return;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 2f;
        shape.radius = Mathf.Min(shape.radius, 0.1f);
        shape.randomDirectionAmount = shape.sphericalDirectionAmount = 0f;
        shape.rotation = (Quaternion.Inverse(puffs.transform.rotation) * Quaternion.LookRotation(back)).eulerAngles;
        // The game's drift for up to two seconds. The air stops these as it does the trail, which loses most of its speed in 0.4 s.
        ParticleSystem.LimitVelocityOverLifetimeModule slows = puffs.limitVelocityOverLifetime;
        slows.enabled = true;
        slows.separateAxes = false;
        slows.limit = 1f;
        slows.dampen = 0.08f;
    }

    private static void Thin(ParticleSystem smoke, float amount)
    {
        ParticleSystem.MainModule main = smoke.main;
        ParticleSystem.MinMaxGradient starts = main.startColor;
        Color low = starts.colorMin, high = starts.colorMax;
        // The game's all start in one colour, or in one between two.
        if (starts.mode == ParticleSystemGradientMode.Color) low = high = starts.color;
        else if (starts.mode != ParticleSystemGradientMode.TwoColors) return;
        low.a = Mathf.Min(1f, low.a * amount);
        high.a = Mathf.Min(1f, high.a * amount);
        main.startColor = new ParticleSystem.MinMaxGradient(low, high);
    }

    /// <param name="holds">What the light and sparks hang on, or null for where the trail starts. The game turns that the wrong way if the motor steers.</param>
    /// <returns>Whether there is any trail to light.</returns>
    private static bool LightSmoke(Vector3 back, Func<Vector3, Vector3> nozzle, ParticleSystem[] fires, TrailEmitter[] trails, Color colour, float reach, float burns, MotorLook look, bool preset, Transform holds)
    {
        bool any = false;
        foreach (TrailEmitter trail in trails)
        {
            if (trail == null || Smoke(trail) is not { } smoke || smoke == null || Emits(trail) == null) continue;
            float width = smoke.main.startSize.constantMax;
            // The UFO's is a thread.
            if (width < 2f || !smoke.TryGetComponent(out ParticleSystemRenderer drawn) || drawn.trailMaterial == null) continue;
            // Two stages may have the same smoke.
            if (preset && SmokeTint.Set(drawn, look.SmokeColour)) Opacity(trail) *= look.Smoke;
            width *= TrailGlow.Narrow(smoke, !MissileExhausts.VanillaTrails.Value);
            Vector3 at = nozzle(Emits(trail).position);
            float start = reach > 0f ? reach : Reach(fires, at, back), length = reach > 0f ? Mathf.Max(3f, reach) : 5f;
            TrailGlow.On(holds != null ? holds : Emits(trail), at, back, FirePictures.Ribbon(drawn.trailMaterial), colour, start, length, width, burns, look);
            any = true;
        }
        return any;
    }

    // It is faint for the last of its way.
    private static float Reach(ParticleSystem[] fires, Vector3 nozzle, Vector3 back)
    {
        float reach = 0f;
        foreach (ParticleSystem fire in fires)
        {
            if (fire == null || !fire.TryGetComponent(out ParticleSystemRenderer drawn) || FireColour.Of(drawn) == null) continue;
            ParticleSystem.MainModule main = fire.main;
            reach = Mathf.Max(reach, Vector3.Dot(fire.transform.position - nozzle, back) + 0.8f * main.startSpeed.constantMax * main.startLifetime.constantMax);
        }
        return reach;
    }
}

[HarmonyPatch]
internal static class MissileMotorPatch
{
    private static MethodBase TargetMethod() => AccessTools.Method(AccessTools.Inner(typeof(Missile), "Motor"), "Activate");

    private static void Postfix(Missile missile, ParticleSystem[] ___particleSystems, TrailEmitter[] ___trailEmitters, Light[] ___lights, float ___thrust, float ___thrustVectoring, float ___burnTime)
    {
        try
        {
            string prefab = MotorFire.Prefab(missile);
            if (MissileExhausts.IsBallistic(prefab)) ReentryHeat.On(missile);
            if (!Plugin.On(Plugin.CustomMissileExhausts) || MotorLook.IsStock(prefab)) return;
            MotorFire.Light(MissileExhausts.Look(prefab), missile.transform, missile, MissileExhausts.IsBallistic(prefab), -missile.transform.forward, ___particleSystems, ___trailEmitters, ___lights, ___thrust, ___thrustVectoring > 0f, ___burnTime, MissileExhausts.After(prefab), MissileExhausts.IsModded(prefab));
            if (MissileExhausts.FlareSmoke(missile.owner)) MissileFlareSmoke.On(missile.transform, 0.7f * MotorFlame.LengthOf(___thrust), ___particleSystems, ___trailEmitters);
        }
        catch (Exception ex)
        {
            MotorFire.Failed(missile.transform, ex);
        }
    }
}

/// <summary>The rocket stage that throws a cruise missile off a ship.</summary>
[HarmonyPatch(typeof(VLSBooster), "Activate")]
internal static class ShipBoosterPatch
{
    private static void Postfix(VLSBooster __instance, Missile ___missile, ParticleSystem[] ___particleSystems, TrailEmitter[] ___trailEmitters, Light[] ___lights, float ___thrust, float ___burnTime)
    {
        if (!Plugin.On(Plugin.CustomMissileExhausts) || ___missile == null) return;
        string prefab = MotorFire.Prefab(___missile);
        bool modded = MissileExhausts.IsModded(prefab);
        MotorFire.Light(modded ? MotorLook.BigRocket : MissileExhausts.Booster(prefab), __instance.transform, ___missile, false, -___missile.transform.forward, ___particleSystems, ___trailEmitters, ___lights, ___thrust, false, ___burnTime, MissileExhausts.After(MotorClass.ShipBooster), modded);
    }
}
