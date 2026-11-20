using UnityEngine;

namespace FireDemo.Player
{
    /// <summary>
    /// Компонент гравця, що тягне тіло в нокдауні (шланг, що переміг, волочить гравця).
    /// <see cref="PlayerPhysicsBody"/> власника прикладає силу щокроку фізики.
    /// </summary>
    public interface IRagdollForce
    {
        /// <summary>Прискорення (м/с²) і точка прикладання у світі; false — сили немає.</summary>
        bool TryGetRagdollForce(out Vector3 acceleration, out Vector3 point);
    }
}
