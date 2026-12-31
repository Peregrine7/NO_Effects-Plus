using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace EffectsPlus;

/// <summary>Of when explosions look as in space, and of which look they get.</summary>
public enum SpaceExplosionRules
{
    /// <summary>From lower down, or more often with the bigger looks.</summary>
    Fun,
    /// <summary>Only from 30 km up and mostly just a flash, or a nuclear one only if it really goes off.</summary>
    Realistic
}

/// <summary>
/// Explosions above the air look as real ones do in space, after films of them, instead of the game's fire, smoke and mushroom clouds: a hit by an interceptor, a payload that
/// goes off, and a nuclear one. Looks only: the game's own explosion is still there, unseen, for its damage, light and sound.
/// </summary>
internal sealed class SpaceBlasts : MonoBehaviour
{
    internal enum Kind { Hit, Payload, Nuclear }

    private const float Space = 30000f, Sometimes = 2000f, RealNuke = 60000f;     // metres
    private const float Nuclear = 100000f;     // kilograms of TNT, as the game tells them apart
    private static readonly int Blast = Shader.PropertyToID("_Blast"), Way = Shader.PropertyToID("_Way"), Left = Shader.PropertyToID("_Left"), Faint = Shader.PropertyToID("_Faint");
    // Tilted, as the Earth's is.
    private static readonly Vector3 Field = new Vector3(0f, 1f, 0.45f).normalized;
    private static Material _material;
    private static Mesh _box;
    private static readonly List<SpaceBlasts> Now = new();
    private static bool _failed;

    private Kind _kind;
    private float _age, _life, _size, _takes, _seed;
    private Vector3 _axis, _flew, _from;
    private bool _chunk, _flash;
    private int _form;      // which of the looks of its kind, as in the shader
    private static ParticleSystem _pieces;
    private MeshRenderer _drawn;
    private MaterialPropertyBlock _look;

    /// <summary>From how high explosions always look as in space, in metres above the sea.</summary>
    /// <param name="high">Only from 30 km up.</param>
    /// <param name="floor">Never lower than this.</param>
    internal static float From(bool high, float floor) => high ? Mathf.Max(Space, floor) : floor;

    /// <summary>How a hit looks, or null for as the game has it.</summary>
    /// <param name="realistic">Of when it does, and then of which look.</param>
    /// <param name="high">In metres above the sea.</param>
    /// <param name="roll">From 0 to 1, by chance.</param>
    internal static Kind? Look(bool realistic, bool realisticTypes, float high, float floor, bool nuclear, float roll)
    {
        float always = From(realistic, floor);
        if (high < always) return !realistic && roll < Mathf.InverseLerp(always - Sometimes, always, high) ? Kind.Hit : null;
        // It is not armed on its way, so it does not go off. Now and then it does here, for the looks.
        if (nuclear) return !realisticTypes && roll < Often(high, (70000f, 0.005f), (75000f, 0.01f), (80000f, 0.03f)) ? Kind.Nuclear : Kind.Hit;
        return roll < (realisticTypes ? Often(high, (40000f, 0.01f), (75000f, 0.5f)) : Often(high, (25000f, 0.01f), (30000f, 0.05f), (55000f, 0.3f))) ? Kind.Payload : Kind.Hit;
    }

    /// <summary>Whether a hit is only a flash, with nothing left after it. By the same roll as <see cref="Look"/>, whose payloads are always among those that show more.</summary>
    internal static bool JustFlash(bool realistic, float high, float roll) => realistic && roll >= Often(high, (30000f, 0.05f), (70000f, 0.6f));

    /// <summary>A chance that is 0 below the first height, rises evenly from each to the next, and stays at the last.</summary>
    private static float Often(float high, params (float high, float often)[] steps)
    {
        if (high < steps[0].high) return 0f;
        for (int i = 1; i < steps.Length; i++)
            if (high < steps[i].high) return Mathf.Lerp(steps[i - 1].often, steps[i].often, Mathf.InverseLerp(steps[i - 1].high, steps[i].high, high));
        return steps[steps.Length - 1].often;
    }

