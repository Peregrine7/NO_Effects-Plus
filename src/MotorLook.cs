using System.Collections.Generic;
using UnityEngine;

namespace EffectsPlus;

/// <summary>A library: a set of looks for all motors.</summary>
public enum MotorPreset
{
    /// <summary>Closest to the real motors.</summary>
    ServiceIssue,
    /// <summary>Cheap motors burn orange and dirty, expensive ones pale and clean.</summary>
    PriceTag,
    /// <summary>Amber flames and dark, thick smoke.</summary>
    ColdWar,
    /// <summary>Like launch rockets: hydrogen, methane, kerosene and large boosters.</summary>
    SpaceProgram
}

internal enum MotorClass { SmallRocket, LargeRocket, SmallAgm, HeavyAgm, HeatSeeker, RadarAirToAir, RadarHunter, Ballistic, HeavyMotor, ShipBooster }

/// <summary>How one kind of motor burns. The smoke has its own colour and amount, and takes nothing from the flame but some of its light.</summary>
internal sealed class MotorLook
{
    /// <summary>The colour along the flame.</summary>
    internal readonly Color Nozzle, Body, Tail;
    /// <summary>Of the middle of the shock diamonds. Null for none.</summary>
    internal readonly Color? Diamond;
    /// <summary>What it casts on aircraft, the ground and smoke.</summary>
    internal readonly Color Light;
    /// <summary>By what burns in the motor: white for aluminium, gold for iron, deep orange for charcoal. They get redder as they cool.</summary>
    internal readonly Color Spark;
    /// <summary>In daylight.</summary>
    internal Color SmokeColour { get; private set; }
    /// <summary>1 is as many as the MLRS rocket has.</summary>
    internal float Sparks { get; private set; }
    /// <summary>Thin, small ones that the fire flings out backwards, by the same measure.</summary>
    internal float FineSparks { get; private set; }
    /// <summary>How large they are, and how far they spread. 1 for a small missile.</summary>
    internal float SparkSize { get; private set; } = 1f;
    /// <summary>1 is as much as the game has.</summary>
    internal float Smoke { get; private set; }
    /// <summary>A flame that one can see through, and not one full of white-hot metal.</summary>
    internal readonly bool Clean;

    private const string Gold = "FFCC6B";

    private MotorLook(string nozzle, string diamond, string body, string tail, string light, float sparks, float smoke, string smokeColour, bool clean, string spark = Gold)
    {
        Nozzle = Hex(nozzle);
        Diamond = diamond == null ? null : Hex(diamond);
        Body = Hex(body);
        // Else it gets deeper in colour as it cools.
        Tail = tail == null ? new Color(Mathf.Pow(Body.r, 1.5f), Mathf.Pow(Body.g, 1.5f), Mathf.Pow(Body.b, 1.5f)) : Hex(tail);
        Light = Hex(light);
        Sparks = FineSparks = sparks;
        Smoke = smoke;
        SmokeColour = Hex(smokeColour);
        Clean = clean;
        Spark = Hex(spark);
    }

    private static MotorLook Plain(string flame, string light, float sparks, float smoke, string smokeColour, string spark = Gold) =>
        new(light, null, flame, null, light, sparks, smoke, smokeColour, smoke < 0.2f, spark);

    /// <summary>
    /// How strongly the flame lights its smoke, where 1 is a big rocket: by how bright the flame is, and how much light the smoke catches.
    /// Pale, thick smoke catches most. Soot swallows it, and it goes through a thin haze.
    /// </summary>
    internal float Glow => Catches(this) / Catches(BigRocket);

    private static float Catches(MotorLook look) =>
        look.Light.linear.grayscale * (look.Clean ? 0.45f : 1f) * look.SmokeColour.linear.grayscale * (1f - Mathf.Exp(-2f * look.Smoke));

    /// <summary>The same flame, with smoke as the game has it. That of the big rockets always is.</summary>
    internal MotorLook InGameSmoke()
    {
        if (this == BigRocket) return this;
        var its = (MotorLook)MemberwiseClone();
        its.SmokeColour = Color.white;
        its.Smoke = 1f;
        return its;
    }

    /// <summary>The same motor in a larger body: the flame goes by its push, and this is for the sparks.</summary>
    private MotorLook Scaled(float by)
    {
        var its = (MotorLook)MemberwiseClone();
        its.Sparks *= by;
        its.FineSparks *= by;
        its.SparkSize *= by;
        return its;
    }

