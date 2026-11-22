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

        public Camera MainCamera => _mainCamera;
        public Transform[] SpawnPoints => _spawnPoints;
        public GameStateController GameState => _gameState;
        public SettingsService Settings => _settings;

        /// <summary>Локальний гравець (лише на його машині). null, поки не заспавнився.</summary>
        public ILocalPlayerInfo LocalPlayer { get; set; }

        /// <summary>Здоров'я локального гравця (лише на його машині). null, поки не заспавнився.</summary>
        public ILocalPlayerStatus LocalStatus { get; set; }

        /// <summary>Екранні ефекти локального гравця (блискавки, спалахи). null — ефектів у сцені немає.</summary>
        public IScreenEffects ScreenEffects { get; set; }

        /// <summary>Програвач звуків цієї машини. null — звуку в сцені немає.</summary>
        public ISoundPlayer Sounds { get; set; }

        /// <summary>Сценарна подія (катсцена), що може забрати керування й камеру. null — такої немає.</summary>
        public ICinematicState Cinematic { get; set; }

        /// <summary>Чи заблоковане зараз керування гравців сценарієм.</summary>
        public bool ControlsLockedByCinematic => Cinematic != null && Cinematic.ControlsLocked;
    }
}
