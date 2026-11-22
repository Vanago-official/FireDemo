using UnityEngine;

namespace FireDemo.Core
{
    /// <summary>Сховище налаштувань (у грі — PlayerPrefs, у тестах — словник).</summary>
    public interface ISettingsStore
    {
        bool HasKey(string key);
        float GetFloat(string key);
        void SetFloat(string key, float value);
        void Flush();
    }

    /// <summary>
    /// Налаштування гравця: чутливість миші, поле зору, гучність, екран, тіні, VSync, скільки води на карті.
    /// Чиста логіка: межі, значення за замовчуванням, читання й запис через <see cref="ISettingsStore"/>.
    /// Застосовує їх <see cref="SettingsService"/>.
    /// </summary>
    public sealed class GameSettings
    {
        public const float MinSensitivity = 0.2f, MaxSensitivity = 3f, DefaultSensitivity = 1f;
        public const float MinFov = 50f, MaxFov = 100f, DefaultFov = 60f;
        public const float DefaultVolume = 0.8f;
        /// <summary>Вода на карті, л: межі повзунка (діє у хоста — воду рахує сервер).</summary>
        public const float MinWater = 20f, MaxWater = 300f, DefaultWater = 150f;

        const string Prefix = "settings.";
        const string SensitivityKey = Prefix + "sensitivity";
        const string FovKey = Prefix + "fov";
        const string VolumeKey = Prefix + "volume";
        const string FullscreenKey = Prefix + "fullscreen";
        const string ShadowsKey = Prefix + "shadows";
        const string VSyncKey = Prefix + "vsync";
        const string WaterKey = Prefix + "maxwater";

        float _sensitivity = DefaultSensitivity;
        float _fov = DefaultFov;
        float _volume = DefaultVolume;
        float _water = DefaultWater;

        /// <summary>Множник до чутливості миші з конфігу гравця.</summary>
        public float Sensitivity
        {
            get => _sensitivity;
            set => _sensitivity = Mathf.Clamp(value, MinSensitivity, MaxSensitivity);
        }

        /// <summary>Вертикальне поле зору камери, градуси.</summary>
        public float Fov
        {
            get => _fov;
            set => _fov = Mathf.Clamp(value, MinFov, MaxFov);
        }

        /// <summary>Загальна гучність 0..1.</summary>
        public float Volume
        {
            get => _volume;
            set => _volume = Mathf.Clamp01(value);
        }

        /// <summary>
        /// Найбільше води на карті, л (окремо для води й піни). Менше — менше частинок рідини рахує сервер:
        /// понад ліміт нова вода доливається в наявні калюжі.
        /// </summary>
        public float WaterLimit
        {
            get => _water;
            set => _water = Mathf.Clamp(value, MinWater, MaxWater);
        }

        public bool Fullscreen { get; set; } = true;
        public bool Shadows { get; set; } = true;
        public bool VSync { get; set; } = true;

        /// <summary>Читає збережені значення; відсутні лишаються за замовчуванням, зіпсовані — обмежуються.</summary>
        public void Load(ISettingsStore store)
        {
            if (store.HasKey(SensitivityKey)) Sensitivity = Sanitize(store.GetFloat(SensitivityKey), DefaultSensitivity);
            if (store.HasKey(FovKey)) Fov = Sanitize(store.GetFloat(FovKey), DefaultFov);
            if (store.HasKey(VolumeKey)) Volume = Sanitize(store.GetFloat(VolumeKey), DefaultVolume);
            if (store.HasKey(FullscreenKey)) Fullscreen = store.GetFloat(FullscreenKey) > 0.5f;
            if (store.HasKey(ShadowsKey)) Shadows = store.GetFloat(ShadowsKey) > 0.5f;
            if (store.HasKey(VSyncKey)) VSync = store.GetFloat(VSyncKey) > 0.5f;
            if (store.HasKey(WaterKey)) WaterLimit = Sanitize(store.GetFloat(WaterKey), DefaultWater);
        }

        public void Save(ISettingsStore store)
        {
            store.SetFloat(SensitivityKey, Sensitivity);
            store.SetFloat(FovKey, Fov);
            store.SetFloat(VolumeKey, Volume);
            store.SetFloat(FullscreenKey, Fullscreen ? 1f : 0f);
            store.SetFloat(ShadowsKey, Shadows ? 1f : 0f);
            store.SetFloat(VSyncKey, VSync ? 1f : 0f);
            store.SetFloat(WaterKey, WaterLimit);
            store.Flush();
        }

        static float Sanitize(float value, float fallback) => float.IsNaN(value) || float.IsInfinity(value) ? fallback : value;
    }

    /// <summary>Сховище налаштувань у PlayerPrefs.</summary>
    public sealed class PlayerPrefsSettingsStore : ISettingsStore
    {
        public bool HasKey(string key) => PlayerPrefs.HasKey(key);
        public float GetFloat(string key) => PlayerPrefs.GetFloat(key);
        public void SetFloat(string key, float value) => PlayerPrefs.SetFloat(key, value);
        public void Flush() => PlayerPrefs.Save();
    }
}
