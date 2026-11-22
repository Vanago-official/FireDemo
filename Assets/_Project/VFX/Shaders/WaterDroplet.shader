// Краплі води для частинок (струмінь, бризки, гейзер): кожна частинка — маленька прозора куля.
// Середина майже прозора (видно справжнє тло, разом зі склом і вогнем), край — відбиття довкілля (френель),
// плюс блік сонця і завжди видимий «зайчик», щоб вода читалась і в тіні.
// Заломлення через _CameraOpaqueTexture тут навмисно немає: у ній немає прозорих об'єктів (скло, вогонь),
// і краплі над ними темніли б; на краплях у кілька пікселів воно й так непомітне.
// Нормаль — півсфера з UV частинки, тож працює і для розтягнутих (Stretch) частинок.
Shader "FireDemo/WaterDroplet"
{
    Properties
    {
        _Tint ("Tint", Color) = (0.82, 0.93, 1, 1)
        _Reflectivity ("Edge reflection", Range(0, 1)) = 0.7
        _EdgeAlpha ("Edge opacity", Range(0, 1)) = 0.9
        _CenterAlpha ("Center opacity", Range(0, 1)) = 0.12
        _Specular ("Sun specular", Range(0, 6)) = 2.5
        _Glint ("View glint", Range(0, 2)) = 0.7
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
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile _ _REFLECTION_PROBE_BOX_PROJECTION
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "WaterCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                half _Reflectivity;
                half _EdgeAlpha;
                half _CenterAlpha;
                half _Specular;
                half _Glint;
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
                float3 positionWS : TEXCOORD0;
                float2 uv : TEXCOORD1;
                half4 color : TEXCOORD2;
                half fog : TEXCOORD3;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = pos.positionCS;
                o.positionWS = pos.positionWS;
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

                // Півсфера в просторі камери → у світ.
                float3 nVS = float3(d.x, d.y, sqrt(1.0 - r2));
                float3 n = normalize(mul((float3x3)UNITY_MATRIX_I_V, nVS));
                float3 v = GetWorldSpaceNormalizeViewDir(i.positionWS);
                half fresnel = pow(1.0h - nVS.z, 2.0h);

                float2 screenUV = GetNormalizedScreenSpaceUV(i.positionCS);
                float3 r = reflect(-v, n);
                half3 env = GlossyEnvironmentReflection(r, i.positionWS, 0.05h, 1.0h, screenUV);

                // Тіло краплі — освітлений довкіллям тінт; край — відбиття.
                half3 body = _Tint.rgb * (SampleSH(n) * 0.6h + 0.05h);
                half3 color = lerp(body, env, saturate(fresnel * _Reflectivity + 0.15h));
                color += WaterSunSpecular(n, v, i.positionWS, 0.92h, _Specular);
                // «Зайчик» угорі зліва — не залежить від сонця, яскравість — від довкілля.
                half glint = pow(saturate(dot(nVS, normalize(float3(-0.45, 0.55, 0.7)))), 48.0h);
                color += glint * _Glint * (0.4h + Luminance(SampleSH(n)));

                half edge = 1.0h - smoothstep(0.75, 1.0, r2);
                half alpha = lerp(_CenterAlpha, _EdgeAlpha, fresnel) * edge * i.color.a;
                color *= i.color.rgb;
                color = MixFog(color, i.fog);
                return half4(color * alpha, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
