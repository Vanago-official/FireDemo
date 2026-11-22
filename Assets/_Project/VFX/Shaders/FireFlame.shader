// Язик полум'я на білборді частинки: форма «краплі» вгору, що рветься шумом і з віком «вигорає»
// знизу догори. Колір — від білого жару в основі через помаранчевий до червоних країв.
// Потоки вершин частинки: Position, Color, UV (xy), AgePercent (z), StableRandom.x (w).
Shader "FireDemo/FireFlame"
{
    Properties
    {
        _Brightness ("Brightness", Range(0.3, 4)) = 0.9
        _Opacity ("Opacity (як сильно закриває фон)", Range(0, 1)) = 0.5
        _Scroll ("Scroll speed", Range(0, 6)) = 2.6
        _CoreColor ("Core", Color) = (1, 0.82, 0.45, 1)
        _MidColor ("Mid", Color) = (1, 0.42, 0.08, 1)
        _EdgeColor ("Edge", Color) = (0.6, 0.08, 0.02, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" "PreviewType" = "Plane" }
        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "Flame"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "FireNoise.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _Brightness;
                half _Opacity;
                half _Scroll;
                half4 _CoreColor;
                half4 _MidColor;
                half4 _EdgeColor;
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
                half fog : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.color = input.color;
                o.uvAgeRandom = input.uvAgeRandom;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 uv = i.uvAgeRandom.xy;
                float age = i.uvAgeRandom.z;
                float rnd = i.uvAgeRandom.w;
                float t = _Time.y;

                // Шум, що біжить угору; у кожної частинки свій зсув.
                float2 q = float2(uv.x * 1.7 + rnd * 31.0, uv.y * 1.4 - t * _Scroll - rnd * 7.0);
                float n = FireFbm3(q);
                // Язик хитається вбік.
                float sway = (FireValueNoise(float2(t * 1.3 + rnd * 11.0, uv.y * 0.8)) - 0.5) * 0.35 * uv.y;
                float x = abs(uv.x - 0.5 - sway) * 2.0;

                // Ширина звужується догори, основа округла.
                float width = lerp(1.0, 0.18, pow(saturate(uv.y), 1.6)) + (n - 0.5) * 0.6;
                float body = saturate(1.0 - x / max(width, 0.02));
                float base = smoothstep(0.0, 0.18, uv.y);
                // Верх рветься шумом на окремі язички.
                float tongues = FireValueNoise(float2(uv.x * 4.0 + rnd * 5.0, uv.y * 2.0 - t * _Scroll * 1.3));
                float top = 1.0 - smoothstep(0.45, 1.0, uv.y + (n - 0.5) * 0.45 + (tongues - 0.5) * 0.35 * uv.y);
                float mask = body * base * top;

                // Вигорання з віком: дірки з'являються зверху і з'їдають язик.
                float erode = age * age * 0.7;
                float d = mask * (0.35 + n * 0.95) - erode;
                // М'який спад до країв: язик прозорий по краях, щільний у серцевині.
                float density = saturate(d * 1.8);
                density *= density;

                // Жар: найгарячіше — в основі й серцевині.
                float heat = saturate(d * 1.5 - uv.y * 0.45 - age * 0.5);
                half3 col = heat > 0.5 ? lerp(_MidColor.rgb, _CoreColor.rgb, (heat - 0.5) * 2.0)
                                       : lerp(_EdgeColor.rgb, _MidColor.rgb, heat * 2.0);
                col *= i.color.rgb * _Brightness;

                half a = density * i.color.a;
                half3 rgb = MixFog(col * a, i.fog);
                return half4(rgb, a * _Opacity);
            }
            ENDHLSL
        }
    }
}