    private static readonly (float takes, float life)[] Forms = { (0.55f, 2.4f), (1f, 8f), (0.7f, 9f), (1f, 8f), (0.7f, 6f), (0.9f, 7f) };

    // A disc, half a ball with a cone behind it, a cone, which is long rather than wide, two cones, a glancing hit, and a crown.
    private static readonly (float wide, float takes, float life)[] HitForms = { (1f, 0.45f, 1.8f), (1.3f, 1f, 4f), (1.5f, 0.7f, 3.5f), (1.3f, 0.8f, 4f), (1.3f, 0.8f, 4f), (1.3f, 0.8f, 4f) };

    private static bool Realistic => Plugin.SpaceBlastChance.Value == SpaceExplosionRules.Realistic;
    private static bool RealisticTypes => Plugin.SpaceBlastTypes.Value == SpaceExplosionRules.Realistic;

    /// <summary>From 0 to 1, always the same for the same missile: the interceptor and what it hits explode one after the other, and must look like one.</summary>
    private static float Roll(Unit its)
    {
        if (its.persistentID.NotValid) return Random.value;
        uint mixed = its.persistentID.Id * 2654435769u;
        mixed = (mixed ^ (mixed >> 15)) * 2246822519u;
        return (mixed ^ (mixed >> 13)) / 4294967296f;
    }

    /// <summary>All that is left to chance.</summary>
    /// <param name="kind">Null for as the game has it.</param>
    /// <param name="flash">Nothing is left after the flash.</param>
    private static SpaceBlastLook Choose(Kind? kind, bool flash)
    {
        // Whether a hit leaves a big piece, and is not even.
        bool chunk = kind == Kind.Hit && Random.value < 1f / (HitForms.Length + 1);
        int form = kind == Kind.Payload ? Random.Range(0, Forms.Length) : kind == Kind.Hit && !chunk ? Random.Range(0, HitForms.Length) : 0;
        return new SpaceBlastLook { Kind = kind, Form = form, Chunk = chunk, Flash = flash, Seed = Random.value, Size = Random.Range(0.9f, 1.1f) };
    }

    /// <summary>Of a recording, which may be of a version with other looks.</summary>
    internal static bool Has(SpaceBlastLook look) => look.Kind switch
    {
        Kind.Hit => look.Form >= 0 && look.Form < HitForms.Length,
        Kind.Payload => look.Form >= 0 && look.Form < Forms.Length,
        Kind.Nuclear => look.Form == 0,
        null => true,
        _ => false
    };

    /// <param name="at">In the world.</param>
    /// <param name="flew">What was hit, in m/s: its pieces fly on.</param>
    /// <param name="scale">Of a payload, against that of an ordinary ballistic missile. Of a nuclear one, against 250 kilotons.</param>
    internal static void Show(SpaceBlastLook look, Vector3 at, Vector3 flew, float scale = 1f)
    {
        if (look.Kind is not { } kind) return;
        // What goes off vaporizes all of it, so then there is nothing to see of the hit.
        foreach (SpaceBlasts other in Now)
            if (other._age < 1f && (other.transform.position - at).magnitude < 1500f)
                if (kind == Kind.Hit) return;
                else if (other._kind == Kind.Hit) Destroy(other.gameObject);
        _material ??= ModShaders.Material("SpaceBlast");
        var place = new GameObject("EffectsPlus space blast");
        place.transform.SetParent(Datum.origin, false);
        place.transform.position = at;
        var blast = place.AddComponent<SpaceBlasts>();
        blast._kind = kind;
        blast._from = place.transform.localPosition;
        blast._flew = flew;
        blast._axis = kind == Kind.Nuclear ? Field : flew.sqrMagnitude > 1f ? flew.normalized : Random.onUnitSphere;
        (blast._seed, blast._chunk, blast._flash, blast._form) = (look.Seed, look.Chunk, look.Flash, look.Form);
        Now.Add(blast);
        // How big it gets in metres, over how many seconds it gets most of that, and how long it is seen.
        float big = Plugin.SpaceBlastSize.Value;
        (blast._size, blast._takes, blast._life) = kind switch
        {
            Kind.Hit => ((Plugin.On(Plugin.SpaceHitBigger) ? 570f : 80f) * big * HitForms[blast._form].wide, HitForms[blast._form].takes, HitForms[blast._form].life),
            // All about as big. The first is over soon, the others are after films of slower ones.
            Kind.Payload => (2270f * scale * big * look.Size, Forms[blast._form].takes, Forms[blast._form].life),
            // In slow motion, as Slow in the shader.
            _ => (15000f * scale * big, 18f, 120f)
        };
        place.AddComponent<MeshFilter>().sharedMesh = Box();
        blast._drawn = place.AddComponent<MeshRenderer>();
        blast._drawn.sharedMaterial = _material;
        blast._drawn.shadowCastingMode = ShadowCastingMode.Off;
        blast._drawn.receiveShadows = false;
        // Else one past the end of the view, about 80 km, is not drawn at all. The shader keeps it in front of that.
        blast._drawn.bounds = new Bounds(at, Vector3.one * 400000f);
        blast._look = new MaterialPropertyBlock();
        blast.Draw();
    }

