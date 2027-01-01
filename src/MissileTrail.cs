using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace EffectsPlus;

/// <summary>
/// The smoke ribbon of one motor. The game leaves its points as fast as the missile flies, so they get ahead of it, and only one each 30 to 70 m. Here the last one stays at the nozzle
/// until the next, and none passes it. It goes with the winds, and high up it makes way for the contrail, which takes the same way: else there would be two trails.
/// </summary>
internal sealed class MissileTrail : MonoBehaviour
{
    private const float Young = 1f;     // seconds that a point may still be fast enough to pass the missile
    private const float Slows = 0.4f;     // seconds in which the air takes most of its speed from smoke
    private const float Near = 4000f, Seldom = 0.1f;     // metres from the camera, and the seconds between moves beyond that

    private static readonly List<Vector4> Left = new();
    private static readonly ConditionalWeakTable<Unit, MissileTrail> Last = new();
    private static ParticleSystem.Particle[] _points = new ParticleSystem.Particle[1024];

    private ParticleSystem _smoke;
    private TrailEmitter _from;
    private Transform _body;
    private Unit _unit;
    private Vector3 _nozzle;
    private float _age, _burns, _smokes, _opacity, _since, _segment, _wide, _flown;
    private Vector3 _was, _ahead;
    private ParticleSystem[] _puffs = { };
    private bool _puffing;

    /// <summary>For the contrail that goes on from it.</summary>
    internal Color Tint { get; private set; }
    internal float Life { get; private set; }
    internal bool Ballistic { get; private set; }

    /// <param name="body">What flies, with its nozzle at this place in the world.</param>
    /// <param name="unit">Null for what leaves no contrail.</param>
    /// <param name="smokes">For how many seconds smoke still comes once the motor has burnt out.</param>
    /// <param name="puffs">The smoke by the nozzle, which the game stops with the motor.</param>
    internal static void On(TrailEmitter from, Transform body, Vector3 nozzle, Unit unit, bool ballistic, MotorLook look, float burns, float smokes, ParticleSystem[] puffs)
    {
        ParticleSystem smoke = MotorFire.Smoke(from);
        bool first = !smoke.TryGetComponent(out MissileTrail trail);
        // Two stages may have the same smoke.
        if (first) trail = smoke.gameObject.AddComponent<MissileTrail>();
        trail.Puff(false);
        trail._puffs = puffs;
        trail._smoke = smoke;
        trail._body = body;
        trail._unit = unit;
        if (unit is not null)
        {
            Last.Remove(unit);
            Last.Add(unit, trail);
        }
        trail._nozzle = body.InverseTransformPoint(nozzle);
        // Not as the last stage left it, which had faded.
        if (trail._from != from) trail._opacity = MotorFire.Opacity(from);
        trail._from = from;
        MotorFire.Opacity(from) = trail._opacity;
        (trail._age, trail._burns, trail._smokes) = (0f, burns, smokes);
        // The game stops it by a clock of its own, for some before the motor does.
        if (burns > 0f) MotorFire.Lasts(from) = burns + smokes;
        // Of a clean motor there is only the ice.
        trail.Tint = Color.Lerp(Color.white, look.SmokeColour, 0.8f * Mathf.Clamp01(look.Smoke)).linear;
        trail.Life = smoke.main.startLifetime.constantMax;
        trail.Ballistic = ballistic;
        if (first && ballistic)
        {
            Widen(smoke);
            smoke.GetComponent<ParticleSystemRenderer>().bounds = NearbyFlare.Everywhere;
        }
        ParticleSystem.SizeOverLifetimeModule size = smoke.sizeOverLifetime;
        trail._wide = smoke.main.startSize.constantMax * (size.enabled ? size.size.Evaluate(0.5f) : 1f);
        trail._segment = MotorFire.Segment(from);
        trail._was = Datum.origin != null ? Datum.origin.InverseTransformPoint(nozzle) : nozzle;
        if (Datum.origin == null) return;
        // Else the first is only left some way from the launcher.
        MotorFire.Counter(from) = 1.01f;
        smoke.Emit(new ParticleSystem.EmitParams { position = Datum.origin.InverseTransformPoint(nozzle), velocity = Vector3.zero, startColor = new Color(1f, 1f, 1f, 0.6f * trail._opacity) }, 1);
        trail.Stretch(0f);
    }

