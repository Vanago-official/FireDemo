using UnityEngine;

namespace FireDemo.Fire
{
    /// <summary>
    /// Територія, що може горіти: прямокутник на підлозі (позиція — центр на рівні підлоги, без повороту),
    /// який <see cref="FireSystem"/> ділить на клітинки. Зони накладаються в порядку масиву системи:
    /// пізніша перезаписує матеріал, а зона-виняток (<see cref="Exclude"/>) прибирає клітинки (сходи, шахти, отвори).
    /// </summary>
    public sealed class FireArea : MonoBehaviour
    {
        [Tooltip("Розмір по X і Z, м.")]
        [SerializeField] Vector2 _size = new(4f, 4f);

        [Tooltip("Матеріал підлоги. Порожньо разом з Exclude — зона прибирає клітинки.")]
        [SerializeField] FireMaterial _material;

        [Tooltip("Прибрати клітинки в цій зоні.")]
        [SerializeField] bool _exclude;

        [Tooltip("Висота над підлогою, де клітинка вважається зайнятою стіною (під стелею — лише стіни, не двері), м.")]
        [SerializeField, Min(0.2f)] float _solidCheckHeight = 2.5f;

        public Vector2 Size => _size;
        public FireMaterial Material => _material;
        public bool Exclude => _exclude || _material == null;
        public float SolidCheckHeight => _solidCheckHeight;

        public void Setup(Vector2 size, FireMaterial material, bool exclude, float solidCheckHeight)
        {
            _size = size;
            _material = material;
            _exclude = exclude;
            _solidCheckHeight = solidCheckHeight;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Exclude ? new Color(0.3f, 0.6f, 1f, 0.6f) : new Color(1f, 0.45f, 0.1f, 0.6f);
            Gizmos.DrawWireCube(transform.position + Vector3.up * 0.05f, new Vector3(_size.x, 0.1f, _size.y));
        }
    }
}
