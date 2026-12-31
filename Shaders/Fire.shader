// Fire and firelight in the shape of one of the game's pictures, of which it uses only the alpha. In the particle's or line's own colour.
Shader "Hidden/EffectsPlus/Fire"
{
    Properties
    {
        _MainTex ("Shape", 2D) = "white" {}
        _Ragged ("Fades by burning away from the edges, and not evenly", Float) = 0
        _Along ("Which way a flat one lies: fades out for who looks along it", Vector) = (0, 0, 0, 0)
        _Gain ("How much of the picture is solid", Float) = 1
    }
    SubShader
    {
        Tags { "Queue" = "Transparent+20" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Cull Off ZWrite Off Blend One OneMinusSrcAlpha

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #include "UnityCG.cginc"
            #include "Clouds.hlsl"
            sampler2D _MainTex;
            float4 _MainTex_ST, _Along;
            float _Ragged, _Gain;
            struct A { float3 at : POSITION; float4 colour : COLOR; float2 uv : TEXCOORD0; };
            struct V { float4 clip : SV_Position; float4 colour : COLOR; float2 uv : TEXCOORD0; float3 world : TEXCOORD1; };
            V Vert(A a) { V o; o.clip = UnityObjectToClipPos(a.at); o.colour = a.colour; o.uv = a.uv * _MainTex_ST.xy + _MainTex_ST.zw; o.world = mul(unity_ObjectToWorld, float4(a.at, 1)).xyz; return o; }
            float4 Frag(V i) : SV_Target
            {
                // Repeats, whatever the picture is set to.
                float shape = saturate(tex2Dgrad(_MainTex, frac(i.uv), ddx(i.uv), ddy(i.uv)).a * _Gain);
                // From 30 degrees off, and gone at 12.
                if (any(_Along.xyz)) i.colour.a *= smoothstep(0.2, 0.5, length(cross(normalize(_WorldSpaceCameraPos - i.world), _Along.xyz)));
                float gone = 1 - i.colour.a;
                float alpha = lerp(shape * i.colour.a, smoothstep(gone, gone + 0.45, shape), _Ragged);
                float3 light = i.colour.rgb * (0.6 + 5 * shape * shape * lerp(1, i.colour.a, _Ragged)) * alpha;
                return float4(light, min(alpha, dot(light, float3(0.2126, 0.7152, 0.0722)) / 8))     // as in FlareFlame
                    * ThroughClouds(ScreenOf(i.clip), i.world);
            }
            ENDHLSL
        }
    }
}
