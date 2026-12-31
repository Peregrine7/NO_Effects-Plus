using UnityEngine;

namespace EffectsPlus;

/// <summary>
/// The air of a round Earth, and what it does to sunlight on the way: Rayleigh scattering off the air itself, Mie scattering off haze, and what ozone takes.
/// With light that scattered more than once, as in Hillaire's "A Scalable and Production Ready Sky and Atmosphere Rendering Technique" (2020), and the numbers of
/// Bruneton (2017). <c>Air.hlsl</c> does the same with the same two maps. Kilometres, and four wavelengths for a sun of 1 outside the air: <see cref="Color"/> makes a linear colour of them.
/// </summary>
internal sealed class Atmosphere
{
    internal const float Ground = 6360f, Thick = 100f;
    internal const int SunWide = 256, SunHigh = 64, MoreWide = 32, MoreHigh = 16;
    private const int Steps = 32;
    // Of clean air at sea level, and of ozone at its thickest, per kilometre, for light of 440, 520, 570 and 630 nm.
    // Three wavelengths, one for each colour of the screen, leave too much green in a sunset, or make dusk purple. These four with the colours below come within half a percent of all of them.
    private static readonly Vector4 Air = new(33.101e-3f, 16.968e-3f, 11.753e-3f, 7.876e-3f), OzoneTakes = new(0.085e-3f, 1.15e-3f, 2.512e-3f, 1.728e-3f);
    // Haze is droplets of damp air, which scatter all colours alike and take next to nothing, so a lot of it is white mist. As fine dust with soot, which it was, it was brown smog. This is for a very clear day.
    private static readonly Vector4 HazeScatters = Vector4.one * 0.005f, HazeTakes = HazeScatters * (1f / 0.98f);
    // Two layers high up, which hardly show by day, but which a low sun shines through lengthwise. Sulfates from volcanoes, some 20 km up, are fine droplets that take nothing, and spread more than half of the light evenly: they make the pink and
    // purple light after sunset. Desert dust, some 5 km up, is coarse and takes blue: it makes the sky low down red and brown.
    private static readonly Vector4 SulfateScatters = new Vector4(1.429f, 1.094f, 0.944f, 0.805f) * 8.5e-3f;
    private static readonly Vector4 DustScatters = new Vector4(0.86f, 0.95f, 0.98f, 0.95f) * 11.3e-3f, DustTakes = new Vector4(1.07f, 1.02f, 0.99f, 0.96f) * 11.9e-3f;
    // What oils of plants, as of eucalyptus forests, become with ozone: droplets so fine that they scatter as the air does, mostly blue and evenly. For an optical depth of 0.025, as over such forests on a clear day.
    private static readonly Vector4 PlantScatters = new Vector4(1.747f, 1.151f, 0.915f, 0.712f) * 0.0208f;
    // To the red, green and blue of a screen. Its white is bluer than the sun outside the air, which is 5778 K hot and so a little warm on it. With that sun as white, sunlight was a greenish yellow and not gold.
    private static readonly Vector4 Red = new(0.05537f, -0.55266f, 0.72874f, 0.87430f), Green = new(-0.07062f, 0.65350f, 0.42631f, -0.03145f), Blue = new(0.82230f, 0.30752f, -0.23197f, 0.00509f);
    // Cameras see more green in blue light than the numbers of the eye give. This much is from five photographed skies whose white balance is known: 11 percent more in a blue sky, 3 in the sun at noon, none in a low sun. No haze, ozone or ground makes up for it.
    private const float PhotoBlue = 0.07f, PhotoGreen = -0.03f;
    /// <summary>Whether <see cref="Color"/> has the green that a camera sees.</summary>
    internal static bool Photo;
    private static readonly Vector3 Sun0 = new(1.10765f, 0.97684f, 0.91242f);
    /// <summary>The sun outside the air, with a brightness of 1.</summary>
    internal static Vector3 Sunny => Seen(Sun0);

    // How bright each of the four looks.
    private static readonly Vector4 Looks = Red * 0.2126f + Green * 0.7152f + Blue * 0.0722f;

    internal static Vector3 Color(Vector4 light) => Seen(new Vector3(Mathf.Max(Vector4.Dot(light, Red), 0f), Mathf.Max(Vector4.Dot(light, Green), 0f), Mathf.Max(Vector4.Dot(light, Blue), 0f)));

    private static Vector3 Seen(Vector3 color)
    {
        if (Photo) color.y += PhotoGreen * color.y + PhotoBlue * color.z;
        return color;
    }

