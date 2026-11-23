using System.Collections.Generic;
using FireDemo.Core;
using FireDemo.Fire;
using FireDemo.Health;
using FireDemo.Water;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Electric
{
    /// <summary>
    /// [Server] Струм у світі: збирає живі джерела (комп'ютери, фени в розетках, дроти), електризує
    /// воду (калюжі, ставок, колодязь), у якій лежить джерело, і всю воду, що з нею з'єднана
    /// ланцюжком дотиків; позначає електричний вогонь і б'є струмом гравців.
    /// Іскри від удару кожна машина малює сама (RPC з точкою), іскри над водоймами — за станом.
    /// </summary>
    public sealed class ElectricSystem : NetworkBehaviour
    {
        [SerializeField] ElectricConfig _config;
        [SerializeField] PuddleSystem _puddles;
        [SerializeField] FireSystem _fire;
        [SerializeField] PowerComputer[] _computers = new PowerComputer[0];
        [SerializeField] PowerSocket[] _sockets = new PowerSocket[0];
        [Tooltip("Відкрита вода сцени (ставок, колодязь); непровідні джерела пропускаються.")]
        [SerializeField] WaterSource[] _waterBodies = new WaterSource[0];
        [Tooltip("Щиток, від якого живиться дріт опори (порожньо — дріт завжди під струмом).")]
        [SerializeField] ElectricPanel _wirePanel;
        [Tooltip("Звідки звисає дріт (верх опори).")]
        [SerializeField] Transform _wireAnchor;
        [Tooltip("Щитки поверхів і проводка будинку.")]
        [SerializeField] BuildingWiring _building;
        [Tooltip("Іскри удару струмом (локально, з пулу).")]
        [SerializeField] ParticleSystem _shockSparksPrefab;
        [SerializeField, Min(1)] int _shockBurstCount = 40;

        // Біт i — водойма _waterBodies[i] під струмом.
        readonly NetworkVariable<int> _electrifiedBodies = new();

        // Сервер
        readonly List<Vector3> _sources = new();
        /// <summary>Джерела, що б'ють струмом через воду, але не роблять вогонь електричним (обірвані дроти на підлозі).</summary>
        readonly List<Vector3> _waterOnlySources = new();
        /// <summary>Джерела фіч, що роблять вогонь електричним навіть без <see cref="ElectricConfig.HouseholdElectricalFire"/>.</summary>
        readonly List<Vector3> _featureFireSources = new();
        readonly List<WaterConduction.Body> _bodies = new();
        bool[] _live = new bool[0];
        bool[] _liveIslands = new bool[0];
        bool[][] _touch = new bool[0][];
        readonly Dictionary<ulong, float> _nextShock = new();
        float _tickTimer;

        // Усі машини
        ParticleSystem[] _bodySparks;
        ParticleSystem[] _bursts;
        int _nextBurst;

        public ElectricConfig Config => _config;

        public override void OnNetworkSpawn()
        {
            _bursts = new ParticleSystem[3];
            for (int i = 0; i < _bursts.Length; i++)
            {
                _bursts[i] = Instantiate(_shockSparksPrefab, transform);
                _bursts[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            CreateBodySparks();
            _electrifiedBodies.OnValueChanged += HandleBodiesChanged;
            HandleBodiesChanged(0, _electrifiedBodies.Value);

            if (!IsServer) return;
            GameEvents.RoundStarted += HandleRoundStarted;
            GameEvents.RoundReset += HandleRoundReset;
        }

        public override void OnNetworkDespawn()
        {
            _electrifiedBodies.OnValueChanged -= HandleBodiesChanged;
            if (_bodySparks != null)
            {
                foreach (var s in _bodySparks)
                {
                    if (s != null) Destroy(s.gameObject);
                }
            }
            if (_bursts != null)
            {
                foreach (var b in _bursts)
                {
                    if (b != null) Destroy(b.gameObject);
                }
            }
            if (!IsServer) return;
            GameEvents.RoundStarted -= HandleRoundStarted;
            GameEvents.RoundReset -= HandleRoundReset;
        }

        void Update()
        {
            if (!IsSpawned || !IsServer) return;
            _tickTimer += Time.deltaTime;
            if (_tickTimer < _config.TickInterval) return;
            _tickTimer = 0f;

            CollectSources();
            UpdateWater();
            UpdateFire();
            ShockPlayersInPuddles();
        }

        // ================= API для фіч (сервер) =================

        /// <summary>[Server] Удар струмом: шкода, нокдаун, поштовх від джерела, іскри. З кулдауном.</summary>
        public bool Shock(PlayerHealth player, Vector3 from)
        {
            if (!IsServer || player == null) return false;
            ulong id = player.OwnerClientId;
            if (_nextShock.TryGetValue(id, out float next) && Time.time < next) return false;
            _nextShock[id] = Time.time + _config.ShockCooldown;

            var away = Vector3.ProjectOnPlane(player.transform.position - from, Vector3.up);
            if (away.sqrMagnitude < 0.01f) away = Random.insideUnitSphere;
            away = Vector3.ProjectOnPlane(away, Vector3.up).normalized;
            var impulse = (away + Vector3.up * 0.8f).normalized * _config.ShockImpulse;

            player.ApplyDamage(_config.ShockDamage);
            player.Knock(impulse, _config.ShockKnockSeconds);
            var feedback = player.GetComponent<Player.PlayerFeedback>();
            if (feedback != null) feedback.Shake(_config.ShockShakeTrauma, _config.ShockShakeFrequency, _config.ShockKnockSeconds);
            PlayerShockedRpc(player.NetworkObject, player.transform.position + Vector3.up * 1f, _config.ShockKnockSeconds);
            Debug.Log($"[Electric] Player {id} shocked");
            return true;
        }

        /// <summary>
        /// [Server] Гравець гасить вогонь водою: якщо потрапив в електричний вогонь — шанс удару.
        /// </summary>
        public bool TryShockFromElectricalFire(PlayerHealth user, CoolingResult result, float dt, Vector3 firePoint)
        {
            if (!IsServer || !result.TouchedElectricalFire) return false;
            if (Random.value >= _config.FireShockChancePerSecond * dt) return false;
            return Shock(user, firePoint);
        }

        /// <summary>
        /// [Server] Гравець ллє воду в точку: якщо там наелектризована вода — струм іде по струменю, шанс удару.
        /// </summary>
        public bool TryShockFromWaterStream(PlayerHealth user, Vector3 point, float dt)
        {
            if (!IsServer || !IsWaterElectrified(point)) return false;
            if (Random.value >= _config.StreamShockChancePerSecond * dt) return false;
            return Shock(user, point);
        }

        /// <summary>Чи вода в цій точці під струмом: калюжа, ставок чи колодязь (на будь-якій машині).</summary>
        public bool IsWaterElectrified(Vector3 point)
        {
            if (_puddles != null && _puddles.WaterAt(point, out bool electrified, out _) && electrified) return true;
            return ElectrifiedBodyAt(point, 0f) >= 0;
        }

        /// <summary>Чи водойма під струмом (на будь-якій машині).</summary>
        public bool IsElectrified(WaterSource body)
        {
            int i = System.Array.IndexOf(_waterBodies, body);
            return i >= 0 && (_electrifiedBodies.Value & (1 << i)) != 0;
        }

        // ================= Сервер =================

        void CollectSources()
        {
            _sources.Clear();
            _waterOnlySources.Clear();
            _featureFireSources.Clear();
            foreach (var computer in _computers)
            {
                if (computer != null && computer.IsLive) _sources.Add(computer.transform.position);
            }
            foreach (var socket in _sockets)
            {
                if (socket == null || !socket.IsPowered) continue;
                var dryer = socket.Plugged;
                if (dryer != null) _sources.Add(dryer.transform.position);
            }

            // Без щитка дріт опори живий завжди.
            bool wireLive = _wirePanel == null || _wirePanel.IsPowered;
            foreach (var obj in NetworkManager.SpawnManager.SpawnedObjectsList)
            {
                // Прилади будинку: у розетці й поверх під струмом.
                if (obj.TryGetComponent<PoweredDevice>(out var device))
                {
                    if (_building == null || !device.IsPlugged(_config.DevicePlugRange)) continue;
                    var panel = _building.PanelAt(device.Home);
                    if (panel != null && panel.IsPowered) _sources.Add(device.transform.position + Vector3.up * 0.3f);
                    continue;
                }
                // Джерела фіч (обірвані дроти тощо).
                if (obj.TryGetComponent<IElectricSource>(out var extra))
                {
                    if (extra.IsLive)
                    {
                        int from = _sources.Count;
                        extra.CollectPoints(extra.ElectrifiesFire ? _sources : _waterOnlySources);
                        if (extra.ElectrifiesFire)
                            for (int k = from; k < _sources.Count; k++) _featureFireSources.Add(_sources[k]);
                    }
                    continue;
                }
                if (!obj.TryGetComponent<LiveWire>(out var wire)) continue;
                if (!wire.IsConfigured && _wireAnchor != null) wire.Configure(_wireAnchor.position);
                wire.SetLive(wireLive);
                if (wireLive) _sources.Add(wire.Tip);
            }
        }

        /// <summary>
        /// Вода з джерелом усередині — під струмом: острів рідини (зв'язана вода калюж) або водойма.
        /// Далі струм іде дотиками: острів ↔ ставок/колодязь ↔ інша водойма ↔ інший острів.
        /// </summary>
        void UpdateWater()
        {
            int islandCount = _puddles != null ? _puddles.IslandCount : 0;
            int bodyCount = _waterBodies.Length;
            if (_liveIslands.Length != islandCount) _liveIslands = new bool[islandCount];
            if (_live.Length != bodyCount) _live = new bool[bodyCount];
            System.Array.Clear(_liveIslands, 0, islandCount);
            System.Array.Clear(_live, 0, bodyCount);

            _bodies.Clear();
            foreach (var body in _waterBodies)
            {
                // Непровідні теж додаємо (щоб індекси збігалися) — далеко за межами світу.
                _bodies.Add(body != null && body.Conductive
                    ? body.Body
                    : new WaterConduction.Body { Position = Vector3.one * 1e6f });
            }

            float margin = _config.SourceInPuddleMargin;
            for (int n = 0; n < _sources.Count + _waterOnlySources.Count; n++)
            {
                var source = n < _sources.Count ? _sources[n] : _waterOnlySources[n - _sources.Count];
                int island = _puddles != null ? _puddles.IslandAt(source, margin) : -1;
                if (island >= 0 && island < islandCount) _liveIslands[island] = true;
                for (int i = 0; i < bodyCount; i++)
                {
                    if (_bodies[i].Radius > 0f && WaterConduction.Contains(_bodies[i], source, margin)) _live[i] = true;
                }
            }

            // Які острови торкаються яких водойм (рахуємо раз за тік).
            if (_touch.Length != bodyCount) _touch = new bool[bodyCount][];
            for (int i = 0; i < bodyCount; i++)
            {
                if (_touch[i] == null || _touch[i].Length != islandCount) _touch[i] = new bool[islandCount];
                else System.Array.Clear(_touch[i], 0, islandCount);
                if (_bodies[i].Radius > 0f && _puddles != null)
                    _puddles.MarkIslandsTouching(_bodies[i], _config.WaterContactMargin, _touch[i]);
            }

            // Поширення, доки щось змінюється (островів і водойм мало).
            bool changed = true;
            while (changed)
            {
                changed = false;
                for (int i = 0; i < bodyCount; i++)
                {
                    for (int k = 0; k < islandCount; k++)
                    {
                        if (!_touch[i][k] || _live[i] == _liveIslands[k]) continue;
                        _live[i] = _liveIslands[k] = true;
                        changed = true;
                    }
                    if (!_live[i]) continue;
                    for (int j = 0; j < bodyCount; j++)
                    {
                        if (_live[j] || _bodies[j].Radius <= 0f || !WaterConduction.Touch(_bodies[i], _bodies[j], _config.WaterContactMargin)) continue;
                        _live[j] = true;
                        changed = true;
                    }
                }
            }

            if (_puddles != null) _puddles.SetIslandsElectrified(_liveIslands);
            int mask = 0;
            for (int j = 0; j < bodyCount && j < 31; j++)
            {
                if (_live[j] && _waterBodies[j] != null && _waterBodies[j].Conductive) mask |= 1 << j;
            }
            if (_electrifiedBodies.Value != mask) _electrifiedBodies.Value = mask;
        }

        void UpdateFire()
        {
            if (_fire == null) return;
            float sqr = _config.ElectricalFireRadius * _config.ElectricalFireRadius;
            for (int i = 0; i < _fire.NodeCount; i++)
            {
                // Прапорець важить лише для вогню, що горить; решту клітинок не перевіряємо — їх тисячі.
                if (_fire.GetNodeState(i, out _) != FireNodeState.Burning)
                {
                    _fire.SetElectrical(i, false);
                    continue;
                }
                var node = _fire.NodePosition(i);
                bool electrical = false;
                bool household = _config.HouseholdElectricalFire;
                foreach (var source in household ? _sources : _featureFireSources)
                {
                    if ((source - node).sqrMagnitude <= sqr)
                    {
                        electrical = true;
                        break;
                    }
                }
                if (!electrical && household) electrical = NearLiveWiring(node, out _, out _);
                _fire.SetElectrical(i, electrical);
            }
            if (_config.HouseholdElectricalFire) SpreadAlongWiring();
        }

        /// <summary>Чи точка на поверсі з проводкою під струмом і близько до неї (по горизонталі).</summary>
        bool NearLiveWiring(Vector3 point, out int run, out float t)
        {
            run = -1;
            t = 0f;
            if (_building == null) return false;
            for (int r = 0; r < _building.RunCount; r++)
            {
                var w = _building.GetRun(r);
                if (!_building.IsFloorPowered(w.Floor) || !_building.OnFloor(w.Floor, point)) continue;
                if (PowerRules.DistanceXZ(point, w.From, w.To, out t) > _config.WireFireRadius) continue;
                run = r;
                return true;
            }
            return false;
        }

        // Проводка під струмом біля вогню коротить: іскри й нове вогнище далі вздовж кабелю.
        // Шанс — на кабель, а не на кожну палаючу клітинку поруч: інакше густа сітка вогню коротила б у рази частіше.
        readonly Dictionary<int, (int node, float t, int count)> _wireFires = new();

        void SpreadAlongWiring()
        {
            if (_building == null) return;
            float chance = _config.WireIgniteChancePerSecond * _config.TickInterval;
            _wireFires.Clear();
            for (int i = 0; i < _fire.NodeCount; i++)
            {
                if (_fire.GetNodeState(i, out _) != FireNodeState.Burning) continue;
                if (!NearLiveWiring(_fire.NodePosition(i), out int run, out float t)) continue;
                // Випадкова палаюча точка кабелю (резервуарна вибірка).
                _wireFires.TryGetValue(run, out var entry);
                entry.count++;
                if (Random.Range(0, entry.count) == 0)
                {
                    entry.node = i;
                    entry.t = t;
                }
                _wireFires[run] = entry;
            }
            foreach (var (run, entry) in _wireFires)
            {
                if (Random.value >= chance) continue;
                var node = _fire.NodePosition(entry.node);
                float t = entry.t;
                var w = _building.GetRun(run);
                var target = PowerRules.SpreadPoint(w.From, w.To, t, _config.WireSpreadDistance);
                var floorPoint = new Vector3(target.x, node.y, target.z);
                if (_fire.IgniteAt(floorPoint, 1.5f))
                {
                    ShockRpc(target);
                    Debug.Log($"[Electric] Wiring short: fire spread to {floorPoint}");
                }
            }
        }

        void ShockPlayersInPuddles()
        {
            if (_puddles == null || !_puddles.HasWater) return;
            foreach (var client in NetworkManager.ConnectedClientsList)
            {
                if (client.PlayerObject == null) continue;
                var health = client.PlayerObject.GetComponent<PlayerHealth>();
                if (health == null || health.Condition == PlayerCondition.Carried) continue;
                var feet = health.transform.position;
                if (_puddles.WaterAt(feet, out bool electrified, out var water) && electrified)
                {
                    Shock(health, water);
                    continue;
                }
                int body = ElectrifiedBodyAt(feet, 0f);
                if (body >= 0) Shock(health, _waterBodies[body].Surface);
            }
        }

        // Одне зі стартових вогнищ — біля увімкненого комп'ютера: у раунді завжди є електрична пожежа.
        void HandleRoundStarted()
        {
            if (_fire == null) return;
            foreach (var computer in _computers)
            {
                if (computer != null && computer.IsLive && _fire.IgniteAt(computer.transform.position, 2.5f))
                {
                    Debug.Log("[Electric] Electrical fire started near the computer");
                    break;
                }
            }
        }

        void HandleRoundReset() => _nextShock.Clear();

        // ================= Усі машини =================

        /// <summary>Наелектризована водойма (ставок, колодязь), у якій точка, або -1.</summary>
        int ElectrifiedBodyAt(Vector3 point, float margin)
        {
            int mask = _electrifiedBodies.Value;
            for (int i = 0; i < _waterBodies.Length && i < 31; i++)
            {
                if ((mask & (1 << i)) == 0 || _waterBodies[i] == null || !_waterBodies[i].Conductive) continue;
                if (WaterConduction.Contains(_waterBodies[i].Body, point, margin)) return i;
            }
            return -1;
        }

        // Іскри над кожною провідною водоймою — коло радіусом водойми, вмикаються за станом.
        void CreateBodySparks()
        {
            _bodySparks = new ParticleSystem[_waterBodies.Length];
            for (int i = 0; i < _waterBodies.Length; i++)
            {
                var body = _waterBodies[i];
                if (body == null || !body.Conductive) continue;
                var sparks = Instantiate(_shockSparksPrefab, transform);
                sparks.transform.position = body.Surface + Vector3.up * 0.03f;
                var shape = sparks.shape;
                shape.radius = body.Radius;
                var emission = sparks.emission;
                emission.rateOverTime = Mathf.Clamp(body.Radius * 15f, 10f, 40f);
                sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                _bodySparks[i] = sparks;
            }
        }

        void HandleBodiesChanged(int previous, int current)
        {
            if (_bodySparks == null) return;
            for (int i = 0; i < _bodySparks.Length; i++)
            {
                var sparks = _bodySparks[i];
                if (sparks == null) continue;
                bool on = (current & (1 << i)) != 0;
                if (on && !sparks.isEmitting) sparks.Play();
                else if (!on && sparks.isEmitting) sparks.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        /// <summary>
        /// Гравця вдарило: іскри, дуги по тілу (усі машини) і блискавки на екрані (лише в нього самого).
        /// </summary>
        [Rpc(SendTo.ClientsAndHost)]
        void PlayerShockedRpc(NetworkObjectReference player, Vector3 position, float seconds)
        {
            ShockBurst(position);
            if (!player.TryGet(out NetworkObject target, NetworkManager)) return;
            var arcs = target.GetComponent<ShockArcs>();
            if (arcs != null) arcs.Play(seconds, target.IsOwner);
            if (!target.IsOwner) return;
            var context = NetworkManager.GetComponent<GameContext>();
            if (context != null && context.ScreenEffects != null) context.ScreenEffects.Shock(seconds);
        }

        [Rpc(SendTo.ClientsAndHost)]
        void ShockRpc(Vector3 position) => ShockBurst(position);

        void ShockBurst(Vector3 position)
        {
            var burst = _bursts[_nextBurst];
            _nextBurst = (_nextBurst + 1) % _bursts.Length;
            burst.transform.position = position;
            burst.Emit(_shockBurstCount);
            this.PlaySound(SoundId.Zap, position);
        }
    }
}
