using UnityEngine;

namespace FireDemo.Player
{
    /// <summary>
    /// Компонент гравця, що штовхає його силою (віддача шланга). <see cref="PlayerController"/> власника передає
    /// прискорення в окремий канал мотора з інерцією: ривок збиває з кроку, а тертя ніг його гасить.
    /// </summary>
    public interface IMovementPush
    {
        /// <summary>Горизонтальне прискорення у світових осях, м/с².</summary>
        Vector3 PushAcceleration { get; }
    }
}
