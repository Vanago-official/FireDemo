using FireDemo.Core;
using UnityEngine;
using UnityEngine.UI;

namespace FireDemo.UI
{
    /// <summary>
    /// Сторінка налаштувань: повзунки й перемикачі пишуть у <see cref="SettingsService"/>,
    /// зміни застосовуються й зберігаються одразу. Та сама сторінка — у головному меню і в паузі.
    /// </summary>
    public sealed class SettingsPanel : MonoBehaviour
    {
        [SerializeField] SettingsService _service;
        [SerializeField] Slider _sensitivity;
        [SerializeField] Text _sensitivityValue;
        [SerializeField] Slider _fov;
        [SerializeField] Text _fovValue;
        [SerializeField] Slider _volume;
        [SerializeField] Text _volumeValue;
        [Tooltip("Вода на карті, л (діє у хоста).")]
        [SerializeField] Slider _water;
        [SerializeField] Text _waterValue;
        [SerializeField] Toggle _fullscreen;
        [SerializeField] Toggle _shadows;
        [SerializeField] Toggle _vSync;

        bool _refreshing;

        void Awake()
        {
            _sensitivity.minValue = GameSettings.MinSensitivity;
            _sensitivity.maxValue = GameSettings.MaxSensitivity;
            _fov.minValue = GameSettings.MinFov;
            _fov.maxValue = GameSettings.MaxFov;
            _fov.wholeNumbers = true;
            _volume.minValue = 0f;
            _volume.maxValue = 1f;
            if (_water != null)
            {
                _water.minValue = GameSettings.MinWater;
                _water.maxValue = GameSettings.MaxWater;
                _water.wholeNumbers = true;
                _water.onValueChanged.AddListener(v => Change(s => s.WaterLimit = v));
            }

            _sensitivity.onValueChanged.AddListener(v => Change(s => s.Sensitivity = v));
            _fov.onValueChanged.AddListener(v => Change(s => s.Fov = v));
            _volume.onValueChanged.AddListener(v => Change(s => s.Volume = v));
            _fullscreen.onValueChanged.AddListener(v => Change(s => s.Fullscreen = v));
            _shadows.onValueChanged.AddListener(v => Change(s => s.Shadows = v));
            _vSync.onValueChanged.AddListener(v => Change(s => s.VSync = v));
        }

        void OnEnable() => Refresh();

        void Change(System.Action<GameSettings> edit)
        {
            if (_refreshing || _service == null) return;
            edit(_service.Settings);
            _service.ApplyAndSave();
            Refresh();
        }

        void Refresh()
        {
            if (_service == null) return;
            var s = _service.Settings;
            _refreshing = true;
            _sensitivity.SetValueWithoutNotify(s.Sensitivity);
            _fov.SetValueWithoutNotify(s.Fov);
            _volume.SetValueWithoutNotify(s.Volume);
            _fullscreen.SetIsOnWithoutNotify(s.Fullscreen);
            _shadows.SetIsOnWithoutNotify(s.Shadows);
            _vSync.SetIsOnWithoutNotify(s.VSync);
            _sensitivityValue.text = s.Sensitivity.ToString("0.0") + "×";
            _fovValue.text = s.Fov.ToString("0") + "°";
            _volumeValue.text = Mathf.RoundToInt(s.Volume * 100f) + "%";
            if (_water != null)
            {
                _water.SetValueWithoutNotify(s.WaterLimit);
                _waterValue.text = s.WaterLimit.ToString("0") + " L";
            }
            _refreshing = false;
        }
    }
}
