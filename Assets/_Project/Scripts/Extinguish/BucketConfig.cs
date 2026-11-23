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

        [Header("Анімація (лише візуал)")]
        [Tooltip("Вихлюп: замах, перекидання, повернення, с. Вода вилітає на BucketRules.SplashMoment цього часу.")]
        [Min(0.1f)] public float SplashAnimDuration = 0.6f;
        [Tooltip("Зачерпування (щойно набрали), с.")]
        [Min(0.1f)] public float ScoopAnimDuration = 0.55f;
        [Tooltip("Хлюпання повного відра: жорсткість пружини, 1/с².")]
        [Min(1f)] public float SloshStiffness = 60f;
        [Tooltip("Загасання хлюпання, 1/с.")]
        [Min(0f)] public float SloshDamping = 5f;
        [Tooltip("Нахил на 1 м/с² прискорення того, хто несе, градуси.")]
        [Min(0f)] public float SloshResponse = 2.2f;
        [Tooltip("Найбільший нахил від хлюпання, градуси.")]
        [Range(0f, 60f)] public float SloshMaxAngle = 22f;
        [Tooltip("Важке погойдування повного відра в руках, градуси.")]
        [Min(0f)] public float HeavySway = 3f;
    }
}