    internal readonly Vector4 Rayleigh, Ozone, HazeColors;
    private readonly Vector4 _hazeScatters, _hazeTakes;
    // Haze scatters as MieTable has it.
    private readonly bool _real;
    internal readonly float Mie, Dust, Sulfates, Plants;
    /// <summary>What is left of sunlight after all air that way, without the Earth itself. Across: the square root of how far up it goes, -1 to 1. Up: the square root of the height.</summary>
    internal readonly Vector4[] Sunlight = new Vector4[SunWide * SunHigh];
    /// <summary>What light that scattered before adds, for each part that scatters. Across: how high the sun is. Up: the height.</summary>
    internal readonly Vector4[] More = new Vector4[MoreWide * MoreHigh];

    /// <param name="rayleigh">These three: how much there is, as a multiple of the real Earth's.</param>
    /// <param name="real">With <see cref="MieTable"/>: how much of each wavelength its haze scatters.</param>
    /// <param name="dust">These two: how much there is, as a multiple of what makes a good sunset.</param>
    internal Atmosphere(float rayleigh, float mie, float ozone, float dust, float sulfates, float plants, Vector4? real = null)
    {
        _real = real.HasValue;
        HazeColors = real ?? Vector4.one;
        _hazeScatters = Vector4.Scale(HazeScatters, HazeColors);
        _hazeTakes = Vector4.Scale(HazeTakes, HazeColors);
        Rayleigh = Air * rayleigh;
        Mie = mie;
        Dust = dust;
        Sulfates = sulfates;
        Plants = plants;
        Ozone = OzoneTakes * ozone;
        for (int y = 0; y < SunHigh; y++)
        for (int x = 0; x < SunWide; x++)
        {
            float part = y / (SunHigh - 1f), side = x * 2f / (SunWide - 1f) - 1f;
            Sunlight[y * SunWide + x] = Through(part * part * Thick, side * Mathf.Abs(side));
        }
        for (int y = 0; y < MoreHigh; y++)
        for (int x = 0; x < MoreWide; x++)
            More[y * MoreWide + x] = Again(Mathf.Clamp(y * Thick / (MoreHigh - 1f), 0.01f, Thick - 0.01f), x * 2f / (MoreWide - 1f) - 1f);
    }

