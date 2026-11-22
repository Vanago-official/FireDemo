// Мокра підлога під рідиною і слід, де вода протекла: темніша й ледь блискуча, висихає поступово.
// Той самий меш, що й FluidWater, але раніше в черзі (Transparent-10): вода лягає зверху,
// а мокрі смуги сусідніх калюж просто темнішають разом, без швів.
Shader "FireDemo/FluidWet"
{
    Properties
    {
        _Threshold ("Water threshold (товщина)", Range(0.05, 2)) = 0.45
        _WetFrom ("Wet from (частка порогу)", Range(0, 1)) = 0.25
        _Darken ("Darken", Range(0, 1)) = 0.38
        _Gloss ("Gloss (відбиття)", Range(0, 1)) = 0.25
        _Specular ("Sun specular", Range(0, 4)) = 0.8
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "FluidWet"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex FluidVert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile _ _REFLECTION_PROBE_BOX_PROJECTION
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "WaterCommon.hlsl"
            #include "FluidSurface.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _Threshold;
                half _WetFrom;
                half _Darken;
                half _Gloss;
                half _Specular;
            CBUFFER_END

            half4 Frag(FluidVaryings i) : SV_Target
            {
                // Нерівна межа мокрого: шум у світових координатах.
                float n = FireValueNoise(i.positionWS.xz * 9.0) * 0.5 + FireValueNoise(i.positionWS.xz * 23.0) * 0.5;
                float from = _Threshold * _WetFrom;
                half near = smoothstep(from, _Threshold, i.field.x + (n - 0.5) * _Threshold * 0.5);
                half trail = saturate(i.field.y) * smoothstep(0.2, 0.6, n + i.field.y * 0.6);
                half wet = max(near, trail);
                if (wet <= 0.001h) discard;

                float3 nrm = WaterRippleNormal(i.positionWS.xz * 2.0, 3.0, 0.0, 0.08);
                float3 v = GetWorldSpaceNormalizeViewDir(i.positionWS);
                float2 screenUV = GetNormalizedScreenSpaceUV(i.positionCS);
                half3 env = GlossyEnvironmentReflection(reflect(-v, nrm), i.positionWS, 0.25h, 1.0h, screenUV);
                half fresnel = WaterFresnel(saturate(dot(nrm, v)), 0.1h, 4.0h);
                half3 gloss = env * fresnel * _Gloss + WaterSunSpecular(nrm, v, i.positionWS, 0.8h, _Specular);

                half alpha = wet * _Darken;
                // Premultiplied: підлога темніє на alpha, блиск додається поверх.
                half3 color = MixFogColor(gloss * wet, half3(0, 0, 0), i.fog);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
