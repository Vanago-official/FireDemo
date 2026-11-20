using UnityEngine;

namespace FireDemo.Player
{
    /// <summary>
    /// Компонент гравця, що обмежує, куди можна піти (наприклад, рукав шланга не пускає далі).
    /// <see cref="PlayerController"/> у власника пропускає зсув кадру через усі обмеження
    /// перед <c>CharacterController.Move</c>.
    /// </summary>
    public interface IMovementConstraint
    {
        /// <summary>Повертає дозволений зсув зі <paramref name="position"/> (світові координати).</summary>
        Vector3 Constrain(Vector3 position, Vector3 delta);
    }
}
