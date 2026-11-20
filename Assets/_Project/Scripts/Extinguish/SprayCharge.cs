using UnityEngine;

namespace FireDemo.Extinguish
{
    /// <summary>
    /// Чиста логіка заряду спрею: витрата, набір, випадкова ємність, стиснення в байт для мережі.
    /// Заряд — секунди безперервного розпилення.
    /// </summary>
    public sealed class SprayCharge
    {
        public float Capacity { get; }
        public float Amount { get; private set; }
        public float Fraction => Capacity > 0f ? Amount / Capacity : 0f;
        public bool IsEmpty => Amount <= 0f;
        public bool IsFull => Amount >= Capacity;

        public SprayCharge(float capacity, bool full = true)
        {
            Capacity = Mathf.Max(0f, capacity);
            Amount = full ? Capacity : 0f;
        }

        /// <summary>Витратити до <paramref name="seconds"/>; повертає, скільки реально витрачено.</summary>
        public float Consume(float seconds)
        {
            if (seconds <= 0f) return 0f;
            float used = Mathf.Min(seconds, Amount);
            Amount -= used;
            return used;
        }

        /// <summary>Додати заряд, не більше ємності.</summary>
        public void Refill(float seconds)
        {
            if (seconds <= 0f) return;
            Amount = Mathf.Min(Capacity, Amount + seconds);
        }

        /// <summary>Ємність з розкидом: <paramref name="random01"/> 0 → −spread, 1 → +spread.</summary>
        public static float RollCapacity(float baseCapacity, float spread, float random01)
        {
            float k = 1f + Mathf.Clamp01(spread) * (Mathf.Clamp01(random01) * 2f - 1f);
            return Mathf.Max(0.1f, baseCapacity * k);
        }

        /// <summary>Частка 0..1 → байт. Ненульовий заряд ніколи не стає 0 (щоб не показати «порожньо»).</summary>
        public static byte Encode(float fraction)
        {
            if (fraction <= 0f) return 0;
            return (byte)Mathf.Clamp(Mathf.RoundToInt(fraction * 255f), 1, 255);
        }

        public static float Decode(byte value) => value / 255f;
    }
}
