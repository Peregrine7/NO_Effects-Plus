#ifndef EFFECTSPLUS_HIGHSUN
#define EFFECTSPLUS_HIGHSUN
// Sunlight above all mountains and clouds, where only the Earth is in the way. After dusk what is high enough is still in the sun. See HighSun.cs.
// The game's: where the middle of the map is now.
float4 _Datum_OriginPosition;
// From what height, 1 over how many metres it takes over in, or 0 for never, and two for how high above the Earth the sun's light passed.
float4 _EffectsPlusHigh;
// How much air is in the way at sea level, by colour, and 1 if the game's own light is the moon.
float4 _EffectsPlusHighAir;
float4 _EffectsPlusHighSun, _EffectsPlusHighTo;

float HeightOf(float3 world) { return world.y - _Datum_OriginPosition.y; }

// From 0, where the maps of terrain and clouds count, to 1, where they do not.
float HighPart(float height) { return saturate((height - _EffectsPlusHigh.x) * _EffectsPlusHigh.y); }

// It gets redder the closer to the ground it passed, and then there is none.
float3 HighSun(float height)
{
    float over = height * _EffectsPlusHigh.z - _EffectsPlusHigh.w;
    return _EffectsPlusHighSun.rgb * exp(-_EffectsPlusHighAir.rgb * exp(-max(over, -40000) / 8000));
}

// How much of the game's own light is left. That sun has set for all heights at once, but the moon shines up there too.
float LowLight(float high) { return 1 - high * (1 - _EffectsPlusHighAir.w); }
#endif
