using UnityEngine;

namespace FireDemo.Fire
{
    /// <summary>
    /// Як горить поверхня чи предмет: паливо, поріг займання, сила полум'я. Один пресет — для підлоги
    /// (<see cref="FireArea"/>) і для предметів. Паливо 0 — не горить (плитка, бетон, метал).
    /// </summary>
    [CreateAssetMenu(fileName = "FireMaterial", menuName = "FireDemo/Fire Material")]
    public sealed class FireMaterial : ScriptableObject
    {
        [Header("Горіння (сервер)")]
        [Tooltip("Скільки секунд горить клітинка на повній інтенсивності. 0 — не горить.")]
        [Min(0f)] public float Fuel = 40f;

        [Tooltip("Скільки тепла треба, щоб зайнялося. Килим — менше, дерево — більше.")]
        [Min(0.05f)] public float IgnitionHeat = 1f;

        [Tooltip("Наскільки за секунду росте інтенсивність після займання.")]
        [Min(0f)] public float Growth = 0.1f;

        [Tooltip("Множник тепла, яке вогонь цього матеріалу віддає сусідам.")]
        [Min(0f)] public float HeatOutput = 1f;

        [Header("Візуал (локально)")]
        [Tooltip("Множник висоти полум'я.")]
        [Min(0.1f)] public float FlameHeight = 1f;

        [Tooltip("Скільки диму (множник).")]
        [Min(0f)] public float Smoke = 1f;

        public bool Flammable => Fuel > 0f;
    }
}
