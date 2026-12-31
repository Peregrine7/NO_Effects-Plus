#ifndef EFFECTSPLUS_AIR
#define EFFECTSPLUS_AIR
// The same air as in Atmosphere.cs, which also makes the two maps. Kilometres, and light of 440, 520, 570 and 630 nm.
#define EARTH 6360.0
#define AIR_THICK 100.0
#define PI_ 3.14159265
sampler2D _AirSun, _AirMore;
float4 _AirRayleigh, _AirOzone;
// Haze near the ground, desert dust, sulfates, and oils of plants.
float4 _AirHaze;
// How much more or less of each wavelength haze scatters than on the whole.
float4 _AirHazeColors;
#define HazeScatters (0.005 * _AirHazeColors)
static const float4 DustScatters = float4(0.86, 0.95, 0.98, 0.95) * 11.3e-3, DustTakes = float4(1.07, 1.02, 0.99, 0.96) * 11.9e-3, SulfateScatters = float4(1.429, 1.094, 0.944, 0.805) * 8.5e-3,
    PlantScatters = float4(1.747, 1.151, 0.915, 0.712) * 0.0208;
// The way to the sun, and how high the camera is.
float4 _AirTo;
// How far below level the horizon is.
float _AirDip;

void AirAt(float h, out float4 air, out float4 haze, out float4 lost)
{
    float3 much = float3(h / 1.2, (h - 5) / 2, (h - 20) / 4);
    much = exp(-float3(much.x, much.yz * much.yz));
    air = _AirRayleigh * exp(-h / 8) + PlantScatters * (_AirHaze.w * much.x) + SulfateScatters * (_AirHaze.z * much.z * 0.6);
    much *= _AirHaze.xyz;
    float4 dust = DustScatters * much.y, fine = SulfateScatters * (much.z * 0.4);
    haze = HazeScatters * much.x + dust + fine;
    lost = air + HazeScatters * (much.x / 0.98) + DustTakes * much.y + fine + _AirOzone * max(0, 1 - abs(h - 25) / 15);
}

// How much of the light each brings to what the eye sees: Looks in Atmosphere.cs.
float AirWhole(float4 lost) { return dot(lost, float4(0.02063, 0.37209, 0.44308, 0.16375)); }

// All that takes light under this height, for a way straight up.
float4 AirUnder(float h)
{
    // Close to the error function, the sum under a bell curve.
    float2 bell = clamp(float2((h - 5) / 2, (h - 20) / 4), -4, 4), low = exp(-h / float2(8, 1.2)), ozone = saturate(float2(h - 10, h - 25) / 15);
    bell = tanh(bell * (1.12838 + 0.10277 * bell * bell)) * 0.886227 * float2(2, 4) * _AirHaze.yz;
    return DustTakes * bell.x + SulfateScatters * bell.y - _AirRayleigh * (8 * low.x) - (HazeScatters / 0.98 * _AirHaze.x + PlantScatters * _AirHaze.w) * (1.2 * low.y)
        + _AirOzone * (7.5 * ozone.x * ozone.x + 15 * ozone.y - 7.5 * ozone.y * ozone.y);
}

// What each kilometre of a straight way between these heights takes, on the whole.
float4 AirBetween(float a, float b)
{
    a = max(a, 0);
    b = max(b, 0);
    // Too close together to subtract.
    if (abs(b - a) < 0.02) { float4 air, haze, lost; AirAt((a + b) / 2, air, haze, lost); return lost; }
    return (AirUnder(b) - AirUnder(a)) / (b - a);
}

// As the difference of two squares, which floats are too coarse for as it is.
float AirHeight(float h, float up, float way)
{
    float r = EARTH + h, over = way * way + 2 * r * up * way;
    return max(h + over / (sqrt(max(r * r + over, 0)) + r), 0);
}

// From the middle of the first texel to the middle of the last.
float2 AirTexel(float2 at, float2 size) { return (saturate(at) * (size - 1) + 0.5) / size; }

float4 AirSun(float h, float up)
{
    float edge = -sqrt(h * (2 * EARTH + h)) / (EARTH + h);
    return smoothstep(0, 1, (up - edge + 0.0047) / 0.0093) * tex2Dlod(_AirSun, float4(AirTexel(float2(sign(up) * sqrt(abs(up)) * 0.5 + 0.5, sqrt(h / AIR_THICK)), float2(256, 64)), 0, 0));
}

float4 AirMore(float h, float up) { return tex2Dlod(_AirMore, float4(AirTexel(float2(up * 0.5 + 0.5, h / AIR_THICK), float2(32, 16)), 0, 0)); }

// To the red, green and blue of a screen, which the sun outside the air has this much of: see Atmosphere.cs.
#define AIR_SUNNY AirSeen(float3(1.10765, 0.97684, 0.91242))
// 1 for the green that a camera sees.
float _AirPhoto;
float3 AirSeen(float3 color)
{
    color.g += _AirPhoto * (0.07 * color.b - 0.03 * color.g);
    return color;
}

float3 AirColor(float4 light)
{
    return AirSeen(max(float3(dot(light, float4(0.05537, -0.55266, 0.72874, 0.87430)), dot(light, float4(-0.07062, 0.65350, 0.42631, -0.03145)), dot(light, float4(0.82230, 0.30752, -0.23197, 0.00509))), 0));
}

// How droplets really scatter light, and 1 where that is used: see MieTable.cs.
sampler2D _AirPhases;
float _AirMie;
float4 AirDroplets(float c, float row) { return tex2Dlod(_AirPhases, float4((sqrt(acos(clamp(c, -1, 1)) / PI_) * 1023 + 0.5) / 1024, (row + 0.5) / 32, 0, 0)); }
// Those of clouds.
#define AIR_CLOUD 31

float4 HazePhase(float c, float ahead)
{
    [branch] if (_AirMie > 0.5) return AirDroplets(c, clamp(ahead / 0.03, 0, 29));
    float g = ahead * ahead;
    return 3 / (8 * PI_) * (1 - g) * (1 + c * c) / ((2 + g) * pow(1 + g - 2 * ahead * c, 1.5));
}
#endif