    private static Color Hex(string rgb) => new Color32(System.Convert.ToByte(rgb.Substring(0, 2), 16), System.Convert.ToByte(rgb.Substring(2, 2), 16), System.Convert.ToByte(rgb.Substring(4, 2), 16), 255);

    /// <summary>Of the MLRS rocket, the same in every library.</summary>
    internal static readonly MotorLook BigRocket = WithoutFine(Plain("FFA342", "FFBE73", 1f, 1f, "8F8A84"));

    private static MotorLook WithoutFine(MotorLook look)
    {
        look.FineSparks = 0f;
        return look;
    }

    // The Scimitar, the UFO's missile, whose glow has to keep up with it, and what flies on a jet engine. The rocket stage of the last is no part of the missile's motors.
    private static readonly HashSet<string> Stock = new() { "AAM4", "missile_ufo", "AShM1", "AShM2", "CruiseMissile1", "CruiseMissile20kt" };

    /// <summary>These keep the game's own look.</summary>
    internal static bool IsStock(string prefab) => prefab != null && Stock.Contains(prefab);

    // The Kingpin burns as the Lynchpin does, but weighs 58 kg and not 11: 1.74 times as large each way.
    internal static MotorLook In(MotorPreset library, MotorClass its)
    {
        if (its == MotorClass.LargeRocket) return Presets[library][MotorClass.SmallRocket].Scaled(1.74f);
        MotorLook look = Presets[library][its];
        if (look.Clean || its is not (MotorClass.HeatSeeker or MotorClass.RadarAirToAir)) return look;
        // As an R-73 that leaves its rail at night: hardly any large sparks, but many thin ones.
        look = (MotorLook)look.MemberwiseClone();
        look.FineSparks = 0.4f;
        return look;
    }

    /// <summary>Of the AGM-48 and the AGM-68 only: gold and amber fire that showers sparks, as a Hellfire that leaves an Apache at dusk. The second weighs 250 kg and not 50.</summary>
    internal static MotorLook Sparky(MotorClass its) => its == MotorClass.HeavyAgm ? SparkyHeavy : SparkySmall;

    private static readonly MotorLook SparkySmall = new("FFDCA0", null, "FFA234", "EC701A", "FFAA48", 1.5f, 0.6f, "CFC4B4", false, "FFC468"),
        SparkyHeavy = new MotorLook("FFD694", null, "FF962C", "E45E18", "FFA040", 1.2f, 0.8f, "BFB2A2", false, "FFB858").Scaled(1.71f);

    /// <summary>Of ballistic missiles in the library Authentic: the fire of ColdWar, with the thick pale smoke of real solid fuel.</summary>
    internal static readonly MotorLook SolidBallistic = new("FFF0C8", null, "FFC46A", "E0702A", "FFE0A8", 0.2f, 1.5f, "F2F0EA", false, "FFB347");

