using UnityEngine;

namespace FireDemo.Interaction
{
    /// <summary>Спільні налаштування дверей, вікон і шафок.</summary>
    [CreateAssetMenu(fileName = "OpenableConfig", menuName = "FireDemo/Openable Config")]
    public sealed class OpenableConfig : ScriptableObject
    {
        [Tooltip("Швидкість відчинення, градусів/с.")]
        [Min(1f)] public float OpenSpeed = 240f;
    }
}
