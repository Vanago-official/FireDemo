using UnityEngine;

namespace FireDemo.Extinguish
{
    /// <summary>Відро: набір води / піску і вихлюп дугою.</summary>
    [CreateAssetMenu(fileName = "BucketConfig", menuName = "FireDemo/Bucket Config")]
    public sealed class BucketConfig : ScriptableObject
    {
        [Header("Набір")]
        [Tooltip("Скільки тримати ЛКМ на джерелі, щоб набрати, с.")]
        [Min(0f)] public float FillTime = 0.5f;
        [Tooltip("З якої відстані можна набрати, м.")]
        [Min(0.5f)] public float Reach = 2.5f;

        [Header("Вихлюп")]
        [Tooltip("Швидкість уздовж прицілу, м/с.")]
        [Min(0.5f)] public float ThrowSpeed = 6f;
        [Tooltip("Додаткова швидкість угору, м/с (дуга).")]
        [Min(0f)] public float ThrowUp = 1.5f;
        [Min(0.1f)] public float Gravity = 9.81f;
        [Tooltip("Найдовший політ, с.")]
        [Min(0.1f)] public float MaxFlightTime = 1.5f;
        [Tooltip("Крок перевірки дуги променями, с.")]
        [Min(0.01f)] public float PathStep = 0.05f;

        [Header("Вода")]
        [Tooltip("Охолодження за один вихлюп (інтенсивність вогню 0..1).")]
        [Min(0f)] public float WaterCooling = 1.2f;
        [Min(0.1f)] public float WaterRadius = 1.5f;
        [Tooltip("Скільки води (умовні літри) падає в калюжу.")]
        [Min(0f)] public float WaterVolume = 2f;
        [Tooltip("Еквівалент секунд контакту зі струмом для шансу удару (шанс = шанс/с × це).")]
        [Min(0f)] public float ShockExposureSeconds = 1f;

        [Header("Пісок")]
        [Min(0f)] public float SandCooling = 0.7f;
        [Min(0.1f)] public float SandRadius = 1.3f;
    }
}
