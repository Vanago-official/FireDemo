using FireDemo.Core;
using FireDemo.Net;
using UnityEngine;
using UnityEngine.UI;

namespace FireDemo.Mission
{
    /// <summary>
    /// UI місії: лічильник урятованих (текст цілі не показується), таймер спуску, екран GAME OVER, «перемотка плівки»
    /// (сепія, смуги, тремтіння, таймкод назад) і екран «Дякую за гру!». Лише показує стан <see cref="MissionDirector"/>.
    /// </summary>
    public sealed class MissionHud : MonoBehaviour
    {
        [SerializeField] MissionDirector _director;
        [SerializeField] GameContext _context;
        [SerializeField] NetworkBootstrap _bootstrap;

        [Header("Ціль")]
        [SerializeField] GameObject _objectiveRoot;
        [SerializeField] Text _objective;
        [SerializeField] Text _rescued;

        [Header("Таймер спуску")]
        [SerializeField] GameObject _timerRoot;
        [SerializeField] Text _timer;

        [Header("Поразка")]
        [SerializeField] GameObject _gameOverRoot;
        [SerializeField] Image _gameOverTint;
        [SerializeField] Text _gameOverTitle;
        const string KnockoutSubtitle = "Усі пожежники вибули";
        Text _gameOverSub;
        string _subText;

        [Header("Перемотка")]
        [SerializeField] RectTransform _rewindRoot;
        [SerializeField] Image _rewindSepia;
        [SerializeField] RectTransform[] _rewindStripes = new RectTransform[0];
        [SerializeField] Text _rewindTimecode;

        [Header("Фінал")]
        [SerializeField] GameObject _thanksRoot;
        [SerializeField] Text _thanksSummary;
        [SerializeField] Button _menuButton;
        [SerializeField] Button _againButton;


        void Awake()
        {
            if (_menuButton != null) _menuButton.onClick.AddListener(() => { if (_bootstrap != null) _bootstrap.Leave(); });
            if (_againButton != null) _againButton.onClick.AddListener(() => { if (_director != null && _director.IsSpawned) _director.RequestRestartRpc(); });
        }

        void Update()
        {
            var state = _context != null ? _context.GameState : null;
            bool playing = _director != null && _director.IsSpawned && state != null && state.IsSpawned && state.State == GameState.Playing;
            var stage = playing ? _director.Stage : MissionStage.None;

            // ---- Ціль ----
            bool cinematic = _context != null && _context.ControlsLockedByCinematic;
            // Текст цілі не показуємо (гравець сам вирішує, що робити) — лише лічильник урятованих.
            string rescued = playing ? MissionRules.RescuedLine(_director.Rescued, _director.NpcTotal) : string.Empty;
            // Плашку задач (лічильник урятованих) прибрано: гравець бачить підсумок лише у фіналі.
            bool showObjective = false;
            SetActive(_objectiveRoot, showObjective);
            if (showObjective)
            {
                if (_objective != null) SetActive(_objective.gameObject, false);
                if (_rescued != null) _rescued.text = rescued;
            }

            // ---- Таймер ----
            double remaining = playing ? _director.EscapeRemaining : double.PositiveInfinity;
            bool showTimer = playing && stage == MissionStage.Escape && !double.IsInfinity(remaining) && !cinematic;
            SetActive(_timerRoot, showTimer);
            if (showTimer)
            {
                _timer.text = MissionRules.FormatTimer(remaining);
                bool hot = remaining <= _director.Config.TickFrom;
                _timer.color = hot ? Color.Lerp(Color.red, Color.white, Mathf.PingPong(Time.time * 4f, 1f)) : new Color(1f, 0.85f, 0.3f);
                _timer.transform.localScale = Vector3.one * (hot ? 1f + 0.08f * Mathf.Sin(Time.time * 12f) : 1f);
            }

            // ---- Поразка й перемотка ----
            float progress = 0f;
            var phase = playing ? _director.LocalGameOverPhase(out progress) : GameOverPhase.None;
            UpdateGameOver(phase, progress);
            UpdateRewind(phase, progress);
            UpdateStrikeRed(playing);

            // ---- Фінал ----
            bool thanks = playing && stage == MissionStage.Ending && _director.EndingElapsed >= _director.ThanksAt;
            SetActive(_thanksRoot, thanks);
            if (thanks)
            {
                if (_thanksSummary != null)
                {
                    string cats = _director.IsCoop ? "Котів урятовано: 2" : "Кота врятовано";
                    string people = MissionRules.RescuedLine(_director.Rescued, _director.NpcTotal);
                    _thanksSummary.text = string.IsNullOrEmpty(people) ? cats : $"{cats}\n{people}";
                }
                if (_againButton != null) SetActive(_againButton.gameObject, _director.IsHost);
                // Курсор потрібен для кнопок — тримаємо розблокованим, поки екран показано (будь-хто міг заблокувати знову).
                if (CursorLock.IsLocked || !Cursor.visible) CursorLock.Unlock();
            }
        }

