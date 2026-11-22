#ifndef FIREDEMO_WATER_COMMON_INCLUDED
#define FIREDEMO_WATER_COMMON_INCLUDED

// Спільне для шейдерів води (краплі, калюжі, мокрі плями): шум, брижі, френель, блік сонця.
// Без текстур: усе процедурне у світових координатах.

#include "FireNoise.hlsl"

// Висота брижів: дві октави шуму, що пливуть у різні боки.
float WaterRippleHeight(float2 p, float t)
{
    return FireValueNoise(p + float2(t * 0.9, t * 0.35)) * 0.6 + FireValueNoise(p * 1.9 - float2(t * 0.5, -t * 1.1)) * 0.4;
}

// Нормаль поверхні води з брижами (y — вгору). scale — частота брижів, 1/м; strength — нахил.
float3 WaterRippleNormal(float2 xz, float scale, float speed, float strength)
{
    float t = _Time.y * speed;
    float2 p = xz * scale;
    const float e = 0.15;
    float h = WaterRippleHeight(p, t);
    float hx = WaterRippleHeight(p + float2(e, 0), t);
    float hz = WaterRippleHeight(p + float2(0, e), t);
    return normalize(float3((h - hx) / e * strength, 1.0, (h - hz) / e * strength));
}

// Френель для води: мінімум — щоб відбиття було видно й згори (стилізовано, не фізично).
half WaterFresnel(half nv, half minimum, half power)
{
    return lerp(minimum, 1.0h, pow(1.0h - nv, power));
}

// Блік від сонця (з тінню — у приміщенні не світить).
half3 WaterSunSpecular(float3 n, float3 v, float3 positionWS, half smoothness, half intensity)
{
    Light sun = GetMainLight(TransformWorldToShadowCoord(positionWS));
    float3 h = normalize(sun.direction + v);
    half spec = pow(saturate(dot(n, h)), exp2(10.0h * smoothness + 1.0h));
    return sun.color * spec * intensity * sun.shadowAttenuation * saturate(dot(n, sun.direction) * 4.0h);
}

#endif
