using System.Collections.Generic;
using FireDemo.Core;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Fire
{
    /// <summary>
    /// Мережевий адаптер <see cref="FireGrid"/>. Територію (<see cref="FireArea"/>) кожна машина ділить на клітинки
    /// сама — однаково, бо сцена однакова. Симулює лише сервер; стан кожної клітинки (1 байт) іде клієнтам
    /// через NetworkList — передаються лише змінені елементи. VFX кожна машина малює сама з цього стану.
    /// «Вузол» у API нижче — клітинка території.
    /// </summary>
    public sealed class FireSystem : NetworkBehaviour
    {
        [SerializeField] FireConfig _config;
        [Tooltip("Зони території. Порядок важливий: пізніша перезаписує попередні; однаковий на всіх машинах.")]
        [SerializeField] FireArea[] _areas = new FireArea[0];

        NetworkList<byte> _cells;

        // Усі машини
        Vector3[] _positions = new Vector3[0];
        FireMaterial[] _nodeMaterials = new FireMaterial[0];

        // Сервер
        FireGrid _grid;
        float _tickTimer;
        bool _dirty;
        readonly RaycastHit[] _hits = new RaycastHit[16];
        readonly Collider[] _overlaps = new Collider[16];

        public FireConfig Config => _config;
        public int NodeCount => _positions.Length;
        public Vector3 NodePosition(int i) => _positions[i];
        public FireMaterial NodeMaterial(int i) => _nodeMaterials[i];

        /// <summary>[Server] Симуляція для фіч, яким треба більше, ніж дають методи нижче.</summary>
        public FireGrid Grid => _grid;

        void Awake()
        {
            _cells = new NetworkList<byte>();
            BuildLayout();
        }

        void BuildLayout()
        {
            var palette = new List<FireMaterial>();
            var boxes = new List<FireAreaBox>(_areas.Length);
            foreach (var area in _areas)
            {
                if (area == null) continue;
                int material = -1;
                if (!area.Exclude)
                {
                    material = palette.IndexOf(area.Material);
                    if (material < 0)
                    {
                        material = palette.Count;
                        palette.Add(area.Material);
                    }
                }
                boxes.Add(new FireAreaBox
                {
                    Center = area.transform.position,
                    Size = area.Size,
                    Material = material,
                    SolidCheckHeight = area.SolidCheckHeight,
                });
            }

            Physics.SyncTransforms();
            var cells = FireCellLayout.Generate(boxes, _config.CellSize, IsSolidColumn);
            _positions = new Vector3[cells.Count];
            _nodeMaterials = new FireMaterial[cells.Count];
            for (int i = 0; i < cells.Count; i++)
            {
                _positions[i] = cells[i].Position;
                _nodeMaterials[i] = palette[cells[i].Material];
            }
        }

        public override void OnNetworkSpawn()
        {
            if (!IsServer)
            {
                // Розкладка рахується локально — кількість має збігтися з серверною.
                if (_cells.Count != _positions.Length)
                    Debug.LogError($"[Fire] Cell count mismatch: server {_cells.Count}, local {_positions.Length}");
                return;
            }

            var edges = BuildEdges(out int dynamicCount, out int blockedCount);
            _grid = new FireGrid(_config, _positions, _nodeMaterials, edges, IsEdgeBlocked);

            _cells.Clear();
            for (int i = 0; i < _positions.Length; i++) _cells.Add(_grid.Encode(i));

            GameEvents.RoundStarted += OnRoundStarted;
            GameEvents.RoundReset += OnRoundReset;
            Debug.Log($"[Fire] Fire system ready: {_positions.Length} cells, {edges.Count} links ({dynamicCount} through doors), {blockedCount} blocked by walls");
        }

        public override void OnNetworkDespawn()
        {
            if (!IsServer) return;
            GameEvents.RoundStarted -= OnRoundStarted;
            GameEvents.RoundReset -= OnRoundReset;
            _grid = null;
        }

        void Update()
        {
            if (!IsSpawned || !IsServer || _grid == null) return;

            float interval = 1f / _config.TickRate;
            _tickTimer += Time.deltaTime;
            if (_tickTimer >= interval)
            {
                _tickTimer -= interval;
                // Після довгого кадру не наздоганяємо кількома тіками — фізика вогню не така точна.
                if (_tickTimer > interval) _tickTimer = 0f;
                _grid.Tick(interval);
                _dirty = true;
            }
        }

        // Зміни від гасіння, підпалу й електрики за кадр — одним проходом.
        void LateUpdate()
        {
            if (!_dirty || _grid == null) return;
            _dirty = false;
            for (int i = 0; i < _positions.Length; i++)
            {
                byte value = _grid.Encode(i);
                if (_cells[i] != value) _cells[i] = value;
            }
        }

        // ---------- Стан для всіх машин ----------

        /// <summary>Повний стан клітинки з мережевого списку (працює і на клієнті).</summary>
        public FireNodeView GetNodeView(int i)
        {
            if (_cells == null || i >= _cells.Count) return default;
            return FireGrid.DecodeView(_cells[i]);
        }

        /// <summary>Стан клітинки з мережевого списку (працює і на клієнті).</summary>
        public FireNodeState GetNodeState(int i, out float intensity) => GetNodeState(i, out intensity, out _);

        /// <summary>Стан клітинки з мережевого списку + чи це електричний вогонь.</summary>
        public FireNodeState GetNodeState(int i, out float intensity, out bool electrical)
        {
            var view = GetNodeView(i);
            intensity = view.Intensity;
            electrical = view.Electrical;
            return view.State;
        }

        /// <summary>Скільки клітинок зараз горить (за мережевим станом).</summary>
        public int BurningCount
        {
            get
            {
                if (_cells == null) return 0;
                int count = 0;
                for (int i = 0; i < _cells.Count; i++)
                {
                    if (FireGrid.DecodeView(_cells[i]).State == FireNodeState.Burning) count++;
                }
                return count;
            }
        }

        // ---------- API для фіч (лише сервер) ----------

        /// <summary>[Server] Підпалити найближчу до точки клітинку в радіусі, що може зайнятися.</summary>
        public bool IgniteAt(Vector3 point, float maxDistance)
        {
            if (!IsServer || _grid == null) return false;
            int node = _grid.NearestNode(point, maxDistance, ignitableOnly: true);
            if (node < 0 || !_grid.Ignite(node)) return false;
            _dirty = true;
            return true;
        }

        /// <summary>[Server] Охолодити клітинки в радіусі (вода, пісок, порошок); вони ще й намокають.</summary>
        public CoolingResult ApplyCooling(Vector3 point, float radius, float amount, CoolingAgent agent = CoolingAgent.Water)
        {
            if (!IsServer || _grid == null) return default;
            var result = _grid.ApplyCooling(point, radius, amount, agent);
            if (result.NodesHit > 0) _dirty = true;
            return result;
        }

        /// <summary>
        /// [Server] Струмінь чи хлюпання гасильного агента пройшов відрізком <paramref name="from"/> → <paramref name="to"/>
        /// з радіусом дії <paramref name="radius"/> (точка — from = to). Клітинки тут не гасяться (для цього
        /// <see cref="ApplyCooling"/>); подію слухають інші системи — напр. гасіння гравця, що горить.
        /// </summary>
        public event System.Action<Vector3, Vector3, float, CoolingAgent> AgentApplied;

        /// <summary>[Server] Повідомити, куди потрапив гасильний агент (див. <see cref="AgentApplied"/>).</summary>
        public void ReportAgent(Vector3 from, Vector3 to, float radius, CoolingAgent agent)
        {
            if (!IsServer) return;
            AgentApplied?.Invoke(from, to, radius, agent);
        }

        /// <summary>[Server] Позначити клітинку електричною (поруч живе джерело струму).</summary>
        public void SetElectrical(int i, bool value)
        {
            if (!IsServer || _grid == null || _grid.IsElectrical(i) == value) return;
            _grid.SetElectrical(i, value);
            _dirty = true;
        }

        // ---------- Сервер ----------

        void OnRoundStarted()
        {
            int seeds = Mathf.Min(_config.SeedCount, _positions.Length);
            int lit = 0;
            for (int attempt = 0; lit < seeds && attempt < seeds * 20; attempt++)
            {
                if (_grid.Ignite(Random.Range(0, _positions.Length))) lit++;
            }
            _dirty = true;
            if (seeds > 0) Debug.Log($"[Fire] Round started: ignited {lit} cells");
        }

        void OnRoundReset()
        {
            _grid.Reset();
            _tickTimer = 0f;
            _dirty = true;
        }

        // Зв'язки сусідніх клітинок: стіна між ними — зв'язку немає; двері, вікна, дошки (кінематичні тіла) —
        // динамічний зв'язок, який перевіряється на кожному тіку; гравці й фізичні предмети не заважають.
        List<FireEdge> BuildEdges(out int dynamicCount, out int blockedCount)
        {
            var links = FireCellLayout.Links(CellsForLayout(), _config.CellSize, _config.DiagonalWeight, _config.VerticalWeight, _config.MaxRise);
            var edges = new List<FireEdge>(links.Count);
            dynamicCount = blockedCount = 0;
            foreach (var link in links)
            {
                switch (Classify(link.A, link.B))
                {
                    case Passage.Wall:
                        blockedCount++;
                        continue;
                    case Passage.Door:
                        dynamicCount++;
                        edges.Add(new FireEdge { A = link.A, B = link.B, Weight = link.Weight, Dynamic = true });
                        break;
                    default:
                        edges.Add(new FireEdge { A = link.A, B = link.B, Weight = link.Weight });
                        break;
                }
            }
            return edges;
        }

        List<FireCell> CellsForLayout()
        {
            var list = new List<FireCell>(_positions.Length);
            foreach (var p in _positions) list.Add(new FireCell { Position = p });
            return list;
        }

        enum Passage { Open, Door, Wall }

        Passage Classify(int a, int b)
        {
            var result = Passage.Open;
            var lift = Vector3.up * _config.BlockCheckHeight;
            var from = _positions[a] + lift;
            var to = _positions[b] + lift;
            var delta = to - from;
            float distance = delta.magnitude;
            if (distance < 0.01f) return result;

            int count = Physics.RaycastNonAlloc(from, delta / distance, _hits, distance, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var collider = _hits[i].collider;
                if (collider is CharacterController) continue;
                var body = collider.attachedRigidbody;
                if (body == null) return Passage.Wall;
                if (body.isKinematic) result = Passage.Door;
            }
            return result;
        }

        bool IsEdgeBlocked(int e)
        {
            var edge = _grid.Edge(e);
            var lift = Vector3.up * _config.BlockCheckHeight;
            var from = _positions[edge.A] + lift;
            var to = _positions[edge.B] + lift;
            var delta = to - from;
            float distance = delta.magnitude;
            if (distance < 0.01f) return false;

            int count = Physics.RaycastNonAlloc(from, delta / distance, _hits, distance, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var collider = _hits[i].collider;
                if (collider is CharacterController) continue;
                var body = collider.attachedRigidbody;
                if (body == null || body.isKinematic) return true;
            }
            return false;
        }

        // Колона клітинки зайнята стіною: на висоті під стелею (вище за двері) — статичний колайдер.
        // Лише статичні — однаково на всіх машинах незалежно від предметів і дверей.
        bool IsSolidColumn(Vector3 cell, float checkHeight)
        {
            var point = new Vector3(cell.x, cell.y - FireCellLayout.CellLift + checkHeight, cell.z);
            int count = Physics.OverlapSphereNonAlloc(point, 0.2f, _overlaps, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var collider = _overlaps[i];
                if (collider is CharacterController || collider.attachedRigidbody != null) continue;
                return true;
            }
            return false;
        }
    }
}
