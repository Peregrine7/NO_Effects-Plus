using UnityEngine;
using UnityEngine.Rendering;

namespace EffectsPlus;

/// <summary>Fire and light out of the back of a rocket pod. One for each pod, used again for each rocket.</summary>
internal sealed class RocketBackblast : MonoBehaviour
{
    /// <summary>The fire itself, for a material that shines. It is cooler than a flare and so dimmer, or its middle would be white too.</summary>
    internal static Color Flame(MotorLook look) => look.Body.linear * 0.2f;

    private const float LightTime = 0.16f;
    private const int Patches = 26;

    private ParticleSystem _fire;
    private Light _light;
    private float _strength, _left;

    /// <param name="sheet">How many pictures there are in a row and in a column of the fire's.</param>
    internal static RocketBackblast At(Transform pod, Material fire, int sheet)
    {
        var place = new GameObject("EffectsPlus backblast") { layer = pod.gameObject.layer };
        place.transform.SetParent(pod, false);
        var blast = place.AddComponent<RocketBackblast>();
        blast._fire = Particles(place, fire, sheet);
        var lit = new GameObject("Light") { layer = place.layer };
        lit.transform.SetParent(place.transform, false);
        blast._light = lit.AddComponent<Light>();
        blast._light.type = LightType.Point;
        blast._light.shadows = LightShadows.None;
        blast._light.enabled = blast.enabled = false;
        return blast;
    }

    /// <param name="back">The way the fire goes.</param>
    /// <param name="size">1 for a 70 mm rocket.</param>
    internal void Fire(Vector3 nozzle, Vector3 back, float size, MotorLook look)
    {
        // It moves with the pod for the moment that it burns.
        Vector3 from = transform.InverseTransformPoint(nozzle), along = transform.InverseTransformDirection(back);
        for (int i = 0; i < Patches; i++)
        {
            // The slow ones stay at the pod and are the hottest, the fast ones make the ragged end.
            float far = i / (Patches - 1f);
            _fire.Emit(new ParticleSystem.EmitParams
            {
                position = from + along * (0.25f * size * Random.value),
                velocity = (along * Mathf.Lerp(1.5f, 42f, far) + Random.insideUnitSphere * Mathf.Lerp(0.6f, 4f, far)) * size,
                startSize = Mathf.Lerp(0.55f, 1.15f, far) * size * Random.Range(0.75f, 1.3f),
                startLifetime = Random.Range(0.09f, 0.18f),
                startColor = look.Body,
                rotation = Random.Range(0f, 360f)
            }, 1);
        }
        _light.color = look.Light;
        _light.transform.position = nozzle + back * (0.9f * size);
        _light.range = 9f * size;
        _strength = 4f * size;
        _left = LightTime;
        _light.intensity = _strength;
        _light.enabled = enabled = true;
    }

    private void Update()
    {
        _left -= Time.deltaTime;
        float rest = Mathf.Clamp01(_left / LightTime);
        _light.intensity = _strength * rest;
        if (rest <= 0f) _light.enabled = enabled = false;
    }

    private static ParticleSystem Particles(GameObject place, Material fire, int sheet)
    {
        ParticleSystem system = RocketSmoke.Empty(place.transform, "Fire", fire, 512);
        if (sheet > 1)
        {
            ParticleSystem.TextureSheetAnimationModule burns = system.textureSheetAnimation;
            burns.enabled = true;
            burns.numTilesX = burns.numTilesY = sheet;
            // The later pictures are nearly burnt out, and it burns away by itself.
            burns.frameOverTime = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.05f), new Keyframe(1f, 0.6f)));
        }
        ParticleSystem.MainModule main = system.main;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        ParticleSystem.SizeOverLifetimeModule size = system.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.5f, 0f, 2f), new Keyframe(1f, 1.5f, 0.4f, 0f)));
        ParticleSystem.ColorOverLifetimeModule colour = system.colorOverLifetime;
        colour.enabled = true;
        colour.color = new Gradient
        {
            colorKeys = new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.85f, 0.7f), 0.45f), new GradientColorKey(new Color(1f, 0.68f, 0.45f), 1f) },
            alphaKeys = new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.7f, 0.4f), new GradientAlphaKey(0f, 1f) }
        };
        // Else what the first rocket emits is lost.
        system.Play();
        return system;
    }
}

/// <summary>What the rockets leave behind in the air. One for the whole match, as it outlasts the pod.</summary>
internal static class RocketSmoke
{
    internal const string Name = "EffectsPlus rocket smoke";