        // Червоний екран від ракети: спалах на весь екран і повільне згасання. Створюється сам (без префаба).
        Image _strikeRed;

        void UpdateStrikeRed(bool playing)
        {
            float age = playing ? _director.StrikeAge : -1f;
            var config = _director != null ? _director.Config : null;
            float alpha = 0f;
            if (age >= 0f && config != null && age < config.StrikeRedSeconds)
            {
                float k = age / config.StrikeRedSeconds;
                // Перші 0.12 с — майже суцільний, далі тане.
                alpha = age < 0.12f ? Mathf.Lerp(config.StrikeRedAlpha, 0.95f, 1f - age / 0.12f) : config.StrikeRedAlpha * (1f - k) * (1f - k);
            }
            if (_strikeRed == null)
            {
                if (alpha <= 0f) return;
                var canvas = GetComponentInParent<Canvas>();
                if (canvas == null) return;
                var go = new GameObject("StrikeRed", typeof(RectTransform), typeof(Image));
                var rt = (RectTransform)go.transform;
                rt.SetParent(canvas.transform, false);
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = rt.offsetMax = Vector2.zero;
                rt.SetAsLastSibling();
                _strikeRed = go.GetComponent<Image>();
                _strikeRed.raycastTarget = false;
            }
            _strikeRed.color = new Color(0.9f, 0.04f, 0.02f, alpha);
            if (_strikeRed.enabled != alpha > 0.001f) _strikeRed.enabled = alpha > 0.001f;
        }

        void UpdateGameOver(GameOverPhase phase, float progress)
        {
            bool show = phase == GameOverPhase.Screen;
            SetActive(_gameOverRoot, show);
            if (!show) return;
            bool knockout = _director.IsKnockout;
            if (_gameOverTint != null)
            {
                // Нокаут: темніє до чорного — гравці встають уже в темряві, без перемотки.
                _gameOverTint.color = knockout
                    ? new Color(0.12f, 0f, 0f, Mathf.Lerp(0.35f, 1f, MissionRules.EaseInOut(progress)))
                    : new Color(0.35f, 0f, 0f, Mathf.Lerp(0.4f, 0.8f, Mathf.Clamp01(progress * 3f)));
            }
            // Підпис під заголовком (Sub): про шахед — лише коли влучила ракета; у нокауті — свій.
            if (_gameOverSub == null && _gameOverRoot != null)
            {
                var sub = _gameOverRoot.transform.Find("Sub");
                _gameOverSub = sub != null ? sub.GetComponent<Text>() : null;
                if (_gameOverSub != null) _subText = _gameOverSub.text;
            }
            if (_gameOverSub != null)
            {
                string text = knockout ? KnockoutSubtitle : _subText;
                if (_gameOverSub.text != text) _gameOverSub.text = text;
            }
            if (_gameOverTitle != null)
            {
                float pop = 1f + 0.4f * Mathf.Exp(-progress * 12f);
                _gameOverTitle.transform.localScale = Vector3.one * pop;
            }
        }

        void UpdateRewind(GameOverPhase phase, float progress)
        {
            bool show = phase == GameOverPhase.Rewind;
            if (_rewindRoot == null) return;
            SetActive(_rewindRoot.gameObject, show);
            if (!show) return;
            // Тремтіння кадру, як у старого відеомагнітофона.
            _rewindRoot.anchoredPosition = new Vector2(Random.Range(-6f, 6f), Random.Range(-4f, 4f));
            if (_rewindSepia != null)
            {
                float fadeOut = progress > 0.85f ? 1f - (progress - 0.85f) / 0.15f : 1f;
                _rewindSepia.color = new Color(0.45f, 0.32f, 0.18f, 0.55f * fadeOut + 0.1f * Mathf.Sin(Time.time * 50f));
            }
            float height = _rewindRoot.rect.height;
            for (int i = 0; i < _rewindStripes.Length; i++)
            {
                var stripe = _rewindStripes[i];
                if (stripe == null) continue;
                // Смуги біжать угору (перемотка назад), з різною швидкістю.
                float y = Mathf.Repeat(Time.time * (600f + 230f * i) + i * 197f, height + 80f) - 40f;
                stripe.anchoredPosition = new Vector2(Random.Range(-20f, 20f), y);
            }
            if (_rewindTimecode != null)
            {
                float total = MissionRules.SegmentTime(_director.Config.SegmentTimes, 0);
                float t = Mathf.Lerp(total, 0f, progress);
                int frames = Mathf.FloorToInt(Time.time * 25f) % 25;
                _rewindTimecode.text = $"<< ПЕРЕМОТКА   00:{Mathf.FloorToInt(t):00}:{frames:00}";
            }
        }

        static void SetActive(GameObject go, bool active)
        {
            if (go != null && go.activeSelf != active) go.SetActive(active);
        }
    }
}
