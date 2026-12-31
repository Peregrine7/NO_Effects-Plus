// Bright light on the scratches and smudges of an aircraft's canopy. Drawn over the world before the cockpit, which has a camera of its own. See CanopyGlass.cs.
// Rays and orientation as in ReplayMotionBlur.shader, so nothing has to be flipped.
Shader "Hidden/EffectsPlus/CanopyGlass"
{
    SubShader
    {
        Cull Off ZWrite Off ZTest Always Blend Off

        HLSLINCLUDE
        #pragma target 4.5
        #include "UnityCG.cginc"

        Texture2D _CanopyScene, _CanopySmall, _CanopyLight, _CanopyWay;
        SamplerState sampler_LinearClamp;
        // Scratches: which way they run, as the cosine and sine of twice the angle, and how deep. Then smudges.
        Texture2D _CanopyMarks;
        SamplerState sampler_CanopyMarks;
        // Width and height, and of the small picture.
        float4 _CanopySize;
        // The projection's x and y scale, the most light that counts, and what is about white on the screen.
        float4 _CanopyLens;
        // Scratches, smudges.
        float4 _CanopyHow;
        // From the camera to the cockpit, and where the eye is in that.
        float4x4 _CanopyTurn;
        float4 _CanopyEye;

        float4 Full(uint id : SV_VertexID) : SV_Position { return float4(id == 1 ? 3 : -1, id == 2 ? 3 : -1, 0.5, 1); }
        float Bright(float3 c) { return dot(c, float3(0.2126, 0.7152, 0.0722)); }
        ENDHLSL

        Pass    // 0: the picture, about 24 high
        {
            HLSLPROGRAM
            #pragma vertex Full
            #pragma fragment Frag
            float4 Frag(float4 at : SV_Position) : SV_Target
            {
                float2 cell = _CanopySize.xy / _CanopySize.zw, from = floor(at.xy) * cell;
                int2 many = clamp(ceil(cell / 2), 1, 16);
                float3 all = 0;
                for (int y = 0; y < many.y; y++)
                    for (int x = 0; x < many.x; x++)
                    {
                        float3 c = max(_CanopyScene.SampleLevel(sampler_LinearClamp, (from + (float2(x, y) + 0.5) * cell / many) / _CanopySize.xy, 0).rgb, 0);
                        // Also takes out what is no number.
                        float bright = Bright(c);
                        all += bright < 1e9 ? c * min(1, _CanopyLens.z / max(bright, 1e-6)) : 0;
                    }
                return float4(all / (many.x * many.y), 1);
            }
            ENDHLSL
        }

        Pass    // 1: how much light comes to each place on the glass from all that stands out, and from which way
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            struct V { float4 clip : SV_Position; nointerpolation float usual : TEXCOORD0; };
            V Vert(uint id : SV_VertexID)
            {
                V o;
                o.clip = Full(id);
                float all = 0;
                for (int y = 0; y < 9; y++)
                    for (int x = 0; x < 16; x++) all += log(Bright(_CanopySmall.SampleLevel(sampler_LinearClamp, (float2(x, y) + 0.5) / float2(16, 9), 0).rgb) + 1e-5);
                o.usual = exp(all / 144);
                return o;
            }
            struct O { float4 light : SV_Target0; float4 way : SV_Target1; };
            O Frag(V i)
            {
                float3 light = 0;
                float2 way = 0;
                int2 size = _CanopySize.zw, here = i.clip.xy;
                // From parts of the height of the picture to the tangent of the angle, so that it is the same at any zoom.
                float each = 1 / _CanopySize.w, wide = 2 / _CanopyLens.y;
                for (int y = 0; y < size.y; y++)
                    for (int x = 0; x < size.x; x++)
                    {
                        float3 c = _CanopySmall.Load(int3(x, y, 0)).rgb;
                        float bright = Bright(c), more = bright - 3 * i.usual;
                        if (more <= 0) continue;
                        float2 to = (int2(x, y) - here) * each;
                        float square = dot(to, to), near = each * each / (square + 0.0012);
                        // Scratches throw light on only a little: hardly any from 30 degrees off, and none from 42.
                        float aside = saturate(1 - sqrt(square) * wide / 0.9);
                        near *= aside * aside;
                        light += c * (more / bright * near);
                        // Twice the angle, as light from the left and right shows the same scratches.
                        way += more * near * float2(to.x * to.x - to.y * to.y, 2 * to.x * to.y) / (square + 1e-5);
                    }
                O o;
                o.light = float4(light, 1);
                o.way = float4(way / max(Bright(light), 1e-6), 0, 1);
                return o;
            }
            ENDHLSL
        }

        Pass    // 2: on the glass
        {
            Blend One One
            HLSLPROGRAM
            #pragma vertex Full
            #pragma fragment Frag

            // Smooth, as each place in the small picture is large on the screen.
            float4 Smooth(Texture2D map, float2 uv)
            {
                float2 size = _CanopySize.zw, at = uv * size - 0.5, f = frac(at), whole = floor(at);
                float2 a = (1 - f) * (1 - f) * (1 - f) / 6, b = (4 - 6 * f * f + 3 * f * f * f) / 6, d = f * f * f / 6, c = 1 - a - b - d;
                float2 low = a + b, high = c + d, from = (whole - 0.5 + b / low) / size, to = (whole + 1.5 + d / high) / size;
                return (map.SampleLevel(sampler_LinearClamp, from, 0) * low.x + map.SampleLevel(sampler_LinearClamp, float2(to.x, from.y), 0) * high.x) * low.y
                     + (map.SampleLevel(sampler_LinearClamp, float2(from.x, to.y), 0) * low.x + map.SampleLevel(sampler_LinearClamp, to, 0) * high.x) * high.y;
            }

            // In metres from the middle of the pilot's head: to the sides, up and ahead.
            static const float3 Glass = float3(0.48, 0.55, 0.7);

            // How bright the marks on one side of the glass are, and its smudges.
            float2 Marks(float2 at, float3 across, float3 up, float3 seen, float2 way)
            {
                float4 mark = _CanopyMarks.Sample(sampler_CanopyMarks, at / 0.37);
                float2 runs = mark.rg * 2 - 1;
                float much = saturate(length(runs) / max(mark.b, 0.02)), angle = 0.5 * atan2(runs.y, runs.x + 1e-6);
                // As it runs on the screen.
                float3 along = mul(cos(angle) * across + sin(angle) * up, (float3x3)_CanopyTurn);
                float2 flat = along.xy - seen.xy / seen.z * along.z;
                float2 twice = float2(flat.x * flat.x - flat.y * flat.y, 2 * flat.x * flat.y) / max(dot(flat, flat), 1e-6);
                // A scratch shines where it lies across the way to the light, which makes rings of them. Specks shine all around.
                float lies = pow(saturate(0.5 - 0.5 * dot(twice, way)), 20);
                return float2(mark.b * lerp(0.35, lies, much), mark.a);
            }

            float4 Frag(float4 at : SV_Position) : SV_Target
            {
                float2 screen = at.xy / _CanopySize.xy;
                float3 light = Smooth(_CanopyLight, screen).rgb;
                if (Bright(light) * _CanopyLens.w < 1e-4) discard;
                float2 way = Smooth(_CanopyWay, screen).xy;
                float3 seen = float3((screen * 2 - 1) / _CanopyLens.xy, 1), ray = mul((float3x3)_CanopyTurn, seen);
                // An egg around the head. It is not the shape of the real glass, but stays with the aircraft as one looks around.
                float3 r = ray / Glass, e = _CanopyEye.xyz / Glass;
                float a = dot(r, r), b = dot(r, e), c = dot(e, e) - 1;
                float3 place = _CanopyEye.xyz + ray * ((sqrt(max(b * b - a * c, 0)) - b) / a);
                float3 side = abs(place / (Glass * Glass));
                side = pow(side / max(side.x, max(side.y, side.z)), 8);
                side /= side.x + side.y + side.z;
                float2 marks = Marks(place.zy, float3(0, 0, 1), float3(0, 1, 0), seen, way) * side.x
                             + Marks(place.xz + 0.13, float3(1, 0, 0), float3(0, 0, 1), seen, way) * side.y
                             + Marks(place.xy + 0.27, float3(1, 0, 0), float3(0, 1, 0), seen, way) * side.z;
                light *= 1.1 * _CanopyHow.x * marks.x + 0.035 * _CanopyHow.y * marks.y;
                // Never far past white.
                return float4(light / (1 + Bright(light) * _CanopyLens.w / 6), 0);
            }
            ENDHLSL
        }
    }
}
