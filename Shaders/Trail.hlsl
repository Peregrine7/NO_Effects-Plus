#ifndef EFFECTSPLUS_TRAIL
#define EFFECTSPLUS_TRAIL
// The game's picture of a trail shows its brightest puff again each few widths. So a second look at it, mirrored and at another scale, takes turns with the first, at no regular distance.
void TrailLooks(float2 uv, out float2 other, out float turn, out float thick)
{
    other = float2(uv.x * 0.731 + 0.37, 1 - uv.y);
    turn = smoothstep(0.25, 0.75, 0.5 + 0.5 * sin(uv.x * 1.9 + 1.7 * sin(uv.x * 0.67)));
    thick = 1 + 0.22 * sin(uv.x * 0.83 + 1.3) * sin(uv.x * 0.31 + 0.4);
}
#endif
