using FireDemo.Core;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Fire
{
    /// <summary>
    /// Мережевий адаптер <see cref="FireSimulation"/>. Симулює лише сервер; стан кожного вузла
    /// (1 байт) іде клієнтам через NetworkList — передаються лише змінені елементи.
    /// VFX кожна машина малює сама з цього стану (<see cref="FireVfx"/>).
    /// </summary>
    public sealed class FireSystem : NetworkBehaviour
    {
        [SerializeField] FireConfig _config;
        [Tooltip("Вузли вогню. Порядок має бути однаковим на всіх машинах (одна сцена).")]
        [SerializeField] FireNode[] _nodes = new FireNode[0];

        NetworkList<byte> _cells;

        // Сервер
        FireSimulation _simulation;
        float _tickTimer;
        readonly RaycastHit[] _hits = new RaycastHit[8];

        public FireConfig Config => _config;
        public int NodeCount => _nodes.Length;
        public Vector3 NodePosition(int i) => _nodes[i].transform.position;

        /// <summary>[Server] Симуляція для фіч, яким треба більше, ніж дають методи нижче.</summary>
        public FireSimulation Simulation => _simulation;

        void Awake() => _cells = new NetworkList<byte>();

        public override void OnNetworkSpawn()
        {
            if (!IsServer) return;

            var positions = new Vector3[_nodes.Length];
            var fuel = new float[_nodes.Length];
            for (int i = 0; i < _nodes.Length; i++)
            {
                positions[i] = _nodes[i].transform.position;
                fuel[i] = _nodes[i].FuelScale;
            }
            _simulation = new FireSimulation(_config, positions, fuel, IsBlocked);

            _cells.Clear();
            for (int i = 0; i < _nodes.Length; i++) _cells.Add(_simulation.Encode(i));

            GameEvents.RoundStarted += OnRoundStarted;
            GameEvents.RoundReset += OnRoundReset;
            Debug.Log($"[Fire] Fire system ready: {_nodes.Length} nodes");
        }

        public override void OnNetworkDespawn()
        {
            if (!IsServer) return;
            GameEvents.RoundStarted -= OnRoundStarted;
            GameEvents.RoundReset -= OnRoundReset;
            _simulation = null;
        }

        void Update()
        {
            if (!IsSpawned || !IsServer || _simulation == null) return;

            float interval = 1f / _config.TickRate;
            _tickTimer += Time.deltaTime;
            if (_tickTimer < interval) return;
            _tickTimer -= interval;
            // Після довгого кадру не наздоганяємо кількома тіками — фізика вогню не така точна.
            if (_tickTimer > interval) _tickTimer = 0f;

            _simulation.Tick(interval);
            Publish();
        }

        // ---------- Стан для всіх машин ----------

        /// <summary>Стан вузла з мережевого списку (працює і на клієнті).</summary>
        public FireNodeState GetNodeState(int i, out float intensity)
        {
            if (_cells == null || i >= _cells.Count)
            {
                intensity = 0f;
                return FireNodeState.Intact;
            }
            return FireSimulation.Decode(_cells[i], out intensity);
        }

        /// <summary>Стан вузла з мережевого списку + чи це електричний вогонь.</summary>
        public FireNodeState GetNodeState(int i, out float intensity, out bool electrical)
        {
            if (_cells == null || i >= _cells.Count)
            {
                intensity = 0f;
                electrical = false;
                return FireNodeState.Intact;
            }
            return FireSimulation.Decode(_cells[i], out intensity, out electrical);
        }

        /// <summary>Скільки вузлів зараз горить (за мережевим станом).</summary>
        public int BurningCount
        {
            get
            {
                if (_cells == null) return 0;
                int count = 0;
                for (int i = 0; i < _cells.Count; i++)
                {
                    if (FireSimulation.Decode(_cells[i], out _) == FireNodeState.Burning) count++;
                }
                return count;
            }
        }

        // ---------- API для фіч (лише сервер) ----------

        /// <summary>[Server] Підпалити найближчий до точки вузол у радіусі.</summary>
        public bool IgniteAt(Vector3 point, float maxDistance)
        {
            if (!IsServer || _simulation == null) return false;
            int node = _simulation.NearestNode(point, maxDistance);
            if (node < 0 || !_simulation.Ignite(node)) return false;
            Publish();
            return true;
        }

        /// <summary>[Server] Охолодити вузли в радіусі (вода, пісок, порошок).</summary>
        public CoolingResult ApplyCooling(Vector3 point, float radius, float amount)
        {
            if (!IsServer || _simulation == null) return default;
            var result = _simulation.ApplyCooling(point, radius, amount);
            if (result.Extinguished > 0) Publish();
            return result;
        }

        /// <summary>
        /// [Server] Струмінь чи хлюпання гасильного агента пройшов відрізком <paramref name="from"/> → <paramref name="to"/>
        /// з радіусом дії <paramref name="radius"/> (точка — from = to). Вузли тут не гасяться (для цього
        /// <see cref="ApplyCooling"/>); подію слухають інші системи — напр. гасіння гравця, що горить.
        /// </summary>
        public event System.Action<Vector3, Vector3, float, CoolingAgent> AgentApplied;

        /// <summary>[Server] Повідомити, куди потрапив гасильний агент (див. <see cref="AgentApplied"/>).</summary>
        public void ReportAgent(Vector3 from, Vector3 to, float radius, CoolingAgent agent)
        {
            if (!IsServer) return;
            AgentApplied?.Invoke(from, to, radius, agent);
        }

        /// <summary>[Server] Позначити вузол електричним (поруч живе джерело струму).</summary>
        public void SetElectrical(int i, bool value)
        {
            if (!IsServer || _simulation == null || _simulation.IsElectrical(i) == value) return;
            _simulation.SetElectrical(i, value);
            Publish();
        }

        // ---------- Сервер ----------

        void OnRoundStarted()
        {
            // Випадкові різні вузли.
            int seeds = Mathf.Min(_config.SeedCount, _nodes.Length);
            int lit = 0;
            for (int attempt = 0; lit < seeds && attempt < seeds * 10; attempt++)
            {
                if (_simulation.Ignite(Random.Range(0, _nodes.Length))) lit++;
            }
            Publish();
            Debug.Log($"[Fire] Round started: ignited {lit} nodes");
        }

        void OnRoundReset()
        {
            _simulation.Reset();
            _tickTimer = 0f;
            Publish();
        }

        void Publish()
        {
            for (int i = 0; i < _nodes.Length; i++)
            {
                byte value = _simulation.Encode(i);
                if (_cells[i] != value) _cells[i] = value;
            }
        }

        // Стіни й зачинені двері між вузлами блокують поширення. Ігноруємо гравців
        // і динамічні фізичні предмети — інакше ящик на підлозі «рятував» би кімнату.
        bool IsBlocked(int a, int b)
        {
            var lift = Vector3.up * _config.BlockCheckHeight;
            var from = _nodes[a].transform.position + lift;
            var to = _nodes[b].transform.position + lift;
            var delta = to - from;
            float distance = delta.magnitude;
            if (distance < 0.01f) return false;

            int count = Physics.RaycastNonAlloc(from, delta / distance, _hits, distance, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var collider = _hits[i].collider;
                if (collider is CharacterController) continue;
                var body = collider.attachedRigidbody;
                if (body != null && !body.isKinematic) continue;
                return true;
            }
            return false;
        }
    }
}
