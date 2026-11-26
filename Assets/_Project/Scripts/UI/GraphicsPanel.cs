using FireDemo.Core;
using UnityEngine;
using UnityEngine.UI;

namespace FireDemo.UI
{
    /// <summary>
    /// Сторінка «Графіка»: пресети «Продуктивність / Баланс / Красиво» і розширені параметри рядками «◀ значення ▶».
    /// Пише в <see cref="SettingsService"/>; зміни застосовуються й зберігаються одразу. Ручна зміна параметра
    /// робить пресет «Свій». Та сама сторінка — у головному меню і в паузі.
    /// </summary>
    public sealed class GraphicsPanel : MonoBehaviour
    {
        [System.Serializable]
        public struct OptionRow
        {
            public GraphicsOption Option;
            public Button Previous;
            public Button Next;
            public Text Value;
        }

        [SerializeField] SettingsService _service;
        [SerializeField] Button _performance;
        [SerializeField] Button _balanced;
        [SerializeField] Button _beautiful;
        [Tooltip("Назва поточного пресету («Свій», якщо значення змінено вручну).")]
        [SerializeField] Text _presetValue;
        [SerializeField] OptionRow[] _rows;

        // Обраний пресет — акцентний колір кнопки (як «Зіграти демо»).
        static readonly Color Selected = new(0.85f, 0.32f, 0.08f, 0.92f);
        Color _normal;

        void Awake()
        {
            _normal = _balanced.colors.normalColor;
            _performance.onClick.AddListener(() => ApplyPreset(GraphicsPreset.Performance));
            _balanced.onClick.AddListener(() => ApplyPreset(GraphicsPreset.Balanced));
            _beautiful.onClick.AddListener(() => ApplyPreset(GraphicsPreset.Beautiful));
            foreach (var row in _rows)
            {
                var option = row.Option;
                row.Previous.onClick.AddListener(() => Change(option, -1));
                row.Next.onClick.AddListener(() => Change(option, 1));
            }
        }

        void OnEnable() => Refresh();

        void ApplyPreset(GraphicsPreset preset) => Edit(g => g.ApplyPreset(preset));

        void Change(GraphicsOption option, int delta) => Edit(g => g.Change(option, delta));

        void Edit(System.Action<GraphicsOptions> edit)
        {
            if (_service == null) return;
            edit(_service.Settings.Graphics);
            _service.ApplyAndSave();
            Refresh();
        }

        void Refresh()
        {
            if (_service == null) return;
            var g = _service.Settings.Graphics;
            var preset = g.Preset;
            _presetValue.text = PresetName(preset);
            Highlight(_performance, preset == GraphicsPreset.Performance);
            Highlight(_balanced, preset == GraphicsPreset.Balanced);
            Highlight(_beautiful, preset == GraphicsPreset.Beautiful);
            foreach (var row in _rows) row.Value.text = Format(g, row.Option);
        }

        void Highlight(Button button, bool on)
        {
            var colors = button.colors;
            colors.normalColor = colors.selectedColor = on ? Selected : _normal;
            button.colors = colors;
        }

        static string PresetName(GraphicsPreset preset) => preset switch
        {
            GraphicsPreset.Performance => "Продуктивність",
            GraphicsPreset.Balanced => "Баланс",
            GraphicsPreset.Beautiful => "Красиво",
            _ => "Свій",
        };

        static string Format(GraphicsOptions g, GraphicsOption option) => option switch
        {
            GraphicsOption.RenderScale => Mathf.RoundToInt(g.RenderScale * 100f) + "%",
            GraphicsOption.Upscaler => g.Upscaler == UpscalerMode.Fsr ? "FSR 1.0" : "Лінійний",
            GraphicsOption.Antialiasing => g.Antialiasing switch
            {
                AntialiasingSetting.Fxaa => "FXAA",
                AntialiasingSetting.Smaa => "SMAA",
                _ => "Вимк",
            },
            GraphicsOption.Shadows => g.Shadows switch
            {
                ShadowSetting.Low => "Низькі",
                ShadowSetting.Medium => "Середні",
                ShadowSetting.High => "Високі",
                _ => "Вимк",
            },
            GraphicsOption.PostProcessing => OnOff(g.PostProcessing),
            GraphicsOption.Bloom => OnOff(g.Bloom),
            GraphicsOption.Ssao => OnOff(g.Ssao),
            GraphicsOption.ParticleDensity => Mathf.RoundToInt(g.ParticleDensity * 100f) + "%",
            GraphicsOption.ViewDistance => g.ViewDistance.ToString("0") + " м",
            GraphicsOption.HalfTextures => g.HalfTextures ? "Половина" : "Повна",
            GraphicsOption.Anisotropic => OnOff(g.Anisotropic),
            GraphicsOption.FpsLimit => g.TargetFrameRate > 0 ? g.TargetFrameRate.ToString() : "Без ліміту",
            GraphicsOption.VSync => OnOff(g.VSync),
            _ => "",
        };

        static string OnOff(bool on) => on ? "Увімк" : "Вимк";
    }
}
