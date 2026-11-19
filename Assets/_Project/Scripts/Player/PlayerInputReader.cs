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
        InputAction _interact, _primary, _secondary, _drop, _startRound;

        public bool IsEnabled => _instance != null;

        public Vector2 Move => _move?.ReadValue<Vector2>() ?? Vector2.zero;
        public Vector2 Look => _look?.ReadValue<Vector2>() ?? Vector2.zero;
        public bool Sprint => _sprint?.IsPressed() ?? false;
        public bool Crouch => _crouch?.IsPressed() ?? false;
        public bool JumpPressed => _jump?.WasPressedThisFrame() ?? false;
        public bool PausePressed => _pause?.WasPressedThisFrame() ?? false;

        /// <summary>E: взаємодія з об'єктом або підбір предмета.</summary>
        public bool InteractPressed => _interact?.WasPressedThisFrame() ?? false;

        /// <summary>ЛКМ: основна дія інструмента / перетягування.</summary>
        public bool PrimaryPressed => _primary?.WasPressedThisFrame() ?? false;
        public bool PrimaryReleased => _primary?.WasReleasedThisFrame() ?? false;
        public bool PrimaryHeld => _primary?.IsPressed() ?? false;

        /// <summary>ПКМ: додаткова дія інструмента.</summary>
        public bool SecondaryPressed => _secondary?.WasPressedThisFrame() ?? false;
        public bool SecondaryReleased => _secondary?.WasReleasedThisFrame() ?? false;

        /// <summary>Q: коротко — скинути, затиснути — кинути з силою.</summary>
        public bool DropPressed => _drop?.WasPressedThisFrame() ?? false;
        public bool DropReleased => _drop?.WasReleasedThisFrame() ?? false;

        /// <summary>Enter: хост починає раунд із лобі.</summary>
        public bool StartRoundPressed => _startRound?.WasPressedThisFrame() ?? false;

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
            _interact = map.FindAction("Interact", true);
            _primary = map.FindAction("Primary", true);
            _secondary = map.FindAction("Secondary", true);
            _drop = map.FindAction("Drop", true);
            _startRound = map.FindAction("StartRound", true);
            map.Enable();
        }

        public void Disable()
        {
            if (_instance == null) return;
            _instance.Disable();
            Destroy(_instance);
            _instance = null;
            _move = _look = _sprint = _crouch = _jump = _pause = null;
            _interact = _primary = _secondary = _drop = _startRound = null;
        }

        void OnDestroy() => Disable();
    }
}