    private static readonly Dictionary<MotorPreset, Dictionary<MotorClass, MotorLook>> Presets = new()
    {
        [MotorPreset.ServiceIssue] = new()
        {
            [MotorClass.SmallRocket] = Plain("FFC680", "FFD6A0", 0.5f, 0.6f, "D8D6D2", "FFD9A0"),
            [MotorClass.SmallAgm] = Plain("FFAE8A", "FFCDB4", 0f, 0.35f, "DCDCDC"),
            [MotorClass.HeavyAgm] = Plain("FFAE5C", "FFC98C", 0.05f, 0.5f, "CFCBC4", "FFB86A"),
            [MotorClass.HeatSeeker] = Plain("FFD070", "FFE0A0", 0f, 0.4f, "E2E2E2"),
            [MotorClass.RadarAirToAir] = Plain("FFE3C2", "FFEEDB", 0f, 0.3f, "E6E6E6"),
            [MotorClass.RadarHunter] = Plain("FF9B52", "FFBC85", 0.05f, 0.6f, "D2CEC8", "FFB070"),
            // Shuttle White
            [MotorClass.Ballistic] = new("FFF8E8", null, "FFF3DA", "FFC070", "FFF7E8", 0.15f, 1.5f, "F6F4F0", false, "FFF4E0"),
            [MotorClass.HeavyMotor] = Plain("FFF0CF", "FFF4E0", 0.15f, 1.3f, "F2F0EA", "FFF1D6"),
            [MotorClass.ShipBooster] = Plain("FFD2C2", "FFDFD2", 0.05f, 1f, "E4E0DC", "FFE6D8")
        },
        [MotorPreset.PriceTag] = new()
        {
            [MotorClass.SmallRocket] = Plain("FF8F3A", "FFB06A", 0.8f, 1f, "A8A29A", "FFA64D"),
            [MotorClass.SmallAgm] = Plain("FFD0B0", "FFE0CC", 0f, 0.25f, "E0E0E0"),
            [MotorClass.HeavyAgm] = Plain("FFB066", "FFCB94", 0.05f, 0.6f, "CCC8C0", "FFC070"),
            [MotorClass.HeatSeeker] = Plain("FFC890", "FFDAB4", 0f, 0.5f, "D8D8D8"),
            [MotorClass.RadarAirToAir] = Plain("EFE0FF", "F3EAFF", 0f, 0.15f, "ECECF0"),
            [MotorClass.RadarHunter] = Plain("FFA85E", "FFC48E", 0.05f, 0.6f, "D0CCC6", "FFBC6E"),
            // Violet Diamonds
            [MotorClass.Ballistic] = new("6A5CFF", "EDE6FF", "B06CFF", "FF6FB4", "C9A6FF", 0f, 0.05f, "ECEEF0", true),
            [MotorClass.HeavyMotor] = Plain("FFF4E6", "FFF8EE", 0.1f, 1f, "F4F2EE", "FFF6EA"),
            [MotorClass.ShipBooster] = Plain("FF9F4A", "FFBE80", 0.1f, 1f, "C8C2BA", "FFB45E")
        },
        [MotorPreset.ColdWar] = new()
        {
            [MotorClass.SmallRocket] = Plain("FF9A40", "FFB56C", 0.6f, 1.1f, "9A948C", "FF9A3C"),
            [MotorClass.SmallAgm] = Plain("FF9E4C", "FFBA7C", 0.05f, 0.9f, "A09A92", "FFAA55"),
            [MotorClass.HeavyAgm] = Plain("FF8E36", "FFAE66", 0.1f, 1.2f, "8C867E", "FF8E34"),
            [MotorClass.HeatSeeker] = Plain("FFB45C", "FFCA8C", 0.05f, 1.1f, "CCC8C2", "FFC070"),
            [MotorClass.RadarAirToAir] = Plain("FFC476", "FFD6A0", 0.05f, 1.2f, "D4D0CA", "FFCB80"),
            [MotorClass.RadarHunter] = Plain("FF9440", "FFB270", 0.1f, 1.1f, "A8A29A", "FF9A40"),
            // Soot and Fire
            [MotorClass.Ballistic] = new("FFF0C8", null, "FFC46A", "E0702A", "FFE0A8", 0.2f, 1.6f, "3E3A36", false, "FFB347"),
            [MotorClass.HeavyMotor] = Plain("FFDC9A", "FFE6B8", 0.2f, 1.5f, "4A4642", "FFC058"),
            [MotorClass.ShipBooster] = Plain("FFA050", "FFBE84", 0.1f, 1.2f, "A8A29A", "FF9E48")
        },
        [MotorPreset.SpaceProgram] = new()
        {
            [MotorClass.SmallRocket] = Plain("FFE9C4", "FFF0D8", 0.3f, 0.5f, "E0DEDA", "FFE8C0"),
            [MotorClass.SmallAgm] = Plain("FFE6D0", "FFEEDF", 0f, 0.05f, "EEEEEE"),
            [MotorClass.HeavyAgm] = Plain("FF9E3D", "FFBC74", 0f, 0.5f, "A6A098"),
            [MotorClass.HeatSeeker] = Plain("FFC8A0", "FFD8BC", 0f, 0.1f, "E6DCD0"),
            [MotorClass.RadarAirToAir] = Plain("C79BFF", "D8B8FF", 0f, 0.05f, "ECEEF0"),
            [MotorClass.RadarHunter] = Plain("BFD4FF", "D2E0FF", 0f, 0.05f, "F0F4FA"),
            // Cluster Fire
            [MotorClass.Ballistic] = new("4FA8FF", "E6F2FF", "FF8A2A", "D98AE8", "FFB27A", 0.05f, 0.15f, "E4E6E8", true, "FFD9A0"),
            [MotorClass.HeavyMotor] = Plain("FFF3DA", "FFF7E8", 0.15f, 1.5f, "F6F4F0", "FFF6E6"),
            [MotorClass.ShipBooster] = Plain("FF7A33", "FF9E66", 0.05f, 0.6f, "D8D0C8", "FF8A3C")
        }
    };
}