    // Nothing stops them, or lights them but their own heat.
    /// <param name="chunk">Whether a big piece is left, with a trail of smoke.</param>
    /// <param name="spray">How fast they fly apart, in m/s, which is as fast as its plasma starts. With 0 they stay in a thin line.</param>
    /// <param name="form">Which way they are thrown, as the look.</param>
    /// <param name="turned">The seed of the look.</param>
    private static void Pieces(Vector3 at, Vector3 flew, bool chunk, float spray, int form, float turned)
    {
        if (_pieces == null) MakePieces();
        float away = NearbyFlare.Away(at);
        Vector3 from = Datum.origin.InverseTransformPoint(at);
        for (int i = Mathf.RoundToInt(120f * Plugin.MotorSparks.Value * Shown()); i > 0; i--)
        {
            float slowed = Random.value;
            uint seed = Embers.Seed();
            _pieces.Emit(new ParticleSystem.EmitParams
            {
                position = from,
                // They fly on nearly as fast as what was hit, most at 99% of it and few at 90%, in a thin line from one point. The vapour stays where it was.
                velocity = spray > 0f ? (form == 1 ? Half(flew) : Thrown(form, flew.normalized, turned, Random.value, Random.value, Random.value)) * (spray * Random.Range(0.95f, 1.05f)) : flew * Mathf.Lerp(0.99f, 0.9f, slowed * slowed) + Random.insideUnitSphere * 1.5f,
                // At least as long as those of a re-entry.
                startLifetime = Random.Range(11f, 18f),
                startSize = Embers.Size(seed, false, away),
                randomSeed = seed,
                startColor = (Color.white * Random.Range(0.6f, 1f)).gamma
            }, 1);
        }
        // By day only if the others show.
        if (chunk && Shown() > 0f) Chunk(from, 0.99f * flew, away);
    }

    /// <summary>Any way that is not back.</summary>
    private static Vector3 Half(Vector3 ahead)
    {
        Vector3 way = Random.onUnitSphere;
        return Vector3.Dot(way, ahead) < 0f ? -way : way;
    }

    /// <summary>Which way an ember goes, and how fast against the plasma, for the looks from the third.</summary>
    /// <param name="turned">The seed of the look: the side of a glancing hit has to be that in the shader.</param>
    /// <param name="a">By chance from 0 to 1, as the next two.</param>
    internal static Vector3 Thrown(int form, Vector3 ahead, float turned, float a, float b, float c)
    {
        Vector3 side = Vector3.Cross(ahead, new Vector3(Mathf.Sin(40f * turned), 0.3f, Mathf.Cos(40f * turned)).normalized).normalized, over = Vector3.Cross(ahead, side);
        Vector3 round = side * Mathf.Cos(2f * Mathf.PI * a) + over * Mathf.Sin(2f * Mathf.PI * a);
        if (form == 3) return b < 0.7f ? ahead + round * (0.45f * Mathf.Sqrt(c)) : round * (0.32f * Mathf.Sqrt(c)) - 0.7f * ahead;
        if (form == 5) return ahead * Mathf.Lerp(0.35f, 0.7f, b) + round * 0.85f;
        float aside = Mathf.Lerp(0.05f, 1.7f, b);
        return ahead * Mathf.Cos(aside) + side * Mathf.Sin(aside) + over * (0.2f * (c - 0.5f));
    }