    /// <summary>It gets as wide as its contrail.</summary>
    private static void Widen(ParticleSystem smoke)
    {
        ParticleSystem.MainModule main = smoke.main;
        ParticleSystem.SizeOverLifetimeModule size = smoke.sizeOverLifetime;
        if (!size.enabled || size.size.mode != ParticleSystemCurveMode.Curve) return;
        ParticleSystem.MinMaxCurve was = size.size;
        const int Keys = 12;
        float start = main.startSize.constantMax, life = main.startLifetime.constantMax, most = Mathf.Max(was.Evaluate(1f), Contrails.Width(1f, true) / start);
        var wide = new AnimationCurve();
        for (int i = 0; i <= Keys; i++)
        {
            float age = (float)i / Keys * i / Keys;
            wide.AddKey(age, Mathf.Max(was.Evaluate(age), Contrails.Width(age * life / Contrails.LifeOf(life), true) / start) / most);
        }
        for (int i = 0; i <= Keys; i++) wide.SmoothTangents(i, 0f);
        size.size = new ParticleSystem.MinMaxCurve(most, wide);
    }

    /// <summary>How thick the smoke is that it leaves now: 1 while the motor burns, and as much once it has burnt out, until it sputters and stops in the last third of its time.</summary>
    internal float Thick
    {
        get
        {
            float after = _age - _burns;
            if (_burns <= 0f || after < 0f) return 1f;
            // The next stage has a trail of its own. The game takes a moment to notice that a motor is out, and a booster has let go of a missile that burns on.
            if (after >= _smokes || after > 0.3f && _unit is Missile missile && missile != null && _body == missile.transform && missile.EngineOn()) return 0f;
            return Sputters(Mathf.InverseLerp(0.7f, 1f, after / _smokes), Mathf.PerlinNoise(4f * _age, 7.3f * (GetInstanceID() & 255)));
        }
    }

    /// <summary>How thick the smoke still is that a missile leaves once its last motor has burnt out.</summary>
    internal static float After(Missile missile) =>
        !missile.disabled && Last.TryGetValue(missile, out MissileTrail trail) && trail != null && trail._burns > 0f && trail._from != null && trail._from.isActiveAndEnabled ? trail.Thick : 0f;

    /// <summary>It comes in ever shorter and thinner bursts.</summary>
    /// <param name="near">From 0 as it starts to sputter to 1 as it ends.</param>
    /// <param name="noise">From 0 to 1, slowly changing.</param>
    internal static float Sputters(float near, float noise)
    {
        float edge = Mathf.Lerp(0f, 0.85f, near);
        return (1f - 0.6f * near * near) * Mathf.InverseLerp(edge - 0.15f, edge + 0.15f, noise);
    }

    // Only starts and stops what the game has stopped, and never what the motor itself still blows out.
    private void Puff(bool on)
    {
        if (on == _puffing) return;
        _puffing = on;
        foreach (ParticleSystem puffs in _puffs)
            if (puffs == null) continue;
            else if (on) puffs.Play(false);
            else puffs.Stop(false);
    }

    /// <summary>
    /// How much of its full width smoke gets that is left here. It starts narrow, as the end of a wide ribbon is a hard edge. That of a ballistic missile has its full width
    /// from where there are contrails.
    /// </summary>
    private float Grown => Mathf.Clamp01(0.1f + _flown / (4f * _wide)) * (Ballistic ? Mathf.Lerp(0.25f, 1f, Mathf.SmoothStep(0f, 1f, _flown / Plugin.ContrailAltitude.Value)) : 1f);

    /// <summary>The game's picture is four times as long as it is wide, and shows once from each point to the next.</summary>
    private void Stretch(float flown)
    {
        _flown += flown;
        MotorFire.Segment(_from) = Mathf.Clamp(2.5f * _wide * Grown, _segment, 200f);
    }

