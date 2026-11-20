using UnityEngine;

namespace FireDemo.Interaction
{
    /// <summary>
    /// Компонент предмета, якому треба знати, що його відпустили з рук (скинули чи кинули).
    /// <see cref="PickupItem"/> викликає його на сервері після того, як задав швидкість тіла.
    /// </summary>
    public interface IReleaseHandler
    {
        /// <summary>[Server] Предмет відпущено з початковою швидкістю <paramref name="velocity"/>.</summary>
        void OnReleased(Vector3 velocity);
    }
}
