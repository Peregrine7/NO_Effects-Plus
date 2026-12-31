using UnityEngine;

namespace EffectsPlus;

/// <summary>Draws the scratches, specks and smudges of a canopy, on a square of 37 cm that repeats.</summary>
internal static class CanopyMarks
{
    private const int Size = 1024;

    internal static Texture2D Draw()
    {
        var random = new System.Random(29);
        var runs = new Vector2[Size * Size];
        var deep = new float[Size * Size];
        // Many short, faint ones and few long, deep ones.
        for (int i = 0; i < 1500; i++)
        {
            float x = Next(0f, Size), y = Next(0f, Size), angle = Next(0f, Mathf.PI * 2f), bend = Next(-0.0015f, 0.0015f), rare = Mathf.Pow(Next(0f, 1f), 4f);
            int length = (int)Mathf.Lerp(15f, 420f, rare * Next(0.4f, 1f));
            float strength = Next(0.15f, 0.5f) + 0.5f * Next(0f, 1f) * rare;
            for (int step = 0; step < length; step++)
            {
                float ends = Mathf.Min(1f, Mathf.Min(step, length - step) / (0.25f * length)) * strength;
                Dot(x, y, 0.8f, ends, new Vector2(Mathf.Cos(2f * angle), Mathf.Sin(2f * angle)));
                x += Mathf.Cos(angle);
                y += Mathf.Sin(angle);
                angle += bend;
            }
        }
        for (int i = 0; i < 420; i++) Dot(Next(0f, Size), Next(0f, Size), 0.8f + 2.6f * Mathf.Pow(Next(0f, 1f), 3f), Next(0.3f, 1f), Vector2.zero);

        var pixels = new Color32[Size * Size];
        float shift = Next(0f, 100f);
        // They are soft, so an eighth of the size will do.
        const int each = 8, few = Size / each;
        var smudges = new float[few * few];
        for (int y = 0; y < few; y++)
            for (int x = 0; x < few; x++)
            {
                float smudge = 0.55f * Noise(x, y, 3, 4) + 0.25f * Noise(x, y, 9, 5) + 0.2f * Noise(x, y, 23, 17);
                smudges[y * few + x] = Mathf.Clamp01((smudge - 0.3f) * 2f);
            }
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                int i = y * Size + x;
                int left = x / each, right = (left + 1) % few, low = y / each * few, high = (y / each + 1) % few * few;
                float over = (float)(x % each) / each, up = (float)(y % each) / each;
                float smudge = Mathf.Lerp(Mathf.Lerp(smudges[low + left], smudges[low + right], over), Mathf.Lerp(smudges[high + left], smudges[high + right], over), up);
                pixels[i] = new Color(runs[i].x * 0.5f + 0.5f, runs[i].y * 0.5f + 0.5f, deep[i], smudge);
            }
        var drawn = new Texture2D(Size, Size, TextureFormat.RGBA32, true, true) { name = "EffectsPlus canopy", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4, hideFlags = HideFlags.HideAndDontSave };
        drawn.SetPixels32(pixels);
        drawn.Apply(true, true);
        return drawn;

        float Next(float from, float to) => from + (float)random.NextDouble() * (to - from);

        void Dot(float x, float y, float wide, float strength, Vector2 way)
        {
            int reach = Mathf.CeilToInt(wide);
            for (int v = Mathf.FloorToInt(y) - reach; v <= y + reach; v++)
                for (int u = Mathf.FloorToInt(x) - reach; u <= x + reach; u++)
                {
                    float much = strength * Mathf.Clamp01(1.3f - Mathf.Sqrt((u - x) * (u - x) + (v - y) * (v - y)) / wide);
                    int i = (v & (Size - 1)) * Size + (u & (Size - 1));
                    if (much > deep[i]) (deep[i], runs[i]) = (much, way * much);
                }
        }

        // Repeats with the picture.
        float Noise(int x, int y, int across, int up)
        {
            float u = (float)x / few, v = (float)y / few;
            return Mathf.Lerp(Mathf.Lerp(At(u, v), At(u - 1f, v), u), Mathf.Lerp(At(u, v - 1f), At(u - 1f, v - 1f), u), v);
            float At(float a, float b) => Mathf.PerlinNoise(shift + (a + 1f) * across, shift + (b + 1f) * up);
        }
    }
}
