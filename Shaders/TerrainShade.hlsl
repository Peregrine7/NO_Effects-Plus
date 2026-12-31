// Up to where the terrain hides the sun, and up to where it might, and 1 over how wide the map is, or 0: see TerrainShade.cs.
Texture2D _EffectsPlusShade;
float _EffectsPlusShadeScale;
// 1 for the setting SmokeShadowQuality = Detailed.
float _EffectsPlusShadeDetailed;
// How many times wider than usual the grid of the map is. It may be wrong by more then.
float _EffectsPlusShadeGrid;
#include "HighSun.hlsl"

// How far this place is above both, or less than 0 below them.
float2 AboveShade(float3 at)
{
    if (_EffectsPlusShadeScale <= 0) return 1000000;
    at -= _Datum_OriginPosition.xyz;
    return at.y - _EffectsPlusShade.SampleLevel(sampler_LinearClamp, at.xz * _EffectsPlusShadeScale + 0.5, 0).rg;
}

// How much of the sun gets here past the terrain. It has wide edges, so that nothing that drifts changes at once. As TerrainShade.Lit.
float PastTerrain(float2 above) { return smoothstep(-20, 10, above.x); }
float PastTerrain(float3 at) { return PastTerrain(AboveShade(at)); }

#if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE)
// The same, but by the game's own shadows where they reach and the map is too coarse to tell. Looked up at two heights, for a softer
// edge. No higher, as by dusk a shadow may end a few metres up.
float PastTerrainNearby(float3 at, float2 above)
{
    float away = GetMainLightShadowFade(at), lit = smoothstep(-20, 10, above.x);
    // As TerrainShade.Unsure.
    if (_EffectsPlusShadeDetailed < 0.5 || away >= 1 || above.x < -150 * _EffectsPlusShadeGrid || above.y > 0) return lit;
    float near = MainLightRealtimeShadow(TransformWorldToShadowCoord(at)) + MainLightRealtimeShadow(TransformWorldToShadowCoord(at + float3(0, 3, 0)));
    return lerp(near / 2, lit, away);
}
float PastTerrainNearby(float3 at) { return PastTerrainNearby(at, AboveShade(at)); }
#endif