    /// <summary>How far the air is from that of midday to that of a low sun, in small steps, as each one makes the maps again: 0 to 1, and below 0 in the morning.</summary>
    /// <param name="degrees">How high the sun is.</param>
    internal static float Shift(float hours, float degrees) => Mathf.Round(Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(30f, 4f, degrees)) * 24f) / 24f * (hours < 12f ? -1f : 1f);

    /// <summary>What <paramref name="noon"/> becomes then: Rayleigh, Mie, ozone, dust, sulfates and plants, as the constructor has them, and how much haze scatters straight on.
    /// The numbers are how the air fitted to photographed skies at sunrise and sunset differs from the one at midday: more haze and dust in the morning, and less haze in the evening. Sulfates hardly show by day.</summary>
    internal static float[] Then(float[] noon, float shift, float much)
    {
        float some = Mathf.Abs(shift) * much;
        bool morning = shift < 0f;
        return new[]
        {
            noon[0], noon[1] * Mathf.Pow(morning ? 1.65f : 0.37f, some), noon[2] * Mathf.Pow(morning ? 1.05f : 0.95f, some), noon[3] + (morning ? 0.44f : 0f) * some, noon[4] + (morning ? 0.73f : 0.38f) * some, noon[5],
            Mathf.Min(noon[6] + (morning ? 0.01f : 0.08f) * some, Mathf.Max(noon[6], 0.95f))
        };
    }

    private static Vector4 Exp(Vector4 v) => new(Mathf.Exp(-v.x), Mathf.Exp(-v.y), Mathf.Exp(-v.z), Mathf.Exp(-v.w));

    // What scatters at this height, and what is lost there in all.
    private void At(float height, out Vector4 air, out Vector4 haze, out Vector4 lost)
    {
        height = Mathf.Max(height, 0f);
        float near = Mathf.Exp(-height / 1.2f), low = Mie * near, middle = (height - 5f) / 2f, high = (height - 20f) / 4f;
        middle = Dust * Mathf.Exp(-middle * middle);
        high = Sulfates * Mathf.Exp(-high * high);
        air = Rayleigh * Mathf.Exp(-height / 8f) + PlantScatters * (Plants * near) + SulfateScatters * (high * 0.6f);
        haze = _hazeScatters * low + DustScatters * middle + SulfateScatters * (high * 0.4f);
        lost = air + _hazeTakes * low + DustTakes * middle + SulfateScatters * (high * 0.4f) + Ozone * Mathf.Max(0f, 1f - Mathf.Abs(height - 25f) / 15f);
    }

    /// <summary>How much of each wavelength is lost per kilometre between this height and the ground. It is why far hills are blue: they give off none, and haze has more of it than of the rest.</summary>
    internal Vector4 Loses(float height)
    {
        Vector4 all = Vector4.zero;
        for (int i = 0; i < 8; i++)
        {
            At(height * (0.1f + 0.9f * (i + 0.5f) / 8f), out _, out _, out Vector4 lost);
            all += lost / 8f;
        }
        return all;
    }

    /// <summary>That on the whole, as the eye sees it.</summary>
    internal static float Whole(Vector4 lost) => Mathf.Max(Vector4.Dot(lost, Looks), 1e-3f);

    private static float HeightAt(float height, float up, float way)
    {
        float r = Ground + height;
        // As the difference of two squares, which floats are too coarse for as it is.
        float over = way * way + 2f * r * up * way;
        return height + over / (Mathf.Sqrt(Mathf.Max(r * r + over, 0f)) + r);
    }

    // To where the air ends, or the ground if that is first.
    private static float Far(float height, float up, out bool ground)
    {
        float r = Ground + height, below = height * (2f * Ground + height), inside = r * r * up * up - below;
        ground = up < 0f && inside >= 0f;
        if (ground) return -r * up - Mathf.Sqrt(inside);
        return Mathf.Max(-r * up + Mathf.Sqrt(Mathf.Max(r * r * up * up + (Thick - height) * (2f * Ground + Thick + height), 0f)), 0f);
    }

    private Vector4 Through(float height, float up)
    {
        float r = Ground + height, far = Mathf.Max(-r * up + Mathf.Sqrt(Mathf.Max(r * r * up * up + (Thick - height) * (2f * Ground + Thick + height), 0f)), 0f);
        Vector4 sum = Vector4.zero;
        for (int i = 0; i < 80; i++)
        {
            At(HeightAt(height, up, far * (i + 0.5f) / 80f), out _, out _, out Vector4 lost);
            sum += lost * (far / 80f);
        }
        return Exp(sum);
    }

    private static Vector4 Read(Vector4[] map, int wide, int high, float x, float y)
    {
        x = Mathf.Clamp01(x) * (wide - 1);
        y = Mathf.Clamp01(y) * (high - 1);
        int i = Mathf.Min((int)x, wide - 2), j = Mathf.Min((int)y, high - 2), at = j * wide + i;
        x -= i;
        y -= j;
        return (map[at] * (1f - x) + map[at + 1] * x) * (1f - y) + (map[at + wide] * (1f - x) + map[at + wide + 1] * x) * y;
    }

    /// <summary>The sunlight at this height, with the sun this far up (its sine): some of its disc may be behind the Earth.</summary>
    internal Vector4 Sun(float height, float up)
    {
        height = Mathf.Clamp(height, 0f, Thick);
        float edge = -Mathf.Sqrt(height * (2f * Ground + height)) / (Ground + height);
        float shows = Mathf.SmoothStep(0f, 1f, (up - edge + 0.0047f) / 0.0093f);
        return shows <= 0f ? Vector4.zero : shows * Read(Sunlight, SunWide, SunHigh, (Mathf.Sign(up) * Mathf.Sqrt(Mathf.Abs(up)) + 1f) / 2f, Mathf.Sqrt(height / Thick));
    }

    private Vector4 MoreAt(float height, float up) => Read(More, MoreWide, MoreHigh, (up + 1f) / 2f, height / Thick);

    // Light from all around that scatters a second time, and from that the sum of all further times.
    private Vector4 Again(float height, float sun)
    {
        const int ways = 32, steps = 16;
        Vector4 light = Vector4.zero, back = Vector4.zero;
        Vector3 to = new(Mathf.Sqrt(1f - sun * sun), sun, 0f);
        for (int w = 0; w < ways; w++)
        {
            float up = 1f - (2f * w + 1f) / ways, side = Mathf.Sqrt(1f - up * up), turn = w * 2.399963f;
            float cos = Vector3.Dot(new Vector3(side * Mathf.Cos(turn), up, side * Mathf.Sin(turn)), to), far = Far(height, up, out bool ground), step = far / steps;
            Vector4 left = Vector4.one;
            for (int i = 0; i < steps; i++)
            {
                float way = (i + 0.5f) * step, h = Mathf.Max(HeightAt(height, up, way), 0f);
                At(h, out Vector4 air, out Vector4 haze, out Vector4 lost);
                Vector4 kept = Exp(lost * step), all = Vector4.Scale(left, Scattered(air + haze, kept, lost));
                light += Vector4.Scale(all, Sun(h, ((Ground + height) * sun + way * cos) / (Ground + h))) / (4f * Mathf.PI);
                back += all;
                left = Vector4.Scale(left, kept);
            }
            if (!ground) continue;
            float there = ((Ground + height) * sun + far * cos) / Ground;
            // The ground gives back a third.
            light += Vector4.Scale(left, Sun(0f, there)) * (Mathf.Max(there, 0f) * 0.3f / Mathf.PI);
        }
        light /= ways;
        back /= ways;
        return new Vector4(light.x / (1f - back.x), light.y / (1f - back.y), light.z / (1f - back.z), light.w / (1f - back.w));
    }

    private const float Middling = 0.6f;

    private static Vector4 Scattered(Vector4 scatters, Vector4 kept, Vector4 lost) => new(
        scatters.x * (1f - kept.x) / Mathf.Max(lost.x, 1e-9f), scatters.y * (1f - kept.y) / Mathf.Max(lost.y, 1e-9f), scatters.z * (1f - kept.z) / Mathf.Max(lost.z, 1e-9f), scatters.w * (1f - kept.w) / Mathf.Max(lost.w, 1e-9f));

    /// <summary>The light of the sky from this height, in a direction above the horizon.</summary>
    /// <param name="to">To the sun.</param>
    /// <param name="ahead">How much haze scatters straight on: 0 as much back, towards 1 all of it on.</param>
    internal Vector4 Look(float height, Vector3 way, Vector3 to, float ahead) => Look(height, way, to, ahead, float.MaxValue, out _);

    /// <param name="reach">Only of the air up to there.</param>
    /// <param name="left">What of the light from there comes through.</param>
    private Vector4 Look(float height, Vector3 way, Vector3 to, float ahead, float reach, out Vector4 left)
    {
        float far = Mathf.Min(Far(height, way.y, out _), reach), cos = Vector3.Dot(way, to), last = 0f;
        float air0 = 3f / (16f * Mathf.PI) * (1f + cos * cos);
        Vector4 haze0 = _real ? MieTable.Phase(cos, ahead) : Vector4.one * Haze(cos, ahead), light = Vector4.zero;
        left = Vector4.one;
        for (int i = 1; i <= Steps; i++)
        {
            float next = far * i * i / (Steps * Steps), step = next - last, at = (next + last) / 2f, h = Mathf.Max(HeightAt(height, way.y, at), 0f);
            last = next;
            At(h, out Vector4 air, out Vector4 haze, out Vector4 lost);
            float sun = ((Ground + height) * to.y + at * cos) / (Ground + h);
            Vector4 kept = Exp(lost * step);
            Vector4 here = Vector4.Scale(Sun(h, sun), air * air0 + Vector4.Scale(haze, haze0)) + Vector4.Scale(MoreAt(h, sun), air + haze);
            light += Vector4.Scale(left, Scattered(here, kept, lost));
            left = Vector4.Scale(left, kept);
        }
        return light;
    }

    // Cornette and Shanks.
    private static float Haze(float cos, float ahead)
    {
        float g = ahead * ahead;
        return 3f / (8f * Mathf.PI) * (1f - g) * (1f + cos * cos) / ((2f + g) * Mathf.Pow(1f + g - 2f * ahead * cos, 1.5f));
    }

    /// <summary>How far below level the horizon is, in radians.</summary>
    internal static float Dip(float height) => Mathf.Acos(Mathf.Clamp(Ground / (Ground + height), 0f, 1f));

    /// <summary>The light of the whole sky as it falls on a level surface, but for a pi, and the light 4 degrees above the horizon, where hills end.</summary>
    /// <param name="along">At 22.5, 67.5, 112.5 and 157.5 degrees to the side of the sun.</param>
    /// <param name="near">The same, but only of the air in front of the hills one sees, as bright as a lot of it would be. After sunset that is in the shadow of the Earth, and has only the light of the sky, while the horizon is air far away that still has the sun.</param>
    /// <param name="clouds">How high clouds are.</param>
    /// <param name="aloft">As near, but up to the clouds instead of down to the ground.</param>
    internal void Around(float height, Vector3 to, float ahead, float clouds, out Vector3 sky, Vector3[] along, Vector3[] near, Vector3[] aloft)
    {
        float turn = Mathf.Atan2(to.x, to.z), low = 0.07f - Dip(height);
        sky = Vector3.zero;
        for (int a = 0; a < along.Length; a++)
        {
            // Half of it, as the other half is the same.
            float t = turn + (a + 0.5f) * Mathf.PI / along.Length, sin = Mathf.Sin(t), cos = Mathf.Cos(t);
            var way = new Vector3(sin * Mathf.Cos(low), Mathf.Sin(low), cos * Mathf.Cos(low));
            along[a] = Color(Look(height, way, to, ahead));
            near[a] = Front(-0.9f * height);
            aloft[a] = Front(0.9f * (clouds - height));
            for (int e = 0; e < 4; e++)
            {
                // Each stands for as much of the light on a level surface.
                float up = Mathf.Sqrt((e + 0.5f) / 4f), flat = Mathf.Sqrt(1f - up * up);
                sky += Color(Look(height, new Vector3(sin * flat, up, cos * flat), to, ahead)) / (4f * along.Length);
            }

            // The 20 km up to a place so much higher or lower.
            Vector3 Front(float rise)
            {
                float far = Mathf.Sqrt(400f + rise * rise);
                Vector4 light = Look(height, new Vector3(sin * 20f / far, rise / far, cos * 20f / far), to, ahead, far, out Vector4 left), lost = new(-Mathf.Log(Mathf.Max(left.x, 1e-6f)), -Mathf.Log(Mathf.Max(left.y, 1e-6f)), -Mathf.Log(Mathf.Max(left.z, 1e-6f)), -Mathf.Log(Mathf.Max(left.w, 1e-6f)));
                // Each wavelength as it is in a middling amount of the game's haze, which is thinner than this.
                Vector4 some = Vector4.one * 1.0001f - Exp(lost * (Middling / Mathf.Max(Vector4.Dot(lost, Looks), 1e-6f)));
                return Color(new Vector4(light.x * some.x / (1.0001f - left.x), light.y * some.y / (1.0001f - left.y), light.z * some.z / (1.0001f - left.z), light.w * some.w / (1.0001f - left.w))) / (1f - Mathf.Exp(-Middling));
            }
        }
    }

    /// <summary>How much of the sky the game's clouds cover from below. Its own number is only how much of their noise becomes cloud. This is from pictures of them, looking up: 0.37 is 6 percent, 0.45 is 14, 0.55 is 34, 0.7 is 75.</summary>
    internal static float Covers(float coverage) => 1f / (1f + Mathf.Exp(11.5f * (0.605f - coverage)));

    /// <summary>The light of the sky with clouds in it, which a low sun makes gold: without them what is in the shade was far too blue. A white ball in the sun is a quarter as bright from all around as a white wall that faces it.</summary>
    /// <param name="sky">The light of the clear sky.</param>
    /// <param name="sun">The sun up there.</param>
    /// <param name="covered">How much of the sky they cover. They take as much of the sun from each other.</param>
    internal static Vector3 Clouded(Vector3 sky, Vector3 sun, float covered) => Vector3.Lerp(sky, sky * 0.8f + sun * (0.8f * (1f - covered) / (4f * Mathf.PI)), covered);

    /// <summary>The light along the horizon where this looks. Less so the steeper it looks, as then there is all of it around the picture.</summary>
    internal static Vector3 Toward(Vector3[] along, Vector3 way, Vector3 to)
    {
        Vector3 mean = Vector3.zero;
        foreach (Vector3 each in along) mean += each / along.Length;
        float far = Mathf.Sqrt(way.x * way.x + way.z * way.z), side = Mathf.Sqrt(to.x * to.x + to.z * to.z);
        if (far < 1e-4f || side < 1e-4f) return mean;
        float at = Mathf.Clamp(Mathf.Acos(Mathf.Clamp((way.x * to.x + way.z * to.z) / (far * side), -1f, 1f)) / Mathf.PI * along.Length - 0.5f, 0f, along.Length - 1.001f);
        int i = (int)at;
        return Vector3.Lerp(mean, Vector3.Lerp(along[i], along[i + 1], at - i), Mathf.Clamp01(far * 1.5f));
    }
}