    private static readonly int Map = Shader.PropertyToID("_BaseMap"), Emission = Shader.PropertyToID("_EmissionColor"), Fade = Shader.PropertyToID("_CameraFadeParams");
    private static ParticleSystem _smoke;

    /// <param name="world">What the game moves when it moves its world: the smoke goes with it.</param>
    /// <param name="puff">The game's own smoke.</param>
    /// <param name="fading">The game's smoke that clears before the camera, or null.</param>
    internal static void Leave(Transform world, Material puff, Material fading, Vector3 nozzle, Vector3 back, Vector3 velocity, float size, MotorLook look)
    {
        if (_smoke == null) _smoke = Make(world, Clear(puff, fading));
        Light(_smoke, look);
        // The big rockets' is the grey that it always was.
        Color smoke = look == MotorLook.BigRocket ? new Color(0.71f, 0.69f, 0.65f) : look.SmokeColour;
        // At speed they are spread over more of the way.
        int puffs = Mathf.Clamp(12 + (int)(velocity.magnitude / 10f), 12, 34);
        for (int i = 0; i < puffs; i++)
        {
            // Some of it stops at once and some is dragged along, so that at speed it is a streak and not a ball.
            float dragged = (i + Random.value) / puffs;
            float grey = Random.Range(0.85f, 1.15f);
            _smoke.Emit(new ParticleSystem.EmitParams
            {
                position = world.InverseTransformPoint(nozzle + back * (0.4f * size)),
                velocity = velocity * dragged + (back * Random.Range(4f, 26f) + Random.insideUnitSphere * 5f) * size,
                startSize = Random.Range(3f, 5.5f) * size,
                startLifetime = Random.Range(2.5f, 5f),
                startColor = new Color(smoke.r * grey, smoke.g * grey, smoke.b * grey, Random.Range(0.17f, 0.28f) * look.Smoke),
                rotation = Random.Range(0f, 360f)
            }, 1);
        }
    }

    // The chase camera flies through it, so it clears from 10 m to 2 m away.
    private static Material Clear(Material puff, Material fading)
    {
        if (fading == null || !fading.IsKeywordEnabled("_FADING_ON") || !fading.HasProperty(Map)) return puff;
        var clear = new Material(fading) { name = Name };
        clear.SetTexture(Map, puff.GetTexture(Map));
        clear.SetColor(Emission, Color.black);
        clear.SetVector(Fade, new Vector4(2f, 1f / 8f, 0f, 0f));
        return clear;
    }

    private static ParticleSystem Make(Transform world, Material material)
    {
        ParticleSystem system = Empty(world, Name, material, 3000);
        ParticleSystem.MainModule main = system.main;
        main.simulationSpace = ParticleSystemSimulationSpace.Custom;
        main.customSimulationSpace = world;
        ParticleSystem.LimitVelocityOverLifetimeModule drag = system.limitVelocityOverLifetime;
        drag.enabled = true;
        drag.limit = 1.5f;
        drag.dampen = 0.25f;
        ParticleSystem.SizeOverLifetimeModule size = system.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.16f, 0f, 14f), new Keyframe(0.05f, 0.5f, 3f, 3f), new Keyframe(1f, 1f, 0.2f, 0f)));
        // Else what the first rocket emits is lost.
        system.Play();
        return system;
    }

    // The fire lights it for as long as it burns.
    private static void Light(ParticleSystem system, MotorLook look)
    {
        ParticleSystem.ColorOverLifetimeModule colour = system.colorOverLifetime;
        colour.enabled = true;
        colour.color = new Gradient
        {
            colorKeys = new[] { new GradientColorKey(Color.Lerp(Color.white, look.Light, look.Glow), 0f), new GradientColorKey(Color.white, 0.02f) },
            alphaKeys = new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.015f), new GradientAlphaKey(0.7f, 0.25f), new GradientAlphaKey(0f, 1f) }
        };
    }

    internal static ParticleSystem Empty(Transform parent, string name, Material material, int most)
    {
        var made = new GameObject(name) { layer = parent.gameObject.layer };
        made.transform.SetParent(parent, false);
        var system = made.AddComponent<ParticleSystem>();
        ParticleSystem.MainModule main = system.main;
        main.playOnAwake = false;
        main.scalingMode = ParticleSystemScalingMode.Local;
        main.maxParticles = most;
        ParticleSystem.EmissionModule emission = system.emission;
        emission.enabled = false;
        ParticleSystem.ShapeModule shape = system.shape;
        shape.enabled = false;
        var drawn = made.GetComponent<ParticleSystemRenderer>();
        drawn.sharedMaterial = material;
        drawn.shadowCastingMode = ShadowCastingMode.Off;
        drawn.receiveShadows = false;
        return system;
    }
}
