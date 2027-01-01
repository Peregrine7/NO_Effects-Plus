float _VC_WeatherHazeDensity, _VC_Thickness, _VC_DensityMultiplier;

// Whether the game works out its valley fog for each pixel of the screen, and not from the small picture of its clouds: where there is no other haze of the weather, and no clouds can be on the way.
// As its own shader has it, when it does not draw fog behind clouds. For a ray this long, the height of the eye above the clouds' base, and the sizes of the small picture and the screen.
bool FogAlone(float up, float far, float eye, float density, float2 small, float2 screen)
{
    if (density <= 0 || _VC_WeatherHazeDensity > 0 || all(small == screen)) return false;
    float end = eye + up * far;
    return _VC_DensityMultiplier <= 0 || max(eye, end) < 0 || min(eye, end) > _VC_Thickness;
}
