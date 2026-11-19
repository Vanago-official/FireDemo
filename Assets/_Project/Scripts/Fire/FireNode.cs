using UnityEngine;

namespace FireDemo.Fire
{
    /// <summary>
    /// Точка, яка може горіти. Лише маркер у сцені: стан вузла живе у <see cref="FireSystem"/>
    /// (індекс вузла = позиція в його масиві, однакова на всіх машинах, бо сцена однакова).
    /// </summary>
    public sealed class FireNode : MonoBehaviour
    {
        [Tooltip("Множник палива: скільки довше за базовий вузол горить ця точка.")]
        [SerializeField, Min(0f)] float _fuelScale = 1f;

        public float FuelScale => _fuelScale;

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.45f, 0.1f, 0.8f);
            Gizmos.DrawWireSphere(transform.position, 0.15f);
        }
    }
}
