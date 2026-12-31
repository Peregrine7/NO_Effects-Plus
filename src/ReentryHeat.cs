using System;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace EffectsPlus;

/// <summary>
/// The air heats a ballistic missile as it comes back down: it glows as a black body does by its temperature, from a dull red to white, with a tail of the same that cools
/// behind it, embers, and a long trail. The faster it is and the thicker the air, the hotter. Looks only.
/// </summary>
internal sealed class ReentryHeat : MonoBehaviour
{
    // The heat at the nose is Heats * sqrt(air / Nose) * speed^3 (Sutton and Graves), and it gets as hot as it takes to shine that much away. The game's fly at a third of the
    // speed of real ones, and would hardly glow, so here they count as faster.
    private const float Heats = 1.74e-4f, Nose = 0.3f, Shines = 0.9f * 5.67e-8f, Faster = 3.2f;     // the nose in metres
    private const float Hottest = 3900f, Glows = 1300f, White = 3600f;     // kelvins: carbon boils away at the first
    private const float Burns = 0.3f, Full = 0.6f;     // how hot it is, from 0 to 1, when the tail starts and when it has its full length: some 30 and 22 km up
    private const float Takes = 1.5f;     // seconds to take up most of a change
    private const float Smokes = 60f;     // seconds that its trail lasts
    private const float EmbersEachSecond = 1f;

    private static readonly int Heat = Shader.PropertyToID("_Heat"), Nozzle = Shader.PropertyToID("_Nozzle"), Body = Shader.PropertyToID("_Body"), Tail = Shader.PropertyToID("_Tail"),
        Shape = Shader.PropertyToID("_Shape"), Strength = Shader.PropertyToID("_Strength");
    private static Material _hot;
    private static Mesh _tubes;
    private static ParticleSystem _embers;
    private static bool _failed;
    private static readonly AccessTools.FieldRef<Missile, float> Supersonic = AccessTools.FieldRefAccess<Missile, float>("supersonicDrag");

    private Missile _missile;
    private FlareFlame _point;
    private Transform _tip;
    private MeshRenderer _sheath, _tail;
    private MaterialPropertyBlock _look;
    private float _nose, _length, _kelvins = 300f, _owed, _age, _sheds, _seed, _flies;
    private Vector3 _last;
    private bool _known;

    /// <summary>Of a missile whose motor lights.</summary>
    internal static void On(Missile missile)
    {
        if (_failed || missile.TryGetComponent(out ReentryHeat _)) return;
        missile.gameObject.AddComponent<ReentryHeat>()._missile = missile;
    }

    /// <summary>How thick a trail it leaves for being hot, from 0 to 1.</summary>
    internal static float Trail(Missile missile) => Plugin.On(Plugin.ReentryGlow) && Plugin.ReentryTrail.Value && missile.TryGetComponent(out ReentryHeat heat) ? 0.6f * heat.Hot : 0f;

    internal static float TrailLife => Smokes;

    private float Hot => Mathf.InverseLerp(Glows, White, _kelvins);

    private void LateUpdate()
    {
        float time = Time.deltaTime;
        if (time <= 0f || Datum.origin == null) return;
        Vector3 at = Datum.origin.InverseTransformPoint(transform.position), way = (at - _last) / time;
        bool jumped = !_known || way.sqrMagnitude > 5000f * 5000f;
        // In a replay it goes in uneven steps. Its embers may start slower than it flies, never faster.
        _flies = jumped ? way.magnitude : Mathf.Lerp(way.magnitude, _flies, Mathf.Exp(-time / 0.3f));
        _known = true;
        _last = at;
        if (jumped) return;
        if (_missile.disabled)
        {
            _kelvins = 300f;
            Show(0f, way);
            enabled = false;
            return;
        }
        // The game has no air from 30 km up, where real ones already glow.
        float air = 1.225f * Mathf.Exp(-Mathf.Max(at.y, 0f) / 7100f), fast = Faster * way.magnitude;
        float to = Plugin.On(Plugin.ReentryGlow) && way.y < 0f && !_missile.EngineOn() ? Mathf.Clamp(Mathf.Pow(Heats * Mathf.Sqrt(air / Nose) * fast * fast * fast / Shines, 0.25f), 300f, Hottest) : 300f;
        // A slower one stays cold, and it is no sharp step.
        float mach = _flies / LevelInfo.GetSpeedOfSound(at.y), least = Plugin.ReentryMinMach.Value;
        if (least > 0f) to = Mathf.Lerp(300f, to, Mathf.InverseLerp(least, least + 0.2f, mach));
        _kelvins = Mathf.Lerp(to, _kelvins, Mathf.Exp(-time / Takes));
        if (Hot <= 0f && _sheath == null) return;
        try
        {
            if (_sheath == null) Make();
            _age += time;
            Show(Hot, way);
            Shed(Vector3.ClampMagnitude(way, _flies), time);
        }
        catch (Exception ex)
        {
            _failed = true;
            enabled = false;
            Plugin.Logger.LogWarning("Ballistic missiles come down without a glow. " + ex);
        }
    }

