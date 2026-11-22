// Слід вогню на підлозі: один меш на всю територію, квад на клітинку. Колір вершини:
// r — обвуглення (0..1), g — жар (палає зараз), b — мокро, a — випадкове число клітинки.
// Плями рвані (шум у світових координатах — сусідні клітинки зливаються в одну пляму),
// у жарі — тріщини, що жевріють і пульсують.
Shader "FireDemo/FireFloorChar"
{
    Properties
    {
        _CharColor ("Char", Color) = (0.035, 0.03, 0.027, 1)
        _WetColor ("Wet", Color) = (0.05, 0.06, 0.07, 1)
        [HDR] _EmberColor ("Ember", Color) = (1.1, 0.32, 0.05, 1)
        _NoiseScale ("Noise scale (на метр)", Range(0.2, 6)) = 1.7
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-50" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Offset -1, -1

        Pass
        {
            Name "FloorChar"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "FireNoise.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _CharColor;
                half4 _WetColor;
                half4 _EmberColor;
                half _NoiseScale;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half fog : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.color = input.color;
                o.uv = input.uv;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 w = i.positionWS.xz * _NoiseScale;
                float n = FireFbm3(w);
                // Край квада — м'який, щоб клітинки не виглядали квадратами.
                float2 p = i.uv * 2.0 - 1.0;
                float edge = saturate(1.0 - dot(p, p) * 0.85);

                half charAmount = i.color.r;
                half glow = i.color.g;
                half wet = i.color.b;

                // Обвуглення: поріг шуму опускається з ростом обвуглення — пляма «росте» рвано.
                half charMask = saturate((charAmount * 1.25 - (1.0 - n) * 0.55) * 4.0) * edge;
                // Мокра підлога — ледь темніша, поверх обвуглення.
                half wetMask = wet * edge * 0.45;

                // Тріщини жару: вузькі смуги шуму, порвані другим шумом на окремі вуглинки; пульсують.
                float cracks = 1.0 - abs(FireFbm2(w * 2.3) * 2.0 - 1.0);
                cracks = pow(saturate(cracks), 10.0);
                float breakup = saturate((FireValueNoise(w * 5.7 + 3.1) - 0.35) * 2.5);
                float pulse = 0.55 + 0.45 * sin(_Time.y * (1.7 + i.color.a * 2.0) + n * 12.0);
                half emberMask = glow * cracks * breakup * pulse * edge * saturate(charMask + 0.3);

                half3 col = lerp(_WetColor.rgb, _CharColor.rgb, saturate(charMask / max(charMask + wetMask, 1e-3)));
                half a = saturate(charMask + wetMask);
                col += _EmberColor.rgb * emberMask;
                a = saturate(a + emberMask);
                col = MixFog(col, i.fog);
                return half4(col, a);
            }
            ENDHLSL
        }
    }
}
