using System;
using UnityEngine;

namespace FireDemo.Core
{
    /// <summary>
    /// Тримає <see cref="GameSettings"/>, читає їх із PlayerPrefs на старті й застосовує:
    /// гучність, повний екран, поле зору камери. Чутливість миші читає сам гравець; графіку застосовує
    /// <c>GraphicsApplier</c> за подією <see cref="Changed"/>.
    /// Лежить на одному GameObject з <see cref="GameContext"/>. Лише локально — нічого не синхронізує.
    /// </summary>
    public sealed class SettingsService : MonoBehaviour
    {
        [SerializeField] GameContext _context;

        readonly ISettingsStore _store = new PlayerPrefsSettingsStore();

        public GameSettings Settings { get; } = new();

        /// <summary>Налаштування змінились і застосовані.</summary>
        public event Action Changed;

        void Awake()
        {
            Settings.Load(_store);
            Apply();
        }

        /// <summary>Застосувати поточні значення і зберегти їх.</summary>
        public void ApplyAndSave()
        {
            Apply();
            Settings.Save(_store);
        }

        /// <summary>Застосувати поточні значення без збереження (напр. бенчмарк пробує пресети).</summary>
        public void Apply()
        {
            AudioListener.volume = Settings.Volume;
            if (Screen.fullScreen != Settings.Fullscreen) Screen.fullScreen = Settings.Fullscreen;
            var camera = _context != null ? _context.MainCamera : null;
            if (camera != null) camera.fieldOfView = Settings.Fov;
            Changed?.Invoke();
        }
    }
}
