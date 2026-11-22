// Піна на підлозі (пінний вогнегасник) — та сама поверхня з частинок, що й вода (FluidSurfaceVfx),
// але мультяшна піна: біла пухка «хмарка», піднята горбом за товщиною (з грудками шуму), пласкі
// смуги світла й тіні, бульбашки-кружечки, сірувато-синій контур по краю. Непрозора, без заломлення.
Shader "FireDemo/FluidFoam"
{
    Properties
    {
        _Threshold ("Foam threshold (товщина)", Range(0.05, 2)) = 0.45
        _Softness ("Edge softness", Range(0.002, 0.2)) = 0.02
        _EdgeNoise ("Edge noise (пухкий край)", Range(0, 1)) = 0.55
        _FoamColor ("Foam color", Color) = (0.97, 0.98, 1, 1)
        _ShadeColor ("Shade color", Color) = (0.74, 0.82, 0.93, 1)
        _OutlineColor ("Outline color", Color) = (0.38, 0.48, 0.62, 1)
        _BubbleColor ("Bubble ring color", Color) = (0.8, 0.87, 0.96, 1)
        _Outline ("Outline width (товщина)", Range(0, 0.5)) = 0.08
        _Height ("Heap height, м", Range(0, 0.5)) = 0.14
        _HeightReach ("Heap reach (товщина)", Range(0.1, 6)) = 1.2
        _Lumps ("Lumps (грудки), м", Range(0, 0.2)) = 0.05
        _BubbleScale ("Bubble scale, 1/м", Range(2, 40)) = 14
        _Bubbles ("Bubbles amount", Range(0, 1)) = 0.8
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "FluidFoam"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "WaterCommon.hlsl"
            #include "FluidSurface.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _Threshold;
                half _Softness;
                half _EdgeNoise;
                half4 _FoamColor;
                half4 _ShadeColor;
                half4 _OutlineColor;
                half4 _BubbleColor;
                half _Outline;
                half _Height;
                half _HeightReach;
                half _Lumps;
                half _BubbleScale;
                half _Bubbles;
            CBUFFER_END

            // Горб за товщиною + грудки шуму (повільно «дихають»).
            FluidVaryings Vert(FluidAttributes input)
            {
                float3 world = TransformObjectToWorld(input.positionOS.xyz);
                float body = smoothstep(_Threshold * 0.5, _Threshold + _HeightReach, input.uv0.x);
                float lumps = FireValueNoise(world.xz * 6.0 + _Time.y * 0.05) - 0.5;
                FluidVaryings o = FluidVertRaised(input, _Height, _Threshold, _HeightReach);
                o.positionWS.y += lumps * _Lumps * body;
                o.positionCS = TransformWorldToHClip(o.positionWS);
                return o;
            }

            // Бульбашки: найближча точка в комірці (Вороного) → кільце навколо неї.
            half BubbleRing(float2 p)
            {
                float2 cell = floor(p);
                float best = 10.0;
                for (int y = -1; y <= 1; y++)
                for (int x = -1; x <= 1; x++)
                {
                    float2 c = cell + float2(x, y);
                    float h = FireValueNoise(c * 1.37 + 0.5);
                    float2 centre = c + float2(FireValueNoise(c + 3.1), FireValueNoise(c - 7.7));
                    float d = length(p - centre);
                    float r = 0.12 + h * 0.25;
                    best = min(best, abs(d - r));
                }
                return 1.0h - step(0.035, best);
            }

            half4 Frag(FluidVaryings i) : SV_Target
            {
                float thickness = i.field.x;
                float noise = FireValueNoise(i.positionWS.xz * 9.0) * 0.6 + FireValueNoise(i.positionWS.xz * 23.0) * 0.4;
                float t = thickness + (noise - 0.5) * _EdgeNoise;
                half foam = smoothstep(_Threshold - _Softness, _Threshold + _Softness, t);
                if (foam <= 0.001h) discard;

                // Нормаль: схил горба + грудки; світло — дві смуги.
                float3 n = normalize(i.normalWS + float3(noise - 0.5, 0, FireValueNoise(i.positionWS.zx * 9.0) - 0.5) * 0.8);
                Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half lit = step(0.4h, saturate(dot(n, light.direction)) * light.shadowAttenuation);
                half3 color = lerp(_ShadeColor.rgb, _FoamColor.rgb, lit);
                color *= saturate(light.color * 0.55h + SampleSH(float3(0, 1, 0)) * 0.7h);

                color = lerp(color, _BubbleColor.rgb * color, BubbleRing(i.positionWS.xz * _BubbleScale) * _Bubbles);

                float edge = t - _Threshold;
                color = lerp(color, _OutlineColor.rgb, step(edge, _Outline));

                color = MixFog(color, i.fog);
                return half4(color * foam, foam);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
