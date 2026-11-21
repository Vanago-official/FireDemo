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
        InputAction _slot1, _slot2, _slot3, _slotScroll;
        InputActionMap _map;
        bool _suspended;

        public bool IsEnabled => _instance != null;

        /// <summary>
        /// Тимчасово вимкнути всі дії, крім паузи й огляду (вибух, катсцена). Вимкнені дії читаються як «нічого не натиснуто».
        /// </summary>
        public bool Suspended
        {
            get => _suspended;
            set
            {
                if (_suspended == value) return;
                _suspended = value;
                ApplySuspended();
            }
        }

        void ApplySuspended()
        {
            if (_map == null) return;
            foreach (var action in _map.actions)
            {
                if (action == _pause || action == _look) continue;
                if (_suspended) action.Disable();
                else action.Enable();
            }
        }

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

        /// <summary>1/2/3: вибрати слот інвентаря (0..2), або -1 — нічого не натиснуто.</summary>
        public int SlotPressed =>
            _slot1 != null && _slot1.WasPressedThisFrame() ? 0 :
            _slot2 != null && _slot2.WasPressedThisFrame() ? 1 :
            _slot3 != null && _slot3.WasPressedThisFrame() ? 2 : -1;

        /// <summary>Коліщатко: +1 — наступний слот, -1 — попередній, 0 — не крутили.</summary>
        public int SlotScroll
        {
            get
            {
                float v = _slotScroll?.ReadValue<float>() ?? 0f;
                return v > 0.01f ? -1 : v < -0.01f ? 1 : 0;
            }
        }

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
            _slot1 = map.FindAction("Slot1", true);
            _slot2 = map.FindAction("Slot2", true);
            _slot3 = map.FindAction("Slot3", true);
            _slotScroll = map.FindAction("SlotScroll", true);
            map.Enable();
            _map = map;
            ApplySuspended();
        }

        public void Disable()
        {
            if (_instance == null) return;
            _instance.Disable();
            Destroy(_instance);
            _instance = null;
            _map = null;
            _move = _look = _sprint = _crouch = _jump = _pause = null;
            _interact = _primary = _secondary = _drop = _startRound = null;
            _slot1 = _slot2 = _slot3 = _slotScroll = null;
        }

        void OnDestroy() => Disable();
    }
}
