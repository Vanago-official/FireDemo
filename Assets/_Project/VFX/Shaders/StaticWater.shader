// Відкрита вода сцени: ставок, колодязь, фонтан, вода у відрі. Уся поверхня — вода: брижі,
// заломлення (_CameraOpaqueTexture), відбиття довкілля за френелем, блік сонця.
// Під струмом (_Electric, ставить електрика) — блакитне сяйво й «блискавки».
Shader "FireDemo/StaticWater"
{
    Properties
    {
        _Tint ("Tint (rgb — колір глибини)", Color) = (0.55, 0.72, 0.82, 1)
        _Depth ("Depth tint strength", Range(0, 1)) = 0.45
        _RippleScale ("Ripple scale, 1/м", Range(0.5, 20)) = 5
        _RippleSpeed ("Ripple speed", Range(0, 4)) = 0.6
        _RippleStrength ("Ripple strength", Range(0, 1)) = 0.12
        _Refraction ("Refraction", Range(0, 0.1)) = 0.03
        _Reflectivity ("Reflectivity", Range(0, 1)) = 0.85
        _MinReflection ("Reflection from above", Range(0, 1)) = 0.32
        _Specular ("Sun specular", Range(0, 6)) = 3
        _ElectricColor ("Electric color", Color) = (0.55, 0.85, 1, 1)
        _Electric ("Electric 0..1", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "PuddleWater"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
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

            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                half _Depth;
                half _RippleScale;
                half _RippleSpeed;
                half _RippleStrength;
                half _Refraction;
                half _Reflectivity;
                half _MinReflection;
                half _Specular;
                half4 _ElectricColor;
                half _Electric;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 uv : TEXCOORD1;
                half fog : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = pos.positionCS;
                o.positionWS = pos.positionWS;
                o.uv = input.uv;
                o.fog = ComputeFogFactor(pos.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half water = 1.0h;
                half depth = 1.0h;

                // Під струмом брижить сильніше й швидше.
                half speed = _RippleSpeed * (1.0h + _Electric * 4.0h);
                half strength = _RippleStrength * (1.0h + _Electric * 1.5h);
                float3 n = WaterRippleNormal(i.positionWS.xz + 0.0, _RippleScale, speed, strength);
                float3 v = GetWorldSpaceNormalizeViewDir(i.positionWS);
                half nv = saturate(dot(n, v));

                float2 screenUV = GetNormalizedScreenSpaceUV(i.positionCS);
                half3 floorColor = SampleSceneColor(screenUV + n.xz * _Refraction * water);
                // Глибше — темніше й синіше; мокра підлога під водою теж темніша.
                half3 under = floorColor * lerp(half3(0.82, 0.84, 0.86), _Tint.rgb, depth * _Depth);

                float3 r = reflect(-v, n);
                half3 env = GlossyEnvironmentReflection(r, i.positionWS, 0.04h, 1.0h, screenUV);
                half fresnel = WaterFresnel(nv, _MinReflection, 4.0h) * _Reflectivity;

                half3 color = lerp(under, env, fresnel);
                color += WaterSunSpecular(n, v, i.positionWS, 0.95h, _Specular);

                if (_Electric > 0.001h)
                {
                    float t = _Time.y * 9.0;
                    float arcs = FireValueNoise(i.positionWS.xz * 4.0 + float2(t, -t * 0.7));
                    arcs = 1.0 - smoothstep(0.0, 0.04, abs(arcs - 0.5));
                    color += _ElectricColor.rgb * _Electric * (0.25h + arcs * 1.6h);
                }

                color = MixFog(color, i.fog);
                return half4(color * water, water);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
