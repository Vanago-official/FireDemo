// Мокра пляма на стіні чи предметі, куди влучила вода: поверхня темніє й блищить,
// з плями вниз стікають патьоки з краплею на кінці. Квад лежить на поверхні, його «верх» —
// світовий верх, спроєктований на площину. Параметри плями ставить WaterImpactVfx
// через MaterialPropertyBlock: розмір кваду, де центр плями, вологість (висихання), довжина патьоків.
Shader "FireDemo/WetSurface"
{
    Properties
    {
        _Darken ("Darken", Range(0, 1)) = 0.42
        _Gloss ("Gloss (відбиття)", Range(0, 1)) = 0.45
        _Specular ("Sun specular", Range(0, 4)) = 1.2
        _EdgeNoise ("Edge noise", Range(0, 0.8)) = 0.45
        _DripWidth ("Drip column width, м", Range(0.01, 0.2)) = 0.05
        [HideInInspector] _Quad ("Quad size (x, y), м; z — центр плями (uv.y); w — радіус плями, м", Vector) = (0.5, 0.5, 0.5, 0.2)
        [HideInInspector] _Wet ("Wetness 0..1", Float) = 1
        [HideInInspector] _Drip ("Drip progress 0..1", Float) = 0
        [HideInInspector] _Seed ("Seed", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-20" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Back
        Offset -1, -1

        Pass
        {
            Name "WetSurface"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile _ _REFLECTION_PROBE_BOX_PROJECTION
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "WaterCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _Darken;
                half _Gloss;
                half _Specular;
                half _EdgeNoise;
                half _DripWidth;
                float4 _Quad;
                half _Wet;
                half _Drip;
                float _Seed;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                half fog : TEXCOORD3;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = pos.positionCS;
                o.positionWS = pos.positionWS;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.uv = input.uv;
                o.fog = ComputeFogFactor(pos.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                // Координати в метрах від центру плями: x — уздовж поверхні, y — вгору.
                float2 p = float2(i.uv.x - 0.5, i.uv.y - _Quad.z) * _Quad.xy;
                float size = _Quad.w;

                // Пляма: нерівне коло, шум прив'язаний до плями (не до світу — предмет може рухатись).
                float edgeNoise = FireFbm3(p * (3.0 / max(size, 0.05)) + _Seed * 13.7) - 0.5;
                float blob = smoothstep(0.0, size * 0.25, size - length(p * float2(1.0, 1.15)) + edgeNoise * size * _EdgeNoise);

                // Патьоки: вузькі колонки під плямою, кожна своєї довжини, з краплею на кінці.
                float drip = 0.0;
                if (_Drip > 0.001 && p.y < 0.0)
                {
                    float column = floor(p.x / _DripWidth);
                    float h = FireHash(float2(column, _Seed));
                    float inside = step(abs(p.x), size * 0.8) * step(0.45, h);
                    float dripLength = (_Quad.y * (1.0 - _Quad.z) - 0.02) * _Drip * (0.35 + 0.65 * FireHash(float2(_Seed, column)));
                    float dx = abs(frac(p.x / _DripWidth) - 0.5) * _DripWidth;
                    float along = saturate(-p.y / max(dripLength, 1e-3));
                    float width = _DripWidth * lerp(0.22, 0.1, along);
                    float stream = (1.0 - smoothstep(width * 0.6, width, dx)) * step(-p.y, dripLength);
                    float bulb = 1.0 - smoothstep(width * 0.9, width * 1.6, distance(float2(dx, p.y), float2(0.0, -dripLength)));
                    drip = max(stream, bulb) * inside;
                }

                half wet = saturate(max(blob, drip)) * _Wet;
                if (wet <= 0.001h) discard;

                float3 nBase = normalize(i.normalWS);
                // Нерівна плівка води: нормаль трохи «пливе», патьоки — опуклі.
                float3 n = normalize(nBase + float3(FireValueNoise(p * 25.0 + _Time.y * 0.3) - 0.5, 0, FireValueNoise(p * 25.0 + 4.1) - 0.5) * 0.25);
                float3 v = GetWorldSpaceNormalizeViewDir(i.positionWS);
                float2 screenUV = GetNormalizedScreenSpaceUV(i.positionCS);
                half3 env = GlossyEnvironmentReflection(reflect(-v, n), i.positionWS, 0.15h, 1.0h, screenUV);
                half fresnel = WaterFresnel(saturate(dot(n, v)), 0.12h, 3.0h);
                half3 gloss = env * fresnel * _Gloss + WaterSunSpecular(n, v, i.positionWS, 0.85h, _Specular);

                half alpha = wet * _Darken;
                half3 color = MixFogColor(gloss * wet, half3(0, 0, 0), i.fog);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
