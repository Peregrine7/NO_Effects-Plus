// The game's volumetric clouds. As its own smoke does it.
#include "HighSun.hlsl"
Texture3D _VC_CloudDepthTexture;
float4 _VC_CloudDepthParams;
float _VC_RenderedCloudEnabled, _VC_MaxDistance;
// How high they reach, and 1 if that is known.
float4 _EffectsPlusCloudTop;
#if !defined(UNIVERSAL_PIPELINE_CORE_INCLUDED)
SamplerState sampler_LinearClamp;
float4 _ScaledScreenParams, _ScaleBiasRt;
#endif

// Past the end of the view, some 80 km away, nothing is drawn. This puts it right before that.
// The game's sky writes depth too: 5e-7, as if it were solid 74 km away. So it has to be before that.
static const float SkyDepth = 1e-6;
float4 PastEnd(float4 clip)
{
    #if defined(UNITY_REVERSED_Z)
    clip.z = max(clip.z, SkyDepth * clip.w);
    #else
    clip.z = min(clip.z, 0.999999 * clip.w);
    #endif
    return clip;
}

float2 ScreenOf(float4 clip)
{
    float2 screen = clip.xy / _ScaledScreenParams.xy;
    screen.y = 1 - (screen.y * _ScaleBiasRt.x + _ScaleBiasRt.y);
    return screen;
}

// How much of what is here is seen through the clouds before it.
float ThroughClouds(float2 screen, float3 world)
{
    if (_VC_RenderedCloudEnabled < 0.5) return 1;
    // Seen from above them, and above them too.
    if (_EffectsPlusCloudTop.y > 0.5 && HeightOf(float3(0, min(world.y, _WorldSpaceCameraPos.y), 0)) > _EffectsPlusCloudTop.x) return 1;
    float away = distance(world, _WorldSpaceCameraPos);
    if (away <= 0.0001) return 1;
    float slice = pow(saturate(away / _VC_MaxDistance), _VC_CloudDepthParams.w) * (_VC_CloudDepthParams.x - 1) + 0.5;
    float through = exp(-max(_VC_CloudDepthTexture.SampleLevel(sampler_LinearClamp, float3(screen, slice * _VC_CloudDepthParams.y), 0).r, 0));
    // Clouds that look solid still let a quarter through. That is enough to see a trail in the sun or a flame, which are much brighter than the cloud, so there it is nothing. Haze and thin edges stay as they are.
    return through * smoothstep(0.25, 0.8, through);
}
