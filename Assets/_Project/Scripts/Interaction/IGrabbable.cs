using UnityEngine;

namespace FireDemo.Interaction
{
    /// <summary>
    /// Те, що можна схопити ЛКМ з порожніми руками і тягати за прицілом: фізичні тіла (<see cref="CarryableBody"/>),
    /// двері й дверцята (<see cref="Openable"/>). Реалізує <c>NetworkBehaviour</c>. Усі методи, крім властивостей, — [Server].
    /// </summary>
    public interface IGrabbable
    {
        /// <summary>Назва для підказки: crate, door…</summary>
        string DisplayName { get; }

        bool IsSpawned { get; }

        /// <summary>Цей гравець може схопити (ніхто інший не тримає).</summary>
        bool CanGrab(ulong clientId);

        /// <summary>[Server] Схопити в точці, куди дивиться приціл.</summary>
        bool TryBeginGrab(ulong clientId, Vector3 aimOrigin, Vector3 aimDirection);

        /// <summary>[Server] Новий приціл від того, хто тримає.</summary>
        void UpdateAim(ulong clientId, Vector3 aimOrigin, Vector3 aimDirection);

        /// <summary>[Server] Відпустити (лише той, хто тримає).</summary>
        void EndGrab(ulong clientId);

        /// <summary>[Server] Кинути (Q з утриманням): відпустити з поштовхом. Швидкість — для тіла масою <see cref="Mass"/>.</summary>
        void Throw(ulong clientId, Vector3 velocity);

        /// <summary>Маса для розрахунку кидка, кг.</summary>
        float Mass { get; }

        /// <summary>[Server] Відпустити незалежно від того, хто тримає.</summary>
        void ForceRelease();
    }
}
