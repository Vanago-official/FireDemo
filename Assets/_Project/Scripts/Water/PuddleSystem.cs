using System;
using System.Collections.Generic;
using FireDemo.Core;
using FireDemo.Fire;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Water
{
    /// <summary>Що за рідина: вода чи піна (пінний вогнегасник). Кожна — своя <see cref="PuddleSystem"/>.</summary>
    public enum FluidKind : byte
    {
        Water,
        Foam,
    }

    /// <summary>
    /// Вода на підлозі — рідина з частинок (<see cref="FluidSimulation"/>), яку рахує лише сервер:
    /// інструменти додають воду (<see cref="AddWater"/>, <see cref="PourWater"/>), вона тече, злипається
    /// в калюжі, стікає вниз, гасить вогонь, проводить струм (по островах — зв'язаній воді).
    /// Клієнтам сервер шле змінені частинки (<see cref="FluidPacket"/>, іменоване повідомлення), а клієнт
    /// плавно доганяє їхні позиції. Малює воду <see cref="FluidSurfaceVfx"/> на кожній машині.
    /// Піна — та сама рідина з іншим <see cref="FluidConfig"/> (<see cref="FluidKind.Foam"/>, на дочірньому
    /// об'єкті <c>[Game]/Foam</c>), зі своїм каналом повідомлень. Струм проводить лише вода (див. ElectricSystem).
    /// </summary>
    public sealed class PuddleSystem : NetworkBehaviour, ICheckpointState
    {
        [SerializeField] FluidKind _kind;
        [SerializeField] PuddleConfig _config;
        [SerializeField] FluidConfig _fluid;
        [Tooltip("Вогонь, який гасить вода. Може бути порожнім.")]
        [SerializeField] FireSystem _fire;

        struct ClientParticle
        {
            public ushort Id;
            public Vector3 Target;
            public Vector3 Display;
            public bool Airborne;
            public bool Electrified;
            public float Size;
            /// <summary>Швидкість краплі в польоті (з двох пакетів) — щоб між пакетами вона летіла, а не стояла.</summary>
            public Vector3 Velocity;
            public Vector3 Received;
            public float ReceivedAt;
        }

        // Сервер
        FluidSimulation _sim;
        SettingsService _settings;
        float _stepTimer;
        float _tickTimer;
        float _syncTimer;
        readonly Dictionary<int, ulong> _sent = new();
        readonly HashSet<ulong> _readyClients = new();
        readonly List<FluidPacket.Particle> _updates = new();
        readonly List<ushort> _removed = new();
        readonly List<ulong> _targets = new();
        readonly List<Rigidbody> _bodies = new();
        readonly Collider[] _overlap = new Collider[64];
        readonly Dictionary<ulong, Vector3> _playerPositions = new();
        bool[] _electrifiedIslands = new bool[0];

        // Клієнт
        readonly List<ClientParticle> _view = new();
        readonly Dictionary<ushort, int> _viewIndex = new();

        public PuddleConfig Config => _config;
        public FluidConfig Fluid => _fluid;
        public FluidKind Kind => _kind;

        /// <summary>Система потрібної рідини на об'єкті гри (вода — на ньому, піна — на дочірньому).</summary>
        public static PuddleSystem Find(GameObject game, FluidKind kind)
        {
            if (game == null) return null;
            foreach (var system in game.GetComponentsInChildren<PuddleSystem>(true))
            {
                if (system._kind == kind) return system;
            }
            return null;
        }

        string MessageName => _kind == FluidKind.Water ? FluidPacket.MessageName : $"{FluidPacket.MessageName}.{_kind}";

        /// <summary>Частинка впала на підлогу з польоту (на всіх машинах) — для бризок.</summary>
        public event Action<Vector3> Landed;

        // ================= Перегляд (усі машини) =================

        bool ServerSide => IsServer && _sim != null;

        public int ParticleCount => !IsSpawned ? 0 : ServerSide ? _sim.Count : _view.Count;
        public bool HasWater => ParticleCount > 0;
        /// <summary>Позиція для показу: на сервері — між двома кроками симуляції (плавно щокадру), на клієнті — згладжена з мережі.</summary>
        public Vector3 ParticlePosition(int i) => ServerSide ? _sim.DisplayPosition(i, StepBlend) : _view[i].Display;

        // Яка частка кроку минула з останнього кроку симуляції (показ відстає на крок, зате без ривків).
        float StepBlend => Mathf.Clamp01(_stepTimer / Mathf.Max(1e-4f, _config.SimulationStep));
        public bool ParticleAirborne(int i) => ServerSide ? _sim.Airborne(i) : _view[i].Airborne;
        public bool ParticleElectrified(int i) => ServerSide ? _sim.Electrified(i) : _view[i].Electrified;
        /// <summary>Об'єм частинки, л.</summary>
        public float ParticleVolume(int i) => ServerSide ? _sim.Volume(i) : _view[i].Size * _fluid.ParticleVolume;

        /// <summary>Чи точка у воді (на будь-якій машині); найближча частинка й чи вона під струмом.</summary>
        public bool WaterAt(Vector3 point, out bool electrified, out Vector3 nearest)
        {
            electrified = false;
            nearest = point;
            if (!IsSpawned) return false;
            if (ServerSide)
            {
                int i = _sim.Nearest(point, _config.WaterReach, _config.HeightTolerance);
                if (i < 0) return false;
                electrified = _sim.Electrified(i);
                nearest = _sim.Position(i);
                return true;
            }
            float best = _config.WaterReach * _config.WaterReach;
            int found = -1;
            for (int i = 0; i < _view.Count; i++)
            {
                var p = _view[i];
                if (p.Airborne) continue;
                var d = p.Display - point;
                if (Mathf.Abs(d.y) > _config.HeightTolerance) continue;
                float sqr = d.x * d.x + d.z * d.z;
                if (sqr > best) continue;
                best = sqr;
                found = i;
            }
            if (found < 0) return false;
            electrified = _view[found].Electrified;
            nearest = _view[found].Display;
            return true;
        }

        public bool WaterAt(Vector3 point) => WaterAt(point, out _, out _);

        // ================= Життєвий цикл =================

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                _sim = new FluidSimulation(_fluid, new UnityFluidWorld(Physics.DefaultRaycastLayers), Environment.TickCount);
                // Повзунок «вода на карті» хоста — скільки частинок можна рахувати.
                var context = NetworkManager.GetComponent<GameContext>();
                _settings = context != null ? context.Settings : null;
                if (_settings != null) _settings.Changed += ApplyWaterLimit;
                ApplyWaterLimit();
                GameEvents.RoundReset += HandleRoundReset;
                NetworkManager.OnClientDisconnectCallback += HandleClientDisconnected;
            }
            else
            {
                NetworkManager.CustomMessagingManager.RegisterNamedMessageHandler(MessageName, HandlePacket);
                RequestSnapshotRpc();
            }
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer)
            {
                GameEvents.RoundReset -= HandleRoundReset;
                if (_settings != null) _settings.Changed -= ApplyWaterLimit;
                _settings = null;
                if (NetworkManager != null) NetworkManager.OnClientDisconnectCallback -= HandleClientDisconnected;
                _sim = null;
                _sent.Clear();
                _readyClients.Clear();
            }
            else if (NetworkManager != null && NetworkManager.CustomMessagingManager != null)
            {
                NetworkManager.CustomMessagingManager.UnregisterNamedMessageHandler(MessageName);
            }
            _view.Clear();
            _viewIndex.Clear();
        }

        void Update()
        {
            if (!IsSpawned) return;
            if (ServerSide) ServerUpdate();
            else ClientUpdate();
        }

        // ================= Сервер: API =================

        /// <summary>[Server] Вилити воду в точку на підлозі; <paramref name="velocity"/> — куди вона біжить.</summary>
        public void AddWater(Vector3 point, float amount, Vector3 velocity = default)
        {
            if (!ServerSide || amount <= 0f) return;
            var world = new UnityFluidWorld(Physics.DefaultRaycastLayers);
            var normal = Vector3.up;
            if (world.ProbeFloor(point + Vector3.up * 0.2f, 0.5f, out var floor, out var floorNormal, out bool sink))
            {
                if (sink) return; // у ставок — просто вливається
                point = floor;
                normal = floorNormal;
            }
            _sim.Add(point, velocity, amount, true, normal);
        }

        /// <summary>[Server] Вода летить (вихлюп, розрив балона): падає, де впаде, і тече далі.</summary>
        public void PourWater(Vector3 origin, Vector3 velocity, float amount)
        {
            if (!ServerSide || amount <= 0f) return;
            _sim.Add(origin, velocity, amount, false, Vector3.up, spread: 1f);
        }

        /// <summary>
        /// [Server] Струмінь із сопла: за <paramref name="duration"/> с вилетіло <paramref name="amount"/> рідини
        /// зі швидкістю <paramref name="velocity"/>. Краплі летять дугою, б'ються об стіни й гравців і стікають у калюжу.
        /// </summary>
        public void EmitStream(Vector3 origin, Vector3 velocity, float amount, float duration, float spread = 0.4f)
        {
            if (!ServerSide || amount <= 0f) return;
            _sim.AddStream(origin, velocity, amount, duration, spread);
        }

        /// <summary>[Server] Острови (зв'язана вода) — для струму.</summary>
        public int IslandCount => ServerSide ? _sim.IslandCount : 0;

        /// <summary>[Server] Острів, у якому точка (з запасом), або -1.</summary>
        public int IslandAt(Vector3 point, float margin)
        {
            if (!ServerSide) return -1;
            int i = _sim.Nearest(point, _config.WaterReach + margin, _config.HeightTolerance);
            return i >= 0 ? _sim.Island(i) : -1;
        }

        /// <summary>[Server] Позначити острови, що торкаються водойми (ставок, колодязь).</summary>
        public void MarkIslandsTouching(WaterConduction.Body body, float margin, bool[] mark)
        {
            if (!ServerSide) return;
            for (int i = 0; i < _sim.Count; i++)
            {
                int island = _sim.Island(i);
                if (island < 0 || island >= mark.Length || mark[island]) continue;
                if (WaterConduction.Contains(body, _sim.Position(i), margin)) mark[island] = true;
            }
        }

        /// <summary>[Server] Які острови під струмом (рахує електрика).</summary>
        public void SetIslandsElectrified(bool[] live)
        {
            if (!ServerSide) return;
            if (_electrifiedIslands.Length < live.Length) _electrifiedIslands = new bool[live.Length];
            Array.Copy(live, _electrifiedIslands, live.Length);
            for (int i = live.Length; i < _electrifiedIslands.Length; i++) _electrifiedIslands[i] = false;
            ApplyElectrified();
        }

        /// <summary>[Server] Центр острова — звідки «б'є» струм.</summary>
        public Vector3 IslandCenter(int island) => ServerSide && island >= 0 && island < _sim.IslandCount ? _sim.IslandBounds(island).center : Vector3.zero;

        void ApplyWaterLimit()
        {
            if (_sim == null) return;
            float liters = _settings != null ? _settings.Settings.WaterLimit : GameSettings.DefaultWater;
            _sim.Limit = Mathf.Max(1, Mathf.RoundToInt(liters / _fluid.ParticleVolume));
        }

        // ================= Сервер: цикл =================

        void ServerUpdate()
        {
            float dt = Time.deltaTime;
            _tickTimer += dt;
            if (_tickTimer >= _config.TickInterval)
            {
                _tickTimer = 0f;
                _sim.RebuildIslands();
                ApplyElectrified();
                CoolFire();
                CollectBodies();
            }

            _stepTimer += dt;
            if (_stepTimer >= _config.SimulationStep)
            {
                float step = Mathf.Min(_stepTimer, 0.1f);
                _stepTimer = 0f;
                PushBodies(step);
                _sim.Step(step);
                foreach (var landing in _sim.Landings) Landed?.Invoke(landing);
                _sim.Landings.Clear();
            }

            _syncTimer += dt;
            if (_syncTimer >= _config.SyncInterval)
            {
                _syncTimer = 0f;
                SendDelta();
            }
        }

        // Острови перенумеровуються щоразу — прапорець «під струмом» тримає кожна частинка.
        void ApplyElectrified()
        {
            for (int i = 0; i < _sim.Count; i++)
            {
                int island = _sim.Island(i);
                _sim.SetElectrified(i, island >= 0 && island < _electrifiedIslands.Length && _electrifiedIslands[island]);
            }
        }

        void CoolFire()
        {
            if (_fire == null || _sim.Count == 0) return;
            for (int i = 0; i < _fire.NodeCount; i++)
            {
                if (_fire.GetNodeState(i, out _) != FireNodeState.Burning) continue;
                var node = _fire.NodePosition(i);
                if (_sim.Nearest(node, _config.FireReach, _config.HeightTolerance) < 0) continue;
                _fire.ApplyCooling(node, _config.FireReach, _config.FireCoolingPerTick,
                    _kind == FluidKind.Foam ? CoolingAgent.Foam : CoolingAgent.Water);
            }
        }

        // Рухомі тіла біля води (ящики, стільці, кинуті предмети). Гравців рахуємо окремо — за позицією.
        void CollectBodies()
        {
            _bodies.Clear();
            for (int island = 0; island < _sim.IslandCount; island++)
            {
                var bounds = _sim.IslandBounds(island);
                var extents = bounds.extents + new Vector3(0.6f, 0.6f, 0.6f);
                int count = Physics.OverlapBoxNonAlloc(bounds.center, extents, _overlap, Quaternion.identity,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                for (int k = 0; k < count; k++)
                {
                    var body = _overlap[k].attachedRigidbody;
                    if (body == null || body.isKinematic || _bodies.Contains(body)) continue;
                    var root = body.transform.root.GetComponent<NetworkObject>();
                    if (root != null && root.IsPlayerObject) continue;
                    _bodies.Add(body);
                }
            }
        }

        void PushBodies(float dt)
        {
            float minSqr = _config.PushMinSpeed * _config.PushMinSpeed;
            foreach (var body in _bodies)
            {
                if (body == null) continue;
                var velocity = body.linearVelocity;
                if (velocity.sqrMagnitude < minSqr) continue;
                var bounds = BodyBounds(body);
                float radius = Mathf.Clamp(Mathf.Max(bounds.extents.x, bounds.extents.z) + 0.1f, 0.15f, 1f);
                _sim.Push(new Vector3(bounds.center.x, bounds.min.y, bounds.center.z), radius, velocity, _config.PushStrength);
            }

            foreach (var client in NetworkManager.ConnectedClientsList)
            {
                var player = client.PlayerObject;
                if (player == null) continue;
                var position = player.transform.position;
                bool known = _playerPositions.TryGetValue(client.ClientId, out var last);
                _playerPositions[client.ClientId] = position;
                if (!known || dt <= 1e-4f) continue;
                var velocity = (position - last) / dt;
                if (velocity.sqrMagnitude < minSqr || velocity.sqrMagnitude > 400f) continue; // телепорт — не штовхає
                _sim.Push(position, _config.PlayerPushRadius, velocity, _config.PushStrength);
            }
        }

        static Bounds BodyBounds(Rigidbody body)
        {
            var colliders = body.GetComponentsInChildren<Collider>();
            var bounds = new Bounds(body.position, Vector3.zero);
            bool first = true;
            foreach (var c in colliders)
            {
                if (c.isTrigger || !c.enabled) continue;
                if (first) bounds = c.bounds;
                else bounds.Encapsulate(c.bounds);
                first = false;
            }
            return bounds;
        }

        void HandleRoundReset()
        {
            _sim.Clear();
            _electrifiedIslands = new bool[0];
        }

        // ---------- Чекпойнт (сервер) ----------

        public object CaptureCheckpoint() => _sim.Capture();

        public void RestoreCheckpoint(object state, CheckpointContext context)
        {
            _sim.Restore((FluidSimulation.ParticleSnapshot[])state);
            _electrifiedIslands = new bool[0];
            _bodies.Clear();
        }

        // ================= Мережа: сервер =================

        [Rpc(SendTo.Server)]
        void RequestSnapshotRpc(RpcParams rpcParams = default)
        {
            if (!ServerSide) return;
            ulong client = rpcParams.Receive.SenderClientId;
            _updates.Clear();
            for (int i = 0; i < _sim.Count; i++) _updates.Add(Snapshot(i));
            _removed.Clear();
            Send(client, full: true);
            _readyClients.Add(client);
        }

        void HandleClientDisconnected(ulong client)
        {
            _readyClients.Remove(client);
            _playerPositions.Remove(client);
        }

        void SendDelta()
        {
            _updates.Clear();
            _removed.Clear();
            for (int i = 0; i < _sim.Count; i++)
            {
                var p = Snapshot(i);
                ulong packed = FluidPacket.Pack(p);
                if (_sent.TryGetValue(_sim.Id(i), out ulong last) && last == packed) continue;
                _sent[_sim.Id(i)] = packed;
                _updates.Add(p);
            }
            foreach (int id in _sim.RemovedIds)
            {
                _sent.Remove(id);
                _removed.Add((ushort)id);
            }
            _sim.RemovedIds.Clear();
            if (_updates.Count == 0 && _removed.Count == 0) return;

            _targets.Clear();
            foreach (ulong client in _readyClients)
            {
                if (client != NetworkManager.ServerClientId) _targets.Add(client);
            }
            if (_targets.Count == 0) return;
            using var writer = FluidPacket.Build(false, _updates, _removed);
            NetworkManager.CustomMessagingManager.SendNamedMessage(MessageName, _targets, writer,
                NetworkDelivery.ReliableFragmentedSequenced);
        }

        void Send(ulong client, bool full)
        {
            if (client == NetworkManager.ServerClientId) return;
            using var writer = FluidPacket.Build(full, _updates, _removed);
            NetworkManager.CustomMessagingManager.SendNamedMessage(MessageName, client, writer,
                NetworkDelivery.ReliableFragmentedSequenced);
        }

        FluidPacket.Particle Snapshot(int i) => new()
        {
            Id = (ushort)_sim.Id(i),
            Position = _sim.Position(i),
            Airborne = _sim.Airborne(i),
            Electrified = _sim.Electrified(i),
            Size = _sim.Volume(i) / _fluid.ParticleVolume,
        };

        // ================= Мережа: клієнт =================

        readonly List<FluidPacket.Particle> _received = new();
        readonly List<ushort> _receivedRemoved = new();

        void HandlePacket(ulong sender, FastBufferReader reader)
        {
            FluidPacket.Read(reader, out bool full, _received, _receivedRemoved);
            if (full)
            {
                _view.Clear();
                _viewIndex.Clear();
            }
            foreach (ushort id in _receivedRemoved) RemoveView(id);
            foreach (var p in _received)
            {
                if (_viewIndex.TryGetValue(p.Id, out int i))
                {
                    var v = _view[i];
                    if (v.Airborne && !p.Airborne) Landed?.Invoke(p.Position);
                    float since = Time.time - v.ReceivedAt;
                    v.Velocity = v.Airborne && p.Airborne && since > 1e-3f ? (p.Position - v.Received) / Mathf.Max(since, _config.SyncInterval * 0.5f) : Vector3.zero;
                    v.Received = p.Position;
                    v.ReceivedAt = Time.time;
                    v.Target = p.Position;
                    v.Airborne = p.Airborne;
                    v.Electrified = p.Electrified;
                    v.Size = p.Size;
                    _view[i] = v;
                }
                else
                {
                    _viewIndex[p.Id] = _view.Count;
                    _view.Add(new ClientParticle
                    {
                        Id = p.Id,
                        Target = p.Position,
                        Display = p.Position,
                        Airborne = p.Airborne,
                        Electrified = p.Electrified,
                        Size = p.Size,
                        Received = p.Position,
                        ReceivedAt = Time.time,
                    });
                }
            }
        }

        void RemoveView(ushort id)
        {
            if (!_viewIndex.TryGetValue(id, out int i)) return;
            int last = _view.Count - 1;
            if (i != last)
            {
                _view[i] = _view[last];
                _viewIndex[_view[i].Id] = i;
            }
            _view.RemoveAt(last);
            _viewIndex.Remove(id);
        }

        // Вода на підлозі плавно доганяє позицію з мережі. Крапля в польоті між пакетами летить далі
        // (швидкість з двох останніх пакетів + гравітація) — інакше струмінь у клієнта «тупцює» на 15 Гц.
        void ClientUpdate()
        {
            float dt = Time.deltaTime;
            float t = 1f - Mathf.Exp(-_config.ClientSmoothing * dt);
            for (int i = 0; i < _view.Count; i++)
            {
                var v = _view[i];
                if (v.Airborne && v.Velocity.sqrMagnitude > 1e-6f)
                {
                    v.Velocity += Vector3.down * (_fluid.Gravity * dt);
                    v.Target += v.Velocity * dt;
                    v.Display += v.Velocity * dt;
                }
                v.Display = Vector3.Lerp(v.Display, v.Target, t);
                _view[i] = v;
            }
        }
    }
}
