using UnityEngine;
using UnityEngine.Rendering;

namespace EffectsPlus;

/// <summary>The flame of one flare, drawn over the game's own glowing ball.</summary>
internal sealed class FlareFlame
{
    private const float HalfWidth = 0.24f;
    private static readonly int Tail = Shader.PropertyToID("_FlareTail"), State = Shader.PropertyToID("_FlareState"), Head = Shader.PropertyToID("_FlareHead"), Tint = Shader.PropertyToID("_FlareTint");
    private static Mesh _mesh;

    private readonly MeshRenderer _renderer;
    private readonly MaterialPropertyBlock _look = new();
    private readonly float _seed = Random.value;

    internal FlareFlame(Transform flare, Material material)
    {
        var drawn = new GameObject("EffectsPlus flame") { layer = flare.gameObject.layer };
        drawn.transform.SetParent(flare, false);
        drawn.AddComponent<MeshFilter>().sharedMesh = Quads();
        _renderer = drawn.AddComponent<MeshRenderer>();
        _renderer.sharedMaterial = material;
        _renderer.shadowCastingMode = ShadowCastingMode.Off;
        _renderer.receiveShadows = false;
        _renderer.enabled = false;
    }

    /// <summary>How long the flame is: about 2.5 m at the speed of a jet, and as it stands still a small ball of fire.</summary>
    internal static float Reach(float airspeed) => Mathf.Clamp(airspeed * 0.0125f, 0.7f, 3.5f);

    /// <summary>
    /// The game's ball is no larger than this one, but over 80 times as bright, and the camera's bloom makes it large. So from
    /// afar this one gives off as much light, by the area of both. From nearby that would hide the flame. From 150 m on it is
    /// wider, and as much dimmer, as it would flicker between the pixels.
    /// </summary>
    internal static Vector4 Ball(float away)
    {
        float wide = Mathf.Max(1f, away / 150f);
        return new Vector4(Mathf.Pow(25f, Mathf.InverseLerp(40f, 100f, away)) / (wide * wide), wide);
    }

    /// <param name="tail">How much of the flame behind the ball shows.</param>
    internal void Show(Vector3 through, float age, float strength, float away = 0f, float tail = 1f) => Show(through, age, strength, Ball(away), tail, HalfWidth, Vector4.zero);

    /// <summary>Only its bright point, for what else is too bright to look at.</summary>
    /// <param name="half">Half of how wide it is, in metres.</param>
    /// <param name="most">How much brighter it gets far away.</param>
    internal void Point(Color linear, float age, float strength, float half, float away, float most)
    {
        Vector4 ball = Ball(away);
        // Never less than about a pixel and a half.
        ball.y = Mathf.Max(ball.y, 0.0012f * away / half);
        ball.x = Mathf.Clamp(ball.x, 1.5f, most);
        Show(Vector3.zero, age, strength, ball, 0f, half, new Vector4(linear.r, linear.g, linear.b, 1f));
        if (_renderer.enabled) NearbyFlare.SeenFromAfar(_renderer);
    }

    private void Show(Vector3 through, float age, float strength, Vector4 ball, float tail, float half, Vector4 tint)
    {
        _renderer.enabled = strength > 0.01f;
        if (!_renderer.enabled) return;
        float airspeed = through.magnitude;
        // It takes a moment to catch fire. Without wind the flame goes up.
        float caught = Mathf.SmoothStep(0.3f, 1f, age / 0.12f);
        Vector3 behind = Vector3.Slerp(Vector3.up, airspeed > 0.1f ? -through / airspeed : Vector3.up, airspeed / 15f);
        behind *= Reach(airspeed) * caught;
        _look.SetVector(Tail, new Vector4(behind.x, behind.y, behind.z, tail));
        _look.SetVector(Head, ball);
        _look.SetVector(Tint, tint);
        _look.SetVector(State, new Vector4(half * caught, age, strength, _seed));
        _renderer.SetPropertyBlock(_look);
    }

    private static Mesh Quads()
    {
        if (_mesh != null) return _mesh;
        return _mesh = new Mesh
        {
            name = "EffectsPlus flame",
            hideFlags = HideFlags.HideAndDontSave,
            vertices = new Vector3[] { new(-1, 0, 0), new(1, 0, 0), new(1, 1, 0), new(-1, 1, 0), new(-1, 0, 1), new(1, 0, 1), new(1, 1, 1), new(-1, 1, 1) },
            triangles = new[] { 4, 5, 6, 4, 6, 7, 0, 1, 2, 0, 2, 3 },
            bounds = new Bounds(Vector3.zero, Vector3.one * 32f)
        };
    }
}

