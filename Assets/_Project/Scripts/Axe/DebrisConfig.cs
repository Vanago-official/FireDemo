using UnityEngine;

namespace FireDemo.Axe
{
    /// <summary>Параметри фізичних уламків (дошки від дверей, шафок, ящиків).</summary>
    [CreateAssetMenu(fileName = "DebrisConfig", menuName = "FireDemo/Debris Config")]
    public sealed class DebrisConfig : ScriptableObject
    {
        [Tooltip("Найтонший бік уламка не товщий за це, м.")]
        [Min(0.01f)] public float MaxThickness = 0.08f;

        [Tooltip("Густина дерева, кг/м³: маса уламка = густина × об'єм.")]
        [Min(1f)] public float Density = 500f;

        [Min(0.05f)] public float MinMass = 0.4f;
        [Min(0.05f)] public float MaxMass = 8f;

        [Tooltip("Швидкість, з якою уламки відлітають у бік удару, м/с.")]
        [Min(0f)] public float LaunchSpeed = 2.5f;

        [Tooltip("Випадкова добавка до швидкості, м/с.")]
        [Min(0f)] public float RandomSpeed = 0.8f;

        [Tooltip("Випадкове обертання, рад/с.")]
        [Min(0f)] public float RandomSpin = 3f;

        [Header("Скло")]
        [Tooltip("Скільки великих шматків скла (мережевих, їх можна підняти) лишає розбита шибка.")]
        [Range(0, 6)] public int GlassShardCount = 3;
        [Tooltip("Товщина шматка скла, м (тонше — фізика провалює крізь підлогу).")]
        [Min(0.01f)] public float GlassThickness = 0.03f;
        [Tooltip("Частка смуги шибки, яку займає шматок (решта — дрібні локальні осколки).")]
        [Range(0.3f, 1f)] public float GlassShardFill = 0.75f;
        [Min(0.05f)] public float GlassShardMass = 1.2f;
        [Tooltip("Не більше стількох шматків скла за раунд: старіші зникають.")]
        [Min(0)] public int MaxGlassShards = 36;
    }
}
