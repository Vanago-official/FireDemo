using FireDemo.Interaction;
using UnityEngine;

namespace FireDemo.Extinguish
{
    /// <summary>
    /// Пісочниця: маркер на статичному об'єкті сцени з колайдером. Відро, що влучило прицілом
    /// у такий колайдер, набирає пісок одним кліком. Під прицілом обводиться контуром.
    /// </summary>
    public sealed class SandSource : MonoBehaviour, IOutlineTarget
    {
        /// <summary>Пісочниця, якій належить колайдер (або null).</summary>
        public static SandSource Of(Collider collider) =>
            collider != null ? collider.GetComponentInParent<SandSource>() : null;

        public bool OutlineEnabled => isActiveAndEnabled;
    }
}
