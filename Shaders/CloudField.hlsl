// How dense the game's clouds are at a place, as its own shader (Raymarch) has it, without the fine wisps at the edges. The names are the game's: it sets them all for its own pass.
Texture3D<float> _VC_ShapeField;
Texture2D _VC_MacroField, _VC_ProfileLut;
SamplerState sampler_LinearRepeat, sampler_LinearClamp;
float4 _VC_OriginOffset, _VC_LightDirection, _VC_LightColor, _VC_AmbientColor, _VC_SunLayerDistanceParams, _VC_DensitySupportParams, _VC_MacroAdvectionOffset, _VC_ShapeAdvectionOffset, _VC_CloudViewportSize;
float4 _VC_DensityResponseSamples[8];
float _VC_Thickness, _VC_MaxDistance, _VC_Extinction, _VC_LightDistance, _VC_HasDirectLight, _VC_PhaseForwardAnisotropy, _VC_PhaseBackwardAnisotropy, _VC_PhaseBackwardWeight, _VC_MultipleScatteringExtinctionScale,
    _VC_BaseHorizontalPeriod, _VC_BaseVerticalPeriod, _VC_MacroHorizontalPeriod, _VC_DensityMultiplier;
int _VC_FarSunOcclusion;

float CloudResponse(int i) { return _VC_DensityResponseSamples[i >> 2][i & 3]; }

// 0 to 1, where 1 is the middle of a cloud, before the curve and how thick today's clouds are. The place is from the clouds' origin, whose height is their base.
float CloudShape(float3 at, float mip)
{
    float h = at.y / _VC_Thickness;
    if (h <= 0 || h >= 1) return 0;
    float2 macro = _VC_MacroField.SampleLevel(sampler_LinearRepeat, (at.xz - _VC_MacroAdvectionOffset.xy) / _VC_MacroHorizontalPeriod, 0).rg;
    float covers = saturate(saturate(macro.r + _VC_DensitySupportParams.x) * _VC_DensitySupportParams.y), tall = min(covers, saturate(macro.g + _VC_DensitySupportParams.z));
    float2 profile = _VC_ProfileLut.SampleLevel(sampler_LinearClamp, float2(h, 0.5), 0).rg;
    float all = saturate(pow(tall, h * 2 + 1) * max(profile.g - profile.r, 0) + profile.r), most = all > 0 ? all - (1 - covers) * 0.65 : 0;
    if (most <= 0) return 0;
    float shape = _VC_ShapeField.SampleLevel(sampler_LinearRepeat, float3(at.xz - _VC_ShapeAdvectionOffset.xy, at.y).xzy / float3(_VC_BaseHorizontalPeriod, _VC_BaseVerticalPeriod, _VC_BaseHorizontalPeriod), mip);
    return saturate((most + shape - 1) / max(most, 0.0001));
}

float CloudDensity(float3 at, float mip)
{
    float shape = CloudShape(at, mip);
    if (shape < _VC_DensitySupportParams.w) return 0;
    float on = shape * 31;
    int i = min((int)on, 30);
    return lerp(CloudResponse(i), CloudResponse(i + 1), on - i) * _VC_DensityMultiplier;
}

float CloudPhase(float c)
{
    float2 g = float2(_VC_PhaseForwardAnisotropy, _VC_PhaseBackwardAnisotropy), one = (1 - g * g) / (4 * 3.14159265) / pow(max(1 + g * g - 2 * g * c, 0.0001), 1.5);
    return lerp(one.x, one.y, _VC_PhaseBackwardWeight);
}

// What the game has between a place and the sun: one look halfway up to 1 km, and one further on.
float GameShadow(float3 at)
{
    float all = max(at.y * _VC_SunLayerDistanceParams.x + _VC_SunLayerDistanceParams.y, 0), near = min(all, _VC_LightDistance);
    float past = CloudDensity(at + _VC_LightDirection.xyz * near * 0.5, 0) * near;
    if (_VC_FarSunOcclusion && all > near + 0.0001)
        past += CloudDensity(at + _VC_LightDirection.xyz * min(near * 3, near + (all - near) * 0.5), 0) * min(all - near, near);
    return past * _VC_Extinction;
}

// Sunlight and what it leaves after many turns in the cloud. The second is less in thin cloud.
float CloudSun(float phase, float past, float shape) { return _VC_HasDirectLight >= 0.5 ? phase * exp(-past) + min(shape + 0.05, 1) / (4 * 3.14159265) * exp(-past * _VC_MultipleScatteringExtinctionScale) : 0; }
