using UnityEngine;

namespace FireDemo.Core
{
    /// <summary>Тривалості станів ігрового циклу, секунди.</summary>
    [CreateAssetMenu(fileName = "GameLoopConfig", menuName = "FireDemo/Game Loop Config")]
    public sealed class GameLoopConfig : ScriptableObject
    {
        [Tooltip("Тривалість раунду, с.")]
        [Min(10f)] public float RoundDuration = 240f;

        [Tooltip("Скільки показувати результати перед поверненням у лобі, с.")]
        [Min(1f)] public float ResultsDuration = 10f;

        [Tooltip("Після поразки (не перемоги) раунд починається знову сам, а не зависає в лобі.")]
        public bool RestartAfterDefeat = true;
    }
}
