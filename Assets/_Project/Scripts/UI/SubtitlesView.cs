using FireDemo.Core;
using UnityEngine;
using UnityEngine.UI;

namespace FireDemo.UI
{
    /// <summary>
    /// Субтитри реплік (<see cref="ISubtitles"/>) унизу екрана: «Мовець: текст», черга, плавна поява й згасання.
    /// Видно й під час катсцен (лежить на полотні UI поза HUD). Реєструється в <see cref="GameContext.Subtitles"/>.
    /// </summary>
    public sealed class SubtitlesView : MonoBehaviour, ISubtitles
    {
        [SerializeField] GameContext _context;
        [SerializeField] CanvasGroup _group;
        [SerializeField] Text _text;
        [SerializeField, Min(0.01f)] float _fadeSeconds = 0.25f;
        [Tooltip("Колір імені мовця.")]
        [SerializeField] Color _speakerColor = new(1f, 0.7f, 0.2f);

        readonly SubtitleQueue _queue = new();

        void OnEnable()
        {
            if (_context != null) _context.Subtitles = this;
            if (_group != null) _group.alpha = 0f;
        }

        void OnDisable()
        {
            if (_context != null && ReferenceEquals(_context.Subtitles, this)) _context.Subtitles = null;
        }

        public void Show(string speaker, string text, float seconds)
        {
            bool wasEmpty = !_queue.Current.HasValue;
            _queue.Enqueue(speaker, text, seconds);
            if (wasEmpty) Refresh();
        }

        void Update()
        {
            if (_queue.Tick(Time.unscaledDeltaTime)) Refresh();
            if (_group == null) return;
            float target = 0f;
            if (_queue.Current.HasValue)
            {
                float left = _queue.Current.Value.Seconds - _queue.Elapsed;
                target = Mathf.Clamp01(Mathf.Min(_queue.Elapsed, left) / _fadeSeconds);
            }
            _group.alpha = Mathf.MoveTowards(_group.alpha, target, Time.unscaledDeltaTime / _fadeSeconds);
        }

        void Refresh()
        {
            if (_text == null) return;
            if (!_queue.Current.HasValue)
            {
                _text.text = "";
                return;
            }
            var line = _queue.Current.Value;
            _text.text = string.IsNullOrEmpty(line.Speaker)
                ? line.Text
                : $"<color=#{ColorUtility.ToHtmlStringRGB(_speakerColor)}><b>{line.Speaker}:</b></color> {line.Text}";
        }
    }
}
