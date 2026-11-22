// Марево над вогнем: частинка зсуває картинку сцени за собою (_CameraOpaqueTexture) шумом, що біжить угору.
// Потрібна Opaque Texture в URP-ассеті. Малюється перед полум'ям (черга Transparent−10), щоб не стирати його.
// Потоки вершин частинки: Position, Color, UV (xy), AgePercent (z), StableRandom.x (w).
Shader "FireDemo/FireHeatHaze"
{
    Properties
    {
        _Strength ("Strength (частка екрана)", Range(0, 0.05)) = 0.012
        _Scale ("Noise scale", Range(0.5, 8)) = 3
        _Speed ("Rise speed", Range(0, 4)) = 1.6
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" "PreviewType" = "Plane" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "HeatHaze"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "FireNoise.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _Strength;
                half _Scale;
                half _Speed;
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
                float4 screenPos : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.color = input.color;
                o.uvAgeRandom = input.uvAgeRandom;
                o.screenPos = ComputeScreenPos(o.positionCS);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 uv = i.uvAgeRandom.xy;
                float rnd = i.uvAgeRandom.w;
                float2 p = uv * 2.0 - 1.0;
                float mask = saturate(1.0 - dot(p, p));
                mask *= mask * i.color.a;

                float t = _Time.y * _Speed;
                float2 q = uv * _Scale + float2(rnd * 13.0, -t);
                float2 offset = float2(FireValueNoise(q), FireValueNoise(q + 17.3)) - 0.5;

                float2 screenUV = i.screenPos.xy / i.screenPos.w;
                screenUV += offset * _Strength * mask;
                half3 scene = SampleSceneColor(screenUV);
                return half4(scene, saturate(mask * 2.0));
            }
            ENDHLSL
        }
    }
}
