// Краплі для частинок (струмінь, бризки, гейзер, краплі рідини в польоті): мультяшна кулька —
// пласкі смуги світла й тіні, темний контур по краю, білий «зайчик» угорі зліва.
// Той самий шейдер малює й краплі піни (інші кольори в матеріалі FoamDroplet).
// Нормаль — півсфера з UV частинки, тож працює і для розтягнутих (Stretch) частинок.
Shader "FireDemo/WaterDroplet"
{
    Properties
    {
        _Tint ("Body color", Color) = (0.38, 0.8, 1, 1)
        _ShadeColor ("Shade color", Color) = (0.16, 0.52, 0.95, 1)
        _OutlineColor ("Outline color", Color) = (0.05, 0.2, 0.45, 1)
        _HighlightColor ("Highlight color", Color) = (1, 1, 1, 1)
        _Outline ("Outline width (частка радіуса)", Range(0, 0.5)) = 0.16
        _Highlight ("Highlight size", Range(0, 1)) = 0.32
        _Alpha ("Opacity", Range(0, 1)) = 0.92
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" "PreviewType" = "Plane" }
        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "WaterDroplet"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                half4 _ShadeColor;
                half4 _OutlineColor;
                half4 _HighlightColor;
                half _Outline;
                half _Highlight;
                half _Alpha;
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
                float2 uv : TEXCOORD0;
                half4 color : TEXCOORD1;
                half fog : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = pos.positionCS;
                o.uv = input.uv;
                o.color = input.color;
                o.fog = ComputeFogFactor(pos.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 d = i.uv * 2.0 - 1.0;
                float r2 = dot(d, d);
                if (r2 >= 1.0) discard;

                // Півсфера в просторі камери → у світ; світло — дві смуги.
                float3 nVS = float3(d.x, d.y, sqrt(1.0 - r2));
                float3 n = normalize(mul((float3x3)UNITY_MATRIX_I_V, nVS));
                Light light = GetMainLight();
                half lit = step(0.2h, dot(n, light.direction));
                half3 color = lerp(_ShadeColor.rgb, _Tint.rgb, lit);
                color *= saturate(light.color * 0.55h + SampleSH(float3(0, 1, 0)) * 0.7h);

                // «Зайчик» угорі зліва — чітка біла пляма.
                float2 h = d - float2(-0.35, 0.38);
                color = lerp(color, _HighlightColor.rgb, step(dot(h, h), _Highlight * _Highlight));

                // Контур.
                float r = sqrt(r2);
                color = lerp(color, _OutlineColor.rgb, step(1.0 - _Outline, r));

                half alpha = _Alpha * i.color.a * (1.0h - smoothstep(0.96, 1.0, r));
                color *= i.color.rgb;
                color = MixFog(color, i.fog);
                return half4(color * alpha, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
