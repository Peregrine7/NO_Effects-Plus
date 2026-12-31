using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace EffectsPlus;

/// <summary>
/// The flame of one burning motor, near the camera in place of the game's own. That is only a few pictures, but bright and large
/// enough to see from afar, so it takes over again there.
/// </summary>
internal sealed class MotorFlame : MonoBehaviour
{
    // Of the box it is drawn on, in nozzle radii: the shader has the same. The flame itself is 40 long.
    internal const float Wide = 3f, Long = 44f;
    // Of the game's red fire, so that a missile can be seen from as far in any colour.
    private const float StockBright = 45f;
    private static readonly int Noise = Shader.PropertyToID("_Noise"), Nozzle = Shader.PropertyToID("_Nozzle"), Body = Shader.PropertyToID("_Body"), Tail = Shader.PropertyToID("_Tail"),
        Diamond = Shader.PropertyToID("_Diamond"), Shape = Shader.PropertyToID("_Shape"), Strength = Shader.PropertyToID("_Strength"), Emission = Shader.PropertyToID("_EmissionColor");
    private static Material _material;
    private static Mesh _mesh, _core;
    private static bool _failed;

    private ParticleSystem _stock;
    private ParticleSystemRenderer _stockDrawn;
    private Color _stockShines;
    private MeshRenderer _drawn;
    private MaterialPropertyBlock _look, _stockLook;
    private float _length, _age, _burns;
    private const float Glares = 0.006f, Widest = 0.15f;     // half of how wide the bright point at the nozzle is, for the length of the flame, and at most in metres

    // The game's flame is never less than some pixels wide, but not drawn past the end of the view at 80 km. Over these metres a point as bright takes its place.
    private const float Leaves = 60000f, Left = 75000f, AsBright = 3f;

    private FlareFlame _glare;
    private bool _glares;
    private Transform _nozzle;
    private Color _shines;

    /// <summary>In metres, by the push of the motor in newtons: 14 m for the Piledriver, and 3 m for a small missile.</summary>
    internal static float LengthOf(float thrust) => Mathf.Clamp(0.053f * Mathf.Sqrt(thrust), 1f, 22f);

    internal static Material Material => _material != null ? _material : _material = Make();

    /// <param name="stock">The game's own flame, already in the colour of this look.</param>
    /// <param name="nozzle">Where the missile ends: the game's flames start up to half a metre before or behind it.</param>
    /// <param name="back">The way the fire goes, or null if the game turns its flame that way itself.</param>
    /// <returns>False if it cannot be drawn here: then the game's stays.</returns>
    internal static bool On(ParticleSystem stock, Vector3 nozzle, Vector3? back, MotorLook look, float thrust, float burns)
    {
        if (_failed) return false;
        try
        {
            _ = Material;
        }
        catch (Exception ex)
        {
            _failed = true;
            Plugin.Logger.LogWarning("Motors keep the game's own flame, in the colors of the preset. " + ex);
            return false;
        }
        // The next stage of the same nozzle.
        foreach (MotorFlame last in stock.GetComponentsInChildren<MotorFlame>()) Destroy(last.gameObject);

        var place = new GameObject("EffectsPlus motor flame") { layer = stock.gameObject.layer };
        place.transform.SetParent(stock.transform, false);
        if (back != null) place.transform.rotation = Quaternion.LookRotation(back.Value);
        var flame = place.AddComponent<MotorFlame>();
        flame._length = LengthOf(thrust);
        float radius = flame._length / 40f;
        place.transform.position = nozzle;
        place.transform.localScale = new Vector3(Wide * radius, Wide * radius, Long * radius);
        flame._burns = burns;
        flame._stock = stock;
        flame._stockDrawn = stock.GetComponent<ParticleSystemRenderer>();
        Color shines = flame._stockDrawn.sharedMaterial.GetColor(Emission);
        flame._stockShines = shines * (StockBright / shines.grayscale);
        flame._stockLook = new MaterialPropertyBlock();

        place.AddComponent<MeshFilter>().sharedMesh = Box();
        flame._drawn = place.AddComponent<MeshRenderer>();
        flame._drawn.sharedMaterial = _material;
        flame._drawn.shadowCastingMode = ShadowCastingMode.Off;
        flame._drawn.receiveShadows = false;
        ReplayBlur.Fires.Add((place.GetComponentInParent<Missile>(), flame._drawn));
        flame._look = new MaterialPropertyBlock();
        flame._look.SetVector(Nozzle, look.Nozzle.linear);
        flame._look.SetVector(Body, look.Body.linear);
        flame._look.SetVector(Tail, look.Tail.linear);
        Color middle = look.Diamond?.linear ?? Color.clear;
        flame._look.SetVector(Diamond, new Vector4(middle.r, middle.g, middle.b, look.Diamond == null ? 0f : 1f));
        flame._look.SetVector(Shape, new Vector4(look.Clean ? 1f : 0f, look.Clean ? 0.5f : 1f, radius, Random.value));
        // One can look into the flames of clean motors, so those have no bright point until they are far away.
        flame._glares = !look.Clean;
        flame._nozzle = new GameObject("EffectsPlus nozzle") { layer = place.layer }.transform;
        flame._nozzle.SetParent(stock.transform, false);
        // Behind it, or the missile would cover half.
        flame._nozzle.position = nozzle + place.transform.forward * Mathf.Min(Glares * flame._length, Widest);
        flame._glare = new FlareFlame(flame._nozzle, FlarePatches.Burns());
        flame._shines = look.Light.linear;
        flame.LateUpdate();
        return true;
    }

