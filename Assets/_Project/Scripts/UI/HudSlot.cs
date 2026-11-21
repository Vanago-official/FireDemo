using UnityEngine;
using UnityEngine.UI;

namespace FireDemo.UI
{
    /// <summary>
    /// Слот інвентаря в HUD: іконка й підпис. Активний (у руках) — помаранчева рамка
    /// зі світінням, плавно збільшується й піднімається; порожній — напівпрозорий.
    /// Стан задає <see cref="Hud"/> через <see cref="Set"/>.
    /// </summary>
    public sealed class HudSlot : MonoBehaviour
    {
        [Tooltip("Те, що масштабується й піднімається (увесь вміст слота).")]
        [SerializeField] RectTransform _content;
        [SerializeField] Image _background;
        [SerializeField] Image _frame;
        [SerializeField] Image _glow;
        [SerializeField] Image _icon;
        [SerializeField] Text _label;
        [SerializeField] Color _frameIdle = new(1f, 1f, 1f, 0.22f);
        [SerializeField] Color _frameActive = new(1f, 0.55f, 0.12f, 1f);
        [SerializeField] Color _backgroundIdle = new(0.07f, 0.07f, 0.09f, 0.72f);
        [SerializeField] Color _backgroundActive = new(0.2f, 0.11f, 0.05f, 0.85f);
        [SerializeField] float _activeScale = 1.12f;
        [SerializeField] float _activeRaise = 10f;

        float _active;
        float _filled;
        bool _targetActive;
        bool _targetFilled;
        Vector2 _restPosition;

        void Awake()
        {
            if (_content != null) _restPosition = _content.anchoredPosition;
        }

        public void Set(bool active, Sprite icon, string label)
        {
            bool hasItem = icon != null || !string.IsNullOrEmpty(label);
            if (_icon != null)
            {
                _icon.sprite = icon;
                _icon.enabled = icon != null;
            }
            if (_label != null) _label.text = label ?? string.Empty;
            _targetActive = active;
            _targetFilled = hasItem;
        }

        void Update()
        {
            float k = 1f - Mathf.Exp(-16f * Time.deltaTime);
            _active = Mathf.Lerp(_active, _targetActive ? 1f : 0f, k);
            _filled = Mathf.Lerp(_filled, _targetFilled ? 1f : 0f, k);

            if (_content != null)
            {
                _content.localScale = Vector3.one * Mathf.Lerp(1f, _activeScale, _active);
                _content.anchoredPosition = _restPosition + Vector2.up * (_activeRaise * _active);
            }
            if (_frame != null) _frame.color = Color.Lerp(_frameIdle, _frameActive, _active);
            if (_background != null)
            {
                var bg = Color.Lerp(_backgroundIdle, _backgroundActive, _active);
                bg.a *= Mathf.Lerp(0.6f, 1f, Mathf.Max(_filled, _active));
                _background.color = bg;
            }
            if (_glow != null)
            {
                var c = _frameActive;
                c.a = 0.75f * _active;
                _glow.color = c;
            }
        }
    }
}