    private void Make()
    {
        _nose = MotorFire.End(transform, transform.forward);
        _length = _nose + MotorFire.End(transform, -transform.forward);
        _seed = 100f * Random.value;
        _look = new MaterialPropertyBlock();
        if (_hot == null)
        {
            _hot = ModShaders.Material("ReentrySheath");
            _hot.SetTexture("_Noise", MotorFlame.Material.GetTexture("_Noise"));
        }
        _sheath = Fire("EffectsPlus re-entry sheath", Tubes(), _hot);
        _tail = Fire("EffectsPlus re-entry tail", MotorFlame.Box(), MotorFlame.Material);
        _tip = new GameObject("EffectsPlus re-entry head") { layer = gameObject.layer }.transform;
        _tip.SetParent(transform, false);
        _tip.position = transform.position + transform.forward * _nose;
        _point = new FlareFlame(_tip, FlarePatches.Burns());
    }

    /// <summary>Three around each other, 1 long and wide where the fins are. Closed at the nose.</summary>
    private static Mesh Tubes()
    {
        if (_tubes != null) return _tubes;
        const int Sides = 28, Rings = 28, Shells = 3;
        var corners = new System.Collections.Generic.List<Vector3>();
        var shells = new System.Collections.Generic.List<Vector2>();
        var faces = new System.Collections.Generic.List<int>();
        for (int shell = 0; shell < Shells; shell++)
            for (int ring = 0; ring <= Rings; ring++)
            {
                // More of them at the nose, where it is round.
                float z = Mathf.Pow((float)ring / Rings, 1.6f);
                float wide = z < 0.1f ? 0.28f * Mathf.Sqrt(z / 0.1f) : z < 0.4f ? Mathf.Lerp(0.28f, 0.5f, Mathf.SmoothStep(0f, 1f, (z - 0.1f) / 0.3f)) : Mathf.Lerp(0.5f, 0.3f, (z - 0.4f) / 0.6f);
                wide = Mathf.Max(wide, 0.001f) * (1f + 0.17f * shell);
                for (int side = 0; side <= Sides; side++)
                {
                    float turn = side * 2f * Mathf.PI / Sides;
                    corners.Add(new Vector3(wide * Mathf.Cos(turn), wide * Mathf.Sin(turn), z));
                    shells.Add(new Vector2(shell, 0f));
                    if (ring == Rings || side == Sides) continue;
                    int a = corners.Count - 1, b = a + Sides + 1;
                    faces.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
                }
            }
        _tubes = new Mesh { name = "EffectsPlus re-entry sheath", hideFlags = HideFlags.HideAndDontSave };
        _tubes.SetVertices(corners);
        _tubes.SetUVs(0, shells);
        _tubes.SetTriangles(faces, 0);
        return _tubes;
    }

