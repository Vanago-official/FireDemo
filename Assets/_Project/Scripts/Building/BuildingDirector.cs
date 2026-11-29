using System.Collections.Generic;
using FireDemo.Core;
using FireDemo.Electric;
using FireDemo.Health;
using FireDemo.Hose;
using FireDemo.Interaction;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Building
{
    /// <summary>
    /// [Server] Загальні правила механік поверхів на <c>[Game]</c>:
    /// вимкнення струму щитком у провулку (подія <see cref="MissionEvents.PowerCut"/> + рація);
    /// кооп — гідранти вибухають, щойно до них підключили рукав,
    /// і «соло»-дошки 4-го поверху прибираються (у коопі дошки лише за замкненими дверима).
    /// </summary>
    public sealed class BuildingDirector : NetworkBehaviour, ICheckpointState
    {
        [SerializeField] BuildingConfig _config;
        [Tooltip("Головний щиток будинку в провулку.")]
        [SerializeField] ElectricPanel _alleyPanel;
        [Tooltip("Гідранти (і патрубок машини — він не вибухає, TryBurst його пропустить).")]
        [SerializeField] HoseConnector[] _connectors = new HoseConnector[0];
        [Tooltip("Де лежать «соло»-дошки 4-го поверху; у коопі їх прибираємо.")]
        [SerializeField] Transform _soloPlanks;
        [SerializeField, Min(0.5f)] float _soloPlankRadius = 3f;

        readonly Dictionary<HoseConnector, float> _connectedSince = new();
        bool _wasPowered = true;
        bool _powerCutRaised;
        float _pruneAt = -1f;

        public override void OnNetworkSpawn()
        {
            if (!IsServer) return;
            GameEvents.RoundReset += HandleRoundReset;
            GameEvents.RoundStarted += HandleRoundStarted;
            HandleRoundReset();
        }

        public override void OnNetworkDespawn()
        {
            if (!IsServer) return;
            GameEvents.RoundReset -= HandleRoundReset;
            GameEvents.RoundStarted -= HandleRoundStarted;
        }

        void HandleRoundReset()
        {
            _connectedSince.Clear();
            _wasPowered = true;
            _powerCutRaised = false;
            _pruneAt = -1f;
        }

        // ---------- Чекпойнт (сервер) ----------

        public object CaptureCheckpoint() => (_wasPowered, _powerCutRaised);

        public void RestoreCheckpoint(object state, CheckpointContext context)
        {
            (_wasPowered, _powerCutRaised) = ((bool, bool))state;
            _connectedSince.Clear();
        }

        void HandleRoundStarted()
        {
            HandleRoundReset();
            _pruneAt = Time.time + (_config != null ? _config.CoopPlankPruneDelay : 1.5f);
        }

        void Update()
        {
            if (!IsSpawned || !IsServer || _config == null) return;
            WatchPower();
            if (BuildingNet.IsCoop(this)) BurstConnectedHydrants();
            if (_pruneAt >= 0f && Time.time >= _pruneAt)
            {
                _pruneAt = -1f;
                if (BuildingNet.IsCoop(this)) PruneSoloPlanks();
            }
        }

        void WatchPower()
        {
            if (_alleyPanel == null || !_alleyPanel.IsSpawned) return;
            bool powered = _alleyPanel.IsPowered;
            if (_wasPowered && !powered && !_powerCutRaised)
            {
                _powerCutRaised = true;
                Debug.Log("[Building] Building power cut at the alley panel");
                MissionEvents.RaisePowerCut();
                RadioRpc(SoundId.VoiceRadioPowerCut, "Струм вимкнено. Можна заходити.", _config.PowerCutRadioDelay);
            }
            _wasPowered = powered;
        }

        // Кооп: гідрант, до якого підключили рукав, гарантовано вибухає — працюють одним рукавом від машини.
        void BurstConnectedHydrants()
        {
            foreach (var c in _connectors)
            {
                if (c == null || !c.IsSpawned || c.IsBurst) continue;
                if (c.Hose == null)
                {
                    _connectedSince.Remove(c);
                    continue;
                }
                if (!_connectedSince.TryGetValue(c, out float since))
                {
                    _connectedSince[c] = Time.time;
                    continue;
                }
                if (Time.time - since < _config.CoopHydrantBurstDelay) continue;
                if (c.TryBurst(1f)) Debug.Log($"[Building] Coop: {c.DisplayName} burst on hose connect");
                _connectedSince.Remove(c);
            }
        }

        void PruneSoloPlanks()
        {
            if (_soloPlanks == null) return;
            var toDespawn = new List<NetworkObject>();
            foreach (var obj in NetworkManager.SpawnManager.SpawnedObjectsList)
            {
                if (!obj.TryGetComponent<Plank>(out _)) continue;
                if (obj.TryGetComponent<PickupItem>(out var item) && item.IsHeld) continue;
                if (Vector3.Distance(obj.transform.position, _soloPlanks.position) <= _soloPlankRadius) toDespawn.Add(obj);
            }
            foreach (var obj in toDespawn) obj.Despawn(destroy: true);
            if (toDespawn.Count > 0) Debug.Log($"[Building] Coop: removed {toDespawn.Count} solo planks on floor 4");
        }

        [Rpc(SendTo.ClientsAndHost)]
        void RadioRpc(SoundId voice, string text, float delay)
        {
            if (delay <= 0f) BuildingNet.Radio(this, voice, text);
            else StartCoroutine(RadioLater(voice, text, delay));
        }

        System.Collections.IEnumerator RadioLater(SoundId voice, string text, float delay)
        {
            yield return new WaitForSeconds(delay);
            BuildingNet.Radio(this, voice, text);
        }
    }
}
