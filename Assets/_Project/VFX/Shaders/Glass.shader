// Скло вікон, дверей і перегородок: майже безбарвне в лоб, під кутом — відбиття довкілля
// (reflection probe / небо) і френелівський відблиск. Блік від головного світла.
// Скло помітне й у лоб: легкий тінт, освітлений довкіллям, і плями-розводи (процедурний шум у світових
// координатах — без текстури й UV), щоб було видно, що там скло.
Shader "FireDemo/Glass"
{
    Properties
    {
        _Tint ("Tint (rgb — відтінок, a — прозорість у лоб)", Color) = (0.75, 0.88, 0.92, 0.08)
        _EdgeAlpha ("Alpha at grazing angle", Range(0, 1)) = 0.35
        _FresnelPower ("Fresnel power", Range(0.5, 8)) = 4
        _Reflectivity ("Reflectivity", Range(0, 1)) = 0.6
        _MaxReflection ("Max reflection at grazing angle", Range(0, 1)) = 0.45
        _Smoothness ("Smoothness", Range(0, 1)) = 0.95
        _Specular ("Sun specular", Range(0, 4)) = 1.5
        _Smudge ("Smudges (розводи)", Range(0, 0.5)) = 0.15
        _SmudgeScale ("Smudge scale, 1/m", Range(0.2, 8)) = 1.6
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "Glass"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                half _EdgeAlpha;
                half _FresnelPower;
                half _Reflectivity;
                half _Smoothness;
                half _Specular;
                half _MaxReflection;
                half _Smudge;
                half _SmudgeScale;
            CBUFFER_END

            float Hash3(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            float ValueNoise3(float3 x)
            {
                float3 i = floor(x);
                float3 f = frac(x);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(lerp(Hash3(i), Hash3(i + float3(1, 0, 0)), f.x),
                                 lerp(Hash3(i + float3(0, 1, 0)), Hash3(i + float3(1, 1, 0)), f.x), f.y),
                            lerp(lerp(Hash3(i + float3(0, 0, 1)), Hash3(i + float3(1, 0, 1)), f.x),
                                 lerp(Hash3(i + float3(0, 1, 1)), Hash3(i + float3(1, 1, 1)), f.x), f.y), f.z);
            }

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                half fog : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = pos.positionCS;
                o.positionWS = pos.positionWS;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.fog = ComputeFogFactor(pos.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i, bool frontFace : SV_IsFrontFace) : SV_Target
            {
                float3 n = normalize(i.normalWS) * (frontFace ? 1.0 : -1.0);
                float3 v = GetWorldSpaceNormalizeViewDir(i.positionWS);
                half nv = saturate(dot(n, v));
                half fresnel = pow(1.0h - nv, _FresnelPower);

                // Відбиття довкілля: проба з урахуванням блендингу й box projection.
                float3 r = reflect(-v, n);
                half perceptualRoughness = 1.0h - _Smoothness;
                float2 screenUV = GetNormalizedScreenSpaceUV(i.positionCS);
                half3 env = GlossyEnvironmentReflection(r, i.positionWS, perceptualRoughness, 1.0h, screenUV);
                half reflection = lerp(0.08h, _MaxReflection, fresnel) * _Reflectivity;

                // Блік від сонця — з тінню, щоб не світив у кімнаті крізь стіни.
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float3 h = normalize(sun.direction + v);
                // Лише з того боку, де сонце: зсередини будинку блік крізь скло не видно.
                half nl = saturate(dot(n, sun.direction));
                half spec = pow(saturate(dot(n, h)), exp2(10.0h * _Smoothness + 1.0h)) * _Specular * nl * sun.shadowAttenuation;

                // Розводи: два масштаби шуму, витягнуті вертикально (сліди від протирання).
                float3 sp = i.positionWS * _SmudgeScale * float3(1, 0.45, 1);
                float smudge = ValueNoise3(sp) * 0.65 + ValueNoise3(sp * 3.1 + 7.3) * 0.35;
                smudge = smoothstep(0.45, 0.85, smudge) * _Smudge;

                half alpha = saturate(lerp(_Tint.a, _EdgeAlpha, fresnel) + smudge);
                // Тінт освітлений довкіллям (SH): скло не сіре в тіні й світле на сонці.
                half3 ambient = SampleSH(n) + sun.color * saturate(dot(n, sun.direction)) * sun.shadowAttenuation * 0.3h;
                // Premultiplied: тінт множиться на прозорість, відбиття й блік — додаються поверх.
                half3 color = _Tint.rgb * ambient * alpha + env * reflection + sun.color * spec;
                color = MixFog(color, i.fog);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
