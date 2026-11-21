using System;
using UnityEngine;

namespace FireDemo.Core
{
    /// <summary>
    /// Тримає <see cref="GameSettings"/>, читає їх із PlayerPrefs на старті й застосовує:
    /// гучність, повний екран, VSync, тіні сонця, поле зору камери. Чутливість миші читає сам гравець.
    /// Лежить на одному GameObject з <see cref="GameContext"/>. Лише локально — нічого не синхронізує.
    /// </summary>
    public sealed class SettingsService : MonoBehaviour
    {
        [SerializeField] GameContext _context;
        [Tooltip("Сонце: тіні вмикаються/вимикаються налаштуванням.")]
        [SerializeField] Light _sun;

        readonly ISettingsStore _store = new PlayerPrefsSettingsStore();
        LightShadows _sunShadows = LightShadows.Soft;

        public GameSettings Settings { get; } = new();

        /// <summary>Налаштування змінились і застосовані.</summary>
        public event Action Changed;

        void Awake()
        {
            if (_sun != null && _sun.shadows != LightShadows.None) _sunShadows = _sun.shadows;
            Settings.Load(_store);
            Apply();
        }

        /// <summary>Застосувати поточні значення і зберегти їх.</summary>
        public void ApplyAndSave()
        {
            Apply();
            Settings.Save(_store);
        }

        void Apply()
        {
            AudioListener.volume = Settings.Volume;
            QualitySettings.vSyncCount = Settings.VSync ? 1 : 0;
            if (Screen.fullScreen != Settings.Fullscreen) Screen.fullScreen = Settings.Fullscreen;
            if (_sun != null) _sun.shadows = Settings.Shadows ? _sunShadows : LightShadows.None;
            var camera = _context != null ? _context.MainCamera : null;
            if (camera != null) camera.fieldOfView = Settings.Fov;
            Changed?.Invoke();
        }
    }
}
