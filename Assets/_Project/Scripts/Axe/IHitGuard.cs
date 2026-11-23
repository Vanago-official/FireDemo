using UnityEngine;

namespace FireDemo.Axe
{
    /// <summary>
    /// Умова, за якої <see cref="Breakable"/> на тому самому об'єкті приймає удар (напр. завал не рубається,
    /// поки ніхто не тримає балку). Викликається лише на сервері.
    /// </summary>
    public interface IHitGuard
    {
        /// <summary>[Server] true — удар зараховується; false — відскочив (лічильник ударів не росте).</summary>
        bool AllowHit(Vector3 push);
    }
}
