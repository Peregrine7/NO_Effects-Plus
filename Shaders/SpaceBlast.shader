// Explosions where there is no air: nothing holds them together, so they are thin shells that fly apart evenly, and are gone in a moment.
// After films of real ones. Drawn inside a box around it, by where the camera's ray passes. Sizes are in metres.
Shader "Hidden/EffectsPlus/SpaceBlast"
{
    SubShader
    {
        Tags { "Queue" = "Transparent+20" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        // The far side of the box, so that it also shows from inside.
        Cull Front ZWrite Off Blend One OneMinusSrcAlpha

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #include "UnityCG.cginc"
            #include "Clouds.hlsl"
            float4 _Blast;      // 0 a hit, 0.25 one that leaves a big chunk, from 0.3 to 0.7 other looks of a hit, 1 a payload and from 1.1 to 1.5 other looks of it, 2 a nuclear one; its age in seconds, radius, and how far its glow goes
            float4 _Way;        // which way what was hit flew, or the magnetic field; and in w a seed
            float _Left;        // from 1 to 0 over its life
            float _Faint;       // how much shows of what is left after the flash of a hit or a payload, by how dark it is
            static const float Slow = 20;   // a nuclear one goes on this many times slower than its films, but not its flash

            struct V { float4 clip : SV_Position; float3 world : TEXCOORD0; };
            V Vert(float3 at : POSITION)
            {
                V o;
                o.world = mul(unity_ObjectToWorld, float4(at, 1)).xyz;
                o.clip = mul(UNITY_MATRIX_VP, float4(o.world, 1));
                // Else its far side is cut off at the end of the view.
                #if defined(UNITY_REVERSED_Z)
                o.clip.z = max(o.clip.z, 1e-6 * o.clip.w);
                #else
                o.clip.z = min(o.clip.z, 0.999999 * o.clip.w);
                #endif
                return o;
            }

            float Hash(float3 p) { p = frac(p * 0.3183099 + 0.1); p *= 17; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
            float Noise(float3 p)
            {
                float3 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(lerp(Hash(i), Hash(i + float3(1, 0, 0)), f.x), lerp(Hash(i + float3(0, 1, 0)), Hash(i + float3(1, 1, 0)), f.x), f.y),
                            lerp(lerp(Hash(i + float3(0, 0, 1)), Hash(i + float3(1, 0, 1)), f.x), lerp(Hash(i + float3(0, 1, 1)), Hash(i + 1), f.x), f.y), f.z);
            }
            float Rough(float3 p) { return Noise(p) * 0.55 + Noise(p * 2.1 + 7) * 0.3 + Noise(p * 4.3 + 19) * 0.15; }

            // How much of a hollow ball a ray passes through on each side of it: 1 in its middle, and several times that near its rim.
            float Shell(float q, float inner) { return q >= 1 ? 0 : (sqrt(1 - q * q) - sqrt(max(inner * inner - q * q, 0))) / (1 - inner); }
            float Spot(float by, float wide) { by /= wide; return exp(-by * by); }

            float3 Hit(float3 eye, float3 way, float near, float by, float R, float age, float seed)
            {
                float3 light = 0;
                // As when two bullets meet: a flat disc and a hollow ring, square to the way they flew, with bubbles of vapour on it and hot debris in the middle.
                // With a big chunk left it is as a drop that hits water: a column rises from the ring, wide at its foot, with that debris and a bead at its tip.
                float chunk = step(0.1, _Blast.x), low = 0.25 * chunk;
                float rises = lerp(0.35, 1, saturate(age / 0.7));
                float q = by / R;
                if (q < 1)
                {
                    float3 axis = _Way.xyz, side = normalize(cross(axis, abs(axis.y) < 0.9 ? float3(0, 1, 0) : float3(1, 0, 0))), over = cross(axis, side);
                    float half_ = sqrt(1 - q * q), sum = 0, bubbles = 0, column = 0, disc = 0;
                    const int Steps = 64;
                    const float Many = 9;
                    float start = near / R - half_, each = 2 * half_ / Steps;
                    for (int i = 0; i < Steps; i++)
                    {
                        float along = start + each * (i + 0.5);
                        if (along < 0) continue;
                        float3 p = eye / R + way * along;
                        float high = dot(p, axis), x = dot(p, side), y = dot(p, over), out_ = length(float2(x, y));
                        float turn = atan2(y, x) / 6.2831853 + 0.5;
                        float2 round_ = float2(x, y) / max(out_, 1e-4);
                        // Never quite even: one side is thicker.
                        float uneven = Noise(float3(round_ * 1.3, seed)), fine = Noise(float3(round_ * 4, seed + 5));
                        float thick = 0.09 + 0.06 * fine, off = (length(float2(out_ - 0.7, high + low)) - thick) / 0.035;
                        sum += exp(-off * off) * (0.35 + 1.3 * uneven);
                        // A second, fainter ring further out.
                        off = (length(float2(out_ - 0.92, high + low)) - 0.025) / 0.03;
                        sum += exp(-off * off) * 0.22 * uneven;
                        float which = floor(turn * Many), its = Hash(float3(which, seed, 3)), wide = 0.05 + 0.08 * its;
                        float where_ = ((which + 0.5 + 0.35 * (Hash(float3(which, seed, 7)) - 0.5)) / Many - 0.5) * 6.2831853, out2 = 0.72 + 0.08 * its;
                        float shell = (length(float3(x - out2 * cos(where_), y - out2 * sin(where_), high + low - 0.16 * (its - 0.5))) - wide) / 0.028;
                        bubbles += exp(-shell * shell);
                        float flat_ = (high + low) / 0.03;
                        disc += exp(-flat_ * flat_) * step(out_, 0.7) * smoothstep(0.25, 0.75, Noise(float3(round_ * 9, seed + 11)));
                        float up = (high + low) / rises, foot = (out_ - 0.04 - 0.5 * exp(-up / 0.13)) / 0.035;
                        column += exp(-foot * foot) * step(0, up) * smoothstep(0.72, 0.6, up) * (0.35 + 1.6 * saturate(up / 0.6)) * chunk;
                    }
                    float3 hot = lerp(float3(0.75, 0.16, 0.05), lerp(float3(1.6, 0.6, 0.2), float3(3, 2.2, 1.5), saturate(_Left * 4 - 3)), saturate(_Left * 1.6 - 0.3));
                    light += (hot * (sum / 0.035 * 1.1 + column / 0.035 * 0.55 + disc / 0.03 * 0.3) + lerp(hot, dot(hot, 0.33), 0.5) * bubbles / 0.028 * 0.3) * each * _Left * _Left;
                }
                // The hot debris near the tip, with a small ring of its own, and the bead that comes off it.
                float chunk_ = step(0.1, _Blast.x);
                float3 tip = eye - _Way.xyz * (0.42 * lerp(0.35, 1, saturate(age / 0.7)) - 0.05) * R * chunk_;
                float close = length(tip - way * dot(tip, way)), ring = Shell(close / (0.1 * R), 0.8);
                light += float3(1.1, 1, 0.95) * ring * 0.5 * _Left;
                float3 other = eye - _Way.xyz * (0.66 * lerp(0.35, 1, saturate(age / 0.7)) - 0.05) * R;
                float past = length(other - way * dot(other, way)), least = max(0.02 * R, 0.0012 * length(eye));
                light += float3(6, 5.4, 4.6) * (Spot(close, max(least, 0.09 * R * saturate(1 - age * 2.5))) + Spot(past, least) * chunk_) * saturate(_Left * 2);
                return light;
            }

            float3 Payload(float3 eye, float3 way, float near, float by, float3 n1, float3 n2, bool two, bool one, float R, float age, float seed)
            {
                // As a soap bubble: not quite round, thicker in places, but without holes.
                float3 out_ = (eye + way * near) / max(by, 1);
                float along = dot(out_, _Way.xyz);
                float q = by / (R * (0.97 - 0.13 * along * along - 0.1 * Noise(out_ * 1.5 + seed))), skin = Shell(q, 0.92), chord = q < 1 ? sqrt(1 - q * q) : 0;
                float each = 0;
                if (one) each += 0.3 + 1.4 * smoothstep(0.25, 0.75, Rough(n1 * 1.4 + seed));
                if (two) each += 0.3 + 1.4 * smoothstep(0.25, 0.75, Rough(n2 * 1.4 + seed));
                float fresh = exp(-age * 3.2), pale = frac(seed * 7.3);
                float3 light = lerp(float3(0.62, 0.42, 1), float3(1, 0.62, 0.55), pale) * (chord * 3 * fresh + smoothstep(1, 0.93, q) * each * 0.3) * _Left;
                light += lerp(lerp(float3(0.8, 0.68, 0.95), float3(1, 0.75, 0.66), pale), float3(1.6, 1.4, 1.7), fresh) * skin * each * 0.42 * pow(_Left, 1.3);
                return light;
            }

            // How far a ray passes from a point, both in radii. For things this far away the ray is the same way all over them.
            float3 Beside(float3 at, float3 way, float3 from) { return at - (from - way * dot(from, way)); }

            // The other looks of a payload, after films of them. They are slower, and none is even.
            float3 Other(float3 eye, float3 way, float near, float by, float R, float age, float seed, float form)
            {
                float q = by / R;
                if (q >= 1) return 0;
                float3 at = (eye + way * near) / R, axis = _Way.xyz, side = normalize(cross(axis, normalize(float3(sin(seed), 0.3, cos(seed)))));
                float edge = smoothstep(1, 0.65, q), lumps = Rough(at * 3.5 + seed + 30), fresh = exp(-age * 1.5);
                float3 light = 0;
                [branch] if (form < 1.5)
                {
                    // A soft halo as of a lamp in mist, with a few wisps, and off its middle a small teal ball with a pink rim that stays.
                    light = lerp(float3(0.8, 0.72, 0.62), float3(1.3, 1, 0.65), fresh) * (Spot(q, 0.42) * (0.35 + 1.1 * lumps) * (0.8 + 3 * fresh) + Spot(q, 0.75) * 0.25);
                    float3 middle = side * 0.12 + axis * 0.06, up = normalize(cross(way, side));
                    float ball = smoothstep(0.135, 0.09, length(Beside(at, way, middle))), rim = smoothstep(0.135, 0.09, length(Beside(at, way, middle + up * 0.045)));
                    light += (float3(0.35, 1.7, 1.7) * ball + float3(1.7, 0.5, 0.6) * rim * (1 - ball)) * smoothstep(0, 0.8, age) * 1.3;
                }
                else if (form < 2.5)
                {
                    // Two that fly apart: a magenta ball, blue on one side at first, and a pale knot of vapour, with a tan fan between them.
                    float apart = lerp(0.1, 0.62, 1 - exp(-age / 2.2));
                    float3 a = -axis * apart, b = axis * apart, to = b - a - way * dot(b - a, way), from = Beside(at, way, a);
                    float ball = length(from), along = saturate(dot(from, to) / max(dot(to, to), 1e-4)), off = length(from - to * along);
                    light = lerp(float3(1.35, 0.4, 1.45), float3(0.6, 0.8, 1.9), saturate(dot(from, axis) * -6) * exp(-age * 0.5)) * Spot(ball, 0.17) * (1.5 + 3 * fresh);
                    light += float3(1, 0.8, 0.52) * Spot(off, lerp(0.14, 0.03, along)) * along * smoothstep(1, 0.9, along) * 1.1 * smoothstep(0.3, 2, age);
                    light += float3(1.35, 1.2, 1) * Spot(length(Beside(at, way, b)), lerp(0.09, 0.19, saturate(age / 6))) * lerp(1, 0.45 + 1.5 * smoothstep(0.2, 0.8, Rough(at * 7 + seed + 30)), saturate(age / 4)) * (1.3 + 5 * fresh);
                }
                else if (form < 3.5)
                {
                    // A ragged cloud with lobes, from white through beige to a faint green, and a teal spark off its middle.
                    float3 over = cross(axis, side);
                    float cloud = Spot(length(Beside(at, way, side * 0.1 - over * 0.05)), 0.42) + 0.7 * Spot(length(Beside(at, way, -side * 0.35 + over * 0.18)), 0.3) + 0.6 * Spot(length(Beside(at, way, side * 0.42 + over * 0.2)), 0.28);
                    light = lerp(float3(0.42, 0.72, 0.58), float3(1.35, 1.2, 0.95), exp(-age * 0.45)) * cloud * (0.25 + 0.9 * smoothstep(0.15, 0.85, lumps)) * (0.8 + 4.5 * fresh);
                    float3 spark = Beside(at, way, over * 0.12 + side * 0.06);
                    float long_ = dot(spark, side);
                    light += float3(0.5, 1.7, 1.45) * (Spot(length(spark - side * long_ * 0.7), 0.035) * 2 + Spot(length(spark), 0.12) * 0.5) * smoothstep(0.5, 2.5, age);
                }
                else
                {
                    // A pearl, from white to pink with blue around it, a grey-blue wake behind it, and a few bits in that.
                    float3 from = Beside(at, way, axis * 0.42), back = -axis + way * dot(axis, way);
                    float away = length(from), behind = dot(from, back) / max(dot(back, back), 0.05), off = length(from - back * behind);
                    light = lerp(float3(0.5, 0.72, 1.35), lerp(float3(1.3, 0.72, 0.95), 1.5, fresh), Spot(away, 0.2)) * Spot(away, 0.3) * (1.4 + 4 * fresh);
                    light += float3(0.4, 0.55, 0.8) * Spot(off, 0.1 + 0.28 * saturate(behind)) * smoothstep(0.05, 0.3, behind) * smoothstep(1.35, 0.4, behind) * (0.25 + 1.1 * lumps) * 0.8;
                    for (int i = 0; i < 4; i++)
                        light += float3(2.4, 2.1, 1.7) * Spot(length(Beside(at, way, axis * (0.12 - 0.22 * i * Hash(float3(i, seed, 1))) + side * 0.16 * (Hash(float3(i, seed, 2)) - 0.5))), 0.014);
                }
                return light * edge * smoothstep(0, 0.6, _Left);
            }

            // How far a ray passes from the line between two points, and how far along that is, from 0 to 1.
            float2 Line(float3 at, float3 way, float3 a, float3 b)
            {
                float3 to = b - a - way * dot(b - a, way), from = Beside(at, way, a);
                float along = saturate(dot(from, to) / max(dot(to, to), 1e-5));
                return float2(length(from - to * along), along);
            }

            // The other looks of a hit, after two films of them.
            float3 OtherHit(float3 eye, float3 way, float near, float by, float R, float age, float seed)
            {
                float q = by / R;
                if (q >= 1) return 0;
                bool cone = _Blast.x > 0.35;
                float3 at = (eye + way * near) / R, axis = _Way.xyz, side = normalize(cross(axis, normalize(float3(sin(seed), 0.3, cos(seed))))), over = cross(axis, side), light = 0;
                float half_ = sqrt(1 - q * q), body = 0, rim = 0, thin = max(0.005, 0.0005 * length(eye) / R);
                const int Steps = 48;
                float start = near / R - half_, each = 2 * half_ / Steps;
                for (int i = 0; i < Steps; i++)
                {
                    float along = start + each * (i + 0.5);
                    if (along < 0) continue;
                    float3 p = eye / R + way * along;
                    float high = dot(p, axis);
                    float2 flat_ = float2(dot(p, side), dot(p, over));
                    float out_ = length(flat_);
                    float2 round_ = flat_ / max(out_, 1e-4);
                    [branch] if (cone)
                    {
                        // A hollow cone from where it was hit, open the way that flew, with a frayed rim that is brighter.
                        float h = (high + 0.72) / 1.3, end = 0.86 + 0.14 * Noise(float3(round_ * 6 + 20, seed));
                        if (h < 0 || h > 1.05) continue;
                        float skin = (out_ - 0.64 * pow(h, 0.85)) / (0.03 + 0.03 * h), strands = smoothstep(0.2, 0.8, Noise(float3(round_ * 14 + 40, seed + h)));
                        skin = exp(-skin * skin) * smoothstep(end + 0.04, end - 0.03, h);
                        body += skin * (0.6 + 0.6 * strands);
                        rim += skin * smoothstep(end - 0.3, end - 0.03, h) * lerp(0.8, 1.9 * strands, saturate(age / 1.5));
                    }
                    else
                    {
                        // What was hit goes on as half a hollow ball of plasma, soft and uneven. The interceptor goes the other way, as a cone of spray.
                        float far_ = length(p), off = (far_ - 0.72) / (0.07 + 0.07 * Noise(p / max(far_, 1e-4) * 2.5 + seed + 20));
                        body += exp(-off * off) * smoothstep(-0.12, 0.2, high) * (0.35 + 1.1 * Noise(p / max(far_, 1e-4) * 1.4 + seed + 25));
                        float back = -high, across = out_ / max(0.05 + 0.5 * back, 0.05);
                        rim += step(0, back) * exp(-across * across * 1.6) * smoothstep(0.95, 0.35, back) * smoothstep(0, 0.12, back) * (0.2 + 1.3 * smoothstep(0.25, 0.8, Noise(float3(round_ * 7 + 40, seed + 2 * back))));
                    }
                }
                [branch] if (cone)
                {
                    float3 top = -axis * 0.72;
                    light = float3(1.5, 0.72, 0.2) * body * each * 9 * exp(-age * 1.1) + float3(1.5, 0.95, 0.72) * rim * each * 9 * exp(-age * 0.55);
                    // White hot at first.
                    light = lerp(light, dot(light, 0.4) * float3(1.2, 0.95, 0.6), exp(-age * 4)) * (1 + 16 * exp(-age * 6));
                    // Where it was hit a pale bead stays. The piece that is left is an ember with a trail, see Chunk.
                    light += lerp(float3(1.6, 2.1, 2.1), float3(6, 5.6, 5), exp(-age * 2)) * Spot(length(Beside(at, way, top)), max(thin, 0.035)) * _Left;
                }
                else
                {
                    light = float3(1.6, 0.42, 0.14) * body * each * 5 * exp(-age * 1.1) + float3(1.4, 0.4, 0.14) * rim * each * 3.2 * exp(-age * 0.7);
                    // White hot at first, as the cone.
                    light = lerp(light, dot(light, 0.5) * float3(1.2, 0.85, 0.5), exp(-age * 4)) * (1 + 12 * exp(-age * 5));
                    // The white cloud in the middle, with a short jet back out of it that is hot at its tip at first, and later a teal scrap. The embers are real ones, see Pieces.
                    float3 white = axis * 0.04, tip = -axis * 0.2 - over * 0.03;
                    float puff = Spot(length(Beside(at, way, white)), 0.12) + 0.7 * Spot(length(Beside(at, way, white + over * 0.08 + side * 0.03)), 0.08) + 0.6 * Spot(length(Beside(at, way, white - over * 0.07 + axis * 0.06)), 0.08);
                    light += lerp(float3(0.75, 0.85, 0.95), float3(3.4, 3.7, 3.8), exp(-age * 0.8)) * smoothstep(0.15, 1.1, puff * (0.3 + 1.2 * Rough(at * 12 + seed + 30))) * (0.25 + 1.5 * smoothstep(0.2, 0.8, Rough(at * 22 + seed + 50)));
                    float2 jet = Line(at, way, white, tip);
                    light += float3(1.8, 1.8, 1.8) * Spot(jet.x, 0.03) * exp(-age * 1.4) + lerp(float3(0.3, 0.85, 0.75), float3(6, 2.4, 1), exp(-age * 2.2)) * Spot(length(Beside(at, way, tip)), 0.035);
                }
                return light * smoothstep(1, 0.9, q) * smoothstep(0, 0.5, _Left);
            }

            // The colour of a black body. As in ReentryHeat.
            float3 Glowing(float kelvins)
            {
                float cold = 1 / max(kelvins, 700) - 1 / 6504.0;
                float3 its = exp(-float3(23587, 26160, 30940) * cold);
                return its / max(its.r, max(its.g, its.b));
            }

            // The moment of a hit: a white hot point, with a tight orange glow and a wide, dim red one. It cools outwards, and as it ages.
            float3 HitFlash(float by, float wide, float age, float away)
            {
                float g = saturate(1 - by / wide), cooled = pow(1 + 10 * age, -1.0 / 3);
                return Glowing(7000 * cooled) * Spot(by, max(0.022 * wide, 0.0008 * away)) * 90 * exp(-age * 8)
                    + Glowing(lerp(1600, 3300, pow(g, 12)) * cooled) * (pow(g, 18) * 8 * exp(-age * 7) + g * g * 0.35 * exp(-age * 5));
            }

            float3 Nuclear(float3 eye, float3 way, float near, float by, float3 n1, float3 n2, bool two, bool one, float R, float age, float seed)
            {
                float real = age;
                age /= Slow;
                float torn = smoothstep(1.3, 3.4, age);
                // Around it there are only its rays, and those not yet.
                bool within = by < 2 * R, rays_ = age > 0.35;
                [branch] if (!within && !rays_) return 0;
                // Later its edge is torn, and all of it is streaks away from the middle.
                float3 out_ = (eye + way * near) / max(by, 1);
                float q = by / R * (1 + 0.5 * torn * (Rough(out_ * 7 + seed) - 0.35)), chord = q < 1 ? sqrt(1 - q * q) : 0;
                float streaks = lerp(1, 0.25 + 1.9 * smoothstep(0.3, 0.75, Rough(out_ * 11 + seed + q * 1.3)), torn * saturate(q * 3));
                float white = exp(-real * 3.5), clear = smoothstep(0.1, 1.2, real);
                float3 light = float3(9, 8, 8.4) * smoothstep(0, 0.35, chord) * white;
                // Clear and blue, with a rim.
                float skin = Shell(q, lerp(0.9, 0.6, torn));
                float3 blue = lerp(float3(0.25, 0.75, 2.2), float3(0.3, 0.28, 1.9), torn);
                float edge = 0;
                // Streaks that all come from the middle: the same all the way out.
                if (one) { float a = Rough(n1 * 5 + seed), b = Rough(n1 * 13 + seed); edge += lerp(0.8 + 0.4 * a, 2.6 * smoothstep(0.42, 0.75, 0.55 * a + 0.45 * b), torn); }
                if (two) { float a = Rough(n2 * 5 + seed), b = Rough(n2 * 13 + seed); edge += lerp(0.8 + 0.4 * a, 2.6 * smoothstep(0.42, 0.75, 0.55 * a + 0.45 * b), torn); }
                light += blue * skin * edge * streaks * 0.4 * clear * lerp(1, smoothstep(1, 0.75, q), torn);
                light += blue * chord * streaks * 0.5 * clear;
                // The middle, mottled and still hot.
                float3 at = (eye + way * near) / R;
                float knot = Rough(at * lerp(7, 5, torn) + seed), heart = lerp(0.55, 0.24, torn);
                light += lerp(float3(3.2, 4, 5), float3(0.35, 1.5, 2.6), saturate(real / 5)) * Spot(by, heart * R) * smoothstep(0.25, 0.7, knot) * 1.5 * clear;
                // What is charged goes up along the magnetic field.
                [branch] if (rays_)
                {
                float3 beside = cross(way, _Way.xyz);
                float lean = max(length(beside), 0.05), from = dot(eye, beside) / lean;
                float3 square = cross(beside / lean, way);
                float up = dot(eye, square) / max(abs(dot(_Way.xyz, square)), 0.05) * -sign(dot(_Way.xyz, square));
                up = -up / R;
                float rays = Spot(from, 0.7 * R) * smoothstep(0, 0.7, up) * smoothstep(2.8, 0.8, up) * smoothstep(0.25, 0.75, Noise(float3(from / R * 6, seed, age * 0.15)));
                light += float3(0.1, 0.22, 1.5) * rays * smoothstep(0.35, 1, age) * smoothstep(4.5, 2, age);
                }
                // The view brightens at night, and it would be white all along.
                return light * smoothstep(0, 0.45, _Left) * lerp(1, 0.25 * (1 - 9 * _Faint), clear);
            }

            // The looks of a hit and a payload that are not after films, but follow the same rules.
            float3 Later(float3 eye, float3 way, float near, float by, float R, float age, float seed, float form)
            {
                float q = by / R;
                if (q >= 1) return 0;
                float3 at = (eye + way * near) / R, axis = _Way.xyz, side = normalize(cross(axis, normalize(float3(sin(seed), 0.3, cos(seed))))), over = cross(axis, side), light = 0;
                float half_ = sqrt(1 - q * q), a = 0, b = 0, thin = max(0.005, 0.0005 * length(eye) / R), hot = exp(-age * 4), fresh = exp(-age * 1.5);
                const int Steps = 64;
                float start = near / R - half_, each = 2 * half_ / Steps;
                [branch] if (form < 1) for (int i = 0; i < Steps; i++)
                {
                    float along = start + each * (i + 0.5);
                    if (along < 0) continue;
                    float3 p = eye / R + way * along;
                    float high = dot(p, axis), x = dot(p, side), y = dot(p, over), out_ = length(float2(x, y)), far_ = length(p);
                    float2 round_ = float2(x, y) / max(out_, 1e-4);
                    if (form < 0.55)
                    {
                        // Two cones, tip to tip: what was hit goes on, and the interceptor sprays back.
                        float h = abs(high), fore = step(0, high), end = lerp(0.62, 0.9, fore) * (0.85 + 0.15 * Noise(float3(round_ * 6 + 20, seed + fore)));
                        float strands = smoothstep(0.2, 0.8, Noise(float3(round_ * 12 + 40, seed + 9 * fore + h)));
                        float skin = (out_ - lerp(0.45, 0.42, fore) * pow(h, 1.15)) / (0.025 + 0.035 * h);
                        skin = exp(-skin * skin) * smoothstep(end + 0.05, end - 0.05, h) * (0.35 + 1.1 * strands);
                        a += skin * fore * (0.6 + 1.2 * smoothstep(0.4, 0.85, h)); b += skin * (1 - fore);
                    }
                    else if (form < 0.65)
                    {
                        // A sheet thrown to one side.
                        float r = length(float2(high, x)), turn = atan2(x, high), sheet = y / (0.02 + 0.09 * r), ragged = 0.62 + 0.32 * Noise(float3(turn * 16 + 20, seed, 1));
                        float d = exp(-sheet * sheet) * smoothstep(0.02, 0.3, turn) * smoothstep(1.9, 1.2, turn) * smoothstep(ragged + 0.12, ragged - 0.12, r) * smoothstep(0.02, 0.12, r);
                        d *= 0.2 + 1.5 * smoothstep(0.25, 0.8, Noise(float3(turn * 34 + 40, seed + r * 0.7, 3)));
                        a += d * (0.4 + 1.3 * smoothstep(0.45, 0.8, r)); b += d * smoothstep(0.5, 0.1, r);
                    }
                    else
                    {
                        // The wall of a crown, and the thin disc under it.
                        float top = 0.2 + 0.1 * Noise(float3(round_ * 5 + 20, seed)), wall = (out_ - 0.3 - 0.42 * pow(saturate(high / 0.35), 0.7)) / 0.035;
                        a += exp(-wall * wall) * smoothstep(-0.02, 0.03, high) * smoothstep(top + 0.03, top - 0.03, high) * (0.4 + 1.1 * smoothstep(0.2, 0.8, Noise(float3(round_ * 9 + 40, seed + high))));
                        float flat_ = high / 0.02;
                        b += exp(-flat_ * flat_) * smoothstep(0.7, 0.3, out_) * (0.3 + Noise(float3(round_ * 8 + 30, seed + out_ * 2)));
                    }
                }
                if (form < 0.55)
                {
                    light = float3(1.5, 0.75, 0.25) * a * each * 11 * exp(-age * 0.8) + float3(1.4, 0.38, 0.12) * b * each * 9 * exp(-age);
                    light = lerp(light, dot(light, 0.45) * float3(1.2, 0.95, 0.6), hot) * (1 + 12 * exp(-age * 6));
                    light += lerp(float3(1.6, 2, 2.1), 6, exp(-age * 2)) * Spot(by / R, max(thin, 0.035)) * _Left;
                }
                else if (form < 0.65)
                {
                    light = float3(1.6, 0.68, 0.22) * a * each * 9 * exp(-age * 0.75) + float3(1.6, 1.3, 1) * b * each * 10 * exp(-age * 1.2);
                    light = lerp(light, dot(light, 0.45) * float3(1.2, 0.95, 0.6), hot) * (1 + 10 * exp(-age * 6));
                    // Vapour that comes off what flies on.
                    for (int i = 0; i < 5; i++)
                        light += float3(0.85, 0.95, 1.05) * Spot(length(Beside(at, way, axis * (0.1 + 0.15 * i) - side * 0.05 * sin(i * 2.1 + seed))), 0.04 + 0.012 * i) * (0.4 + Rough(at * 14 + seed + 30)) * 0.7 * _Left;
                }
                else if (form < 0.75)
                {
                    light = float3(1.6, 0.85, 0.42) * a * each * 11 * exp(-age * 0.8) + float3(1.3, 0.45, 0.18) * b * each * 5 * exp(-age);
                    // Fingers from its rim, each with a drop at its tip.
                    for (int i = 0; i < 26; i++)
                    {
                        float h = Hash(float3(i + 1, seed, 1)), turn = (i + 0.9 * h) / 26 * 6.2831853;
                        float3 round3 = side * cos(turn) + over * sin(turn), foot = round3 * 0.6 + axis * 0.2, tip = round3 * (0.66 + 0.2 * h) + axis * (0.24 + 0.42 * Hash(float3(i + 1, seed, 2)));
                        float2 finger = Line(at, way, foot, tip);
                        light += float3(1.7, 0.95, 0.5) * Spot(finger.x, lerp(0.022, 0.006, finger.y)) * lerp(1, 0.4, finger.y) * exp(-age * 0.7) + float3(2.5, 1.9, 1.3) * Spot(length(Beside(at, way, tip)), max(0.5 * thin, 0.007)) * _Left;
                    }
                    light = lerp(light, dot(light, 0.45) * float3(1.2, 0.95, 0.6), hot) * (1 + 10 * exp(-age * 6));
                    light += float3(4, 3.8, 3.6) * Spot(q, max(thin, 0.03)) * _Left;
                }
                else
                {
                    // Two bubbles, one in the other: first the fuel, then the payload.
                    float3 n = Beside(at, way, 0) / max(q, 1e-3), c = Beside(at, way, -axis * 0.1);
                    float inside = length(c), patches = smoothstep(0.2, 0.8, Rough(at * 2.2 + seed + 30)), patches2 = smoothstep(0.2, 0.8, Rough(at * 5 + seed + 60));
                    float o = q / (0.96 - 0.1 * Noise(n * 1.5 + seed)), in_ = inside / (0.56 - 0.06 * Noise(c / max(inside, 1e-3) * 1.7 + seed + 9));
                    light = float3(0.4, 0.5, 1.15) * (Shell(o, 0.93) * 0.35 + smoothstep(1, 0.93, o) * 0.35) * (0.4 + patches);
                    light += float3(1.25, 0.72, 0.85) * (Shell(in_, 0.8) * 0.15 + smoothstep(1.05, 0.45, in_) * 0.8) * (0.4 + patches2);
                    light *= (1 + 3 * fresh) * _Left;
                }
                return light * smoothstep(1, 0.9, q) * smoothstep(0, 0.4, _Left);
            }

            float4 Frag(V i) : SV_Target
            {
                float R = max(_Blast.z, 0.1), age = _Blast.y, seed = _Way.w * 40;
                float3 middle = mul(unity_ObjectToWorld, float4(0, 0, 0, 1)).xyz, eye = _WorldSpaceCameraPos - middle, way = normalize(i.world - _WorldSpaceCameraPos);
                float near = -dot(eye, way), by = length(eye + way * near);
                float half_ = by < R ? sqrt(R * R - by * by) : 0;
                bool two = by < R && near + half_ > 0, one = by < R && near - half_ > 0;
                float3 n1 = (eye + way * (near - half_)) / R, n2 = (eye + way * (near + half_)) / R, light;
                if ((_Blast.x > 0.45 && _Blast.x < 0.9) || (_Blast.x > 1.45 && _Blast.x < 1.7)) light = Later(eye, way, near, by, R, age, seed, _Blast.x) * _Faint;
                else if (_Blast.x > 0.28 && _Blast.x < 0.45) light = OtherHit(eye, way, near, by, R, age, seed) * _Faint;
                else if (_Blast.x < 0.28) light = Hit(eye, way, near, by, R, age, seed) * _Faint;
                else if (_Blast.x < 1.05) light = Payload(eye, way, near, by, n1, n2, two, one, R, age, seed) * _Faint;
                else if (_Blast.x < 1.45) light = Other(eye, way, near, by, R, age, seed, (_Blast.x - 1) * 10) * _Faint;
                else light = Nuclear(eye, way, near, by, n1, n2, two, one, R, age, seed);
                // The flash.
                [branch] if (_Blast.x < 0.9)
                {
                    // That of the cone is at its tip.
                    float3 from = eye + _Way.xyz * (_Blast.x > 0.35 && _Blast.x < 0.45 ? 0.72 * R : 0);
                    float ahead = -dot(from, way);
                    light = (near > 0 || length(eye) < R ? light : 0) + HitFlash(ahead > 0 ? length(from + way * ahead) : length(from), _Blast.w, age, length(eye));
                }
                else
                {
                float glow = saturate(1 - (near > 0 ? by : length(eye)) / _Blast.w);
                float3 flash = _Blast.x > 1.7 ? lerp(float3(7, 8, 11), float3(2, 3.5, 11), saturate(age)) * exp(-age * 4.5) * pow(glow, 2.5) + float3(30, 30, 32) * exp(-age * 9) * glow : float3(10, 9, 8) * exp(-age * 16) * pow(glow, 5);
                light = near > 0 || length(eye) < R ? light + flash : flash;
                }
                // As in FlareFlame.
                float shines = dot(light, float3(0.2126, 0.7152, 0.0722));
                [branch] if (shines < 1e-5) return 0;
                return float4(light, min(saturate(shines), shines / 8)) * ThroughClouds(ScreenOf(i.clip), _WorldSpaceCameraPos + way * max(near, 1));
            }
            ENDHLSL
        }
    }
}