/// <summary>
/// Smoke from the flame on, and the flare's light on it. The game strings its smoke between five points a second, which take a
/// quarter of a second to show, and leaves it out near the camera. These puffs go there until then, and move as those points do.
/// </summary>
internal sealed class FlareSmoke
{
    private const float Life = 0.9f, GlowLife = 0.18f, FarGlowLife = 0.35f, Spacing = 0.5f;

    private readonly ParticleSystem _puffs, _glow;
    private readonly Transform _world;
    private readonly float _throw;
    private Vector3? _last;

    /// <param name="stock">The flare's own smoke.</param>
    /// <param name="world">What the game moves when it moves its world: the smoke goes with it.</param>
    /// <param name="thick">0 for only the light.</param>
    internal FlareSmoke(ParticleSystem stock, Transform world, Material glow, float thick)
    {
        _world = world;
        // As the game has it: a hundredth of the speed for each.
        _throw = stock.main.startSpeed.constant * 0.01f;
        float whole = Mathf.Max(Life, stock.main.startLifetime.constantMax), grown = stock.main.startSize.Evaluate(0f, 0.5f);
        if (stock.sizeOverLifetime.enabled) grown *= stock.sizeOverLifetime.size.Evaluate(Life / whole, 0.5f);
        // The cloud on a puff's picture fills it. The game's trail does not.
        grown = Mathf.Clamp(grown * 0.8f, 0.8f, 3f);

        Material puff = stock.GetComponent<ParticleSystemRenderer>().sharedMaterial;
        if (thick > 0f && puff != null)
            _puffs = Copy(stock, puff, Life, new AnimationCurve(new Keyframe(0f, 0.55f, 0f, 1.8f * grown), new Keyframe(1f, grown, 0.5f * grown, 0f)), Color.white, Color.white,
                new[] { new GradientAlphaKey(0.18f * thick, 0f), new GradientAlphaKey(0.38f * thick, 0.1f), new GradientAlphaKey(0.26f * thick, 0.45f), new GradientAlphaKey(0f, 1f) });
        _glow = Copy(stock, glow, GlowLife, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(1f, 0.9f)), new Color(1f, 0.66f, 0.3f), new Color(1f, 0.52f, 0.2f),
            new[] { new GradientAlphaKey(0.16f, 0f), new GradientAlphaKey(0.06f, 0.4f), new GradientAlphaKey(0f, 1f) });
    }

    // Everything that moves the game's is kept.
    private ParticleSystem Copy(ParticleSystem stock, Material material, float life, AnimationCurve grows, Color first, Color last, GradientAlphaKey[] shows)
    {
        GameObject made = Object.Instantiate(stock.gameObject, _world);
        made.name = "EffectsPlus flare smoke";
        made.transform.localPosition = Vector3.zero;
        made.transform.localScale = stock.transform.lossyScale;
        foreach (Transform child in made.transform) Object.Destroy(child.gameObject);
        var system = made.GetComponent<ParticleSystem>();
        system.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule main = system.main;
        main.simulationSpace = ParticleSystemSimulationSpace.Custom;
        main.customSimulationSpace = _world;
        main.loop = true;
        main.startLifetime = life;
        main.startSize3D = false;
        main.startColor = Color.white;
        main.stopAction = ParticleSystemStopAction.None;
        main.maxParticles = 1000;
        ParticleSystem.EmissionModule emission = system.emission;
        emission.enabled = false;
        ParticleSystem.TrailModule trails = system.trails;
        trails.enabled = false;
        ParticleSystem.SizeOverLifetimeModule size = system.sizeOverLifetime;
        size.enabled = true;
        size.separateAxes = false;
        size.size = new ParticleSystem.MinMaxCurve(1f, grows);
        ParticleSystem.ColorOverLifetimeModule colour = system.colorOverLifetime;
        colour.enabled = true;
        colour.color = new Gradient { colorKeys = new[] { new GradientColorKey(first, 0f), new GradientColorKey(last, 1f) }, alphaKeys = shows };
        var drawn = made.GetComponent<ParticleSystemRenderer>();
        drawn.sharedMaterial = material;
        drawn.renderMode = ParticleSystemRenderMode.Billboard;
        return system;
    }

    /// <summary>Each frame, for the way since the last one.</summary>
    /// <param name="near">With puffs, and not only the light on the smoke.</param>
    internal void Leave(Vector3 place, Vector3 velocity, bool near)
    {
        Vector3 to = _world.InverseTransformPoint(place), from = _last ?? to;
        float way = Vector3.Distance(from, to), spacing = near ? Spacing : Spacing * 1.5f;
        if (_last != null && way < spacing) return;
        _last = to;
        // More than any flare flies in a frame: a jump.
        int count = Mathf.Min(Mathf.CeilToInt(way / spacing), 40);
        for (int i = 1; i <= count; i++)
        {
            var puff = new ParticleSystem.EmitParams
            {
                position = Vector3.Lerp(from, to, i / (float)count),
                // The game knows only all or nothing here, which so close together would make lanes.
                velocity = velocity + velocity.magnitude * _throw * new Vector3(Random.Range(-1f, 0f), Random.Range(-1f, 0f), Random.Range(-1f, 0f)),
                startSize = Random.Range(0.75f, 1.25f)
            };
            if (near && _puffs != null) _puffs.Emit(puff, 1);
            // Without the puffs, long enough to reach the game's smoke.
            puff.startLifetime = near ? GlowLife : FarGlowLife;
            if (!near)
            {
                puff.startSize *= 2.5f;
                puff.startColor = new Color(1f, 1f, 1f, 0.5f);
            }
            _glow.Emit(puff, 1);
        }
    }

    /// <param name="now">As the replay jumps: the flare is not burnt out, but gone.</param>
    internal void End(bool now)
    {
        if (_glow != null) Object.Destroy(_glow.gameObject, now ? 0f : FarGlowLife);
        if (_puffs != null) Object.Destroy(_puffs.gameObject, now ? 0f : Life);
    }
}