    private MeshRenderer Fire(string name, Mesh shape, Material material)
    {
        var place = new GameObject(name) { layer = gameObject.layer };
        place.transform.SetParent(transform, false);
        place.AddComponent<MeshFilter>().sharedMesh = shape;
        var drawn = place.AddComponent<MeshRenderer>();
        drawn.sharedMaterial = material;
        drawn.shadowCastingMode = ShadowCastingMode.Off;
        drawn.receiveShadows = false;
        ReplayBlur.Fires.Add((_missile, drawn));
        return drawn;
    }

    private void Show(float hot, Vector3 way)
    {
        if (_sheath == null) return;
        float bright = Mathf.Pow(hot, 1.5f);
        // The air tears at it, and now and then a piece of it comes off.
        _sheds = Mathf.InverseLerp(0.66f, 0.85f, Mathf.PerlinNoise(_age * 2.3f, _seed));
        float flickers = 1f + 0.5f * (Mathf.PerlinNoise(_age * 13f, _seed + 7f) - 0.5f) + 0.4f * (Mathf.PerlinNoise(_age * 31f, _seed + 19f) - 0.5f) + 0.7f * _sheds;
        float kelvins = _kelvins * (0.94f + 0.06f * flickers);
        Vector3 nose = _tip.position, back = -way.normalized;
        float away = NearbyFlare.Away(nose), size = _length / 7f;
        // Up close the sheath shows how hot it is, and the point would hide its nose.
        float far = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(400f, 900f, away / size));
        _point.Point(Glowing(kelvins), _age, far * 1.2f * Shining(kelvins) * flickers, size * Mathf.Lerp(0.16f, 0.34f, hot) * (0.85f + 0.15f * flickers), away, 25f);
        // Around it from a little before the nose. Too small to see from far away.
        float near = Mathf.InverseLerp(3000f, 1500f, away), reach = _length * Mathf.Lerp(1.5f, 2.6f, hot);
        _sheath.enabled = hot > 0f && near > 0f;
        if (_sheath.enabled)
        {
            _sheath.transform.SetPositionAndRotation(nose - back * (0.35f * size), Quaternion.LookRotation(back));
            _sheath.transform.localScale = new Vector3(2.3f * size, 2.3f * size, reach);
            _look.Clear();
            _look.SetVector(Heat, new Vector4(kelvins, 2.4f * Mathf.Sqrt(hot) * near * (0.8f + 0.2f * flickers) * Plugin.MotorFlameBrightness.Value, reach, _seed));
            _sheath.SetPropertyBlock(_look);
        }
        // From far away it stays wide enough to see.
        float pixel = 0.0008f * away;
        // What it loses goes on behind it and cools. It glows a little first, then the tail starts and soon has its length.
        float grown = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Burns, Full, hot)), length = Plugin.ReentryTailLength.Value * grown;
        Place(_tail, nose + back * (0.8f * _length), back, Mathf.Max(Mathf.Lerp(0.5f, 1.1f, hot), 1.2f * pixel * bright), length, length < 1f ? 0f : Mathf.Lerp(1.3f, 3.5f, Mathf.InverseLerp(500f, 4000f, away)) * bright * (0.7f + 0.3f * flickers), 0.62f, 0.48f, 0.36f);
    }

    private void Place(MeshRenderer fire, Vector3 from, Vector3 back, float radius, float length, float strength, float first, float middle, float last)
    {
        fire.enabled = strength > 0.001f;
        if (!fire.enabled) return;
        fire.transform.SetPositionAndRotation(from, Quaternion.LookRotation(back));
        // The flame is 40 of the 44 that the box is long.
        fire.transform.localScale = new Vector3(MotorFlame.Wide * radius, MotorFlame.Wide * radius, length * 1.1f);
        _look.Clear();
        _look.SetVector(Nozzle, Glowing(_kelvins * first));
        _look.SetVector(Body, Glowing(_kelvins * middle));
        _look.SetVector(Tail, Glowing(_kelvins * last));
        _look.SetVector(Shape, new Vector4(0f, 1f, radius, 0.37f));
        _look.SetFloat(Strength, strength * Plugin.MotorFlameBrightness.Value);
        fire.SetPropertyBlock(_look);
        NearbyFlare.SeenFromAfar(fire);
    }

    // What a black body shines in red, green and blue light against one as hot as daylight. As in ReentrySheath.shader.
    private static Color Against(float kelvins)
    {
        float cold = 1f / Mathf.Max(kelvins, 700f) - 1f / 6504f;
        return new Color(Mathf.Exp(-23587f * cold), Mathf.Exp(-26160f * cold), Mathf.Exp(-30940f * cold));
    }

    /// <summary>The colour of a black body, for the shaders.</summary>
    internal static Color Glowing(float kelvins)
    {
        Color its = Against(kelvins);
        return new Color(its.r / its.maxColorComponent, its.g / its.maxColorComponent, its.b / its.maxColorComponent);
    }

    /// <summary>How bright it looks, 1 at 3600 K. In truth it falls much faster, too much for a screen.</summary>
    private static float Shining(float kelvins)
    {
        Color its = Against(kelvins);
        return Mathf.Pow((0.2126f * its.r + 0.7152f * its.g + 0.0722f * its.b) / 0.041f, 0.35f);
    }

    internal static ParticleSystem AllEmbers()
    {
        if (_embers != null) return _embers;
        if (FlarePatches.Spark == null) FlarePatches.Spark = ModShaders.Material("FlareSpark");
        // Not those of motors, or many missiles at once would leave none for them.
        _embers = TrailGlow.Sparks(Datum.origin, FlarePatches.Spark);
        _embers.name = "EffectsPlus re-entry embers";
        ParticleSystem.MainModule main = _embers.main;
        main.maxParticles = 8000;
        main.gravityModifier = 1f;
        _embers.GetComponent<ParticleSystemRenderer>().lengthScale = 2.5f;
        _embers.gameObject.AddComponent<Embers>().Slowed = true;
        return _embers;
    }

    /// <summary>What share of its speed a missile loses to the air for each metre it flies, where the air weighs 1 kg per cubic metre.</summary>
    private static float SlowedBy(Missile missile) => missile.rb == null ? 0f :
        0.5f * missile.GetDragCoef(5f * Mathf.Deg2Rad) * missile.GetFinArea() * (1f + Supersonic(missile)) / Mathf.Max(missile.rb.mass, 1f);

    private void Shed(Vector3 way, float time)
    {
        float hot = Hot, away = NearbyFlare.Away(transform.position);
        if (hot < 0.15f) return;
        ParticleSystem embers = AllEmbers();
        // Some four at a time.
        _owed += EmbersEachSecond * (0.7f + _sheds) * Plugin.MotorSparks.Value * time;
        Vector3 nose = Datum.origin.InverseTransformPoint(transform.position + transform.forward * _nose);
        // The air has to slow them more than any missile, or they get ahead of it.
        Embers.Missile = Mathf.Max(Embers.Missile, SlowedBy(_missile));
        Vector3 ahead = way.normalized;
        // They start as fast as the missile, and the air holds them back: hardly where it is thin.
        float held = Mathf.Lerp(0.01f, 0.08f, Mathf.Exp(-Mathf.Max(_last.y, 0f) / 7100f));
        for (; _owed >= 1f; _owed--)
        {
            uint seed = Embers.Seed();
            float big = Embers.Big(seed), size = Embers.Size(seed, true, away);
            embers.Emit(new ParticleSystem.EmitParams
            {
                // From far away they are drawn many metres wide, and none of that may show before the nose.
                position = nose - way * (time * Random.value) - ahead * (0.8f + size) + Vector3.ProjectOnPlane(Random.insideUnitSphere, ahead) * 0.8f,
                // The air stops small ones sooner.
                velocity = way * (1f - held * Random.Range(0.3f, 1f) * (1f - 0.7f * big)) + Vector3.ProjectOnPlane(Random.insideUnitSphere, ahead) * 12f,
                startLifetime = Random.Range(3f, 6f) * Random.Range(0.4f, 1.8f) * Mathf.Lerp(0.5f, 1f, hot),
                startSize = size,
                randomSeed = seed,
                startColor = Glowing(_kelvins * Random.Range(0.6f, 0.95f)).gamma
            }, 1);
        }
    }
}
