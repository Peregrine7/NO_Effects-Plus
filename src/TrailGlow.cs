using UnityEngine;
using UnityEngine.Rendering;

namespace EffectsPlus;

/// <summary>For as long as a missile's motor burns, its fire lights the start of the smoke trail, fainter than a flare does, and throws sparks.</summary>
internal sealed class TrailGlow : MonoBehaviour
{
    private const float SparksEachSecond = 180f, FineEachSecond = 900f;
    private static readonly int Picture = Shader.PropertyToID("_MainTex_ST"), Along = Shader.PropertyToID("_Along");
    private static MaterialPropertyBlock _block;

    // All missiles share them, so that they do not go out with one that hits.
    private static ParticleSystem _sparks;

    private LineRenderer _light;
    private Vector3 _last, _origin;
    private float _left, _owed, _flown, _throws, _throwsFine, _owedFine, _size, _lit;
    private Color _spark;

    /// <param name="at">Where the missile ends.</param>
    /// <param name="back">Where the fire goes.</param>
    /// <param name="ribbon">Shows the game's own trail picture. Null for sparks only.</param>
    /// <param name="start">Where the flame ends, in metres from the nozzle: the light on the smoke does not cover it.</param>
    /// <param name="length">How far the light reaches from there.</param>
    /// <param name="width">How wide the smoke starts, in metres.</param>
    /// <param name="look">Of the motor, for how strong its light on the smoke is, and for its sparks.</param>
    internal static void On(Transform nozzle, Vector3 at, Vector3 back, Material ribbon, Color colour, float start, float length, float width, float burns, MotorLook look)
    {
        var place = new GameObject("EffectsPlus trail glow") { layer = nozzle.gameObject.layer };
        place.transform.SetParent(nozzle, false);
        place.transform.SetPositionAndRotation(at, Quaternion.LookRotation(back));
        var glow = place.AddComponent<TrailGlow>();
        if (ribbon != null) glow._light = Light(place, ribbon, colour, start, length, width, look.Glow);
        glow._last = at;
        // Until it is a few pixels long: that of a small missile is so much sooner.
        glow._lit = Mathf.Max(3000f, 500f * length);
        glow._origin = Datum.origin.position;
        glow._left = burns;
        float share = Plugin.MotorSparks.Value * Plugin.SparkMultiplier.Value;
        glow._throws = look.Sparks * share;
        glow._throwsFine = look.FineSparks * share;
        glow._size = look.SparkSize;
        glow._spark = look.Spark;
        if (look.Sparks + look.FineSparks <= 0f) return;
        if (FlarePatches.Spark == null) FlarePatches.Spark = ModShaders.Material("FlareSpark");
        if (_sparks == null) _sparks = FineSparks.Make(Datum.origin, FlarePatches.Spark);
    }

    private void LateUpdate()
    {
        float time = Time.deltaTime;
        if (time <= 0f) return;
        Vector3 place = transform.position, moved = place - _last, origin = Datum.origin.position;
        _last = place;
        _left -= time;
        // Further than any missile flies in a frame: the replay jumped, or the game moved its world.
        bool jumped = origin != _origin || moved.sqrMagnitude > 200f * 200f;
        _origin = origin;
        float away = NearbyFlare.Away(place);
        if (!jumped) _flown += moved.magnitude;
        if (_light != null)
        {
            _light.enabled = _left > 0f && away < _lit;
            Show(_light, _flown);
        }
        if (_left <= 0f)
        {
            Destroy(gameObject);
            return;
        }
        if (jumped || _throws + _throwsFine <= 0f || _sparks == null || away > 3000f) return;
        // From there only the few that are still wide enough to see.
        bool far = away > 500f;
        Vector3 velocity = moved / time;
        if (far) time /= FineSparks.Every;
        _owed += SparksEachSecond * _throws * time;
        for (; _owed >= 1f; _owed--) Throw(_sparks, place - moved * Random.value, velocity, _spark, _size, far);
        _owedFine += FineEachSecond * _throwsFine * time;
        for (; _owedFine >= 1f; _owedFine--) Fling(_sparks, place - moved * Random.value, transform.forward, velocity.magnitude, _spark, far);
    }

    /// <summary>A thin spark that flies out with the fire: backwards through the air, however fast the missile is.</summary>
    /// <param name="missile">Its speed. They spread as a cone behind it, so a fast one needs them to go sideways faster.</param>
    private static void Fling(ParticleSystem sparks, Vector3 place, Vector3 back, float missile, Color colour, bool far)
    {
        float speed = Random.Range(100f, 350f);
        sparks.Emit(new ParticleSystem.EmitParams
        {
            position = sparks.transform.InverseTransformPoint(place),
            velocity = back * speed + Random.insideUnitSphere * (0.015f * (missile + speed)),
            startLifetime = Random.Range(0.02f, 0.07f),
            startSize = FineSparks.Width,
            randomSeed = FineSparks.Seed(far),
            startColor = colour
        }, 1);
    }