/// <summary>Light, and small sparks straight out, where a flare leaves the aircraft. One for each opening, used again for each flare.</summary>
internal sealed class FlareLaunch : MonoBehaviour
{
    /// <summary>What burning magnesium throws on the skin: amber, where the game has a deep red-orange.</summary>
    internal static readonly Color Amber = new(1f, 0.72f, 0.4f);

    private const float LightTime = 0.12f;

    private ParticleSystem _sparks;
    private Light _light;
    private float _strength, _left;

    internal static FlareLaunch At(Transform opening, int layer, Material material)
    {
        // Under the opening rather than on it, as that may be scaled.
        var place = new GameObject("EffectsPlus flare launch") { layer = layer };
        place.transform.SetParent(opening, false);
        var launch = place.AddComponent<FlareLaunch>();
        launch._sparks = Particles(place, material);
        var lit = new GameObject("Light") { layer = layer };
        lit.transform.SetParent(place.transform, false);
        launch._light = lit.AddComponent<Light>();
        launch._light.type = LightType.Point;
        launch._light.color = Amber;
        launch._light.range = 5f;
        launch._light.shadows = LightShadows.None;
        launch._light.enabled = false;
        launch.enabled = false;
        return launch;
    }

    internal void Fire(float strength)
    {
        _sparks.Emit(14);
        _light.transform.position = transform.position + transform.forward * 0.6f;
        _strength = strength;
        _left = LightTime;
        _light.intensity = strength;
        _light.enabled = enabled = true;
    }

    private void Update()
    {
        _left -= Time.deltaTime;
        float rest = Mathf.Clamp01(_left / LightTime);
        _light.intensity = _strength * rest * rest;
        if (rest <= 0f) _light.enabled = enabled = false;
    }

    private static ParticleSystem Particles(GameObject place, Material material)
    {
        var made = new GameObject("Particles") { layer = place.layer };
        made.transform.SetParent(place.transform, false);
        var system = made.AddComponent<ParticleSystem>();
        ParticleSystem.MainModule main = system.main;
        main.playOnAwake = false;
        main.loop = false;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.scalingMode = ParticleSystemScalingMode.Local;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.06f, 0.22f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(8f, 22f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.024f);
        main.maxParticles = 128;
        ParticleSystem.EmissionModule emission = system.emission;
        emission.enabled = false;
        ParticleSystem.ShapeModule shape = system.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 6f;
        shape.radius = 0.02f;
        ParticleSystem.ColorOverLifetimeModule colour = system.colorOverLifetime;
        colour.enabled = true;
        // Not SetKeys: its span version does not compile for this framework.
        var fade = new Gradient
        {
            colorKeys = new[] { new GradientColorKey(new Color(1f, 0.88f, 0.6f), 0f), new GradientColorKey(new Color(1f, 0.5f, 0.15f), 0.7f) },
            alphaKeys = new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.5f), new GradientAlphaKey(0f, 1f) }
        };
        colour.color = fade;
        var drawn = made.GetComponent<ParticleSystemRenderer>();
        drawn.sharedMaterial = material;
        drawn.renderMode = ParticleSystemRenderMode.Stretch;
        drawn.velocityScale = 0.025f;
        drawn.lengthScale = 1f;
        drawn.shadowCastingMode = ShadowCastingMode.Off;
        drawn.receiveShadows = false;
        return system;
    }
}
