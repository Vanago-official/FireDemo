using FireDemo.Core;
using FireDemo.Net;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace FireDemo.UI
{
    /// <summary>
    /// Головне меню (поки немає сесії) і пауза (Esc під час гри).
    /// Меню: «Зіграти демо» — локальний host лише на 127.0.0.1 і одразу старт раунду; «Мультиплеєр» — IP, Host / Join;
    /// «Налаштування» (з підсторінкою «Графіка»); «Автори»; «Вихід». Пауза: продовжити, налаштування, вийти в меню.
    /// Лише показує стан і передає команди в <see cref="NetworkBootstrap"/> і <see cref="GameStateController"/>.
    /// </summary>
    public sealed class MainMenu : MonoBehaviour
    {
        enum Page { Main, Multiplayer, Settings, Credits }

        [SerializeField] NetworkBootstrap _bootstrap;
        [SerializeField] GameContext _context;
        [Tooltip("Декорація меню (пожежник біля машини): видно лише без сесії.")]
        [SerializeField] GameObject _stage;

        [Header("Головне меню")]
        [SerializeField] GameObject _menuRoot;
        [Tooltip("Логотип: ховається під високою сторінкою «Графіка».")]
        [SerializeField] GameObject _logo;
        [SerializeField] GameObject _mainPage;
        [SerializeField] Button _playDemoButton;
        [SerializeField] Button _multiplayerButton;
        [SerializeField] Button _settingsButton;
        [SerializeField] Button _creditsButton;
        [SerializeField] Button _quitButton;

        [Header("Мультиплеєр")]
        [SerializeField] GameObject _multiplayerPage;
        [SerializeField] InputField _addressInput;
        [SerializeField] Button _hostButton;
        [SerializeField] Button _joinButton;
        [SerializeField] Button _multiplayerBackButton;
        [SerializeField] Text _statusText;

        [Header("Налаштування й автори")]
        [SerializeField] GameObject _settingsPage;
        [SerializeField] Button _settingsBackButton;
        [SerializeField] Button _graphicsButton;
        [SerializeField] GameObject _graphicsPage;
        [SerializeField] Button _graphicsBackButton;
        [SerializeField] GameObject _creditsPage;
        [SerializeField] Button _creditsBackButton;

        [Header("Пауза")]
        [SerializeField] GameObject _pausePanel;
        [SerializeField] Button _resumeButton;
        [SerializeField] Button _pauseSettingsButton;
        [SerializeField] Button _leaveButton;

        Page _page = Page.Main;
        bool _settingsFromPause;
        bool _graphicsOpen;
        bool _pendingDemoStart;

        void Start()
        {
            _addressInput.text = _bootstrap.Config.DefaultAddress;

            _playDemoButton.onClick.AddListener(PlayDemo);
            _multiplayerButton.onClick.AddListener(() => Open(Page.Multiplayer));
            _settingsButton.onClick.AddListener(() => OpenSettings(fromPause: false));
            _creditsButton.onClick.AddListener(() => Open(Page.Credits));
            _quitButton.onClick.AddListener(Quit);

            _hostButton.onClick.AddListener(() => _bootstrap.StartHost());
            _joinButton.onClick.AddListener(() => _bootstrap.StartClient(_addressInput.text));
            _multiplayerBackButton.onClick.AddListener(() => Open(Page.Main));
            _settingsBackButton.onClick.AddListener(CloseSettings);
            _graphicsButton.onClick.AddListener(() => _graphicsOpen = true);
            _graphicsBackButton.onClick.AddListener(() => _graphicsOpen = false);
            _creditsBackButton.onClick.AddListener(() => Open(Page.Main));

            _resumeButton.onClick.AddListener(CursorLock.Lock);
            _pauseSettingsButton.onClick.AddListener(() => OpenSettings(fromPause: true));
            _leaveButton.onClick.AddListener(LeaveToMenu);
        }

        void Update()
        {
            bool running = _bootstrap.IsRunning;
            // Вільний курсор на фінальному екрані — не пауза: інакше панель паузи лягає поверх його кнопок.
            bool modal = _context != null && _context.ModalScreenOpen;
            bool paused = running && !CursorLock.IsLocked && !modal;

            // Повернулися в гру (Esc у паузі) — сторінка налаштувань паузи закривається.
            if (running && !paused && _settingsFromPause) CloseSettings();
            if (!running && _settingsFromPause) CloseSettings();

            if (!running && _page != Page.Main && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                if (_page == Page.Settings && _graphicsOpen) _graphicsOpen = false;
                else if (_page == Page.Settings) CloseSettings();
                else Open(Page.Main);
            }

            bool settingsInPause = paused && _settingsFromPause;
            _menuRoot.SetActive(!running);
            if (_stage != null && _stage.activeSelf == running) _stage.SetActive(!running);
            _mainPage.SetActive(!running && _page == Page.Main);
            _multiplayerPage.SetActive(!running && _page == Page.Multiplayer);
            _creditsPage.SetActive(!running && _page == Page.Credits);
            bool settingsVisible = (!running && _page == Page.Settings) || settingsInPause;
            _settingsPage.SetActive(settingsVisible && !_graphicsOpen);
            _graphicsPage.SetActive(settingsVisible && _graphicsOpen);
            if (_logo != null) _logo.SetActive(!_graphicsOpen);
            _pausePanel.SetActive(paused && !settingsInPause);

            bool canStart = _bootstrap.CanStart;
            _playDemoButton.interactable = canStart;
            _hostButton.interactable = canStart;
            _joinButton.interactable = canStart;
            _statusText.text = _bootstrap.Status;

            TryStartDemoRound();
        }

        void Open(Page page)
        {
            _page = page;
            _settingsFromPause = false;
            _graphicsOpen = false;
        }

        void OpenSettings(bool fromPause)
        {
            _page = Page.Settings;
            _settingsFromPause = fromPause;
        }

        void CloseSettings()
        {
            _page = Page.Main;
            _settingsFromPause = false;
            _graphicsOpen = false;
        }

        void PlayDemo()
        {
            _pendingDemoStart = _bootstrap.StartHost(localOnly: true);
            if (_pendingDemoStart) Debug.Log("[UI] Starting demo");
        }

        // [Server] Демо: щойно ігровий цикл заспавнився — одразу раунд, без Enter у лобі.
        void TryStartDemoRound()
        {
            if (!_pendingDemoStart) return;
            if (!_bootstrap.IsRunning)
            {
                _pendingDemoStart = false;
                return;
            }
            var gameState = _context != null ? _context.GameState : null;
            if (gameState == null || !gameState.IsSpawned || !gameState.IsServer) return;
            _pendingDemoStart = false;
            if (gameState.State == GameState.Lobby) gameState.StartRound();
        }

        void LeaveToMenu()
        {
            _bootstrap.Leave();
            Open(Page.Main);
        }

        static void Quit()
        {
            Debug.Log("[UI] Quit");
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
