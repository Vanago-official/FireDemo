#ifndef FIREDEMO_FIRE_NOISE_INCLUDED
#define FIREDEMO_FIRE_NOISE_INCLUDED

// Процедурний шум для шейдерів вогню: без текстур, дешевий (value noise + 2–3 октави).

float FireHash(float2 p)
{
    p = frac(p * float2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return frac(p.x * p.y);
}

float FireValueNoise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    float2 u = f * f * (3.0 - 2.0 * f);
    float a = FireHash(i);
    float b = FireHash(i + float2(1, 0));
    float c = FireHash(i + float2(0, 1));
    float d = FireHash(i + float2(1, 1));
    return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
}

float FireFbm2(float2 p)
{
    return FireValueNoise(p) * 0.65 + FireValueNoise(p * 2.13 + 7.1) * 0.35;
}

float FireFbm3(float2 p)
{
    return FireValueNoise(p) * 0.55 + FireValueNoise(p * 2.07 + 3.3) * 0.3 + FireValueNoise(p * 4.21 + 9.7) * 0.15;
}

#endif
