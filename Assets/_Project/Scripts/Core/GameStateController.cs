using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Core
{
    /// <summary>
    /// Мережевий адаптер <see cref="GameStateMachine"/>. Стан змінює лише сервер;
    /// клієнти отримують стан, підсумок і час кінця через NetworkVariable
    /// і самі рахують залишок за серверним часом.
    /// </summary>
    public sealed class GameStateController : NetworkBehaviour
    {
        [SerializeField] GameLoopConfig _config;

        readonly NetworkVariable<GameState> _state = new(GameState.Lobby);
        readonly NetworkVariable<RoundOutcome> _outcome = new(RoundOutcome.None);
        readonly NetworkVariable<double> _stateEndTime = new(double.PositiveInfinity);

        GameStateMachine _machine;

        public GameState State => _state.Value;
        public RoundOutcome Outcome => _outcome.Value;

        /// <summary>Залишок часу поточного стану за серверним часом, с.</summary>
        public double Remaining => IsSpawned
            ? GameStateMachine.RemainingUntil(_stateEndTime.Value, NetworkManager.ServerTime.Time)
            : 0;

        public override void OnNetworkSpawn()
        {
            if (!IsServer) return;
            _machine = new GameStateMachine(_config.RoundDuration, _config.ResultsDuration);
            Publish();
        }

        void Update()
        {
            if (!IsSpawned || !IsServer) return;
            var outcome = _machine.Outcome;
            if (!_machine.Tick(NetworkManager.ServerTime.Time)) return;
            OnStateChanged();
            // Поразка: після результатів — не зависати в лобі з напівзруйнованим світом, а грати знову.
            if (_machine.State == GameState.Lobby && outcome != RoundOutcome.Victory && outcome != RoundOutcome.None
                && _config.RestartAfterDefeat)
                StartRound();
        }

        /// <summary>[Server] Почати раунд (лише з лобі).</summary>
        public bool StartRound()
        {
            if (!IsServer) return false;
            if (!_machine.TryStartRound(NetworkManager.ServerTime.Time)) return false;
            OnStateChanged();
            return true;
        }

        /// <summary>[Server] Завершити раунд — для фіч з умовою перемоги/поразки.</summary>
        public bool EndRound(RoundOutcome outcome)
        {
            if (!IsServer) return false;
            if (!_machine.TryEndRound(outcome, NetworkManager.ServerTime.Time)) return false;
            OnStateChanged();
            return true;
        }

        /// <summary>
        /// [Server] Почати раунд заново одразу: світ — у початковий стан (<see cref="GameEvents.RoundReset"/>),
        /// далі звичайний старт (<see cref="GameEvents.RoundStarted"/>). Для поразки без чекпойнта.
        /// </summary>
        public void RestartRound()
        {
            if (!IsServer) return;
            Debug.Log("[Game] Restart round");
            GameEvents.RaiseRoundReset();
            _machine.Restart(NetworkManager.ServerTime.Time);
            Publish();
            GameEvents.RaiseRoundStarted();
        }

        /// <summary>[Server] Посунути кінець раунду (вступна катсцена).</summary>
        public bool ExtendRound(double seconds)
        {
            if (!IsServer || !_machine.TryExtendRound(seconds)) return false;
            Publish();
            return true;
        }

        /// <summary>Клієнт просить почати раунд. Дозволено лише хосту.</summary>
        [Rpc(SendTo.Server)]
        public void RequestStartRoundRpc(RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != NetworkManager.ServerClientId) return;
            StartRound();
        }

        void OnStateChanged()
        {
            Publish();
            Debug.Log($"[Game] State -> {_machine.State} ({_machine.Outcome})");
            // Повернення в лобі — світ у початковий стан.
            if (_machine.State == GameState.Lobby) GameEvents.RaiseRoundReset();
            else if (_machine.State == GameState.Playing) GameEvents.RaiseRoundStarted();
        }

        void Publish()
        {
            _state.Value = _machine.State;
            _outcome.Value = _machine.Outcome;
            _stateEndTime.Value = _machine.StateEndTime;
        }
    }
}