    private void LateUpdate()
    {
        _age += Time.deltaTime;
        if (_stock == null || _stockDrawn == null) return;
        // It is out once the motor is, or as the game stops its own, as when the missile hits.
        if (_age > _burns || _age > 0.1f && !_stock.isEmitting)
        {
            // What is left of the game's own would flash up now.
            Destroy(gameObject);
            if (_nozzle != null) Destroy(_nozzle.gameObject);
            return;
        }
        float far = Far(NearbyFlare.Away(transform.position), _length);
        // The motor takes a moment to get going, and to go out.
        float burning = Mathf.SmoothStep(0.2f, 1f, _age / 0.1f) * Mathf.SmoothStep(0f, 1f, (_burns - _age) / 0.15f);
        _drawn.enabled = far < 1f;
        if (_drawn.enabled)
        {
            _look.SetFloat(Strength, 2.2f * burning * (1f - far) * Plugin.MotorFlameBrightness.Value);
            _drawn.SetPropertyBlock(_look);
            NearbyFlare.SeenFromAfar(_drawn);
        }
        // Far away it is all that is left of the flame but for the game's own.
        float past = far * Mathf.InverseLerp(Leaves, Left, NearbyFlare.Metres(transform.position)), glares = _glares ? (1f - 0.6f * far) * Plugin.MotorFlameBrightness.Value : 0f;
        _glare.Point(_shines, _age, burning * Mathf.Lerp(glares, AsBright, past), Mathf.Min(Glares * _length, Widest), NearbyFlare.Away(transform.position), 3f);
        _stockDrawn.enabled = far > 0f && past < 1f;
        if (!_stockDrawn.enabled) return;
        // Not SetColor: that takes it for a colour as on a screen, which makes it deep red and far too bright.
        _stockLook.SetVector(Emission, _stockShines * (far * (1f - past)));
        _stockDrawn.SetPropertyBlock(_stockLook);
    }

