using System;
using FireDemo.Core;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Fire
{
    /// <summary>
    /// Мережевий стан фізичного предмета, що горить (<see cref="Flammable"/> на мережевому тілі).
    /// Сервер займає під предмет слот у <see cref="FireSystem"/> і пише стан (+ обвуглення) у NetworkVariable.
    /// Палаючий предмет переносить вогонь: де він лежить — там і гріє. Згорілий — легкий обвуглений каркас,
    /// що розсипається від сильного удару.
    /// </summary>
    [RequireComponent(typeof(Flammable))]
    public sealed class FlammableBody : NetworkBehaviour
    {
        readonly NetworkVariable<ushort> _state = new();

        Flammable _flammable;
        FireSystem _fire;
        Rigidbody _body;
        float _baseMass;
        bool _crumbled;

        public Flammable Flammable => _flammable != null ? _flammable : _flammable = GetComponent<Flammable>();

        /// <summary>[Server] Маса цілого предмета (згорілий легший).</summary>
        public float BaseMass => _baseMass;

        /// <summary>[Server] Слот у сітці вогню (-1 — немає).</summary>
        internal int Slot { get; set; } = -1;

        /// <summary>Каркас розсипався: центр і розмір габаритів (усі машини, для VFX).</summary>
        public static event Action<Vector3, Vector3> Crumbled;

        public override void OnNetworkSpawn()
        {
            _body = GetComponent<Rigidbody>();
            if (_body != null) _baseMass = _body.mass;
            _state.OnValueChanged += OnStateChanged;
            OnStateChanged(0, _state.Value);

            var context = NetworkManager.GetComponent<GameContext>();
            var game = context != null ? context.GameState : null;
            _fire = game != null ? game.GetComponent<FireSystem>() : null;
            if (_fire != null) _fire.RegisterBody(this);
        }

        public override void OnNetworkDespawn()
        {
            _state.OnValueChanged -= OnStateChanged;
            if (_fire != null) _fire.UnregisterBody(this);
            _fire = null;
        }

        /// <summary>[Server] Новий стан із сітки.</summary>
        internal void ServerPublish(ushort word)
        {
            if (_state.Value != word) _state.Value = word;
        }

        void OnStateChanged(ushort previous, ushort current)
        {
            var view = FireGrid.DecodeView(current);
            Flammable.SetView(view);
            // Згорілий каркас легший — його легко штовхнути й кинути.
            if (IsServer && _body != null && _fire != null)
                _body.mass = view.State == FireNodeState.BurntOut ? _baseMass * _fire.Config.BurntMassFactor : _baseMass;
        }

        // [Server] Сильний удар по згорілому каркасу — розсипається.
        void OnCollisionEnter(Collision collision)
        {
            if (!IsServer || !IsSpawned || _crumbled || _fire == null) return;
            if (Flammable.View.State != FireNodeState.BurntOut) return;
            float impulse = collision.impulse.magnitude;
            if (impulse < 1e-3f && _body != null) impulse = _body.mass * collision.relativeVelocity.magnitude;
            if (impulse < _fire.Config.CrumbleImpulse) return;
            _crumbled = true;
            var bounds = Flammable.WorldBounds();
            CrumbleRpc(bounds.center, bounds.size);
            Debug.Log($"[Fire] {name} crumbled to ash");
            NetworkObject.Despawn(destroy: true);
        }

        [Rpc(SendTo.Everyone)]
        void CrumbleRpc(Vector3 center, Vector3 size) => Crumbled?.Invoke(center, size);
    }
}