    /// <summary>The biggest piece: the brightest of the embers, and hardly slower than the missile was.</summary>
    private static void Chunk(Vector3 from, Vector3 flew, float away)
    {
        const float Life = 18f;
        _pieces.Emit(new ParticleSystem.EmitParams { position = from, velocity = flew, startLifetime = Life, startSize = Embers.Size(Embers.Chunk, false, away), randomSeed = Embers.Chunk, startColor = Color.white }, 1);
        if (Contrails.Leave(14f, 12f, new Color(1f, 0.86f, 0.72f)) is not { } trail) return;
        var chunk = new GameObject("EffectsPlus intercept chunk").AddComponent<ChunkTrail>();
        chunk.transform.SetParent(Datum.origin, false);
        (chunk.Trail, chunk.From, chunk.Flew, chunk.Life) = (trail, from, flew, 0.7f * Life);
    }

    private static void MakePieces()
    {
        FlarePatches.Spark ??= ModShaders.Material("FlareSpark");
        _pieces = TrailGlow.Sparks(Datum.origin, FlarePatches.Spark);
        _pieces.name = "EffectsPlus intercept embers";
        ParticleSystem.MainModule main = _pieces.main;
        main.maxParticles = 8000;
        // They fall as what was hit did.
        main.gravityModifier = 1f;
        _pieces.GetComponent<ParticleSystemRenderer>().lengthScale = 2.5f;
        // Each somewhere between these two.
        ParticleSystem.ColorOverLifetimeModule colour = _pieces.colorOverLifetime;
        colour.color = new ParticleSystem.MinMaxGradient(Cooling(6200f, 2300f), Cooling(5000f, 1300f));
        _pieces.gameObject.AddComponent<Embers>();
    }