    /// <summary>0 where only this flame shows, to 1 where it would be too thin for the pixels and only the game's does.</summary>
    internal static float Far(float away, float length) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(45f * length, 110f * length, away));

    private static Material Make()
    {
        Material made = ModShaders.Material("MotorFlame");
        // From the game's afterburners.
        Texture2D noise = Array.Find(Resources.FindObjectsOfTypeAll<Texture2D>(), picture => picture.name == "clouds_cirrus");
        if (noise == null) throw new InvalidOperationException("the game's picture clouds_cirrus is not there");
        made.SetTexture(Noise, noise);
        return made;
    }

    /// <summary>About as wide as the flame looks inside its box. Not from before it, or the blur would draw fire over the tail of the missile.</summary>
    internal static Mesh Core()
    {
        if (_core != null) return _core;
        const int Sides = 8;
        (float Z, float Wide)[] rings = { (0f, 0.3f), (0.3f, 0.5f), (1f, 0.25f) };
        var corners = new List<Vector3>();
        var faces = new List<int>();
        foreach ((float z, float wide) in rings)
            for (int i = 0; i < Sides; i++) corners.Add(new Vector3(wide * Mathf.Cos(i * Mathf.PI * 2f / Sides), wide * Mathf.Sin(i * Mathf.PI * 2f / Sides), z));
        for (int ring = 0; ring < rings.Length - 1; ring++)
            for (int i = 0; i < Sides; i++)
            {
                int a = ring * Sides + i, b = ring * Sides + (i + 1) % Sides;
                faces.AddRange(new[] { a, b, a + Sides, b, b + Sides, a + Sides });
            }
        for (int i = 1; i < Sides - 1; i++) faces.AddRange(new[] { 0, i, i + 1, 2 * Sides, 2 * Sides + i, 2 * Sides + i + 1 });
        _core = new Mesh { name = "EffectsPlus flame motion", hideFlags = HideFlags.HideAndDontSave };
        _core.SetVertices(corners);
        _core.SetTriangles(faces, 0);
        return _core;
    }

    internal static Mesh Box()
    {
        if (_mesh != null) return _mesh;
        return _mesh = new Mesh
        {
            name = "EffectsPlus motor flame",
            hideFlags = HideFlags.HideAndDontSave,
            vertices = new Vector3[] { new(-1, -1, 0), new(1, -1, 0), new(1, 1, 0), new(-1, 1, 0), new(-1, -1, 1), new(1, -1, 1), new(1, 1, 1), new(-1, 1, 1) },
            triangles = new[] { 0, 3, 2, 0, 2, 1, 4, 5, 6, 4, 6, 7, 0, 1, 5, 0, 5, 4, 3, 7, 6, 3, 6, 2, 0, 4, 7, 0, 7, 3, 1, 2, 6, 1, 6, 5 },
            bounds = new Bounds(new Vector3(0f, 0f, 0.5f), new Vector3(2f, 2f, 1f))
        };
    }
}

/// <summary>The game's smoke in the colour of a preset. The game changes how its smoke shines with the time of day, so this follows.</summary>
internal static class SmokeTint
{
    private static readonly int Base = Shader.PropertyToID("_BaseColor"), Emission = Shader.PropertyToID("_EmissionColor");
    private static readonly Dictionary<(Material, Color), Material> Made = new();

    /// <returns>False if it has had its colour before.</returns>
    internal static bool Set(ParticleSystemRenderer smoke, Color colour)
    {
        if (Made.ContainsValue(smoke.sharedMaterial) || Made.ContainsValue(smoke.trailMaterial)) return false;
        smoke.sharedMaterial = Tinted(smoke.sharedMaterial, colour);
        if (smoke.trailMaterial != null) smoke.trailMaterial = Tinted(smoke.trailMaterial, colour);
        return true;
    }

    private static Material Tinted(Material stock, Color colour)
    {
        if (stock == null || !stock.HasProperty(Base) || !stock.HasProperty(Emission)) return stock;
        if (Made.TryGetValue((stock, colour), out Material made) && made != null) return made;
        Made[(stock, colour)] = made = new Material(stock) { name = "EffectsPlus " + stock.name };
        made.SetColor(Base, stock.GetColor(Base) * colour);
        Follow(stock, colour, made);
        return made;
    }

    private static void Follow(Material stock, Color colour, Material made)
    {
        Color shines = stock.GetColor(Emission), dims = colour.linear;
        made.SetColor(Emission, new Color(shines.r * dims.r, shines.g * dims.g, shines.b * dims.b, shines.a));
        made.renderQueue = stock.renderQueue;
    }

    internal static void Poll()
    {
        foreach (KeyValuePair<(Material Stock, Color Colour), Material> each in Made)
            if (each.Key.Stock != null && each.Value != null) Follow(each.Key.Stock, each.Key.Colour, each.Value);
    }
}
