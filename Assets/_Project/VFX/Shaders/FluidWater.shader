// Вода на підлозі — поверхня, зібрана з частинок рідини (меш від FluidSurfaceVfx). Де товщина
// вища за поріг — вода: калюжі, що зблизились, зливаються в одну пляму без швів, бо поріг береться
// від спільної товщини. Вигляд мультяшний: пласкі смуги кольору (мілко / глибоко, світло / тінь),
// темний контур по краю, біла пінна облямівка всередині контуру, мальовані відблиски-риски, що пливуть.
// Калюжа трохи піднята «подушкою» над підлогою (за товщиною). Крізь воду ледь видно підлогу.
// Під струмом — блакитне сяйво й «блискавки».
Shader "FireDemo/FluidWater"
{
    Properties
    {
        _Threshold ("Water threshold (товщина)", Range(0.05, 2)) = 0.45
        _Softness ("Edge softness", Range(0.002, 0.2)) = 0.015
        _EdgeNoise ("Edge noise", Range(0, 1)) = 0.3
        _ShallowColor ("Shallow color", Color) = (0.36, 0.8, 1, 1)
        _DeepColor ("Deep color", Color) = (0.13, 0.5, 0.95, 1)
        _ShadeColor ("Shade (тінь, множник)", Color) = (0.62, 0.72, 0.95, 1)
        _OutlineColor ("Outline color", Color) = (0.05, 0.2, 0.45, 1)
        _RimColor ("Foam rim color", Color) = (0.95, 0.99, 1, 1)
        _DeepFrom ("Deep band from (товщина)", Range(0.5, 6)) = 1.6
        _Outline ("Outline width (товщина)", Range(0, 0.5)) = 0.07
        _Rim ("Foam rim width (товщина)", Range(0, 1)) = 0.16
        _Opacity ("Opacity", Range(0, 1)) = 0.82
        _Height ("Raise height, м", Range(0, 0.1)) = 0.025
        _HeightReach ("Raise reach (товщина)", Range(0.1, 4)) = 1
        _GlintScale ("Glint scale, 1/м", Range(0.5, 10)) = 2.2
        _GlintSpeed ("Glint speed", Range(0, 2)) = 0.25
        _Glint ("Glint amount", Range(0, 1)) = 0.9
        _ElectricColor ("Electric color", Color) = (0.55, 0.85, 1, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "FluidWater"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "WaterCommon.hlsl"
            #include "FluidSurface.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _Threshold;
                half _Softness;
                half _EdgeNoise;
                half4 _ShallowColor;
                half4 _DeepColor;
                half4 _ShadeColor;
                half4 _OutlineColor;
                half4 _RimColor;
                half _DeepFrom;
                half _Outline;
                half _Rim;
                half _Opacity;
                half _Height;
                half _HeightReach;
                half _GlintScale;
                half _GlintSpeed;
                half _Glint;
                half4 _ElectricColor;
            CBUFFER_END

            FluidVaryings Vert(FluidAttributes input)
            {
                return FluidVertRaised(input, _Height, _Threshold, _HeightReach);
            }

            half4 Frag(FluidVaryings i) : SV_Target
            {
                float thickness = i.field.x;
                // Той самий шум краю, що й у FluidMask, — щоб контур і облямівка йшли за краєм.
                float noise = FireValueNoise(i.positionWS.xz * 7.0 + _Time.y * 0.15) * 0.6 + FireValueNoise(i.positionWS.xz * 19.0 - _Time.y * 0.1) * 0.4;
                float t = thickness + (noise - 0.5) * _EdgeNoise;
                half water = smoothstep(_Threshold - _Softness, _Threshold + _Softness, t);
                if (water <= 0.001h) discard;
                half electric = saturate(i.field.z);

                // Пласкі смуги: мілко / глибоко.
                half deep = step(_DeepFrom, t);
                half3 color = lerp(_ShallowColor.rgb, _DeepColor.rgb, deep);

                // Світло — дві смуги (світло / тінь) від сонця й нормалі «подушки».
                Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float3 n = normalize(i.normalWS);
                half lit = step(0.35h, saturate(dot(n, light.direction)) * light.shadowAttenuation);
                color *= lerp(_ShadeColor.rgb, half3(1, 1, 1), lit);
                color *= saturate(light.color * 0.6h + SampleSH(float3(0, 1, 0)) * 0.6h);

                // Крізь воду ледь видно підлогу.
                float2 screenUV = GetNormalizedScreenSpaceUV(i.positionCS);
                half3 floorColor = SampleSceneColor(screenUV);
                color = lerp(floorColor * color, color, _Opacity);

                // Мальовані відблиски: риски-«зайчики», що повільно пливуть (з порогу шуму — чіткі краї).
                float2 g = i.positionWS.xz * _GlintScale;
                float glint = FireValueNoise(float2(g.x * 2.2, g.y * 0.6) + float2(_Time.y * _GlintSpeed, 0.0));
                glint *= FireValueNoise(g * 1.3 - _Time.y * _GlintSpeed * 0.7);
                color = lerp(color, _RimColor.rgb, step(0.42, glint) * _Glint * (1.0h - deep * 0.3h));

                // Край: біла пінна облямівка, а по самому краю — темний контур.
                float edge = t - _Threshold;
                color = lerp(color, _RimColor.rgb, step(edge, _Outline + _Rim));
                color = lerp(color, _OutlineColor.rgb, step(edge, _Outline));

                if (electric > 0.001h)
                {
                    float te = _Time.y * 9.0;
                    float arcs = FireValueNoise(i.positionWS.xz * 4.0 + float2(te, -te * 0.7));
                    arcs = 1.0 - smoothstep(0.0, 0.04, abs(arcs - 0.5));
                    half flicker = 0.6h + 0.4h * FireValueNoise(float2(_Time.y * 12.0, 0.5));
                    color += _ElectricColor.rgb * electric * flicker * (0.25h + arcs * 1.6h);
                }

                color = MixFog(color, i.fog);
                return half4(color * water, water);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
