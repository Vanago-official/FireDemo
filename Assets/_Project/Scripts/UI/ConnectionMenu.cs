using FireDemo.Core;
using FireDemo.Net;
using UnityEngine;
using UnityEngine.UI;

namespace FireDemo.UI
{
    /// <summary>
    /// Меню підключення: поле IP, Host / Join; під час гри по Esc — Resume / Leave.
    /// Лише показує стан і передає команди в <see cref="NetworkBootstrap"/>.
    /// </summary>
    public sealed class ConnectionMenu : MonoBehaviour
    {
        [SerializeField] NetworkBootstrap _bootstrap;

        [Header("Меню підключення")]
        [SerializeField] GameObject _connectPanel;
        [SerializeField] InputField _addressInput;
        [SerializeField] Button _hostButton;
        [SerializeField] Button _joinButton;
        [SerializeField] Text _statusText;

        [Header("Пауза")]
        [SerializeField] GameObject _pausePanel;
        [SerializeField] Button _resumeButton;
        [SerializeField] Button _leaveButton;

        void Start()
        {
            _addressInput.text = _bootstrap.Config.DefaultAddress;
            _hostButton.onClick.AddListener(() => _bootstrap.StartHost());
            _joinButton.onClick.AddListener(() => _bootstrap.StartClient(_addressInput.text));
            _resumeButton.onClick.AddListener(CursorLock.Lock);
            _leaveButton.onClick.AddListener(_bootstrap.Leave);
        }

        void Update()
        {
            bool running = _bootstrap.IsRunning;
            _connectPanel.SetActive(!running);
            _pausePanel.SetActive(running && !CursorLock.IsLocked);

            bool canStart = _bootstrap.CanStart;
            _hostButton.interactable = canStart;
            _joinButton.interactable = canStart;
            _statusText.text = _bootstrap.Status;
        }
    }
}
