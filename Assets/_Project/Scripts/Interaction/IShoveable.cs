using UnityEngine;

namespace FireDemo.Interaction
{
    /// <summary>
    /// Те, що реагує на поштовх тілом гравця по-своєму (стулки, інші гравці). Звичайні динамічні тіла
    /// без цього інтерфейсу штовхаються через <c>Rigidbody</c>. Реалізує <c>NetworkBehaviour</c>.
    /// </summary>
    public interface IShoveable
    {
        /// <summary>Маса для розрахунку поштовху, кг.</summary>
        float Mass { get; }

        /// <summary>
        /// [Server] Гравець <paramref name="byClient"/> штовхнув імпульсом <paramref name="impulse"/> (Н·с)
        /// у точці <paramref name="point"/>; <paramref name="pusherVelocity"/> — його фактична швидкість.
        /// </summary>
        void Shove(ulong byClient, Vector3 impulse, Vector3 point, Vector3 pusherVelocity);
    }
}
