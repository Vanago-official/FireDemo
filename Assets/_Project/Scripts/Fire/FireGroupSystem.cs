using System;
using System.Collections.Generic;
using FireDemo.Core;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Fire
{
    /// <summary>
    /// Групи вогню (<see cref="FireGroup"/>): вогонь не поширюється, а горить на заготовлених позиціях.
    /// [Server] На влучанні ракети (<see cref="MissionEvents.MissileImpact"/>) запалює всі групи; недогашена група
    /// через <see cref="FireConfig.GroupRegrowDelay"/> с відновлюється до початкового розміру; загашена повністю — гасне назавжди.
    /// Вузли груп «вічні» (не вигоряють, <see cref="FireConfig.GroupEternalFuel"/>).
    /// [Усі машини] Вузли груп кожна машина знаходить сама (розкладка вогню однакова) — лічильник груп, що горять, для HUD.
    /// Лежить на <c>[Game]</c> поруч із <see cref="FireSystem"/>.
    /// </summary>
    public sealed class FireGroupSystem : NetworkBehaviour
    {
        [SerializeField] FireSystem _fire;
        [Tooltip("Групи в порядку, однаковому на всіх машинах.")]
        [SerializeField] FireGroup[] _groups = new FireGroup[0];

        const float StepInterval = 0.25f;

        FireGroupTracker[] _trackers = new FireGroupTracker[0];
        readonly Dictionary<string, int> _byName = new(StringComparer.Ordinal);
        bool[] _electrified = new bool[0];
        bool _resolved, _gridPrepared, _ignitedThisRound;
        float _stepTimer;
        double _fallbackAt = -1;
        int _countFrame = -1, _countCache;

        /// <summary>[Server] Групу загасили повністю (гравці, Ansul, пісок). Аргумент — назва групи.</summary>
        public event Action<string> GroupDied;

        public IReadOnlyList<FireGroup> Groups => _groups;
        public int GroupCount => _groups.Length;

        void Start() => Resolve();

        public override void OnNetworkSpawn()
        {
            Resolve();
            if (_fire != null) _fire.Groups = this;
            if (!IsServer) return;
            MissionEvents.MissileImpact += OnMissileImpact;
            MissionEvents.PowerCut += OnPowerCut;
            GameEvents.RoundStarted += OnRoundStarted;
            GameEvents.RoundReset += OnRoundReset;
        }

        public override void OnNetworkDespawn()
        {
            if (_fire != null && _fire.Groups == this) _fire.Groups = null;
            if (!IsServer) return;
            MissionEvents.MissileImpact -= OnMissileImpact;
            MissionEvents.PowerCut -= OnPowerCut;
            GameEvents.RoundStarted -= OnRoundStarted;
            GameEvents.RoundReset -= OnRoundReset;
        }

        // Вузли груп за розкладкою вогню (FireSystem будує її в Awake — однаково на всіх машинах).
        void Resolve()
        {
            if (_resolved || _fire == null) return;
            _resolved = true;
            _trackers = new FireGroupTracker[_groups.Length];
            _electrified = new bool[_groups.Length];
            _byName.Clear();
            int fixedCount = _fire.FixedNodeCount;
            var nodes = new List<int>();
            int total = 0;
            for (int g = 0; g < _groups.Length; g++)
            {
                nodes.Clear();
                var group = _groups[g];
                if (group != null)
                {
                    var bounds = group.WorldBounds();
                    for (int i = 0; i < fixedCount; i++)
                    {
                        if (_fire.NodeMaterial(i) == null) continue;
                        if (bounds.Contains(_fire.NodePosition(i))) nodes.Add(i);
                    }
                    _byName[group.GroupName] = g;
                    _electrified[g] = group.Electric;
                    if (nodes.Count == 0) Debug.LogWarning($"[Fire] Fire group {group.GroupName} has no fire nodes (no FireArea under it?)");
                }
                _trackers[g] = new FireGroupTracker(nodes.ToArray());
                total += nodes.Count;
            }
            Debug.Log($"[Fire] Fire groups: {_groups.Length} groups, {total} nodes");
        }

        // [Server] Сітка вогню з'являється в OnNetworkSpawn FireSystem — вузли груп робимо вічними, щойно вона є.
        void PrepareGrid()
        {
            if (_gridPrepared || _fire == null || _fire.Grid == null) return;
            _gridPrepared = true;
            if (!_fire.Config.GroupEternalFuel) return;
            foreach (var t in _trackers)
                foreach (int n in t.Nodes) _fire.SetEternal(n, true);
        }

        void Update()
        {
            if (!IsSpawned || !IsServer || _fire == null) return;
            PrepareGrid();
            if (_fire.Grid == null) return;

            if (_fallbackAt >= 0 && !_ignitedThisRound && NetworkManager.ServerTime.Time >= _fallbackAt)
            {
                Debug.Log("[Fire] No missile impact — igniting fire groups by fallback timer");
                IgniteAll();
            }

            _stepTimer += Time.deltaTime;
            if (_stepTimer < StepInterval) return;
            float dt = _stepTimer;
            _stepTimer = 0f;

            var grid = _fire.Grid;
            Func<int, bool> burning = n => grid.State(n) == FireNodeState.Burning;
            float delay = _fire.Config.GroupRegrowDelay;
            for (int g = 0; g < _trackers.Length; g++)
            {
                var tracker = _trackers[g];
                switch (tracker.Step(burning, dt, delay))
                {
                    case FireGroupAction.Regrow:
                        int lit = IgniteNodes(g);
                        Debug.Log($"[Fire] Group {_groups[g].GroupName} regrew ({lit} nodes)");
                        break;
                    case FireGroupAction.Died:
                        Debug.Log($"[Fire] Group {_groups[g].GroupName} extinguished");
                        GroupDied?.Invoke(_groups[g].GroupName);
                        break;
                }
                // Електричний прапорець: ElectricSystem щотіку перераховує його від джерел — тримаємо примусовим.
                if (_electrified[g])
                    foreach (int n in tracker.Nodes) _fire.SetForcedElectrical(n, true);
            }
        }

        // ---------- Сервер ----------

        void OnRoundStarted()
        {
            _ignitedThisRound = false;
            _fallbackAt = NetworkManager.ServerTime.Time + _fire.Config.GroupFallbackIgniteDelay;
        }

        void OnRoundReset()
        {
            _ignitedThisRound = false;
            _fallbackAt = -1;
            for (int g = 0; g < _trackers.Length; g++)
            {
                _trackers[g].Reset();
                _electrified[g] = _groups[g] != null && _groups[g].Electric;
                foreach (int n in _trackers[g].Nodes) _fire.SetForcedElectrical(n, false);
            }
        }

        void OnMissileImpact() => IgniteAll();

        void OnPowerCut()
        {
            for (int g = 0; g < _groups.Length; g++)
                if (_electrified[g]) SetElectrified(g, false);
        }

        /// <summary>[Server] Запалити всі групи (крім загашених назавжди). Повторно в раунді — нічого.</summary>
        public void IgniteAll()
        {
            if (!IsServer || _fire == null || _fire.Grid == null || _ignitedThisRound) return;
            PrepareGrid();
            _ignitedThisRound = true;
            int lit = 0;
            for (int g = 0; g < _trackers.Length; g++)
            {
                if (_trackers[g].Dead) continue;
                lit += IgniteNodes(g);
                _trackers[g].MarkIgnited();
            }
            Debug.Log($"[Fire] Fire groups ignited: {lit} nodes in {_trackers.Length} groups");
        }

        int IgniteNodes(int g)
        {
            int lit = 0;
            float intensity = _fire.Config.GroupStartIntensity;
            foreach (int n in _trackers[g].Nodes)
            {
                if (_fire.ForceIgniteNode(n, intensity)) lit++;
                if (_electrified[g]) _fire.SetForcedElectrical(n, true);
            }
            return lit;
        }

        /// <summary>[Server] Погасити групу назавжди (до нового раунду). false — групи з такою назвою немає.</summary>
        public bool ExtinguishGroup(string groupName)
        {
            if (!IsServer || !_byName.TryGetValue(groupName, out int g)) return false;
            KillGroup(g);
            return true;
        }

        /// <summary>[Server] Погасити назавжди всі групи поверху (Ansul / спринклери).</summary>
        public int ExtinguishFloor(int floor)
        {
            if (!IsServer) return 0;
            int count = 0;
            for (int g = 0; g < _groups.Length; g++)
            {
                if (_groups[g] == null || _groups[g].Floor != floor) continue;
                KillGroup(g);
                count++;
            }
            Debug.Log($"[Fire] Floor {floor}: {count} fire groups extinguished");
            return count;
        }

        void KillGroup(int g)
        {
            var tracker = _trackers[g];
            bool wasAlive = !tracker.Dead;
            float wet = _fire.Config.MaxWetness;
            foreach (int n in tracker.Nodes) _fire.ExtinguishNode(n, wet);
            tracker.Kill();
            if (wasAlive) GroupDied?.Invoke(_groups[g].GroupName);
        }

        /// <summary>[Server] Електричний вогонь групи (синій, б'є струмом від води) — поки є струм.</summary>
        public void SetGroupElectrified(string groupName, bool electrified)
        {
            if (!IsServer || !_byName.TryGetValue(groupName, out int g)) return;
            SetElectrified(g, electrified);
        }

        void SetElectrified(int g, bool electrified)
        {
            if (_electrified[g] == electrified) return;
            _electrified[g] = electrified;
            foreach (int n in _trackers[g].Nodes) _fire.SetForcedElectrical(n, electrified);
            Debug.Log($"[Fire] Group {_groups[g].GroupName} electrified: {electrified}");
        }

        // ---------- Усі машини ----------

        /// <summary>Чи жоден вузол групи не горить (за мережевим станом; працює і на клієнті). Невідома група — true.</summary>
        public bool IsGroupOut(string groupName)
        {
            Resolve();
            if (!_byName.TryGetValue(groupName, out int g)) return true;
            return !IsBurning(g);
        }

        /// <summary>Чи не горить жодна група поверху.</summary>
        public bool IsFloorOut(int floor)
        {
            Resolve();
            for (int g = 0; g < _groups.Length; g++)
                if (_groups[g] != null && _groups[g].Floor == floor && IsBurning(g)) return false;
            return true;
        }

        /// <summary>Скільки груп зараз горить (для HUD «вогнищ»).</summary>
        public int BurningGroupCount
        {
            get
            {
                if (_countFrame == Time.frameCount) return _countCache;
                Resolve();
                _countFrame = Time.frameCount;
                _countCache = 0;
                for (int g = 0; g < _trackers.Length; g++)
                    if (IsBurning(g)) _countCache++;
                return _countCache;
            }
        }

        bool IsBurning(int g)
        {
            if (_fire == null || g >= _trackers.Length) return false;
            foreach (int n in _trackers[g].Nodes)
                if (_fire.GetNodeView(n).State == FireNodeState.Burning) return true;
            return false;
        }
    }
}
