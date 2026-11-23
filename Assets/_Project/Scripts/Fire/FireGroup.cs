using UnityEngine;

namespace FireDemo.Fire
{
    /// <summary>
    /// Маркер групи вогню в рівні (<c>Level/FireGroups/&lt;name&gt;</c>): прямокутник з дітей <c>Min</c> / <c>Max</c>.
    /// Вузли вогню всередині (клітинки підлоги й сталі предмети) горять разом — див. <see cref="FireGroupSystem"/>.
    /// Назва «F{n}_…» — група поверху n (для <see cref="FireGroupSystem.ExtinguishFloor"/>); «Alley_Blue…» — електричний вогонь.
    /// </summary>
    public sealed class FireGroup : MonoBehaviour
    {
        [Tooltip("Поверх групи (−1 — з назви «F{n}_…»).")]
        [SerializeField] int _floor = -1;
        [Tooltip("Електричний (синій) вогонь, поки не вимкнуть струм (за замовчуванням — з назви «Alley_Blue…»).")]
        [SerializeField] bool _electric;
        [Tooltip("Наскільки нижче за нижчий кут ще беремо вузли, м.")]
        [SerializeField, Min(0f)] float _below = 0.5f;
        [Tooltip("Наскільки вище за вищий кут ще беремо вузли, м (клітинки поверху вище — на 3.6 м, не дотягнутися).")]
        [SerializeField, Min(0f)] float _above = 1.8f;

        public string GroupName => name;
        public int Floor => _floor >= 0 ? _floor : FireGroupTracker.FloorFromName(name);
        public bool Electric => _electric || FireGroupTracker.IsElectricName(name);

        /// <summary>Світовий AABB групи (з дітей Min/Max; без них — 2×2 м навколо маркера).</summary>
        public Bounds WorldBounds()
        {
            var min = transform.Find("Min");
            var max = transform.Find("Max");
            Vector3 a, b;
            if (min != null && max != null)
            {
                a = min.position;
                b = max.position;
            }
            else
            {
                a = transform.position - new Vector3(1f, 0f, 1f);
                b = transform.position + new Vector3(1f, 0f, 1f);
            }
            var lo = Vector3.Min(a, b) - Vector3.up * _below;
            var hi = Vector3.Max(a, b) + Vector3.up * _above;
            var bounds = new Bounds();
            bounds.SetMinMax(lo, hi);
            return bounds;
        }

        void OnDrawGizmosSelected()
        {
            var b = WorldBounds();
            Gizmos.color = Electric ? new Color(0.3f, 0.6f, 1f, 0.6f) : new Color(1f, 0.4f, 0.1f, 0.6f);
            Gizmos.DrawWireCube(b.center, b.size);
        }
    }
}
