using FireDemo.Core;
using FireDemo.Health;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FireDemo.Cheats
{
    /// <summary>
    /// Чит-коди гравця (на префабі гравця). Власник ловить набраний текст (<see cref="Keyboard.onTextInput"/>),
    /// лише поки курсор захоплений грою, і шле серверу намір (<see cref="CheatRpc"/>). Сервер застосовує чит до
    /// цього гравця: HESOYAM — здоров'я, AEZAKMI — безсмертя, DVERIGEN — злам з одного удару. Підказки з кодами —
    /// листочки на пожежній машині. Стан перемикачів — NetworkVariable; підтвердження бачить лише власник.
    /// </summary>
    public sealed class PlayerCheats : NetworkBehaviour, IPlayerCheats
    {
        [SerializeField] PlayerHealth _health;

        readonly NetworkVariable<bool> _immortal = new();
        readonly NetworkVariable<bool> _oneHitBreak = new();

        readonly CheatCodes _codes = new();
        Keyboard _keyboard;
        GameContext _context;

        public bool Immortal => _immortal.Value;
        public bool OneHitBreak => _oneHitBreak.Value;

        public override void OnNetworkSpawn()
        {
            if (!IsOwner) return;
            _context = NetworkManager.GetComponent<GameContext>();
            _keyboard = Keyboard.current;
            if (_keyboard != null) _keyboard.onTextInput += HandleText;
        }

        public override void OnNetworkDespawn()
        {
            if (_keyboard != null) _keyboard.onTextInput -= HandleText;
            _keyboard = null;
        }

        // [Owner] Набраний символ. Меню й поле адреси не рахуються — лише гра.
        void HandleText(char c)
        {
            if (!CursorLock.IsLocked)
            {
                _codes.Clear();
                return;
            }
            if (_codes.Push(c, out var id)) CheatRpc(id);
        }

        [Rpc(SendTo.Server)]
        void CheatRpc(CheatId id)
        {
            bool on = true;
            switch (id)
            {
                case CheatId.Hesoyam:
                    if (_health != null) _health.CheatRestore();
                    break;
                case CheatId.Aezakmi:
                    on = _immortal.Value = !_immortal.Value;
                    break;
                case CheatId.Dverigen:
                    on = _oneHitBreak.Value = !_oneHitBreak.Value;
                    break;
                default:
                    return;
            }
            Debug.Log($"[Cheats] Player {OwnerClientId}: {id}{(id == CheatId.Hesoyam ? string.Empty : on ? " on" : " off")}");
            ConfirmRpc(id, on);
        }

        [Rpc(SendTo.Owner)]
        void ConfirmRpc(CheatId id, bool on)
        {
            _context?.Subtitles?.Show("Чит", CheatCodes.Describe(id, on), 2.5f);
            _context?.Sounds?.Play2D(SoundId.SwitchClick);
        }
    }
}
