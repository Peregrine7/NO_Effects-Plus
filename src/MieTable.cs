using System;
using System.IO;
using UnityEngine;

namespace EffectsPlus;

/// <summary>How droplets of water scatter sunlight, by Mie's own series, for light of 440, 520, 570 and 630 nm. Made by scripts/mie-table.py, which says how it is laid out.</summary>
internal static class MieTable
{
    internal const int Angles = 1024, Rows = 32;
    // The last row of haze, and how much more of the light goes straight on in each.
    private const int Largest = 29;
    private const float Every = 0.03f;

    private static readonly Vector4[] Colors = new Vector4[Rows];
    /// <summary>As the table has it, in half floats.</summary>
    internal static byte[] Phases { get; private set; }
    private static Vector4[] _phases;

    internal static void Load(Stream file)
    {
        using var from = new BinaryReader(file);
        byte[] phases = from.ReadBytes(Angles * Rows * 8);
        var all = new Vector4[Angles * Rows];
        for (int i = 0; i < all.Length; i++)
            all[i] = new Vector4(Half(i * 4), Half(i * 4 + 1), Half(i * 4 + 2), Half(i * 4 + 3));
        for (int i = 0; i < Rows; i++) Colors[i] = new Vector4(from.ReadSingle(), from.ReadSingle(), from.ReadSingle(), from.ReadSingle());
        (_phases, Phases) = (all, phases);

        float Half(int i) => Mathf.HalfToFloat(BitConverter.ToUInt16(phases, i * 2));
    }

    private static int Row(float ahead, out float part)
    {
        float at = Mathf.Clamp(ahead / Every, 0f, Largest - 0.001f);
        part = at - (int)at;
        return (int)at;
    }

    /// <summary>What haze scatters that way, with droplets as large as makes this much of it go straight on.</summary>
    internal static Vector4 Phase(float cos, float ahead)
    {
        float at = Mathf.Sqrt(Mathf.Acos(Mathf.Clamp(cos, -1f, 1f)) / Mathf.PI) * (Angles - 1);
        int i = Mathf.Min((int)at, Angles - 2), row = Row(ahead, out float up) * Angles + i;
        at -= i;
        return Vector4.Lerp(Vector4.Lerp(_phases[row], _phases[row + 1], at), Vector4.Lerp(_phases[row + Angles], _phases[row + Angles + 1], at), up);
    }

    /// <summary>How much more or less such haze scatters of each wavelength than on the whole. Small droplets scatter blue the most, so they make sunlight redder.</summary>
    internal static Vector4 Color(float ahead)
    {
        int row = Row(ahead, out float up);
        return Vector4.Lerp(Colors[row], Colors[row + 1], up);
    }
}
