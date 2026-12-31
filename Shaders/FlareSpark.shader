// Soft, glowing particles in the particle's own colour.
Shader "Hidden/EffectsPlus/FlareSpark"
{
    SubShader
    {
        Tags { "Queue" = "Transparent+20" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Cull Off ZWrite Off Blend One OneMinusSrcAlpha

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "UnityCG.cginc"
            #include "Clouds.hlsl"
            struct A { float3 at : POSITION; float4 colour : COLOR; float2 uv : TEXCOORD0; };
            struct V { float4 clip : SV_Position; float4 colour : COLOR; float2 uv : TEXCOORD0; float3 world : TEXCOORD1; };
            V Vert(A a)
            {
                V o;
                o.clip = UnityObjectToClipPos(a.at);
                // Also past the end of the view, as SpaceBlast.
                #if defined(UNITY_REVERSED_Z)
                o.clip.z = max(o.clip.z, 1e-6 * o.clip.w);
                #else
                o.clip.z = min(o.clip.z, 0.999999 * o.clip.w);
                #endif
                o.colour = a.colour; o.uv = a.uv * 2 - 1; o.world = mul(unity_ObjectToWorld, float4(a.at, 1)).xyz;
                return o;
            }
            float4 Frag(V i) : SV_Target
            {
                float inside = saturate(1 - length(i.uv));
                float alpha = saturate(inside * 2) * i.colour.a;
                float3 light = i.colour.rgb * (1 + 6 * inside * inside) * alpha;
                return float4(light, min(alpha, dot(light, float3(0.2126, 0.7152, 0.0722)) / 8))     // as in FlareFlame
                    * ThroughClouds(ScreenOf(i.clip), i.world);
            }
            ENDHLSL
        }
    }
}
