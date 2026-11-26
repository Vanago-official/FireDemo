using FireDemo.Core;
using FireDemo.Net;
using UnityEngine;
using UnityEngine.UI;

namespace FireDemo.Mission
{
    /// <summary>
    /// UI місії: лічильник урятованих (текст цілі не показується), таймер спуску, екран GAME OVER, «перемотка плівки»
    /// (сепія, смуги, тремтіння, таймкод назад), плашка «Збережено» і екран «Дякую за гру!».
    /// Лише показує стан <see cref="MissionDirector"/>.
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
            UpdateSaveToast(playing && stage != MissionStage.GameOver);

            // ---- Фінал ----
            bool thanks = playing && stage == MissionStage.Ending && _director.EndingElapsed >= _director.ThanksAt;
            SetActive(_thanksRoot, thanks);
            if (_context != null) _context.ModalScreenOpen = thanks;
            // Хост почав знову — фінальний екран зник посеред гри: курсор назад у гру, а не в паузу.
            if (_thanksShown && !thanks && playing) CursorLock.Lock();
            _thanksShown = thanks;
            if (thanks)
            {
                if (_thanksSummary != null)
                {
                    string cats = _director.IsCoop ? "Котів урятовано: 2" : "Кота врятовано";
                    string people = MissionRules.RescuedLine(_director.Rescued, _director.NpcTotal);
                    string summary = string.IsNullOrEmpty(people) ? cats : $"{cats}\n{people}";
                    if (!_director.IsHost) summary += "\n\nХост може почати гру знову";
                    _thanksSummary.text = summary;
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

        // Плашка «Збережено» в правому нижньому куті: темна підкладка, ромбик-«диск», що крутиться, і підпис.
        // Створюється сама (без префаба), як і червоний спалах.
        RectTransform _saveToast;
        CanvasGroup _saveGroup;
        RectTransform _saveIcon;
        Text _saveLabel;
        int _saveLabelFloor = int.MinValue;

        void UpdateSaveToast(bool visible)
        {
            var config = _director != null ? _director.Config : null;
            float alpha = visible && config != null ? MissionRules.SaveToastAlpha(_director.SaveAge, config.SaveToastSeconds) : 0f;
            if (_saveToast == null)
            {
                if (alpha <= 0f || !CreateSaveToast()) return;
            }
            _saveGroup.alpha = alpha;
            bool on = alpha > 0.001f;
            if (_saveToast.gameObject.activeSelf != on) _saveToast.gameObject.SetActive(on);
            if (!on) return;
            int floor = _director.SavedFloor;
            if (floor != _saveLabelFloor)
            {
                _saveLabelFloor = floor;
                _saveLabel.text = MissionRules.SaveLabel(floor, _director.RoofFloor);
            }
            // «Диск» крутиться, поки плашку видно; з'являючись — трохи виїжджає справа.
            _saveIcon.localRotation = Quaternion.Euler(0f, 0f, -Time.unscaledTime * 240f);
            _saveToast.anchoredPosition = new Vector2(-24f + 40f * (1f - Mathf.Clamp01(alpha * 2f)), 24f);
        }

        bool CreateSaveToast()
        {
            var canvas = GetComponentInParent<Canvas>();
            if (canvas == null) return false;
            var font = _timer != null && _timer.font != null ? _timer.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            var root = new GameObject("SaveToast", typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
            _saveToast = (RectTransform)root.transform;
            _saveToast.SetParent(canvas.transform, false);
            _saveToast.anchorMin = _saveToast.anchorMax = _saveToast.pivot = new Vector2(1f, 0f);
            _saveToast.sizeDelta = new Vector2(300f, 52f);
            _saveToast.SetAsLastSibling();
            _saveGroup = root.GetComponent<CanvasGroup>();
            _saveGroup.blocksRaycasts = false;
            _saveGroup.interactable = false;
            var bg = root.GetComponent<Image>();
            bg.color = new Color(0.05f, 0.05f, 0.06f, 0.72f);
            bg.raycastTarget = false;

            var icon = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            _saveIcon = (RectTransform)icon.transform;
            _saveIcon.SetParent(_saveToast, false);
            _saveIcon.anchorMin = _saveIcon.anchorMax = new Vector2(0f, 0.5f);
            _saveIcon.anchoredPosition = new Vector2(28f, 0f);
            _saveIcon.sizeDelta = new Vector2(20f, 20f);
            var iconImage = icon.GetComponent<Image>();
            iconImage.color = new Color(1f, 0.72f, 0.2f, 1f);
            iconImage.raycastTarget = false;

            var label = new GameObject("Label", typeof(RectTransform), typeof(Text));
            var lt = (RectTransform)label.transform;
            lt.SetParent(_saveToast, false);
            lt.anchorMin = Vector2.zero;
            lt.anchorMax = Vector2.one;
            lt.offsetMin = new Vector2(52f, 0f);
            lt.offsetMax = new Vector2(-12f, 0f);
            _saveLabel = label.GetComponent<Text>();
            _saveLabel.font = font;
            _saveLabel.fontSize = 22;
            _saveLabel.fontStyle = FontStyle.Bold;
            _saveLabel.alignment = TextAnchor.MiddleLeft;
            _saveLabel.color = Color.white;
            _saveLabel.raycastTarget = false;
            _saveLabelFloor = int.MinValue;
            return true;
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

        void OnDisable()
        {
            if (_context != null) _context.ModalScreenOpen = false;
        }

        static void SetActive(GameObject go, bool active)
        {
            if (go != null && go.activeSelf != active) go.SetActive(active);
        }
    }
}
