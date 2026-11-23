// Контур навколо меша (inverted hull): задні грані, роздуті вздовж нормалі в екранному просторі —
// товщина в пікселях однакова на будь-якій відстані. Нормалі краще згладжені (див. OutlineDrawer), інакше на
// гострих кутах low-poly мешів контур рветься. Малюється Graphics.RenderMesh поверх звичайного меша.
Shader "FireDemo/Outline"
{
    Properties
    {
        _Color ("Color", Color) = (1, 0.92, 0.6, 1)
        _Width ("Width (px)", Range(0, 16)) = 4
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Width;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                float4 pos = TransformObjectToHClip(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                float2 normalCS = mul((float3x3)UNITY_MATRIX_VP, normalWS).xy;
                float len = length(normalCS);
                if (len > 1e-5)
                    pos.xy += normalCS / len * (_Width * 2.0 / _ScreenParams.xy) * pos.w;
                o.positionCS = pos;
                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                return _Color;
            }
            ENDHLSL
        }
    }
}
