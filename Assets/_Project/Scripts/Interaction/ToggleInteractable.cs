using FireDemo.Core;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Interaction
{
    /// <summary>
    /// База для об'єктів з двома станами (відчинено/зачинено, увімкнено/вимкнено).
    /// Стан — NetworkVariable, змінює лише сервер; вигляд кожен клієнт оновлює сам.
    /// </summary>
    public abstract class ToggleInteractable : NetworkBehaviour, IInteractable, ICheckpointState
    {
        [Tooltip("Стан на початку раунду.")]
        [SerializeField] bool _initialState;

        readonly NetworkVariable<bool> _isOn = new();

        public bool IsOn => _isOn.Value;
        public abstract string Prompt { get; }
        public virtual bool CanInteract => IsSpawned;

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                _isOn.Value = _initialState;
                GameEvents.RoundReset += ResetState;
            }
            _isOn.OnValueChanged += HandleChanged;
            OnStateChanged(_isOn.Value, instant: true);
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer) GameEvents.RoundReset -= ResetState;
            _isOn.OnValueChanged -= HandleChanged;
        }

        public void Interact(InteractionContext context)
        {
            if (!IsServer) return;
            bool next = !_isOn.Value;
            OnBeforeToggle(context, next);
            _isOn.Value = next;
        }

        /// <summary>[Server] Перед зміною стану — напр. двері вибирають, у який бік відчинитись.</summary>
        protected virtual void OnBeforeToggle(InteractionContext context, bool willBeOn) { }

        /// <summary>[Server] Задати стан напряму (двері, які дотягли рукою за половину ходу).</summary>
        protected void SetState(bool isOn)
        {
            if (IsServer && _isOn.Value != isOn) _isOn.Value = isOn;
        }

        void ResetState() => _isOn.Value = _initialState;

        // ---------- Чекпойнт (сервер) ----------

        public virtual object CaptureCheckpoint() => _isOn.Value;

        public virtual void RestoreCheckpoint(object state, CheckpointContext context) => SetState((bool)state);

        void HandleChanged(bool previous, bool current)
        {
            OnStateChanged(current, instant: false);
            this.PlaySound(ToggleSound, transform.position);
        }

        /// <summary>Звук перемикання (кожна машина грає сама). None — об'єкт звучить сам (двері рипять від руху).</summary>
        protected virtual SoundId ToggleSound => SoundId.SwitchClick;

        /// <summary>Оновити вигляд. instant — без анімації (спавн, підключення посеред гри).</summary>
        protected abstract void OnStateChanged(bool isOn, bool instant);
    }
}
