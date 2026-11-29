using UnityEngine;

namespace FireDemo.Hose
{
    /// <summary>
    /// Смуга напору шланга (0..1). Росте, поки вода йде і ніхто не допомагає тримати;
    /// інакше спадає. Повна смуга — «шланг переміг»: гравця кидає, закрити наконечник не можна,
    /// доки напір не спаде до <c>releaseLevel</c> (гістерезис).
    /// </summary>
    public sealed class HosePressure
    {
        public float Value { get; private set; }
        public bool Overpowered { get; private set; }

        /// <summary>Крок симуляції. Повертає <see cref="Overpowered"/>.</summary>
        public bool Step(bool flowing, bool helped, float dt, float fillSeconds, float decaySeconds, float releaseLevel)
        {
            if (flowing && !helped) Value += dt / Mathf.Max(0.01f, fillSeconds);
            else Value -= dt / Mathf.Max(0.01f, decaySeconds);
            Value = Mathf.Clamp01(Value);

            if (Value >= 1f) Overpowered = true;
            else if (Value <= releaseLevel) Overpowered = false;
            return Overpowered;
        }

        public void Reset()
        {
            Value = 0f;
            Overpowered = false;
        }

        /// <summary>Повернути збережений напір (чекпойнт).</summary>
        public void Restore(float value, bool overpowered)
        {
            Value = Mathf.Clamp01(value);
            Overpowered = overpowered;
        }

        /// <summary>0..1 → байт для мережі.</summary>
        public static byte Encode(float value) => (byte)Mathf.RoundToInt(Mathf.Clamp01(value) * 255f);

        public static float Decode(byte value) => value / 255f;
    }
}
