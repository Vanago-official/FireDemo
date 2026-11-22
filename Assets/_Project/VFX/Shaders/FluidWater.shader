// Вода на підлозі — поверхня, зібрана з частинок рідини (меш від FluidSurfaceVfx). Де товщина
// вища за поріг — вода: калюжі, що зблизились, зливаються в одну пляму без швів, бо поріг береться
// від спільної товщини. Підлога під водою заломлюється брижами (_CameraOpaqueTexture), зверху —
// відбиття довкілля за френелем, блік сонця, світла лінія по краю (меніск). Глибше — темніше й синіше.
// Під струмом — блакитне сяйво й «блискавки».
Shader "FireDemo/FluidWater"
{
    Properties
    {
        _Threshold ("Water threshold (товщина)", Range(0.05, 2)) = 0.45
        _Softness ("Edge softness", Range(0.005, 0.5)) = 0.06
        _EdgeNoise ("Edge noise", Range(0, 1)) = 0.25
        _Tint ("Tint (rgb — колір глибини)", Color) = (0.5, 0.68, 0.8, 1)
        _Depth ("Depth tint strength", Range(0, 1)) = 0.5
        _DepthReach ("Depth reach (товщина)", Range(0.1, 10)) = 3
        _RippleScale ("Ripple scale, 1/м", Range(0.5, 20)) = 5
        _RippleSpeed ("Ripple speed", Range(0, 4)) = 0.6
        _RippleStrength ("Ripple strength", Range(0, 1)) = 0.1
        _Meniscus ("Edge bulge (вплив нормалі меша)", Range(0, 2)) = 1
        _Refraction ("Refraction", Range(0, 0.1)) = 0.03
        _Reflectivity ("Reflectivity", Range(0, 1)) = 0.85
        _MinReflection ("Reflection from above", Range(0, 1)) = 0.32
        _Specular ("Sun specular", Range(0, 6)) = 3
        _EdgeLight ("Edge highlight", Range(0, 1)) = 0.12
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
            #pragma vertex FluidVert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile _ _REFLECTION_PROBE_BOX_PROJECTION
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "WaterCommon.hlsl"
            #include "FluidSurface.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _Threshold;
                half _Softness;
                half _EdgeNoise;
                half4 _Tint;
                half _Depth;
                half _DepthReach;
                half _RippleScale;
                half _RippleSpeed;
                half _RippleStrength;
                half _Meniscus;
                half _Refraction;
                half _Reflectivity;
                half _MinReflection;
                half _Specular;
                half _EdgeLight;
                half4 _ElectricColor;
            CBUFFER_END

            half4 Frag(FluidVaryings i) : SV_Target
            {
                float thickness = i.field.x;
                half water = FluidMask(thickness, i.positionWS, _Threshold, _Softness, _EdgeNoise);
                if (water <= 0.001h) discard;
                half depth = saturate((thickness - _Threshold) / _DepthReach);
                half electric = saturate(i.field.z);

                // Брижі + опуклий край (нормаль меша від схилу товщини); під струмом брижить сильніше.
                half speed = _RippleSpeed * (1.0h + electric * 4.0h);
                half strength = _RippleStrength * (1.0h + electric * 1.5h);
                float3 ripple = WaterRippleNormal(i.positionWS.xz, _RippleScale, speed, strength);
                float3 bulge = normalize(i.normalWS);
                float3 n = normalize(float3(ripple.x + bulge.x * _Meniscus, 1.0, ripple.z + bulge.z * _Meniscus));
                float3 v = GetWorldSpaceNormalizeViewDir(i.positionWS);
                half nv = saturate(dot(n, v));

                float2 screenUV = GetNormalizedScreenSpaceUV(i.positionCS);
                half3 floorColor = SampleSceneColor(screenUV + n.xz * _Refraction * water);
                half3 under = floorColor * lerp(half3(0.8, 0.82, 0.85), _Tint.rgb, depth * _Depth);

                half3 env = GlossyEnvironmentReflection(reflect(-v, n), i.positionWS, 0.04h, 1.0h, screenUV);
                half fresnel = WaterFresnel(nv, _MinReflection, 4.0h) * _Reflectivity;

                half3 color = lerp(under, env, fresnel);
                color += WaterSunSpecular(n, v, i.positionWS, 0.95h, _Specular);
                // Світла лінія по краю — так око бачить межу води.
                half edge = water * (1.0h - smoothstep(_Threshold, _Threshold + _Softness * 4.0h, thickness));
                color += edge * _EdgeLight * (0.3h + Luminance(SampleSH(float3(0, 1, 0))));

                if (electric > 0.001h)
                {
                    float t = _Time.y * 9.0;
                    float arcs = FireValueNoise(i.positionWS.xz * 4.0 + float2(t, -t * 0.7));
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
