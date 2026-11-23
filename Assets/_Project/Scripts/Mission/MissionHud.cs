using FireDemo.Core;
using FireDemo.Net;
using UnityEngine;
using UnityEngine.UI;

namespace FireDemo.Mission
{
    /// <summary>
    /// UI місії: поточна ціль і лічильник урятованих, таймер спуску, екран GAME OVER, «перемотка плівки»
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

        bool _thanksShown;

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
            string objective = playing
                ? MissionRules.Objective(stage, _director.MaxFloor, _director.RoofFloor, _director.PowerCut, _director.SprinklersOn,
                    _director.EscapeTarget, _director.EscapeDone)
                : string.Empty;
            bool showObjective = playing && !cinematic && !string.IsNullOrEmpty(objective);
            SetActive(_objectiveRoot, showObjective);
            if (showObjective)
            {
                _objective.text = objective;
                if (_rescued != null) _rescued.text = MissionRules.RescuedLine(_director.Rescued, _director.NpcTotal);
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
                if (!_thanksShown) CursorLock.Unlock();
            }
            _thanksShown = thanks;
        }

        void UpdateGameOver(GameOverPhase phase, float progress)
        {
            bool show = phase == GameOverPhase.Screen;
            SetActive(_gameOverRoot, show);
            if (!show) return;
            if (_gameOverTint != null) _gameOverTint.color = new Color(0.35f, 0f, 0f, Mathf.Lerp(0.4f, 0.8f, Mathf.Clamp01(progress * 3f)));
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
