// Motion blur that knows what moves and what is in front. After McGuire et al. 2012, "A Reconstruction Filter for
// Plausible Motion Blur", and Guertin et al. 2014, "A Fast and Stable Feature-Aware Motion Blur Filter", with near and far
// blended as layers. Compared with KinoMotion, HDRP and Sphynx's addon against the average of 64 real moments: closest at edges.
// Built into Assets/shaders.bundle by scripts/build-shaders.ps1. Everything is read and written pixel by pixel, in the
// same orientation as the camera's own picture, so nothing here has to be flipped.
Shader "Hidden/EffectsPlus/ReplayMotionBlur"
{
    SubShader
    {
        Cull Off ZWrite Off ZTest Always Blend Off

        HLSLINCLUDE
        #pragma target 4.5
        #include "UnityCG.cginc"

        Texture2D<float> _BlurDepth;
        Texture2D _BlurMotion, _BlurTiles, _BlurSource;     // motion: half the way in pixels, and distance
        float4x4 _BlurWorldToEye, _BlurEyeToClip, _BlurEyeDelta;    // eye space here looks along +z
        float4 _BlurSize;       // width, height, how much of a frame's motion is blurred, longest half way in pixels
        float4 _BlurLens;       // projection's x and y scale, near, far

        static const int Samples = 40;

        float4 Full(uint id : SV_VertexID) : SV_Position { return float4(id == 1 ? 3 : -1, id == 2 ? 3 : -1, 0.5, 1); }

        float Distance(float device)
        {
            #if !defined(UNITY_REVERSED_Z)
            device = 1 - device;
            #endif
            return _BlurLens.z * _BlurLens.w / (_BlurLens.z + device * (_BlurLens.w - _BlurLens.z));
        }

        float4 Motion(float3 eye, float3 before)
        {
            if (before.z < _BlurLens.z * 0.5) return float4(0, 0, min(eye.z, 60000), 0);
            float2 way = (eye.xy / eye.z - before.xy / before.z) * _BlurLens.xy * 0.5 * _BlurSize.xy;
            way *= 0.5 * _BlurSize.z;
            way *= min(1, _BlurSize.w / max(length(way), 1e-4));
            return float4(way, min(eye.z, 60000), 0);
        }

        struct V { float4 clip : SV_Position; float3 eye : TEXCOORD0; float3 before : TEXCOORD1; };
        V Moved(float4 vertex : POSITION)
        {
            V o;
            o.eye = mul(_BlurWorldToEye, mul(unity_ObjectToWorld, float4(vertex.xyz, 1))).xyz;
            o.before = mul(_BlurEyeDelta, float4(o.eye, 1)).xyz;
            o.clip = mul(_BlurEyeToClip, float4(o.eye, 1));
            return o;
        }
        ENDHLSL

        Pass    // 0: how the still world moves
        {
            HLSLPROGRAM
            #pragma vertex Full
            #pragma fragment Frag
            float4 Frag(float4 at : SV_Position) : SV_Target
            {
                float z = Distance(_BlurDepth.Load(int3(at.xy, 0)));
                float3 eye = float3((at.xy / _BlurSize.xy * 2 - 1) / _BlurLens.xy * z, z);
                return Motion(eye, mul(_BlurEyeDelta, float4(eye, 1)).xyz);
            }
            ENDHLSL
        }

        Pass    // 1: a unit, over it where it can be seen
        {
            // With MSAA a pixel that the unit only touches has the unit's depth. Left out, it would be ground right before
            // the camera, faster than anything, and spoil the tiles around it.
            Conservative True
            HLSLPROGRAM
            #pragma vertex Moved
            #pragma fragment Frag
            float4 Frag(V i) : SV_Target
            {
                float behind = i.eye.z - Distance(_BlurDepth.Load(int3(i.clip.xy, 0)));
                float slope = fwidth(i.eye.z);
                clip(i.eye.z * 0.003 + 0.05 + slope - behind);
                clip(i.eye.z * 0.01 + 0.5 + slope + behind);
                return Motion(i.eye, i.before);
            }
            ENDHLSL
        }

        Pass    // 2: the longest motion in each tile
        {
            HLSLPROGRAM
            #pragma vertex Full
            #pragma fragment Frag
            float4 Frag(float4 at : SV_Position) : SV_Target
            {
                int size = (int)_BlurSize.w;
                int2 from = int2(at.xy) * size;
                float2 best = 0;
                [loop] for (int y = 0; y < size; y += 2)
                    [loop] for (int x = 0; x < size; x += 2)
                    {
                        float2 way = _BlurMotion.Load(int3(min(from + int2(x, y), int2(_BlurSize.xy) - 1), 0)).xy;
                        if (dot(way, way) > dot(best, best)) best = way;
                    }
                return float4(best, 0, 0);
            }
            ENDHLSL
        }

        Pass    // 3: and in the tiles around it
        {
            HLSLPROGRAM
            #pragma vertex Full
            #pragma fragment Frag
            float4 Frag(float4 at : SV_Position) : SV_Target
            {
                int2 last = int2(ceil(_BlurSize.xy / _BlurSize.w)) - 1;
                float2 best = 0;
                for (int y = -1; y <= 1; y++)
                    for (int x = -1; x <= 1; x++)
                    {
                        float2 way = _BlurTiles.Load(int3(clamp(int2(at.xy) + int2(x, y), 0, last), 0)).xy;
                        if (dot(way, way) > dot(best, best)) best = way;
                    }
                return float4(best, 0, 0);
            }
            ENDHLSL
        }

        Pass    // 4: a copy to read from
        {
            HLSLPROGRAM
            #pragma vertex Full
            #pragma fragment Frag
            float4 Frag(float4 at : SV_Position) : SV_Target { return _BlurSource.Load(int3(at.xy, 0)); }
            ENDHLSL
        }

        Pass    // 5: the blur
        {
            HLSLPROGRAM
            #pragma vertex Full
            #pragma fragment Frag
            float Noise(float2 at) { return frac(52.9829189 * frac(dot(at, float2(0.06711056, 0.00583715)))); }
            // Averaged as bright as they are, a single find on the sun-lit smoke or a flare would outshine all others, and which
            // pixels have one is chance: jagged edges. So what is brighter than white, 1 and up, is squeezed into 1 to 2 for it.
            // By how bright it looks, not by its strongest colour: that would squeeze orange more than white, and leave a dark rim
            // around a flare before a bright sky.
            float Light(float3 c) { return dot(c, float3(0.2126, 0.7152, 0.0722)); }
            float3 Dim(float3 c) { float m = Light(c); return m > 1 ? c * ((2 - 1 / m) / m) : c; }
            float3 Bright(float3 c) { float m = Light(c); return m > 1 ? c / (m * max(2 - m, 1e-3)) : c; }
            static const float Most = 1000;
            // With all colors down alike, as else an orange sun turns green.
            float3 Limit(float3 c) { c = max(c, 0); return c * min(1, Most / max(max(c.r, max(c.g, c.b)), 1e-3)); }
            float2 Unit(float2 v, float2 otherwise) { float l = length(v); return l > 1e-3 ? v / l : otherwise; }
            float4 Frag(float4 at : SV_Position) : SV_Target
            {
                int2 last = int2(_BlurSize.xy) - 1;
                float4 colour = _BlurSource.Load(int3(at.xy, 0));
                // The sun, which is far brighter than anything. Its glow is made from this picture later, and must not change as the camera moves.
                if (Light(colour.rgb) > Most) return colour;
                float noise = Noise(at.xy), noise2 = Noise(at.yx + 47);
                // The tiles' edges would show without this.
                int2 tile = int2(clamp(at.xy + (float2(noise, noise2) - 0.5) * 0.5 * _BlurSize.w, 0, _BlurSize.xy - 1) / _BlurSize.w);
                float2 most = _BlurTiles.Load(int3(tile, 0)).xy;
                float reach = length(most);
                if (reach < 0.5) return colour;
                float3 mine = _BlurMotion.Load(int3(at.xy, 0)).xyz;
                float myReach = length(mine.xy);
                float2 mostWay = most / reach, myWay = myReach > 0.5 ? mine.xy / myReach : mostWay;
                // Two layers: this and what is behind it, by its own motion, and over that what moves across in front.
                float3 own = 0, over = 0; float ownSum = 0, overSum = 0;
                for (int i = 0; i < Samples; i++)
                {
                    bool across = ((i >> 1) & 1) == 0;
                    float far = ((i >> 1) + ((i & 1) ? noise : 1 - noise)) / (Samples / 2);
                    float along = far * (across ? reach : myReach);
                    int2 there = clamp(int2(floor(at.xy + (across ? mostWay : myWay) * ((i & 1) ? along : -along))), 0, last);
                    float3 its = _BlurMotion.Load(int3(there, 0)).xyz;
                    float itsReach = length(its.xy);
                    // How sure it is that this one is in front.
                    float front = saturate(0.5 + (mine.z - its.z) / (0.04 * min(mine.z, its.z)));
                    float3 seen = Dim(Limit(_BlurSource.Load(int3(there, 0)).rgb));
                    // Longer ways than its own are looked at too, so each find counts for more.
                    float weight = across ? front * saturate(itsReach - along + 0.5) * abs(dot(Unit(its.xy, mostWay), mostWay)) * reach / max(itsReach, 0.5) : 1 - front;
                    if (across) { over += seen * weight; overSum += weight; }
                    else { own += seen * weight; ownSum += weight; }
                }
                own = ownSum > 1e-3 ? own / ownSum : Dim(max(colour.rgb, 0));
                over = overSum > 1e-3 ? over / overSum : own;
                return float4(Bright(lerp(own, over, saturate(overSum / (Samples / 2)))), colour.a);
            }
            ENDHLSL
        }

        Pass    // 6: a unit's glass. What shows through it is taken along, so that its outline stays clear.
        {
            HLSLPROGRAM
            #pragma vertex Moved
            #pragma fragment Frag
            float4 Frag(V i) : SV_Target
            {
                // It is not in the depth itself, so only what is in front of it counts.
                clip(Distance(_BlurDepth.Load(int3(i.clip.xy, 0))) * 1.003 + 0.05 - i.eye.z);
                return Motion(i.eye, i.before);
            }
            ENDHLSL
        }

        Pass    // 7: the vapour of a wingtip and the smoke of missiles, each part by its own way: at the wingtip as the aircraft, and further back less
        {
            // Through thin smoke it is mostly what is behind it that shows, so that keeps its own way.
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Flown
            #pragma fragment Frag
            struct T { V v; float2 more : TEXCOORD2; };     // how much there is, and 1 to 3 across a ribbon, or 0 for all of it alike
            T Flown(float4 vertex : POSITION, float3 more : TEXCOORD1, float3 moved : TEXCOORD2)
            {
                T o;
                o.v = Moved(vertex);
                o.v.before = mul(_BlurEyeDelta, float4(o.v.eye - mul((float3x3)_BlurWorldToEye, moved), 1)).xyz;
                o.more = more.yz;
                return o;
            }
            float4 Frag(T i) : SV_Target
            {
                bool ribbon = i.more.y > 0.5;
                // Faint at its edges, as its picture.
                float across = i.more.y - 2, seen = ribbon ? smoothstep(0.35, 0.75, i.more.x * (1 - across * across)) : 1;
                clip(ribbon ? seen - 0.01 : i.more.x - 0.1);
                clip(Distance(_BlurDepth.Load(int3(i.v.clip.xy, 0))) * 1.003 + 0.05 - i.v.eye.z);
                return float4(Motion(i.v.eye, i.v.before).xyz, seen);
            }
            ENDHLSL
        }

        Pass    // 8: a flame, by what it burns on
        {
            HLSLPROGRAM
            #pragma vertex Moved
            #pragma fragment Frag
            float4 Frag(V i) : SV_Target
            {
                clip(Distance(_BlurDepth.Load(int3(i.clip.xy, 0))) * 1.003 + 0.05 - i.eye.z);
                // Outshines the smoke around it, so that does not get smeared over it: as if it were in front.
                float4 way = Motion(i.eye, i.before);
                way.z *= 0.9;
                return way;
            }
            ENDHLSL
        }
    }
}