    /// <summary>How many seconds of wind smoke has gone with by this age: it takes a moment to take up its speed. As in Contrail.shader.</summary>
    private static float Joined(float age) => age * age / (age + 2f);

    private void LateUpdate()
    {
        float time = Time.deltaTime;
        if (time <= 0f || Datum.origin == null) return;
        _age += time;
        bool leaves = _from != null && _body != null && _from.isActiveAndEnabled;
        Vector3 nozzle = leaves ? _body.TransformPoint(_nozzle) : default;
        if (leaves)
        {
            // Not where the world moves to stay near the camera.
            Vector3 at = Datum.origin.InverseTransformPoint(nozzle);
            Stretch(Mathf.Min((at - _was).magnitude, 3000f * time));
            _was = at;
        }
        float thick = Thick;
        // A moment later than the motor, as the game goes by a clock of its own and would stop them again.
        Puff(leaves && _burns > 0f && _age > _burns + 0.1f && thick > 0.3f && (_unit == null || !_unit.disabled));
        if (leaves) MotorFire.Opacity(_from) = _opacity * thick * (1f - Contrails.Of(_unit));
        _since += time;
        int count = _smoke.particleCount;
        if (count == 0) return;
        if (leaves) _ahead = Datum.origin.InverseTransformDirection(_body.forward);
        if (_since < Seldom && NearbyFlare.Away(leaves ? nozzle : _smoke.transform.position) > Near) return;
        time = _since;
        _since = 0f;
        if (count > _points.Length) _points = new ParticleSystem.Particle[count * 2];
        count = _smoke.GetParticles(_points);
        _smoke.GetCustomParticleData(Left, ParticleSystemCustomData.Custom1);
        int last = -1;
        if (leaves)
        {
            nozzle = Datum.origin.InverseTransformPoint(nozzle);
            float youngest = float.MaxValue;
            for (int i = 0; i < count; i++)
                if (_points[i].startLifetime - _points[i].remainingLifetime is var age && age < youngest) (youngest, last) = (age, i);
        }
        // Its places are in the game's world, as the game sets it.
        for (int i = 0; i < count; i++)
        {
            ref ParticleSystem.Particle point = ref _points[i];
            float age = point.startLifetime - point.remainingLifetime;
            // Its last number is how wide this one gets.
            float full = Left[i].w > 0f ? Left[i].w : Mathf.Max(point.startSize * Grown, 0.001f);
            // Narrow at the nozzle, or it is a slab much wider than a small missile, that the replay's motion blur also draws out past the nose.
            if (leaves) point.startSize = full * (i == last ? 0.04f : Mathf.Lerp(0.04f, 1f, Vector3.Distance(point.position, nozzle) / Mathf.Max(6f * _wide, _segment)));
            if (leaves && (i == last || age < Young && Vector3.Dot(point.position - nozzle, _ahead) > 0f))
            {
                point.position = nozzle;
                Left[i] = new Vector4(nozzle.x, nozzle.y, nozzle.z, full);
                if (i != last) point.velocity = Vector3.zero;
                continue;
            }
            // As fast as the motor blows it back. The game's would take it on ahead of a missile that slows down, and each a little to another side: a zigzag instead of a smooth curve.
            // The last keeps that for the motion blur.
            point.velocity = _ahead * (-MissileExhausts.SmokeSpeed.Value * Mathf.Exp(-age / Slows));
            // By the wind where it was left, as the contrail does.
            if (Left[i].w == 0f) Left[i] = new Vector4(point.position.x, point.position.y, point.position.z, full);
            point.position += TrailWind.At(Left[i]) * (Joined(age) - Joined(Mathf.Max(age - time, 0f)));
        }
        // Unity drops those whose time is up, and then there would be more numbers than points.
        int kept = 0;
        for (int i = 0; i < count; i++)
            if (_points[i].remainingLifetime > 0f) (_points[kept], Left[kept++]) = (_points[i], Left[i]);
        Left.RemoveRange(kept, Left.Count - kept);
        _smoke.SetParticles(_points, kept);
        _smoke.SetCustomParticleData(Left, ParticleSystemCustomData.Custom1);
    }
}
