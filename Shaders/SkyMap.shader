// The whole sky above the horizon on a small map, for Sky.shader, so that the way through the air is not worked out for each pixel of the screen.
// Across: how far to the side of the sun, 0 to 180 degrees. Up: from the horizon, where it changes most, to overhead. The right half has the light that haze scatters
// straight from the sun, before how much of it goes which way, as that is too sharp around the sun for this map.
Shader "Hidden/EffectsPlus/SkyMap"
{
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert_img
            #pragma fragment Frag
            #pragma target 3.5
            #include "UnityCG.cginc"
            #include "Air.hlsl"

            float4 Frag(v2f_img i) : SV_Target
            {
                const float2 size = float2(96, 128);
                bool right = i.uv.x > 0.5;
                float2 at = saturate((float2(frac(i.uv.x * 2), i.uv.y) * size - 0.5) / (size - 1));
                float side = at.x * PI_, high = at.y * at.y * (PI_ / 2 + _AirDip) - _AirDip, h0 = _AirTo.w, r = EARTH + h0;
                float3 way = float3(cos(high) * cos(side), sin(high), cos(high) * sin(side)), to = float3(sqrt(saturate(1 - _AirTo.y * _AirTo.y)), _AirTo.y, 0);
                float c = dot(way, to), far = max(-r * way.y + sqrt(max(r * r * way.y * way.y + (AIR_THICK - h0) * (2 * EARTH + AIR_THICK + h0), 0)), 0), last = 0;
                float even = 3 / (16 * PI_) * (1 + c * c);
                float4 light = 0, left = 1;
                for (int n = 1; n <= 64; n++)
                {
                    float next = far * n * n / 4096, len = next - last, mid = (next + last) / 2, h = AirHeight(h0, way.y, mid);
                    last = next;
                    float4 air, haze, lost;
                    AirAt(h, air, haze, lost);
                    float up = (r * to.y + mid * c) / (EARTH + h);
                    float4 kept = exp(-lost * len), sun = AirSun(h, up);
                    float4 here = right ? sun * haze : sun * air * even + AirMore(h, up) * (air + haze);
                    light += left * here * (1 - kept) / max(lost, 1e-9);
                    left *= kept;
                }
                return light;
            }
            ENDHLSL
        }
    }
}
