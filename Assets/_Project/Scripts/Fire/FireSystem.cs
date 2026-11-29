using System.Collections.Generic;
using FireDemo.Core;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Fire
{
    /// <summary>
    /// Мережевий адаптер <see cref="FireGrid"/>. Вузли вогню:
    /// <list type="number">
    /// <item>клітинки території (<see cref="FireArea"/>) — кожна машина ділить зони сама, однаково, бо сцена однакова;</item>
    /// <item>сталі предмети сцени (<see cref="Flammable"/> без фізики: меблі, двері) — список у сцені;</item>
    /// <item>фізичні предмети (<see cref="FlammableBody"/>) — сервер дає кожному слот сітки, поки той заспавнений.</item>
    /// </list>
    /// Симулює лише сервер. Стан клітинок і сталих предметів (2 байти: стан + обвуглення) іде через NetworkList —
    /// передаються лише змінені елементи; фізичний предмет несе свій стан у NetworkVariable.
    /// «Вузол» у публічному API — клітинка, сталий предмет або фізичний предмет (індекси саме в такому порядку;
    /// індекси фізичних предметів — локальні для машини й чинні в межах кадру).
    /// </summary>
    public sealed class FireSystem : NetworkBehaviour, ICheckpointState
    {
        [SerializeField] FireConfig _config;
        [Tooltip("Зони території. Порядок важливий: пізніша перезаписує попередні; однаковий на всіх машинах.")]
        [SerializeField] FireArea[] _areas = new FireArea[0];
        [Tooltip("Сталі предмети, що горять (без фізики). Порядок однаковий на всіх машинах.")]
        [SerializeField] Flammable[] _staticObjects = new Flammable[0];
        [Tooltip("Прорізи (вікна, край атріуму), крізь які вогонь іде на поверх вище.")]
        [SerializeField] FireVent[] _vents = new FireVent[0];

        NetworkList<ushort> _nodes;

        // Усі машини: клітинки + сталі предмети.
        int _cellCount;
        Vector3[] _positions = new Vector3[0];
        FireMaterial[] _nodeMaterials = new FireMaterial[0];
        readonly List<FlammableBody> _bodies = new();

        // Сервер
        FireGrid _grid;
        FireCoupling _coupling;
        readonly Stack<int> _freeSlots = new();
        readonly List<FireEdge> _transient = new();
        readonly List<int> _burningObjects = new();
        // Прорізи: клітинки-джерела біля прорізу, клітинки-цілі поверхом вище, таймер перегріву скла.
        int[][] _ventSources = new int[0][], _ventTargets = new int[0][];
        float[] _ventHeat = new float[0];
        float _tickTimer;
        bool _dirty;
        readonly RaycastHit[] _hits = new RaycastHit[16];
        readonly Collider[] _overlaps = new Collider[16];

        public FireConfig Config => _config;
        int FixedCount => _positions.Length;

        /// <summary>Вузлів клітинок + сталих предметів (однаково на всіх машинах; індекси 0..FixedNodeCount−1).</summary>
        public int FixedNodeCount => FixedCount;

        /// <summary>Чи поширюється вогонь (<see cref="FireConfig.SpreadEnabled"/>).</summary>
        public bool SpreadEnabled => _config != null && _config.SpreadEnabled;

        /// <summary>Групи вогню (реєструються самі). null — груп у сцені немає, лічильник — по вузлах.</summary>
        public FireGroupSystem Groups { get; internal set; }

        // [Server] Вузли, що лишаються електричними незалежно від джерел струму поруч (синій вогонь групи).
        bool[] _forcedElectrical = new bool[0];

        /// <summary>Клітинок території (вузли 0..CellCount−1).</summary>
        public int CellCount => _cellCount;
        public int NodeCount => FixedCount + _bodies.Count;
        public IReadOnlyList<Flammable> StaticObjects => _staticObjects;
        public IReadOnlyList<FlammableBody> Bodies => _bodies;
        public IReadOnlyList<FireVent> Vents => _vents;

        public Vector3 NodePosition(int i) =>
            i < FixedCount ? _positions[i] : _bodies[i - FixedCount].Flammable.WorldBounds().center;

        public FireMaterial NodeMaterial(int i) =>
            i < FixedCount ? _nodeMaterials[i] : _bodies[i - FixedCount].Flammable.Material;

        /// <summary>[Server] Симуляція для фіч, яким треба більше, ніж дають методи нижче.</summary>
        public FireGrid Grid => _grid;

        void Awake()
        {
            _nodes = new NetworkList<ushort>();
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
            _cellCount = cells.Count;
            int fixedCount = _cellCount + _staticObjects.Length;
            _positions = new Vector3[fixedCount];
            _nodeMaterials = new FireMaterial[fixedCount];
            for (int i = 0; i < _cellCount; i++)
            {
                _positions[i] = cells[i].Position;
                _nodeMaterials[i] = palette[cells[i].Material];
            }
            for (int k = 0; k < _staticObjects.Length; k++)
            {
                var obj = _staticObjects[k];
                if (obj == null) continue;
                // Двері й шафки — вузли на місці, де стоять на старті.
                obj.FreezeBounds();
                _positions[_cellCount + k] = obj.WorldBounds().center;
                _nodeMaterials[_cellCount + k] = obj.Material;
            }
        }

        public override void OnNetworkSpawn()
        {
            _nodes.OnListChanged += OnNodesChanged;
            if (!IsServer)
            {
                // Розкладка рахується локально — кількість має збігтися з серверною.
                if (_nodes.Count != FixedCount)
                    Debug.LogError($"[Fire] Node count mismatch: server {_nodes.Count}, local {FixedCount}");
                for (int k = 0; k < _staticObjects.Length && _cellCount + k < _nodes.Count; k++)
                    if (_staticObjects[k] != null) _staticObjects[k].SetView(FireGrid.DecodeView(_nodes[_cellCount + k]));
                return;
            }

            BuildGrid(out int links, out int dynamicCount, out int blockedCount, out int objectLinks);
            _forcedElectrical = new bool[FixedCount + _config.MaxBodies];
            BuildVents(out int ventLinks);

            _nodes.Clear();
            for (int i = 0; i < FixedCount; i++) _nodes.Add(_grid.EncodeWord(i));
            // Тіла, що заспавнилися раніше за систему.
            foreach (var body in _bodies) AssignSlot(body);

            GameEvents.RoundStarted += OnRoundStarted;
            GameEvents.RoundReset += OnRoundReset;
            Debug.Log($"[Fire] Fire system ready: {_cellCount} cells, {_staticObjects.Length} static objects, " +
                $"{links} links ({dynamicCount} through doors, {objectLinks} to objects), {blockedCount} blocked by walls, " +
                $"{ventLinks}/{_vents.Length} vents lead upstairs");
        }

        public override void OnNetworkDespawn()
        {
            _nodes.OnListChanged -= OnNodesChanged;
            if (!IsServer) return;
            GameEvents.RoundStarted -= OnRoundStarted;
            GameEvents.RoundReset -= OnRoundReset;
            _grid = null;
        }

        void OnNodesChanged(NetworkListEvent<ushort> change)
        {
            int k = change.Index - _cellCount;
            if (change.Type != NetworkListEvent<ushort>.EventType.Value || k < 0 || k >= _staticObjects.Length) return;
            if (_staticObjects[k] != null) _staticObjects[k].SetView(FireGrid.DecodeView(change.Value));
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
                _transient.Clear();
                UpdateBodies();
                // Без поширення вогонь не йде через вікна поверхом вище і не лопає скло.
                if (_config.SpreadEnabled) UpdateVents(interval);
                _grid.SetTransientEdges(_transient);
                _grid.Tick(interval);
                _dirty = true;
            }
        }

        // Зміни від гасіння, підпалу й електрики за кадр — одним проходом.
        void LateUpdate()
        {
            if (!_dirty || _grid == null) return;
            _dirty = false;
            for (int i = 0; i < FixedCount; i++)
            {
                ushort value = _grid.EncodeWord(i);
                if (_nodes[i] == value) continue;
                _nodes[i] = value;
                if (i >= _cellCount && _staticObjects[i - _cellCount] != null)
                    _staticObjects[i - _cellCount].SetView(FireGrid.DecodeView(value));
            }
            foreach (var body in _bodies)
            {
                if (body.Slot >= 0) body.ServerPublish(_grid.EncodeWord(body.Slot));
            }
        }

        // ---------- Фізичні предмети ----------

        /// <summary>Предмет заспавнився (усі машини).</summary>
        internal void RegisterBody(FlammableBody body)
        {
            if (_bodies.Contains(body)) return;
            _bodies.Add(body);
            if (IsServer && _grid != null) AssignSlot(body);
        }

        /// <summary>Предмет зник (усі машини).</summary>
        internal void UnregisterBody(FlammableBody body)
        {
            _bodies.Remove(body);
            if (body.Slot < 0 || _grid == null) return;
            _grid.SetNode(body.Slot, null, 0f, ParkedPosition, 0f);
            _freeSlots.Push(body.Slot);
            body.Slot = -1;
        }

        static readonly Vector3 ParkedPosition = new(0f, -10000f, 0f);

        void AssignSlot(FlammableBody body)
        {
            if (body.Slot >= 0) return;
            if (_freeSlots.Count == 0)
            {
                Debug.LogWarning($"[Fire] No free fire slot for {body.name} (MaxBodies = {_config.MaxBodies})");
                return;
            }
            body.Slot = _freeSlots.Pop();
            var flammable = body.Flammable;
            var bounds = flammable.WorldBounds();
            _grid.SetNode(body.Slot, flammable.Material, flammable.FuelScale, bounds.center, bounds.extents.magnitude * 0.6f);
            body.ServerPublish(_grid.EncodeWord(body.Slot));
        }

        // [Server] Рухомі предмети: нова позиція і зв'язки на цей тік. Зв'язок важить, лише якщо хоч один бік горить.
        void UpdateBodies()
        {
            if (_bodies.Count == 0) return;
            var coupling = _config.Coupling;

            _burningObjects.Clear();
            for (int k = 0; k < _staticObjects.Length; k++)
            {
                int node = _cellCount + k;
                if (_grid.State(node) == FireNodeState.Burning) _burningObjects.Add(node);
            }
            foreach (var body in _bodies)
            {
                if (body.Slot < 0) continue;
                _grid.SetPosition(body.Slot, body.Flammable.WorldBounds().center);
                if (_grid.State(body.Slot) == FireNodeState.Burning) _burningObjects.Add(body.Slot);
            }

            foreach (var body in _bodies)
            {
                int slot = body.Slot;
                if (slot < 0) continue;
                var state = _grid.State(slot);
                if (state == FireNodeState.BurntOut) continue;
                bool burning = state == FireNodeState.Burning;
                var bounds = body.Flammable.WorldBounds();

                foreach (int c in _coupling.CellsUnder(bounds, coupling))
                {
                    if (burning || _grid.State(c) == FireNodeState.Burning)
                        _transient.Add(new FireEdge { A = c, B = slot, Weight = coupling.CellWeight });
                }

                // Інші предмети: палаючий гріє всіх поруч; цілий — лише від палаючих.
                if (burning)
                {
                    for (int k = 0; k < _staticObjects.Length; k++)
                        AddObjectLink(slot, bounds, _cellCount + k, _staticObjects[k].WorldBounds(), coupling);
                    foreach (var other in _bodies)
                    {
                        // Пара двох палаючих тіл — один раз (від меншого слота).
                        if (other == body || other.Slot < 0) continue;
                        if (_grid.State(other.Slot) == FireNodeState.Burning && other.Slot < slot) continue;
                        AddObjectLink(slot, bounds, other.Slot, other.Flammable.WorldBounds(), coupling);
                    }
                }
                else
                {
                    foreach (int node in _burningObjects)
                    {
                        if (node == slot || node >= FixedCount) continue; // палаючі тіла вже додали зв'язок самі
                        AddObjectLink(slot, bounds, node, _staticObjects[node - _cellCount].WorldBounds(), coupling);
                    }
                }
            }
        }

        // [Server] Прорізи: горить біля відкритого — жар іде на поверх вище; біля закритого вікна — скло гріється.
        // Промінь крізь проріз пускаємо лише тоді, коли джерело горить.
        void UpdateVents(float dt)
        {
            for (int v = 0; v < _vents.Length; v++)
            {
                var vent = _vents[v];
                if (vent == null || _ventSources[v].Length == 0) continue;
                // Найсильніший вогонь біля прорізу.
                int source = -1;
                float best = 0f;
                foreach (int c in _ventSources[v])
                {
                    if (_grid.State(c) != FireNodeState.Burning) continue;
                    float intensity = _grid.Intensity(c);
                    if (source >= 0 && intensity <= best) continue;
                    source = c;
                    best = intensity;
                }
                bool burning = source >= 0;
                if (!burning)
                {
                    FireVentRules.StepOverheat(ref _ventHeat[v], false, 0f, _config.WindowBurstSeconds, dt);
                    continue;
                }
                if (vent.IsOpen())
                {
                    _ventHeat[v] = 0f;
                    float weight = vent.AlwaysOpen ? _config.AtriumVentWeight : _config.WindowVentWeight;
                    if (weight > 0f)
                        foreach (int target in _ventTargets[v]) _transient.Add(new FireEdge { A = source, B = target, Weight = weight });
                }
                else if (FireVentRules.StepOverheat(ref _ventHeat[v], true, _grid.Intensity(source), _config.WindowBurstSeconds, dt))
                {
                    Debug.Log($"[Fire] Window {vent.name} burst from heat");
                    vent.RaiseOverheated();
                }
            }
        }

        void BuildVents(out int linked)
        {
            linked = 0;
            _ventSources = new int[_vents.Length][];
            _ventTargets = new int[_vents.Length][];
            _ventHeat = new float[_vents.Length];
            var found = new List<int>();
            for (int v = 0; v < _vents.Length; v++)
            {
                _ventSources[v] = _ventTargets[v] = new int[0];
                if (_vents[v] == null) continue;
                var point = _vents[v].InsidePoint;
                // Джерела — клітинки підлоги цього приміщення біля прорізу (до півтора метра нижче точки чи трохи вище).
                FireVentRules.FindCells(_positions, _cellCount, point, _config.VentSearchRadius, -1.6f, 0.4f, found);
                if (found.Count == 0) continue;
                _ventSources[v] = found.ToArray();
                // Цілі — клітинки над прорізом поверхом вище (відносно підлоги біля прорізу).
                float floorY = _positions[found[0]].y;
                var above = new Vector3(point.x, floorY, point.z);
                FireVentRules.FindCells(_positions, _cellCount, above, _config.VentSearchRadius,
                    _config.VentRiseMin, _config.VentRiseMax, found);
                _ventTargets[v] = found.ToArray();
                if (found.Count > 0) linked++;
            }
        }

        void AddObjectLink(int a, Bounds boundsA, int b, Bounds boundsB, in FireCouplingSettings coupling)
        {
            float w = FireCoupling.ObjectLinkWeight(boundsA, boundsB, coupling);
            if (w > 0f) _transient.Add(new FireEdge { A = a, B = b, Weight = w });
        }

        // ---------- Стан для всіх машин ----------

        /// <summary>Повний стан вузла (працює і на клієнті).</summary>
        public FireNodeView GetNodeView(int i)
        {
            if (i >= FixedCount)
            {
                int k = i - FixedCount;
                return k < _bodies.Count ? _bodies[k].Flammable.View : default;
            }
            if (_nodes == null || i >= _nodes.Count) return default;
            return FireGrid.DecodeView(_nodes[i]);
        }

        /// <summary>Стан вузла (працює і на клієнті).</summary>
        public FireNodeState GetNodeState(int i, out float intensity) => GetNodeState(i, out intensity, out _);

        /// <summary>Стан вузла + чи це електричний вогонь.</summary>
        public FireNodeState GetNodeState(int i, out float intensity, out bool electrical)
        {
            var view = GetNodeView(i);
            intensity = view.Intensity;
            electrical = view.Electrical;
            return view.State;
        }

        /// <summary>
        /// Скільки вогнищ зараз горить (за мережевим станом): груп вогню, якщо вони є в сцені, інакше — вузлів.
        /// </summary>
        public int BurningCount
        {
            get
            {
                if (Groups != null && Groups.GroupCount > 0) return Groups.BurningGroupCount;
                int count = 0;
                for (int i = 0; i < NodeCount; i++)
                {
                    if (GetNodeView(i).State == FireNodeState.Burning) count++;
                }
                return count;
            }
        }

        // ---------- API для фіч (лише сервер) ----------

        /// <summary>[Server] Підпалити найближчий до точки вузол у радіусі (клітинку чи предмет), що може зайнятися.</summary>
        public bool IgniteAt(Vector3 point, float maxDistance)
        {
            if (!IsServer || _grid == null) return false;
            int node = _grid.NearestNode(point, maxDistance, ignitableOnly: true);
            if (node < 0 || !_grid.Ignite(node)) return false;
            _dirty = true;
            return true;
        }

        /// <summary>[Server] Сюди щойно гасили (точка, радіус) — групи вогню не відновлюються, поки їх гасять.</summary>
        public event System.Action<Vector3, float> Cooled;

        /// <summary>[Server] Охолодити вузли в радіусі (вода, пісок, порошок); вони ще й намокають.</summary>
        public CoolingResult ApplyCooling(Vector3 point, float radius, float amount, CoolingAgent agent = CoolingAgent.Water)
        {
            if (!IsServer || _grid == null) return default;
            var result = _grid.ApplyCooling(point, radius, amount, agent);
            if (result.NodesHit > 0) _dirty = true;
            Cooled?.Invoke(point, radius);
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
            if (!IsServer || _grid == null) return;
            int node = GridIndex(i);
            if (node < 0) return;
            if (node < _forcedElectrical.Length && _forcedElectrical[node]) value = true;
            if (_grid.IsElectrical(node) == value) return;
            _grid.SetElectrical(node, value);
            _dirty = true;
        }

        /// <summary>
        /// [Server] Тримати вузол (0..FixedNodeCount−1) електричним незалежно від джерел струму (синій вогонь групи), або відпустити.
        /// </summary>
        public void SetForcedElectrical(int i, bool value)
        {
            if (!IsServer || _grid == null || i < 0 || i >= FixedCount) return;
            if (_forcedElectrical[i] == value && _grid.IsElectrical(i) == value) return;
            _forcedElectrical[i] = value;
            _grid.SetElectrical(i, value);
            _dirty = true;
        }

        /// <summary>[Server] Підпалити вузол (0..FixedNodeCount−1) примусово — навіть мокрий (групи вогню).</summary>
        public bool ForceIgniteNode(int i, float intensity)
        {
            if (!IsServer || _grid == null || i < 0 || i >= FixedCount) return false;
            if (!_grid.ForceIgnite(i, intensity)) return false;
            _dirty = true;
            return true;
        }

        /// <summary>[Server] Погасити вузол повністю й намочити (<paramref name="wetness"/>). true — горів.</summary>
        public bool ExtinguishNode(int i, float wetness)
        {
            if (!IsServer || _grid == null || i < 0 || i >= FixedCount) return false;
            bool was = _grid.Extinguish(i, wetness);
            _dirty = true;
            return was;
        }

        /// <summary>
        /// [Server] Погасити й намочити всі вузли (клітинки й предмети) в об'ємі — напр. знесені ракетою поверхи.
        /// Повертає, скільки з них горіло.
        /// </summary>
        public int ExtinguishInBox(Bounds box, float wetness)
        {
            if (!IsServer || _grid == null) return 0;
            int count = 0;
            for (int i = 0; i < NodeCount; i++)
            {
                if (!box.Contains(NodePosition(i))) continue;
                int g = GridIndex(i);
                if (g >= 0 && _grid.Extinguish(g, wetness)) count++;
            }
            if (count > 0) _dirty = true;
            return count;
        }

        /// <summary>[Server] Вузол горить, не вигоряючи (група вогню).</summary>
        public void SetEternal(int i, bool value)
        {
            if (!IsServer || _grid == null || i < 0 || i >= FixedCount) return;
            _grid.SetEternal(i, value);
        }

        int GridIndex(int i)
        {
            if (i < FixedCount) return i;
            int k = i - FixedCount;
            return k < _bodies.Count ? _bodies[k].Slot : -1;
        }

        // ---------- Сервер ----------

        void BuildGrid(out int linkCount, out int dynamicCount, out int blockedCount, out int objectLinks)
        {
            int capacity = FixedCount + _config.MaxBodies;
            var positions = new Vector3[capacity];
            var materials = new FireMaterial[capacity];
            System.Array.Copy(_positions, positions, FixedCount);
            System.Array.Copy(_nodeMaterials, materials, FixedCount);
            for (int i = FixedCount; i < capacity; i++) positions[i] = ParkedPosition;

            var edges = BuildCellEdges(out dynamicCount, out blockedCount);
            _coupling = new FireCoupling(_positions, _cellCount, _config.CellSize);
            int before = edges.Count;
            var shapes = new List<FireBodyShape>(_staticObjects.Length);
            for (int k = 0; k < _staticObjects.Length; k++)
                if (_staticObjects[k] != null) shapes.Add(new FireBodyShape { Node = _cellCount + k, Bounds = _staticObjects[k].WorldBounds() });
            _coupling.AddLinks(shapes, _config.Coupling, edges);
            objectLinks = edges.Count - before;
            linkCount = edges.Count;

            _grid = new FireGrid(_config, positions, materials, edges, IsEdgeBlocked);
            for (int k = 0; k < _staticObjects.Length; k++)
            {
                var obj = _staticObjects[k];
                if (obj != null) _grid.SetShape(_cellCount + k, obj.FuelScale, obj.WorldBounds().extents.magnitude * 0.6f);
            }
            _freeSlots.Clear();
            for (int i = capacity - 1; i >= FixedCount; i--) _freeSlots.Push(i);
        }

        void OnRoundStarted()
        {
            int seeds = Mathf.Min(_config.SeedCount, _cellCount);
            int lit = 0;
            for (int attempt = 0; lit < seeds && attempt < seeds * 20; attempt++)
            {
                if (_grid.Ignite(Random.Range(0, _cellCount))) lit++;
            }
            _dirty = true;
            if (seeds > 0) Debug.Log($"[Fire] Round started: ignited {lit} cells");
        }

        void OnRoundReset()
        {
            // Слоти тіл звільняться самі: PropSpawner перестворює предмети.
            _grid.Reset();
            System.Array.Clear(_ventHeat, 0, _ventHeat.Length);
            _tickTimer = 0f;
            _dirty = true;
        }

        // ---------- Чекпойнт (сервер) ----------

        sealed record Checkpoint(FireGrid.NodeSnapshot[] Nodes, bool[] Forced, float[] VentHeat,
            Dictionary<ulong, FireGrid.NodeSnapshot> Bodies);

        public object CaptureCheckpoint()
        {
            var nodes = new FireGrid.NodeSnapshot[FixedCount];
            for (int i = 0; i < nodes.Length; i++) nodes[i] = _grid.CaptureNode(i);
            var bodies = new Dictionary<ulong, FireGrid.NodeSnapshot>();
            foreach (var body in _bodies)
            {
                if (body.Slot >= 0) bodies[body.NetworkObjectId] = _grid.CaptureNode(body.Slot);
            }
            return new Checkpoint(nodes, (bool[])_forcedElectrical.Clone(), (float[])_ventHeat.Clone(), bodies);
        }

        public void RestoreCheckpoint(object state, CheckpointContext context)
        {
            var s = (Checkpoint)state;
            for (int i = 0; i < s.Nodes.Length; i++) _grid.RestoreNode(i, s.Nodes[i]);
            foreach (var pair in s.Bodies)
            {
                var body = context.Find<FlammableBody>(pair.Key);
                if (body != null && body.Slot >= 0) _grid.RestoreNode(body.Slot, pair.Value);
            }
            System.Array.Copy(s.Forced, _forcedElectrical, s.Forced.Length);
            System.Array.Copy(s.VentHeat, _ventHeat, s.VentHeat.Length);
            _dirty = true;
        }

        // Зв'язки сусідніх клітинок: стіна між ними — зв'язку немає; двері, вікна, дошки (кінематичні тіла) —
        // динамічний зв'язок, який перевіряється на кожному тіку; гравці й фізичні предмети не заважають.
        List<FireEdge> BuildCellEdges(out int dynamicCount, out int blockedCount)
        {
            var cells = new List<FireCell>(_cellCount);
            for (int i = 0; i < _cellCount; i++) cells.Add(new FireCell { Position = _positions[i] });
            var links = FireCellLayout.Links(cells, _config.CellSize, _config.DiagonalWeight, _config.VerticalWeight, _config.MaxRise);
            var edges = new List<FireEdge>(links.Count + _staticObjects.Length * 8);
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

        enum Passage { Open, Door, Wall }

        Passage Classify(int a, int b)
        {
            var result = Passage.Open;
            if (!Ray(a, b, out var origin, out var direction, out float distance)) return result;
            int count = Physics.RaycastNonAlloc(origin, direction, _hits, distance, ~0, QueryTriggerInteraction.Ignore);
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
            if (!Ray(edge.A, edge.B, out var origin, out var direction, out float distance)) return false;
            int count = Physics.RaycastNonAlloc(origin, direction, _hits, distance, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var collider = _hits[i].collider;
                if (collider is CharacterController) continue;
                var body = collider.attachedRigidbody;
                if (body == null || body.isKinematic) return true;
            }
            return false;
        }

        bool Ray(int a, int b, out Vector3 origin, out Vector3 direction, out float distance)
        {
            var lift = Vector3.up * _config.BlockCheckHeight;
            origin = _positions[a] + lift;
            var delta = _positions[b] + lift - origin;
            distance = delta.magnitude;
            direction = distance > 0.01f ? delta / distance : Vector3.forward;
            return distance > 0.01f;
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
