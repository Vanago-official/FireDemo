// Клуб диму на білборді частинки: м'яке коло, порване шумом, що повільно клубочиться. Колір і прозорість —
// з частинки (темнішає й розходиться з віком). Знизу підсвічується вогнем (_GlowColor на молодих частинках).
// Потоки вершин частинки: Position, Color, UV (xy), AgePercent (z), StableRandom.x (w).
Shader "FireDemo/FireSmoke"
{
    Properties
    {
        _GlowColor ("Glow from fire (молодий дим)", Color) = (1, 0.45, 0.15, 1)
        _Glow ("Glow", Range(0, 2)) = 0.6
        _Softness ("Softness", Range(0.2, 2)) = 1.0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" "PreviewType" = "Plane" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "Smoke"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "FireNoise.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _GlowColor;
                half _Glow;
                half _Softness;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float4 uvAgeRandom : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float4 uvAgeRandom : TEXCOORD0;
                half3 ambient : TEXCOORD1;
                half fog : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.color = input.color;
                o.uvAgeRandom = input.uvAgeRandom;
                // Дим освітлений довкіллям (вночі — темніший), без тіней.
                o.ambient = SampleSH(half3(0, 1, 0)) + _MainLightColor.rgb * 0.35;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 uv = i.uvAgeRandom.xy;
                float age = i.uvAgeRandom.z;
                float rnd = i.uvAgeRandom.w;
                float2 p = uv * 2.0 - 1.0;
                float r = length(p);

                // Клубочіння: шум, що повільно обертається навколо центру.
                float t = _Time.y * 0.25;
                float n = FireFbm3(p * 1.6 + float2(rnd * 23.0 + t, rnd * 9.0 - t * 1.3) + age * 1.5);
                float puff = saturate(1.0 - r * (0.85 + (1.0 - n) * 0.5));
                puff = pow(puff, _Softness);
                half a = puff * i.color.a * saturate(n * 1.6);

                half3 col = i.color.rgb * saturate(i.ambient);
                // Підсвітка вогнем знизу — у молодого диму.
                half glow = _Glow * saturate(1.0 - age * 3.0) * saturate(1.0 - uv.y);
                col += _GlowColor.rgb * glow;
                col = MixFog(col, i.fog);
                return half4(col, a);
            }
            ENDHLSL
        }
    }
}
