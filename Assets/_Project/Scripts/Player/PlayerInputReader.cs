using UnityEngine;
using UnityEngine.InputSystem;

namespace FireDemo.Player
{
    /// <summary>
    /// Читає дії з <see cref="InputActionAsset"/> (мапа "Player").
    /// Вмикається лише на власнику гравця — див. <see cref="PlayerController"/>.
    /// </summary>
    public sealed class PlayerInputReader : MonoBehaviour
    {
        [SerializeField] InputActionAsset _actions;

        InputActionAsset _instance;
        InputAction _move, _look, _sprint, _crouch, _jump, _pause;

        public Vector2 Move => _move?.ReadValue<Vector2>() ?? Vector2.zero;
        public Vector2 Look => _look?.ReadValue<Vector2>() ?? Vector2.zero;
        public bool Sprint => _sprint?.IsPressed() ?? false;
        public bool Crouch => _crouch?.IsPressed() ?? false;
        public bool JumpPressed => _jump?.WasPressedThisFrame() ?? false;
        public bool PausePressed => _pause?.WasPressedThisFrame() ?? false;

        /// <summary>
        /// Створює власну копію асета і вмикає дії. Копія — щоб гравці на одному
        /// процесі (хост) не ділили стан дій.
        /// </summary>
        public void Enable()
        {
            if (_instance != null) return;
            if (_actions == null)
            {
                Debug.LogError("[Player] InputActionAsset is not assigned");
                return;
            }

            _instance = Instantiate(_actions);
            var map = _instance.FindActionMap("Player", throwIfNotFound: true);
            _move = map.FindAction("Move", true);
            _look = map.FindAction("Look", true);
            _sprint = map.FindAction("Sprint", true);
            _crouch = map.FindAction("Crouch", true);
            _jump = map.FindAction("Jump", true);
            _pause = map.FindAction("Pause", true);
            map.Enable();
        }

        public void Disable()
        {
            if (_instance == null) return;
            _instance.Disable();
            Destroy(_instance);
            _instance = null;
            _move = _look = _sprint = _crouch = _jump = _pause = null;
        }

        void OnDestroy() => Disable();
    }
}