    /// <summary>The smoke starts at under half of the game's width, and is as wide as the game's after a second or so.</summary>
    /// <param name="narrows">False leaves it as the game has it.</param>
    /// <returns>Its size at the start, of what it grows to.</returns>
    internal static float Narrow(ParticleSystem smoke, bool narrows)
    {
        ParticleSystem.SizeOverLifetimeModule size = smoke.sizeOverLifetime;
        if (!size.enabled) return 1f;
        ParticleSystem.MinMaxCurve grows = size.size;
        // The game's has two keys: one with more has been here before.
        if (narrows && grows.mode == ParticleSystemCurveMode.Curve && grows.curve.length == 2) size.size = grows = new ParticleSystem.MinMaxCurve(grows.curveMultiplier, Narrowed(grows.curve));
        return grows.Evaluate(0f, 0.5f);
    }

    private static AnimationCurve Narrowed(AnimationCurve grows)
    {
        const float by = 0.08f;
        float start = grows.Evaluate(0f) * 0.4f, then = grows.Evaluate(by), on = (grows.Evaluate(by + 0.01f) - then) / 0.01f, until = (then - start) / by;
        Keyframe last = grows[1];
        return new AnimationCurve(new Keyframe(0f, start, until, until), new Keyframe(by, then, until, on), last);
    }

    /// <summary>It is left behind by a missile this fast.</summary>
    internal static void Throw(ParticleSystem sparks, Vector3 place, Vector3 velocity, Color colour, float size, bool far)
    {
        float speed = velocity.magnitude;
        sparks.Emit(new ParticleSystem.EmitParams
        {
            position = sparks.transform.InverseTransformPoint(place) + Random.insideUnitSphere * (0.1f * size),
            velocity = velocity * Random.Range(0.6f, 0.96f) + Random.insideUnitSphere * ((1.5f + speed * 0.007f) * size),
            startLifetime = Random.Range(0.05f, 0.2f),
            startSize = FineSparks.Width,
            randomSeed = FineSparks.Seed(far),
            startColor = colour
        }, 1);
    }

    /// <summary>A ribbon that turns to the camera. It stays with the missile, so that it is as long at any speed.</summary>
    internal static LineRenderer Light(GameObject place, Material ribbon, Color colour, float start, float length, float width, float glow)
    {
        const int points = 6;
        var light = place.AddComponent<LineRenderer>();
        light.sharedMaterial = ribbon;
        light.useWorldSpace = false;
        light.textureMode = LineTextureMode.Static;
        light.alignment = LineAlignment.View;
        light.positionCount = points;
        for (int i = 0; i < points; i++) light.SetPosition(i, Vector3.forward * (start + length * i / (points - 1f)));
        // Narrow at the nozzle, as the smoke is.
        light.widthCurve = AnimationCurve.Linear(0f, 0.05f, 1f, 0.9f);
        light.widthMultiplier = width;
        light.shadowCastingMode = ShadowCastingMode.Off;
        light.receiveShadows = false;
        // More would hide the smoke.
        glow = Mathf.Min(glow, 2.3f);
        light.colorGradient = new Gradient
        {
            colorKeys = new[] { new GradientColorKey(colour, 0f), new GradientColorKey(colour, 1f) },
            // Behind the flame it gets less light than at the nozzle, and soon hardly any.
            alphaKeys = new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.3f * glow, 0.12f), new GradientAlphaKey(0.13f * glow, 0.35f), new GradientAlphaKey(0.04f * glow, 0.65f), new GradientAlphaKey(0f, 1f) }
        };
        return light;
    }

    /// <param name="flown">How far the missile has come, in metres: the ribbon's picture stays in the air.</param>
    internal static void Show(LineRenderer light, float flown)
    {
        _block ??= new MaterialPropertyBlock();
        _block.SetVector(Picture, new Vector4(1f / 16f, 1f, -Mathf.Repeat(flown / 16f, 1f), 0f));
        // It is flat, and fades out for who looks along it.
        _block.SetVector(Along, light.transform.forward);
        light.SetPropertyBlock(_block);
    }

    internal static ParticleSystem Sparks(Transform world, Material spark)
    {
        ParticleSystem system = RocketSmoke.Empty(world, "EffectsPlus motor sparks", spark, 12000);
        ParticleSystem.MainModule main = system.main;
        main.simulationSpace = ParticleSystemSimulationSpace.Custom;
        main.customSimulationSpace = world;
        ParticleSystem.ColorOverLifetimeModule colour = system.colorOverLifetime;
        colour.enabled = true;
        colour.color = new Gradient
        {
            colorKeys = new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.58f, 0.29f), 0.7f) },
            alphaKeys = new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.7f, 0.5f), new GradientAlphaKey(0f, 1f) }
        };
        var drawn = system.GetComponent<ParticleSystemRenderer>();
        drawn.renderMode = ParticleSystemRenderMode.Stretch;
        drawn.velocityScale = 0.004f;
        drawn.lengthScale = 6f;
        system.Play();
        return system;
    }
}
