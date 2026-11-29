using System.Collections.Generic;
using FireDemo.Checkpoint;
using FireDemo.Core;
using FireDemo.Fire;
using FireDemo.Health;
using FireDemo.Interaction;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Mission
{
    /// <summary>
    /// Сюжет будинку: вступ → поверхи → кіт на даху → спуск під ракетами з таймером на кожен поверх → фінал.
    /// Пройдений поверх — ракета зносить будинок від поверху вище й до даху (<see cref="RemovedFrom"/>).
    /// Не встигли — ракета влучає в поверх з гравцем, GAME OVER, перемотка плівки й повтор відрізка з чекпойнта.
    /// Сервер змінює стан (NetworkVariable), кожна машина сама рахує вигляд: музику, таймер, камеру поразки, екрани.
    /// Раунд за таймером не закінчується — лише фіналом (або поразкою від Health, коли всі лежать).
    /// Чекпойнт відрізка — остання безпечна точка кожного гравця (на ногах, на землі, у будинку, нижче знесеного),
    /// тож перемотка ніколи не ставить гравця в повітря чи на знесений поверх. З будинку можна вистрибнути у вікно:
    /// гравця ніхто не повертає, шкоду дає падіння. Хто вижив на вулиці — «поверх 0»; відрізки все одно
    /// зараховуються по одному (кожен — після своєї ракети).
    /// Збереження: на кожному новому поверсі (етап поверхів) і на кожному відрізку спуску. Усі лягли — встають на
    /// останньому збереженні, світ відкочується (<see cref="WorldCheckpoint"/>). Плашку «Збережено» кожна машина показує сама з <c>_savedAt</c>.
    /// </summary>
    [DefaultExecutionOrder(220)]
    public sealed class MissionDirector : NetworkBehaviour, IMissionState, ICinematicState, ICheckpointState
    {
        [SerializeField] MissionConfig _config;
        [SerializeField] GameContext _context;
        [Tooltip("Групи вогню — знесені ракетою поверхи гаснуть. Може бути порожнім.")]
        [SerializeField] FireGroupSystem _fireGroups;
        [SerializeField] CutscenePlayer _cutscenes;
        [Tooltip("Префаб кота (NetworkObject + PickupItem + MissionCat).")]
        [SerializeField] NetworkObject _catPrefab;
        [Tooltip("Де лежать коти: [0] — соло, [1] — другий кіт у коопі.")]
        [SerializeField] Transform[] _catAnchors = new Transform[0];
        [SerializeField] Transform _ambulancePoint;
        [Tooltip("Обрис будинку в плані (x, z), з балконом. Поза ним — «вулиця» (поверх 0).")]
        [SerializeField] Rect _footprint = Rect.MinMaxRect(9f, -15.5f, 31.5f, 15.5f);
        [Tooltip("Скільки людей можна врятувати (для лічильника).")]
        [SerializeField] int _npcTotal;
        [Tooltip("Id фінальної катсцени (CutsceneDef у рівні).")]
        [SerializeField] string _endingCutscene = "ending";

        readonly NetworkVariable<MissionStage> _stage = new(MissionStage.None);
        readonly NetworkVariable<bool> _coop = new();
        readonly NetworkVariable<byte> _maxFloor = new();
        readonly NetworkVariable<byte> _rescued = new();
        readonly NetworkVariable<bool> _powerCut = new();
        readonly NetworkVariable<bool> _sprinklers = new();
        readonly NetworkVariable<sbyte> _segment = new(-1);
        readonly NetworkVariable<double> _deadline = new(double.PositiveInfinity);
        readonly NetworkVariable<int> _destroyedMask = new();
        readonly NetworkVariable<sbyte> _strikeFloor = new(-1);
        readonly NetworkVariable<double> _strikeTime = new(-1);
        readonly NetworkVariable<double> _failTime = new(-1);
        readonly NetworkVariable<sbyte> _failFloor = new(-1);
        // Поразка через те, що всі лежать (не ракета): без удару ракети й перемотки.
        readonly NetworkVariable<bool> _knockout = new();
        readonly NetworkVariable<double> _endingTime = new(-1);
        // Останнє збереження: поверх і серверний час (для плашки «Збережено»).
        readonly NetworkVariable<sbyte> _savedFloor = new(-1);
        readonly NetworkVariable<double> _savedAt = new(-1);

        // ---------- Сервер ----------
        double _roundStart = -1, _impactTime = -1;
        readonly List<MissionCat> _cats = new();
        readonly Dictionary<ulong, int> _enteredMask = new();
        readonly Dictionary<ulong, CheckpointSpot> _checkpoint = new();
        readonly Dictionary<ulong, CheckpointSpot> _checkpointScratch = new();
        // [Server] Остання безпечна точка кожного гравця — з неї береться чекпойнт відрізка.
        readonly Dictionary<ulong, CheckpointSpot> _safeSpots = new();
        readonly List<ulong> _catHolders = new();
        readonly List<(double time, MissionLine line)> _voiceQueue = new();
        int _pendingRemoveFloor = -1;
        // [Server] Знесене ракетою (від найнижчого знесеного поверху до даху): там нічого не горить.
        Bounds _removedRegion;
        bool _hasRemovedRegion;
        double _nextRemovedSweep;
        double _pendingRemoveTime;
        // Поразка без чекпойнта (усі лягли до спуску з котом): після екрана — рестарт раунду, а не перемотка.
        bool _restartAfterGameOver;
        // [Server] Знімок світу на останньому збереженні; чи гравців уже поставлено на чекпойнт (кінець екрана поразки).
        readonly WorldCheckpoint _world = new();
        bool _revived;
        // [Server] Найвищий поверх, збережений на етапі поверхів, і куди повернутися після поразки.
        int _floorsSaved = -1;
        MissionStage _resumeStage = MissionStage.Escape;

        // ---------- Кожна машина ----------
        GameOverPhase _localPhase = GameOverPhase.None;
        int _lastTickSecond = -1;
        readonly HashSet<double> _boomed = new();

        public MissionConfig Config => _config;
        public GameContext Context => _context;
        public bool IsCoop => _coop.Value;
        public MissionStage Stage => _stage.Value;
        public int MaxFloor => _maxFloor.Value;
        public int Rescued => _rescued.Value;
        public int NpcTotal => _npcTotal;
        public bool PowerCut => _powerCut.Value;
        public bool SprinklersOn => _sprinklers.Value;
        public int RoofFloor => _config != null ? _config.RoofFloor : 6;
        public Rect Footprint => _footprint;

        /// <summary>
        /// Найнижчий поверх, з якого будинок уже знесено ракетою (усе від нього до даху), або −1. Кожна машина рахує
        /// сама з мережевого стану: поточний удар зараховується лише після влучання.
        /// </summary>
        public int RemovedFrom
        {
            get
            {
                int mask = _destroyedMask.Value;
                if (mask == 0) return -1;
                double now = Now;
                for (int floor = 0; floor <= RoofFloor; floor++)
                {
                    if ((mask & (1 << floor)) == 0) continue;
                    if (floor == _strikeFloor.Value && now < _strikeTime.Value) continue;
                    return floor;
                }
                return -1;
            }
        }

        /// <summary>Поверх, на який треба встигнути (−1 — спуску немає; 0 — вийти з будинку).</summary>
        public int EscapeTarget => _stage.Value == MissionStage.Escape && _segment.Value >= 0 && _segment.Value < MissionRules.SegmentCount(RoofFloor)
            ? MissionRules.TargetFloor(_segment.Value, RoofFloor)
            : (_stage.Value == MissionStage.Escape ? 0 : -1);

        /// <summary>Чи всі відрізки спуску пройдені (лишилось донести кота до швидкої).</summary>
        public bool EscapeDone => _segment.Value >= MissionRules.SegmentCount(RoofFloor);

        double Now => IsSpawned ? NetworkManager.ServerTime.Time : 0;

        /// <summary>Залишок таймера спуску, с (∞ — таймера немає).</summary>
        public double EscapeRemaining =>
            _stage.Value == MissionStage.Escape && !double.IsInfinity(_deadline.Value) ? System.Math.Max(0, _deadline.Value - Now) : double.PositiveInfinity;

        /// <summary>Скільки триває поразка (−1 — поразки немає).</summary>
        public double GameOverElapsed => _stage.Value == MissionStage.GameOver && _failTime.Value >= 0 ? Now - _failTime.Value : -1;

        /// <summary>Скільки триває фінал (−1 — ще ні).</summary>
        public double EndingElapsed => _stage.Value == MissionStage.Ending && _endingTime.Value >= 0 ? Now - _endingTime.Value : -1;

        /// <summary>Коли показати «Дякую за гру» (від початку фіналу), с.</summary>
        public float ThanksAt => (_cutscenes != null ? _cutscenes.DurationOf(_endingCutscene) : 0f) + (_config != null ? _config.ThanksDelay : 1f);

        /// <summary>Поверх останнього збереження (−1 — ще не було).</summary>
        public int SavedFloor => _savedFloor.Value;

        /// <summary>Скільки секунд тому гру збережено (−1 — не було).</summary>
        public double SaveAge => _savedAt.Value >= 0 ? Now - _savedAt.Value : -1;

        /// <summary>Поразка, бо всі гравці лежать (а не ракета): лише екран GAME OVER.</summary>
        public bool IsKnockout => _stage.Value == MissionStage.GameOver && _knockout.Value;

        public GameOverPhase LocalGameOverPhase(out float progress)
        {
            progress = 0f;
            double elapsed = GameOverElapsed;
            if (elapsed < 0 || _config == null) return GameOverPhase.None;
            if (_knockout.Value) return MissionRules.GameOverPhaseAt(elapsed, 0f, _config.KnockoutScreen, 0f, out progress);
            return MissionRules.GameOverPhaseAt(elapsed, _config.GameOverStrike, _config.GameOverScreen, _config.GameOverRewind, out progress);
        }

        float ServerGameOverDuration => _knockout.Value ? _config.KnockoutScreen : MissionRules.GameOverDuration(_config);

        // =====================================================================

        public override void OnNetworkSpawn()
        {
            if (_context != null)
            {
                _context.Mission = this;
                _context.AddCinematic(this);
            }
            _stage.OnValueChanged += HandleStageChanged;
            if (!IsServer) return;
            GameEvents.RoundStarted += HandleRoundStarted;
            GameEvents.RoundReset += HandleRoundReset;
            MissionEvents.MissileImpact += HandleMissileImpact;
            MissionEvents.NpcRescued += HandleNpcRescued;
            MissionEvents.PowerCut += HandlePowerCut;
            MissionEvents.SprinklersTriggered += HandleSprinklers;
        }

        public override void OnNetworkDespawn()
        {
            if (_context != null)
            {
                if (ReferenceEquals(_context.Mission, this)) _context.Mission = null;
                _context.RemoveCinematic(this);
            }
            _stage.OnValueChanged -= HandleStageChanged;
            if (!IsServer) return;
            GameEvents.RoundStarted -= HandleRoundStarted;
            GameEvents.RoundReset -= HandleRoundReset;
            MissionEvents.MissileImpact -= HandleMissileImpact;
            MissionEvents.NpcRescued -= HandleNpcRescued;
            MissionEvents.PowerCut -= HandlePowerCut;
            MissionEvents.SprinklersTriggered -= HandleSprinklers;
        }

        void Update()
        {
            if (!IsSpawned || _config == null) return;
            if (IsServer) ServerTick();
            LocalTick();
        }

        // =============================== Сервер ===============================

        void HandleRoundStarted()
        {
            ResetState();
            _roundStart = Now;
            _coop.Value = NetworkManager.ConnectedClientsIds.Count > 1;
            _stage.Value = MissionStage.Intro;
            // Раунд закінчується фіналом, а не таймером.
            if (_context != null && _context.GameState != null) _context.GameState.ExtendRound(double.PositiveInfinity);
            SpawnCats(_coop.Value ? 2 : 1);
            Debug.Log($"[Mission] Round started ({(_coop.Value ? "coop" : "solo")})");
        }

        void HandleRoundReset()
        {
            DespawnCats();
            ResetState();
            _stage.Value = MissionStage.None;
        }

        void ResetState()
        {
            _roundStart = -1;
            _impactTime = -1;
            _enteredMask.Clear();
            _world.Reset();
            _revived = false;
            _checkpoint.Clear();
            _safeSpots.Clear();
            _catHolders.Clear();
            _voiceQueue.Clear();
            _pendingRemoveFloor = -1;
            _hasRemovedRegion = false;
            _restartAfterGameOver = false;
            _floorsSaved = -1;
            _resumeStage = MissionStage.Escape;
            _savedFloor.Value = -1;
            _savedAt.Value = -1;
            _maxFloor.Value = 0;
            _rescued.Value = 0;
            _powerCut.Value = false;
            _sprinklers.Value = false;
            _segment.Value = -1;
            _deadline.Value = double.PositiveInfinity;
            _destroyedMask.Value = 0;
            _strikeFloor.Value = -1;
            _strikeTime.Value = -1;
            _failTime.Value = -1;
            _failFloor.Value = -1;
            _knockout.Value = false;
            _endingTime.Value = -1;
        }

        void HandleMissileImpact() => _impactTime = Now;
        void HandleNpcRescued(int floor) => _rescued.Value = (byte)Mathf.Min(255, _rescued.Value + 1);
        void HandlePowerCut() => _powerCut.Value = true;
        void HandleSprinklers(int floor) => _sprinklers.Value = true;

        void SpawnCats(int count)
        {
            DespawnCats();
            if (_catPrefab == null) return;
            for (int i = 0; i < count && i < _catAnchors.Length; i++)
            {
                var anchor = _catAnchors[i];
                if (anchor == null) continue;
                var cat = Instantiate(_catPrefab, anchor.position + Vector3.up * 0.15f, anchor.rotation);
                cat.Spawn(true);
                _cats.Add(cat.GetComponent<MissionCat>());
            }
        }

        void DespawnCats()
        {
            foreach (var cat in _cats)
            {
                if (cat != null && cat.IsSpawned) cat.NetworkObject.Despawn(true);
            }
            _cats.Clear();
        }

        void ServerTick()
        {
            if (_context == null || _context.GameState == null || _context.GameState.State != GameState.Playing) return;
            double now = Now;
            TrackFloors();
            if (_stage.Value == MissionStage.Floors || _stage.Value == MissionStage.Escape) TrackSafeSpots();
            DispatchVoices(now);
            if (_pendingRemoveFloor >= 0 && now >= _pendingRemoveTime)
            {
                ClearRemoved(_pendingRemoveFloor);
                _pendingRemoveFloor = -1;
            }
            // Вогонь знизу не має розповзатися в знесене (там невидимо) — раз на секунду гасимо, що встигло зайнятися.
            if (_hasRemovedRegion && now >= _nextRemovedSweep)
            {
                _nextRemovedSweep = now + 1.0;
                var fire = _fireGroups != null ? _fireGroups.Fire : null;
                if (fire != null) fire.ExtinguishInBox(_removedRegion, fire.Config.MaxWetness);
            }

            switch (_stage.Value)
            {
                case MissionStage.Intro:
                    bool impactSettled = _impactTime >= 0 && now - _impactTime > 1.0 && !_context.ControlsLockedByCinematic;
                    if (impactSettled || (_roundStart >= 0 && now - _roundStart > _config.IntroFallback))
                    {
                        _stage.Value = MissionStage.Floors;
                        Debug.Log("[Mission] Stage -> Floors");
                    }
                    break;

                case MissionStage.Floors:
                    TrySaveFloor(now);
                    foreach (var cat in _cats)
                    {
                        if (cat != null && cat.Item.IsHeld)
                        {
                            StartEscape(now);
                            break;
                        }
                    }
                    break;

                case MissionStage.Escape:
                    TickEscape(now);
                    break;

                case MissionStage.GameOver:
                    double left = ServerGameOverDuration - (now - _failTime.Value);
                    if (!_restartAfterGameOver && !_revived && left <= _config.CheckpointReviveLead)
                    {
                        _revived = true;
                        RevivePlayers(onlyFar: false);
                    }
                    if (left > 0) break;
                    if (_restartAfterGameOver) _context.GameState.RestartRound();
                    else RestoreCheckpoint(now);
                    break;
            }
        }

        /// <summary>[Server] Поверх кожного гравця; перший вхід на поверх — подія; найвищий досягнутий — для цілей.</summary>
        void TrackFloors()
        {
            foreach (var client in NetworkManager.ConnectedClientsList)
            {
                if (client.PlayerObject == null) continue;
                int floor = FloorOf(client.PlayerObject.transform.position);
                if (floor > _maxFloor.Value) _maxFloor.Value = (byte)floor;
                _enteredMask.TryGetValue(client.ClientId, out int mask);
                int bit = 1 << floor;
                if ((mask & bit) != 0) continue;
                _enteredMask[client.ClientId] = mask | bit;
                MissionEvents.RaiseFloorEntered(floor, client.ClientId);
            }
        }

        /// <summary>[Server] Запам'ятати безпечну точку кожного гравця, що стоїть на ногах на землі в цілому будинку.</summary>
        void TrackSafeSpots()
        {
            int lowestDestroyed = MissionRules.LowestDestroyed(_destroyedMask.Value, RoofFloor);
            foreach (var client in NetworkManager.ConnectedClientsList)
            {
                var player = client.PlayerObject;
                if (player == null) continue;
                if (!player.TryGetComponent<PlayerHealth>(out var health) || health.Condition != PlayerCondition.Normal) continue;
                var t = player.transform;
                int floor = FloorOf(t.position);
                if (!MissionRules.IsSafeFloor(floor, lowestDestroyed) || !IsGrounded(t)) continue;
                _safeSpots[client.ClientId] = new CheckpointSpot(t.position + Vector3.up * 0.1f, t.eulerAngles.y, floor);
            }
        }

        bool IsGrounded(Transform player)
        {
            float probe = _config.CheckpointGroundProbe;
            return PhysicsQueries.RaycastIgnoring(player, player.position + Vector3.up * 0.3f, Vector3.down, 0.3f + probe, out var hit)
                && hit.normal.y > 0.6f;
        }

        int FloorOf(Vector3 position) =>
            MissionRules.FloorAt(position, _footprint, _config.FloorHeight, RoofFloor, _config.FloorMargin);

        void StartEscape(double now)
        {
            _stage.Value = MissionStage.Escape;
            _segment.Value = 0;
            RecordEscapeCheckpoint(0, now);
            _deadline.Value = now + _config.FirstSegmentLead + MissionRules.SegmentTime(_config.SegmentTimes, 0);
            Say(MissionLine.CatFound, now);
            // Про ракети оператор каже один раз — на кожному поверсі вже не повторює.
            Say(MissionLine.Missiles, now + _config.MissileWarningDelay);
            Debug.Log("[Mission] Cat picked up — escape started");
        }

        void TickEscape(double now)
        {
            int count = MissionRules.SegmentCount(RoofFloor);
            if (_segment.Value >= count)
            {
                if (CatsAtAmbulance()) StartEnding(now);
                return;
            }
            // Ракета за попередній відрізок ще летить — наступний рахуємо після влучання (не більше відрізка за раз).
            if (_pendingRemoveFloor >= 0) return;
            int target = MissionRules.TargetFloor(_segment.Value, RoofFloor);
            int highest = HighestFloor(out bool anyAlive);
            if (!anyAlive) return;
            switch (MissionRules.Evaluate(highest, target, now, _deadline.Value))
            {
                case SegmentResult.Reached:
                    SegmentReached(now, target);
                    break;
                case SegmentResult.Failed:
                    _resumeStage = MissionStage.Escape;
                    _restartAfterGameOver = false;
                    StartGameOver(now, Mathf.Clamp(highest, 1, RoofFloor), knockout: false);
                    break;
            }
        }

        /// <summary>
        /// [Server] Найвищий поверх серед гравців, що стоять на ногах, і котів. Хто вистрибнув і вижив — на вулиці
        /// (поверх 0): у коопі відрізок усе одно чекає найвищого. Більше одного відрізка за раз не зараховується.
        /// </summary>
        int HighestFloor(out bool anyAlive)
        {
            int highest = 0;
            anyAlive = false;
            foreach (var client in NetworkManager.ConnectedClientsList)
            {
                var player = client.PlayerObject;
                if (player == null) continue;
                if (player.TryGetComponent<PlayerHealth>(out var health) && health.IsDown) continue;
                int floor = FloorOf(player.transform.position);
                anyAlive = true;
                highest = Mathf.Max(highest, floor);
            }
            foreach (var cat in _cats)
            {
                if (cat != null) highest = Mathf.Max(highest, FloorOf(cat.transform.position));
            }
            return highest;
        }

        void SegmentReached(double now, int target)
        {
            int destroyed = target + 1;
            _strikeFloor.Value = (sbyte)destroyed;
            _strikeTime.Value = now + _config.StrikeDelay;
            _destroyedMask.Value |= 1 << destroyed;
            _pendingRemoveFloor = destroyed;
            _pendingRemoveTime = _strikeTime.Value;

            int next = _segment.Value + 1;
            _segment.Value = (sbyte)next;
            if (next < MissionRules.SegmentCount(RoofFloor))
            {
                RecordEscapeCheckpoint(next, now);
                _deadline.Value = now + MissionRules.SegmentTime(_config.SegmentTimes, next);
            }
            else
            {
                _deadline.Value = double.PositiveInfinity;
            }
            Debug.Log($"[Mission] Reached floor {target}, missile removes floors {destroyed}..{RoofFloor}");
        }

        /// <summary>
        /// [Server] Усі гравці лежать (<see cref="HealthSystem"/>): той самий GAME OVER, що й від таймера.
        /// Під час спуску — перемотка до чекпойнта відрізка; раніше чекпойнта немає — рестарт раунду.
        /// </summary>
        public bool HandleTeamDown()
        {
            if (!IsServer) return false;
            switch (_stage.Value)
            {
                case MissionStage.None:
                    return false;
                case MissionStage.GameOver:
                case MissionStage.Ending:
                    return true;
            }
            bool resumable = _stage.Value == MissionStage.Escape || _stage.Value == MissionStage.Floors;
            _restartAfterGameOver = !resumable || _checkpoint.Count == 0;
            _resumeStage = _stage.Value;
            StartGameOver(Now, -1, knockout: true);
            return true;
        }

        void StartGameOver(double now, int floor, bool knockout)
        {
            _revived = false;
            _knockout.Value = knockout;
            _stage.Value = MissionStage.GameOver;
            _failTime.Value = now;
            _failFloor.Value = (sbyte)floor;
            _deadline.Value = double.PositiveInfinity;
            _voiceQueue.Clear();
            // Голос оператора — про ракету; у нокауті його немає.
            if (!knockout) Say(MissionLine.GameOver, now + _config.GameOverStrike * 0.3);
            Debug.Log(knockout
                ? $"[Mission] Game over — everyone is down{(_restartAfterGameOver ? ", restart round" : ", back to checkpoint")}"
                : $"[Mission] Too slow — missile hits floor {floor}, game over");
        }

        // ---------- Чекпойнт (сервер) ----------

        sealed record WorldState(byte MaxFloor, byte Rescued, bool PowerCut, bool Sprinklers, Dictionary<ulong, int> Entered);

        public object CaptureCheckpoint() => new WorldState(_maxFloor.Value, _rescued.Value, _powerCut.Value, _sprinklers.Value,
            new Dictionary<ulong, int>(_enteredMask));

        public void RestoreCheckpoint(object state, CheckpointContext context)
        {
            var s = (WorldState)state;
            _maxFloor.Value = s.MaxFloor;
            _rescued.Value = s.Rescued;
            _powerCut.Value = s.PowerCut;
            _sprinklers.Value = s.Sprinklers;
            _enteredMask.Clear();
            foreach (var pair in s.Entered) _enteredMask[pair.Key] = pair.Value;
        }

        /// <summary>
        /// [Server] Усі гравці — на свої чекпойнти (хто зайшов після збереження — поруч із товаришем).
        /// <paramref name="onlyFar"/> — лише ті, хто лежить або не на місці.
        /// </summary>
        void RevivePlayers(bool onlyFar)
        {
            foreach (var client in NetworkManager.ConnectedClientsList)
            {
                var player = client.PlayerObject;
                if (player == null || !player.TryGetComponent<PlayerHealth>(out var health)) continue;
                if (!_checkpoint.TryGetValue(client.ClientId, out var cp))
                {
                    if (!TryAnySpot(_checkpoint, out var mate)) continue;
                    cp = BehindMate(mate);
                    _checkpoint[client.ClientId] = cp;
                }
                float snap = _config.CheckpointSnapDistance;
                if (onlyFar && !health.IsDown && (player.transform.position - cp.Position).sqrMagnitude < snap * snap) continue;
                health.ReviveAt(cp.Position, cp.Yaw);
            }
        }

        // Трохи позаду товариша, щоб не з'явитися в ньому.
        static CheckpointSpot BehindMate(CheckpointSpot mate) =>
            new(mate.Position + Quaternion.Euler(0f, mate.Yaw, 0f) * Vector3.back * 0.8f, mate.Yaw, mate.Floor);

        /// <summary>[Server] Перемотка: світ — як на збереженні, гравці на своїх місцях, коти — знову в руках, таймер заново.</summary>
        void RestoreCheckpoint(double now)
        {
            RevivePlayers(onlyFar: true);
            _world.Restore(NetworkManager);
            // Знімок міг бути ще до влучання ракети: знесене лишається знесеним.
            int removedFrom = RemovedFrom;
            if (removedFrom >= 0) ClearRemoved(removedFrom);
            _safeSpots.Clear();
            foreach (var pair in _checkpoint) _safeSpots[pair.Key] = pair.Value;
            _failTime.Value = -1;
            _failFloor.Value = -1;
            _knockout.Value = false;
            if (_resumeStage == MissionStage.Floors)
            {
                _stage.Value = MissionStage.Floors;
                _deadline.Value = double.PositiveInfinity;
                Debug.Log($"[Mission] Back to save on floor {_floorsSaved}");
                return;
            }
            for (int i = 0; i < _cats.Count && i < _catHolders.Count; i++)
            {
                var cat = _cats[i];
                if (cat == null || !NetworkManager.ConnectedClients.TryGetValue(_catHolders[i], out var client)) continue;
                if (client.PlayerObject != null && client.PlayerObject.TryGetComponent<PlayerInteractor>(out var interactor))
                    interactor.ServerGiveToHands(cat.Item);
            }
            _stage.Value = MissionStage.Escape;
            _deadline.Value = now + MissionRules.SegmentTime(_config.SegmentTimes, Mathf.Max(0, _segment.Value));
            Debug.Log($"[Mission] Rewind — retry segment {_segment.Value}");
        }

        /// <summary>[Server] Збереження на новому поверсі (етап поверхів): щойно хтось стоїть на ньому на ногах.</summary>
        void TrySaveFloor(double now)
        {
            int floor = _maxFloor.Value;
            if (!MissionRules.ShouldSaveFloor(floor, _floorsSaved)) return;
            bool anyOnFloor = false;
            foreach (var spot in _safeSpots.Values)
                anyOnFloor |= spot.Floor >= floor;
            if (!anyOnFloor) return;
            _floorsSaved = floor;
            RecordCheckpoint(floor, RoofFloor);
            _catHolders.Clear();
            MarkSaved(floor, now);
        }

        /// <summary>[Server] Збереження відрізка спуску: не вище його старту, коти — тим, хто їх несе.</summary>
        void RecordEscapeCheckpoint(int segment, double now)
        {
            int from = MissionRules.FromFloor(segment, RoofFloor);
            RecordCheckpoint(1, from);
            RecordCatHolders();
            MarkSaved(from, now);
        }

        void MarkSaved(int floor, double now)
        {
            _savedFloor.Value = (sbyte)floor;
            _savedAt.Value = now;
            _world.Capture(NetworkManager);
            Debug.Log($"[Mission] Saved on floor {floor}");
        }

        /// <summary>
        /// [Server] Чекпойнт: для кожного гравця — його безпечна точка на поверхах [<paramref name="minFloor"/>,
        /// <paramref name="maxFloor"/>]; інакше попередній чекпойнт (якщо ще годиться); інакше поруч із товаришем.
        /// Позицію гравця «як є» (лежить, падає, на знесеному поверсі) не беремо — звідти перемотка вбивала знову.
        /// </summary>
        void RecordCheckpoint(int minFloor, int maxFloor)
        {
            _checkpointScratch.Clear();
            foreach (var client in NetworkManager.ConnectedClientsList)
            {
                ulong id = client.ClientId;
                if (_safeSpots.TryGetValue(id, out var spot) && MissionRules.InFloors(spot.Floor, minFloor, maxFloor))
                    _checkpointScratch[id] = spot;
                else if (_checkpoint.TryGetValue(id, out var old) && MissionRules.InFloors(old.Floor, minFloor, maxFloor))
                    _checkpointScratch[id] = old;
            }
            foreach (var client in NetworkManager.ConnectedClientsList)
            {
                ulong id = client.ClientId;
                if (_checkpointScratch.ContainsKey(id)) continue;
                if (TryAnySpot(_checkpointScratch, out var mate))
                {
                    _checkpointScratch[id] = BehindMate(mate);
                }
                else if (client.PlayerObject != null)
                {
                    var t = client.PlayerObject.transform;
                    _checkpointScratch[id] = new CheckpointSpot(t.position + Vector3.up * 0.1f, t.eulerAngles.y, FloorOf(t.position));
                    Debug.LogWarning($"[Mission] No safe checkpoint for player {id}, using current position");
                }
            }
            _checkpoint.Clear();
            foreach (var pair in _checkpointScratch) _checkpoint[pair.Key] = pair.Value;
        }

        void RecordCatHolders()
        {
            _catHolders.Clear();
            foreach (var cat in _cats)
            {
                ulong holder = ulong.MaxValue;
                if (cat != null)
                {
                    var interactor = cat.Item.IsHeld && cat.transform.parent != null ? cat.transform.parent.GetComponent<PlayerInteractor>() : null;
                    holder = interactor != null ? interactor.OwnerClientId : NearestClient(cat.transform.position);
                }
                _catHolders.Add(holder);
            }
        }

        static bool TryAnySpot(Dictionary<ulong, CheckpointSpot> spots, out CheckpointSpot spot)
        {
            foreach (var pair in spots)
            {
                spot = pair.Value;
                return true;
            }
            spot = default;
            return false;
        }

        ulong NearestClient(Vector3 position)
        {
            ulong best = ulong.MaxValue;
            float bestDistance = float.MaxValue;
            foreach (var client in NetworkManager.ConnectedClientsList)
            {
                if (client.PlayerObject == null) continue;
                float d = (client.PlayerObject.transform.position - position).sqrMagnitude;
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = client.ClientId;
                }
            }
            return best;
        }

        bool CatsAtAmbulance()
        {
            if (_ambulancePoint == null || _cats.Count == 0) return false;
            var a = _ambulancePoint.position;
            float r2 = _config.AmbulanceRadius * _config.AmbulanceRadius;
            foreach (var cat in _cats)
            {
                if (cat == null) continue;
                var p = cat.transform.position;
                if (new Vector2(p.x - a.x, p.z - a.z).sqrMagnitude > r2) return false;
            }
            return true;
        }

        void StartEnding(double now)
        {
            _stage.Value = MissionStage.Ending;
            _endingTime.Value = now;
            _deadline.Value = double.PositiveInfinity;
            Say(MissionLine.AllClear, now + _config.AllClearVoiceDelay);
            if (_cutscenes != null && _cutscenes.DurationOf(_endingCutscene) > 0f) _cutscenes.PlayServer(_endingCutscene);
            Debug.Log("[Mission] Cat delivered — ending");
        }

        /// <summary>
        /// [Server] Знесені поверхи (від <paramref name="from"/> до даху): групи вогню й увесь вогонь, що лишився
        /// (розповзся поза групи), гаснуть; мешканці, що там лишились, зникають (<see cref="MissionEvents.FloorsRemoved"/>).
        /// </summary>
        void ClearRemoved(int from)
        {
            var region = RemovedRegion(from);
            if (_hasRemovedRegion) region.Encapsulate(_removedRegion);
            _removedRegion = region;
            _hasRemovedRegion = true;
            _nextRemovedSweep = 0;

            int fires = 0;
            if (_fireGroups != null)
            {
                for (int floor = Mathf.Max(1, from); floor <= RoofFloor; floor++) _fireGroups.ExtinguishFloor(floor);
                var fire = _fireGroups.Fire;
                if (fire != null) fires = fire.ExtinguishInBox(region, fire.Config.MaxWetness);
            }
            Debug.Log($"[Mission] Floors {from}+ cleared: {fires} leftover fire nodes extinguished");
            MissionEvents.RaiseFloorsRemoved(region);
        }

        /// <summary>Об'єм знесеного: обрис будинку (із запасом на балкони) від підлоги поверху <paramref name="from"/> до неба.</summary>
        Bounds RemovedRegion(int from)
        {
            const float padding = 2f;
            float h = _config != null ? _config.FloorHeight : 3.6f;
            float baseY = (Mathf.Max(1, from) - 1) * h - 0.1f;
            float top = (RoofFloor + 2) * h;
            var region = new Bounds();
            region.SetMinMax(new Vector3(_footprint.xMin - padding, baseY, _footprint.yMin - padding),
                new Vector3(_footprint.xMax + padding, top, _footprint.yMax + padding));
            return region;
        }

        // ---------- Голоси ----------

        void Say(MissionLine line, double at) => _voiceQueue.Add((at, line));

        void DispatchVoices(double now)
        {
            for (int i = _voiceQueue.Count - 1; i >= 0; i--)
            {
                if (now < _voiceQueue[i].time) continue;
                SayRpc(_voiceQueue[i].line);
                _voiceQueue.RemoveAt(i);
            }
        }

        [Rpc(SendTo.ClientsAndHost)]
        void SayRpc(MissionLine line)
        {
            var voice = MissionRules.Line(line);
            _context?.Sounds?.Play2D(voice.Sound);
            _context?.Subtitles?.Show(voice.Speaker, voice.Text, voice.Seconds);
        }

        /// <summary>Хост з екрана «Дякую за гру» починає заново: одразу новий раунд (без зупинки в лобі).</summary>
        [Rpc(SendTo.Server)]
        public void RequestRestartRpc(RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != NetworkManager.ServerClientId) return;
            if (_stage.Value != MissionStage.Ending || _context == null || _context.GameState == null) return;
            Debug.Log("[Mission] Host restarts from the ending screen");
            _context.GameState.RestartRound();
        }

        // =============================== Кожна машина ===============================

        void HandleStageChanged(MissionStage previous, MissionStage current)
        {
            var music = _context != null ? _context.Music : null;
            var sounds = _context != null ? _context.Sounds : null;
            switch (current)
            {
                case MissionStage.Escape:
                    if (previous != MissionStage.GameOver) music?.Play(MusicTrack.Tension, 1f);
                    break;
                case MissionStage.Ending:
                    music?.Play(MusicTrack.Victory, 2f);
                    sounds?.Play2D(SoundId.AllClearSiren);
                    break;
            }
        }

        void LocalTick()
        {
            var sounds = _context != null ? _context.Sounds : null;
            // Тік таймера на останніх секундах.
            double remaining = EscapeRemaining;
            if (!double.IsInfinity(remaining) && remaining <= _config.TickFrom && remaining > 0)
            {
                int second = Mathf.CeilToInt((float)remaining);
                if (second != _lastTickSecond)
                {
                    _lastTickSecond = second;
                    sounds?.Play2D(SoundId.TimerTick, second <= 3 ? 1f : 0.6f);
                }
            }
            else
            {
                _lastTickSecond = -1;
            }

            // Звуки фаз поразки — один раз на перехід.
            var phase = LocalGameOverPhase(out _);
            if (phase != _localPhase)
            {
                if (phase == GameOverPhase.Screen) sounds?.Play2D(SoundId.GameOverStinger);
                else if (phase == GameOverPhase.Rewind) sounds?.Play2D(SoundId.TapeRewind);
                _localPhase = phase;
            }

            // Вибух ракети — один раз на влучання.
            if (TryGetStrike(out var target, out _, out double impact) && Now >= impact && !_boomed.Contains(impact))
            {
                _boomed.Add(impact);
                sounds?.Play(SoundId.Explosion, target);
                // Гучно всюди: той самий вибух ще й без загасання з відстанню.
                sounds?.Play2D(SoundId.Explosion, 1f);
            }
            if (_stage.Value == MissionStage.None || _stage.Value == MissionStage.Intro) _boomed.Clear();
        }

        /// <summary>Скільки секунд тому влучила ракета (−1 — удару немає): для червоного екрана.</summary>
        public float StrikeAge
        {
            get
            {
                if (!TryGetStrike(out _, out _, out double impact)) return -1f;
                double age = Now - impact;
                return age >= 0 ? (float)age : -1f;
            }
        }

        /// <summary>Точка влучання ракети в поверх: фасад на вулицю посередині (дах — центр даху).</summary>
        public Vector3 StrikePoint(int floor)
        {
            float h = _config != null ? _config.FloorHeight : 3.6f;
            if (floor >= RoofFloor) return new Vector3(_footprint.center.x, (RoofFloor - 1) * h + 0.8f, _footprint.center.y);
            return new Vector3(_footprint.xMin + 2f, (Mathf.Max(1, floor) - 1) * h + 1.8f, _footprint.center.y);
        }

        /// <summary>
        /// Активний удар ракети (для візуалу й свисту): точка, звідки летить, і серверний час влучання.
        /// Повертає true від початку свисту (<see cref="MissionConfig.StrikeDelay"/> до влучання) і поки видно вибух.
        /// Поразка має пріоритет над звичайним ударом після відрізка.
        /// </summary>
        public bool TryGetStrike(out Vector3 target, out Vector3 from, out double impactTime)
        {
            target = from = Vector3.zero;
            impactTime = -1;
            if (_config == null) return false;
            int floor = -1;
            if (_stage.Value == MissionStage.GameOver && _failTime.Value >= 0 && !_knockout.Value)
            {
                floor = _failFloor.Value;
                impactTime = _failTime.Value + _config.GameOverStrike * StrikeImpactShare;
            }
            else if (_strikeFloor.Value >= 0 && _strikeTime.Value >= 0)
            {
                floor = _strikeFloor.Value;
                impactTime = _strikeTime.Value;
            }
            if (floor < 0) return false;
            double now = Now;
            float lead = Mathf.Max(_config.StrikeDelay, _config.StrikeFlight);
            if (now < impactTime - lead || now > impactTime + _config.StrikeBlastDuration + 1.5) return false;
            target = StrikePoint(floor);
            from = StrikeFrom(target, floor);
            return true;
        }

        /// <summary>Частка катсцени поразки до влучання ракети.</summary>
        const float StrikeImpactShare = 0.75f;

        /// <summary>
        /// Звідки летить ракета: круто згори з боку вулиці (пологіше — летіла б крізь будинок навпроти; перевірено
        /// Raycast для всіх поверхів).
        /// </summary>
        static Vector3 StrikeFrom(Vector3 target, int floor) => target + new Vector3(-25f, 80f, floor % 2 == 0 ? 15f : -15f);

        // ---------- Камера поразки ----------

        // Вулиця між фасадами (x): камера поразки не заходить у будинки навпроти.
        static readonly Vector2 StreetX = new(-9f, 6f);
        readonly CameraFovOffset _strikeFov = new();

        /// <summary>Кінокамера поразки (<see cref="StrikeCameraRules"/>): кожна машина сама з мережевого часу.</summary>
        void LateUpdate()
        {
            var camera = _context != null ? _context.MainCamera : null;
            if (!OwnsCamera || camera == null)
            {
                _strikeFov.Clear();
                return;
            }
            int floor = Mathf.Max(1, _failFloor.Value);
            var target = StrikePoint(floor);
            var from = StrikeFrom(target, floor);
            float time = StrikeCameraRules.CameraTime(GameOverElapsed, _config.GameOverStrike, _config.GameOverScreen, _config.GameOverRewind);
            var pose = StrikeCameraRules.Evaluate(target, from, time, _config.GameOverStrike * StrikeImpactShare, _config.StrikeFlight, StreetX);
            var forward = pose.Look - pose.Eye;
            var rotation = forward.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(forward, Vector3.up) : camera.transform.rotation;
            camera.transform.SetPositionAndRotation(pose.Eye, rotation * Quaternion.Euler(0f, 0f, pose.Roll));
            _strikeFov.SetAbsolute(camera, pose.Fov);
        }

        public override void OnDestroy()
        {
            _strikeFov.Clear();
            base.OnDestroy();
        }

        // ---------- ICinematicState ----------
        public bool ControlsLocked => _stage.Value == MissionStage.GameOver;
        // Нокаут: камера лишається на гравці, що лежить (екран GAME OVER поверх неї).
        public bool OwnsCamera => _stage.Value == MissionStage.GameOver && !_knockout.Value && LocalGameOverPhase(out _) != GameOverPhase.None;

        public float CameraShake
        {
            get
            {
                if (_config == null || !TryGetStrike(out var target, out _, out double impact)) return 0f;
                double age = Now - impact;
                if (age < 0 || age > _config.StrikeShakeSeconds) return 0f;
                var camera = _context != null ? _context.MainCamera : null;
                float distance = camera != null ? Vector3.Distance(camera.transform.position, target) : 10f;
                // Ракета — ДУЖЕ відчутно: поруч — у рази сильніше за звичайний максимум, трусить і здалеку.
                float near = Mathf.Clamp01(1.15f - distance / 90f);
                float fade = 1f - (float)age / _config.StrikeShakeSeconds;
                return _config.StrikeShake * near * fade * fade;
            }
        }
    }
}