    /// <summary>White hot at first, then as a thing cools that only shines its heat away: fast while it is hot, and ever slower.</summary>
    /// <param name="first">In kelvins, as the last.</param>
    private static Gradient Cooling(float first, float last)
    {
        float quick = Mathf.Pow(first / last, 3f) - 1f;
        return new Gradient
        {
            colorKeys = new[] { 0f, 0.03f, 0.08f, 0.16f, 0.3f, 0.5f, 0.75f, 1f }.Select(when =>
            {
                float cooled = Mathf.Pow(1f + quick * when, -1f / 3f);
                return new GradientColorKey((ReentryHeat.Glowing(first * cooled) * (cooled * cooled)).gamma, when);
            }).ToArray(),
            alphaKeys = new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.75f), new GradientAlphaKey(0f, 1f) }
        };
    }

    /// <summary>From 0 by day and at dusk, when only the flash is bright enough to see, to 1 at night.</summary>
    private static float Dark()
    {
        LevelInfo level = NetworkSceneSingleton<LevelInfo>.i;
        return level == null || level.sun == null ? 1f : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.07f, 0.17f, level.sun.transform.forward.y));
    }

    /// <summary>The view brightens at night, so by day it takes 3.6 times the light to look the same.</summary>
    internal static float ByDay => Mathf.Lerp(3.6f, 1f, Dark());

    /// <summary>How much shows of what is left after the flash of a hit or a payload, from 0 to 1.</summary>
    private static float Shown() => Plugin.On(Plugin.SpaceByDay) ? 1f : Dark();

    private void Update()
    {
        // Not at once, as the payload may go off right after.
        if (_kind == Kind.Hit && !_flash && _age == 0f && Time.deltaTime > 0f) Pieces(transform.parent.TransformPoint(_from), _flew, _form > 0, _form is 0 or 2 ? 0f : 0.75f * _size / _takes, _form, _seed);
        _age += Time.deltaTime;
        if (_age >= _life || Replay.Seeking || !Plugin.On(Plugin.SpaceBlasts)) Destroy(gameObject);
        else Draw();
    }

    private void Draw()
    {
        float radius = _size * (1f - Mathf.Exp(-(_age + 0.02f) / _takes));
        // The flash alone is as quick as it is, and leaves a small ball that then swells slowly.
        if (_kind == Kind.Nuclear) radius = Mathf.Lerp(radius, _size, 0.12f * (1f - Mathf.Exp(-_age / 0.4f)));
        // Far off the flash is still a few pixels. That of a hit is mostly a wide, dim glow around a small point.
        float away = NearbyFlare.Away(transform.position);
        float glow = _kind == Kind.Hit ? Mathf.Max(2.5f * _size, Mathf.Min(0.02f * away, 1000f)) : Mathf.Max(_size * (_kind == Kind.Nuclear ? 3f : 0.35f), Mathf.Min(0.004f * away, 500f));
        // What is drawn costs by how much of the view it fills. Once the flash is over that is only the ball, and the rays that reach three times as far.
        float reach = _kind == Kind.Nuclear ? _age < 2.5f ? glow : 3f * radius : _kind == Kind.Payload ? Mathf.Max(radius, glow) : _age < 1.2f ? glow + radius : radius;
        // The tip of the cone stays where it was hit. In the shader that is this far from its middle.
        if (_kind == Kind.Hit && _form == 2) transform.localPosition = _from + _axis * (0.72f * radius);
        transform.localScale = Vector3.one * (2f * reach);
        _look.SetVector(Blast, new Vector4(_chunk ? 0.25f : _kind == Kind.Payload ? 1f + 0.1f * _form : _kind == Kind.Hit && _form > 0 ? 0.2f + 0.1f * _form : (int)_kind, _age, radius, glow));
        _look.SetVector(Way, new Vector4(_axis.x, _axis.y, _axis.z, _seed));
        _look.SetFloat(Left, 1f - _age / _life);
        float dark = Dark();
        // The shader does this itself for a nuclear one.
        _look.SetFloat(Faint, 0.08f * (_flash ? 0f : _kind == Kind.Nuclear ? dark : Shown() * ByDay));
        _drawn.SetPropertyBlock(_look);
    }

    private void OnDestroy() => Now.Remove(this);

    private static Mesh Box()
    {
        if (_box != null) return _box;
        _box = new Mesh { name = "EffectsPlus space blast", hideFlags = HideFlags.HideAndDontSave };
        _box.SetVertices(Enumerable.Range(0, 8).Select(i => new Vector3((i & 1) - 0.5f, (i >> 1 & 1) - 0.5f, (i >> 2) - 0.5f)).ToList());
        _box.SetTriangles(new[] { 0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6, 0, 1, 4, 1, 5, 4, 2, 6, 3, 3, 6, 7, 0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5 }, 0);
        return _box;
    }

    private static readonly AccessTools.FieldRef<LightAnimation, AnimationCurve> Curve = AccessTools.FieldRefAccess<LightAnimation, AnimationCurve>("intensityCurve");
    private static readonly AccessTools.FieldRef<LightAnimation, Gradient> Colours = AccessTools.FieldRefAccess<LightAnimation, Gradient>("colorAnimation");
    private static readonly AccessTools.FieldRef<LightAnimation, float> Strength = AccessTools.FieldRefAccess<LightAnimation, float>("lightIntensity");
    private static readonly AccessTools.FieldRef<LightAnimation, Light> Lamp = AccessTools.FieldRefAccess<LightAnimation, Light>("animatedLight");

    // The graphics driver gets ready for a shader when it is first drawn, which can stop the game for a third of a second. So draw it once, with no size, as a mission starts.
    [HarmonyPatch(typeof(LevelInfo), "Awake")]
    private static class Ready
    {
        private static void Postfix()
        {
            if (_failed || !Plugin.On(Plugin.SpaceBlasts)) return;
            try
            {
                _material ??= ModShaders.Material("SpaceBlast");
                var place = new GameObject("EffectsPlus space blast, getting ready");
                place.transform.localScale = Vector3.zero;
                place.AddComponent<MeshFilter>().sharedMesh = Box();
                var drawn = place.AddComponent<MeshRenderer>();
                drawn.sharedMaterial = _material;
                drawn.shadowCastingMode = ShadowCastingMode.Off;
                drawn.receiveShadows = false;
                drawn.bounds = new Bounds(Vector3.zero, Vector3.one * 400000f);
                Destroy(place, 5f);
            }
            catch (Exception ex)
            {
                _failed = true;
                Plugin.Logger.LogWarning("Explosions in space look as the game has them. " + ex);
            }
        }
    }

    [HarmonyPatch(typeof(Missile.Warhead), nameof(Missile.Warhead.Detonate))]
    private static class Patch
    {
        private static readonly AccessTools.FieldRef<Missile, float> Health = AccessTools.FieldRefAccess<Missile, float>("hitpoints");
        private static readonly AccessTools.FieldRef<Missile, Missile.Warhead> Its = AccessTools.FieldRefAccess<Missile, Missile.Warhead>("warhead");
        private static readonly AccessTools.FieldRef<Missile.Warhead, GameObject> InAir = AccessTools.FieldRefAccess<Missile.Warhead, GameObject>("airEffect");

        private static bool Ballistic(Missile missile) => missile != null && MissileExhausts.IsBallistic(missile.GetWeaponInfo()?.weaponPrefab?.name);

        /// <summary>How wide its payload's explosion gets against that of an ordinary ballistic missile, which is the biggest there is.</summary>
        private static float Scale(float blastYield)
        {
            float most = Encyclopedia.Lookup.TryGetValue("ballisticMissile1", out UnitDefinition its) && its.unitPrefab.TryGetComponent(out Missile missile) ? missile.GetYield() : 0f;
            return most > 0f ? Mathf.Min(Mathf.Pow(blastYield / most, 1f / 3f), 1f) : 1f;
        }

        /// <summary>The game makes no light for a warhead that is not armed: here is one as of one that is.</summary>
        private static void Light(Missile missile, Vector3 at)
        {
            LightAnimation like = InAir(Its(missile)).GetComponentsInChildren<LightAnimation>(true).OrderByDescending(each => Strength(each)).FirstOrDefault();
            if (like == null) return;
            var place = new GameObject("EffectsPlus space light");
            place.SetActive(false);
            place.transform.SetParent(Datum.origin, false);
            place.transform.position = at;
            var light = place.AddComponent<LightAnimation>();
            Lamp(light) = place.AddComponent<Light>();
            Lamp(light).type = LightType.Point;
            Strength(light) = Strength(like);
            Curve(light) = Curve(like);
            Relight(place.transform);
            place.SetActive(true);
        }

        // How many things there were, or -1 for what is not in space.
        private static void Prefix(Rigidbody rb, Vector3 position, bool ___detonated, out int __state) =>
            __state = !_failed && !___detonated && Datum.origin != null && Plugin.On(Plugin.SpaceBlasts) && (SpaceBlastLog.Of(rb) != null || Datum.origin.InverseTransformPoint(position).y > From(Realistic, Plugin.SpaceBlastAltitude.Value) - (Realistic ? 0f : Sometimes)) ? Datum.origin.childCount : -1;

        /// <summary>The game's light of it, which goes to red: here from white to blue, and soon over. It has to reach the ground.</summary>
        private static void Relight(Transform its)
        {
            foreach (LightAnimation light in its.GetComponentsInChildren<LightAnimation>(true))
            {
                AnimationCurve was = Curve(light);
                float most = was.keys.Length == 0 ? 1f : was.keys.Max(key => key.value);
                Curve(light) = new AnimationCurve(new Keyframe(0f, most), new Keyframe(0.4f, 0.5f * most), new Keyframe(1.5f, 0.12f * most), new Keyframe(4.5f, 0f));
                // Made for one a few kilometres away, and this is ten times as far.
                Strength(light) *= 40f;
                if (Lamp(light) != null) Lamp(light).range = 300000f;
                // It reads this by seconds, up to 1.
                Colours(light) = new Gradient
                {
                    colorKeys = new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.8f, 0.88f, 1f), 0.25f), new GradientColorKey(new Color(0.32f, 0.38f, 1f), 1f) },
                    alphaKeys = new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) }
                };
            }
        }

        private static void Postfix(Rigidbody rb, Vector3 position, bool armed, float blastYield, int __state)
        {
            if (__state < 0) return;
            try
            {
                Missile missile = rb != null ? rb.GetComponent<Missile>() : null;
                // Whether this is what was shot down, and not the interceptor.
                bool down = missile != null && (Ballistic(missile) || Health(missile) <= 0f);
                bool Near(Missile each) => each != null && each != missile && (each.transform.position - position).sqrMagnitude < 1000f * 1000f;
                // All goes the way of what was hit, not of the interceptor.
                Missile hit = down ? missile : missile != null && UnitRegistry.TryGetUnit(missile.targetID, out Unit target) && target is Missile aimed && Near(aimed) ? aimed
                    : UnitRegistry.allUnits.OfType<Missile>().Where(each => Near(each) && Ballistic(each)).OrderBy(each => (each.transform.position - position).sqrMagnitude).FirstOrDefault() ?? missile;
                float high = Datum.origin.InverseTransformPoint(position).y, floor = Plugin.SpaceBlastAltitude.Value;
                bool nuclear = blastYield > Nuclear;
                // One that goes off by itself, not one that is shot down after it armed. Ballistic ones only do so close to the ground.
                bool goes = nuclear && armed && !down;
                // SpaceExplosionAltitude is never higher than that.
                float roll = hit != null ? Roll(hit) : 1f;
                SpaceBlastLook look = SpaceBlastLog.Of(rb);
                if (look == null)
                {
                    Kind? its = goes ? high < RealNuke ? null : Kind.Nuclear : Look(Realistic, RealisticTypes, high, floor, nuclear, roll);
                    // Only what is shot down may show more than the hit. It explodes right after the interceptor, and then takes its place.
                    if (its != null && !down && !goes) its = Kind.Hit;
                    look = Choose(its, its == Kind.Hit && JustFlash(Realistic, high, roll));
                    SpaceBlastLog.Add(missile, look);
                }
                if (look.Kind is not { } kind) return;
                Vector3 flew = hit != null ? hit.transform.forward * hit.speed : Vector3.zero;
                var made = new List<Transform>();
                for (int i = __state; i < Datum.origin.childCount; i++) made.Add(Datum.origin.GetChild(i));
                Show(look, position, flew, kind == Kind.Nuclear ? blastYield / 250e6f : Scale(blastYield));
                if (kind == Kind.Nuclear && !armed) Light(missile, position);
                foreach (Transform its in made)
                {
                    ExplosionFlashes.Skip(its);
                    if (kind == Kind.Nuclear) Relight(its);
                    // Off at once, as it may still start before it is gone, and makes more of itself then.
                    foreach (MushroomCloud cloud in its.GetComponentsInChildren<MushroomCloud>(true))
                    {
                        cloud.enabled = false;
                        Destroy(cloud);
                    }
                    foreach (Renderer drawn in its.GetComponentsInChildren<Renderer>(true)) drawn.enabled = false;
                    // Else it stays as bright as it is now, without the cloud that dims it.
                    foreach (Behaviour flare in its.GetComponentsInChildren<Behaviour>(true).Where(each => each != null && each.GetType().Name == "LensFlareComponentSRP")) Destroy(flare);
                }
            }
            catch (Exception ex)
            {
                _failed = true;
                Plugin.Logger.LogWarning("Explosions in space look as the game has them. " + ex);
            }
        }
    }
}
