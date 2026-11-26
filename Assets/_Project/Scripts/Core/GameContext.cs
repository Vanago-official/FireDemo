using UnityEngine;

namespace FireDemo.Core
{
    /// <summary>
    /// Посилання на об'єкти сцени, потрібні системам (камера, точки спавну, стан гри).
    /// Не синглтон: лежить на одному GameObject з NetworkManager, тож мережеві об'єкти
    /// отримують його як <c>NetworkManager.GetComponent&lt;GameContext&gt;()</c>,
    /// а сценні — через серіалізоване поле.
    /// </summary>
    public sealed class GameContext : MonoBehaviour
    {
        [Tooltip("Камера сцени. Локальний гравець «позичає» її собі в голову.")]
        [SerializeField] Camera _mainCamera;

        [Tooltip("Точки спавну гравців. Позиція і поворот беруться з Transform.")]
        [SerializeField] Transform[] _spawnPoints = new Transform[0];

        [Tooltip("Ігровий цикл (мережевий об'єкт у сцені).")]
        [SerializeField] GameStateController _gameState;

        [Tooltip("Налаштування гравця (чутливість, FOV тощо). Може бути порожнім — тоді значення з конфігів.")]
        [SerializeField] SettingsService _settings;

        [Tooltip("Центральний тік для численних об'єктів (на цьому ж GameObject).")]
        [SerializeField] GameTicker _ticker;

        public Camera MainCamera => _mainCamera;
        public Transform[] SpawnPoints => _spawnPoints;
        public GameStateController GameState => _gameState;
        public SettingsService Settings => _settings;
        public GameTicker Ticker => _ticker;

        /// <summary>Локальний гравець (лише на його машині). null, поки не заспавнився.</summary>
        public ILocalPlayerInfo LocalPlayer { get; set; }

        /// <summary>Здоров'я локального гравця (лише на його машині). null, поки не заспавнився.</summary>
        public ILocalPlayerStatus LocalStatus { get; set; }

        /// <summary>Екранні ефекти локального гравця (блискавки, спалахи). null — ефектів у сцені немає.</summary>
        public IScreenEffects ScreenEffects { get; set; }

        /// <summary>Програвач звуків цієї машини. null — звуку в сцені немає.</summary>
        public ISoundPlayer Sounds { get; set; }

        readonly CinematicSet _cinematics = new();

        /// <summary>
        /// Усі сценарні події (вступ, катсцени поверхів, фінал) як одна: керування заблоковане, якщо його блокує
        /// будь-яка; камера — у катсцени, якщо її забирає будь-яка; тремтіння — найсильніше. null — подій немає.
        /// </summary>
        public ICinematicState Cinematic => _cinematics.Count > 0 ? _cinematics : null;

        /// <summary>Зареєструвати джерело катсцен (у OnNetworkSpawn / OnEnable).</summary>
        public void AddCinematic(ICinematicState source) => _cinematics.Add(source);

        /// <summary>Зняти джерело катсцен (у OnNetworkDespawn / OnDisable).</summary>
        public void RemoveCinematic(ICinematicState source) => _cinematics.Remove(source);

        /// <summary>Чи заблоковане зараз керування гравців сценарієм.</summary>
        public bool ControlsLockedByCinematic => Cinematic != null && Cinematic.ControlsLocked;

        /// <summary>Програвач коротких катсцен (обвал стелі, Ansul, шахед). null — немає.</summary>
        public ICutscenePlayer Cutscenes { get; set; }

        /// <summary>Стан місії (кооп/соло, етап). null — місії в сцені немає.</summary>
        public IMissionState Mission { get; set; }

        /// <summary>Музика цієї машини. null — музики немає.</summary>
        public IMusicPlayer Music { get; set; }

        /// <summary>Субтитри реплік. null — немає.</summary>
        public ISubtitles Subtitles { get; set; }

        /// <summary>
        /// Відкрито екран поверх гри з власними кнопками (фінал): курсор вільний, але це не пауза —
        /// меню паузи не показується.
        /// </summary>
        public bool ModalScreenOpen { get; set; }

        /// <summary>Кілька джерел катсцен як одне.</summary>
        sealed class CinematicSet : ICinematicState
        {
            readonly System.Collections.Generic.List<ICinematicState> _items = new();

            public int Count => _items.Count;
            public void Add(ICinematicState s) { if (s != null && !_items.Contains(s)) _items.Add(s); }
            public void Remove(ICinematicState s) => _items.Remove(s);

            public bool ControlsLocked
            {
                get { foreach (var c in _items) if (c.ControlsLocked) return true; return false; }
            }

            public bool OwnsCamera
            {
                get { foreach (var c in _items) if (c.OwnsCamera) return true; return false; }
            }

            public float CameraShake
            {
                get { float m = 0f; foreach (var c in _items) m = Mathf.Max(m, c.CameraShake); return m; }
            }
        }
    }
}
