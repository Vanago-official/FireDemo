#ifndef FIREDEMO_FLUID_SURFACE_INCLUDED
#define FIREDEMO_FLUID_SURFACE_INCLUDED

// Спільне для шейдерів поверхні рідини (меш будує FluidSurfaceVfx з частинок):
// uv0.x — товщина води в частках спокійної калюжі (1 — звичайна калюжа, більше — глибше),
// uv0.y — «мокрість» підлоги (слід, де вода була), uv1.x — частка води під струмом.
// Нормаль вершини — схил поверхні (опуклий край калюжі — меніск).

struct FluidAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float2 uv0 : TEXCOORD0;
    float2 uv1 : TEXCOORD1;
};

struct FluidVaryings
{
    float4 positionCS : SV_POSITION;
    float3 positionWS : TEXCOORD0;
    float3 normalWS : TEXCOORD1;
    float3 field : TEXCOORD2; // x — товщина, y — мокрість, z — струм
    half fog : TEXCOORD3;
};

FluidVaryings FluidVert(FluidAttributes input)
{
    FluidVaryings o;
    VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
    o.positionCS = pos.positionCS;
    o.positionWS = pos.positionWS;
    o.normalWS = TransformObjectToWorldNormal(input.normalOS);
    o.field = float3(input.uv0.x, input.uv0.y, input.uv1.x);
    o.fog = ComputeFogFactor(pos.positionCS.z);
    return o;
}

// Те саме, але вода піднята над підлогою за товщиною: мультяшна калюжа — опукла «подушка»,
// піна — горб. Висота росте від половини порогу до порогу + reach і далі не більшає.
FluidVaryings FluidVertRaised(FluidAttributes input, half height, half threshold, half reach)
{
    float lift = height * smoothstep(threshold * 0.5, threshold + reach, input.uv0.x);
    input.positionOS.y += lift;
    return FluidVert(input);
}

// Де вода: поріг товщини, край ламається дрібним шумом (не «рівно по сітці»), трохи тремтить.
half FluidMask(float thickness, float3 positionWS, half threshold, half softness, half edgeNoise)
{
    float n = FireValueNoise(positionWS.xz * 7.0 + _Time.y * 0.15) * 0.6 + FireValueNoise(positionWS.xz * 19.0 - _Time.y * 0.1) * 0.4;
    float t = thickness + (n - 0.5) * edgeNoise;
    return smoothstep(threshold - softness, threshold + softness, t);
}

#endif
