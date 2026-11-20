using UnityEngine;

namespace FireDemo.Water
{
    /// <summary>
    /// Велике статичне джерело води (кран, колодязь, ставок). Маркер на об'єкті сцени
    /// з колайдером: інструмент, що влучив прицілом у такий колайдер, може набрати воду.
    /// Калюжі від гравців джерелом не є. Відкрита вода (ставок, колодязь) проводить струм —
    /// як водойма-коло з центром у <see cref="Surface"/>.
    /// </summary>
    public sealed class WaterSource : MonoBehaviour
    {
        [Tooltip("Назва для логів і підказок: tap, well, pond.")]
        [SerializeField] string _displayName = "water";
        [Tooltip("Відкрита вода, що проводить струм (ставок, колодязь). Кран — ні.")]
        [SerializeField] bool _conductive;
        [Tooltip("Центр поверхні води відносно об'єкта.")]
        [SerializeField] Vector3 _surfaceOffset;
        [Tooltip("Радіус водойми для провідності, м.")]
        [SerializeField, Min(0.1f)] float _radius = 1f;
        [Tooltip("Різниця висот, за якої точка ще «у воді», м.")]
        [SerializeField, Min(0.05f)] float _heightTolerance = 0.4f;

        public string DisplayName => _displayName;
        public bool Conductive => _conductive;
        public Vector3 Surface => transform.position + _surfaceOffset;
        public float Radius => _radius;

        public WaterConduction.Body Body => new()
        {
            Position = Surface,
            Radius = _radius,
            HeightTolerance = _heightTolerance,
        };

        /// <summary>Джерело, якому належить колайдер (або null).</summary>
        public static WaterSource Of(Collider collider) =>
            collider != null ? collider.GetComponentInParent<WaterSource>() : null;
    }
}
