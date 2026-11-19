using UnityEngine;

namespace FireDemo.Net
{
    /// <summary>
    /// Налаштування LAN-сесії: порт, ліміт гравців, адреса за замовчуванням.
    /// </summary>
    [CreateAssetMenu(fileName = "LanConfig", menuName = "FireDemo/LAN Config")]
    public sealed class LanConfig : ScriptableObject
    {
        [Tooltip("UDP-порт, на якому хост приймає підключення.")]
        public ushort Port = 7777;

        [Tooltip("Максимум гравців разом із хостом.")]
        [Min(1)] public int MaxPlayers = 4;

        [Tooltip("IP, який підставляється в поле підключення за замовчуванням.")]
        public string DefaultAddress = "127.0.0.1";

        [Tooltip("Адреса, яку слухає хост. 0.0.0.0 — усі мережеві інтерфейси.")]
        public string ListenAddress = "0.0.0.0";
    }
}
