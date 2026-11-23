using System.Collections.Generic;
using FireDemo.Core;
using FireDemo.Fire;
using FireDemo.Health;
using FireDemo.Interaction;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Mission
{
    /// <summary>
    /// Сюжет будинку: вступ → поверхи → кіт на даху → спуск під шахедами з таймером на кожен поверх → фінал.
    /// Не встигли — шахед влітає в поверх з гравцем, GAME OVER, перемотка плівки й повтор відрізка з чекпойнта.
    /// Сервер змінює стан (NetworkVariable), кожна машина сама рахує вигляд: музику, таймер, камеру поразки, екрани.
    /// Раунд за таймером не закінчується — лише фіналом (або поразкою від Health, коли всі лежать).
    /// </summary>
    [DefaultExecutionOrder(220)]
    public sealed class MissionDirector : NetworkBehaviour, IMissionState, ICinematicState
    {
        [SerializeField] MissionConfig _config;
        [SerializeField] GameContext _context;
        [Tooltip("Система вогню — шахед підпалює знищений поверх. Може бути порожнім.")]
        [SerializeField] FireSystem _fire;
        [SerializeField] CutscenePlayer _cutscenes;
        [Tooltip("Префаб кота (NetworkObject + PickupItem + MissionCat).")]
        [SerializeField] NetworkObject _catPrefab;
        [Tooltip("Де лежать коти: [0] — соло, [1] — другий кіт у коопі.")]
        [SerializeField] Transform[] _catAnchors = new Transform[0];
        [SerializeField] Transform _ambulancePoint;
        [Tooltip("Обрис будинку в плані (x, z), з балконом. Поза ним — «вулиця» (поверх 0).")]
        [SerializeField] Rect _footprint = Rect.MinMaxRect(9f, -15.5f, 31.5f, 15.5f);
        [Tooltip("Завали на дверях сходів униз знищених поверхів: індекс — поверх (0 не використовується).")]
        [SerializeField] GameObject[] _rubble = new GameObject[0];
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
        readonly NetworkVariable<double> _endingTime = new(-1);

        // ---------- Сервер ----------
        double _roundStart = -1, _impactTime = -1;
        readonly List<MissionCat> _cats = new();
        readonly Dictionary<ulong, int> _enteredMask = new();
        readonly Dictionary<ulong, (Vector3 position, float yaw)> _checkpoint = new();
        readonly List<ulong> _catHolders = new();
        readonly List<(double time, MissionLine line)> _voiceQueue = new();
        int _pendingIgniteFloor = -1;
        double _pendingIgniteTime;

        // ---------- Кожна машина ----------
        GameOverPhase _localPhase = GameOverPhase.None;
        int _lastTickSecond = -1;
        readonly HashSet<double> _boomed = new();

        public MissionConfig Config => _config;
        public bool IsCoop => _coop.Value;
        public MissionStage Stage => _stage.Value;
        public int MaxFloor => _maxFloor.Value;
        public int Rescued => _rescued.Value;
        public int NpcTotal => _npcTotal;
        public bool PowerCut => _powerCut.Value;
        public bool SprinklersOn => _sprinklers.Value;
        public int RoofFloor => _config != null ? _config.RoofFloor : 6;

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

        public GameOverPhase LocalGameOverPhase(out float progress)
        {
            progress = 0f;
            double elapsed = GameOverElapsed;
            if (elapsed < 0 || _config == null) return GameOverPhase.None;
            return MissionRules.GameOverPhaseAt(elapsed, _config.GameOverStrike, _config.GameOverScreen, _config.GameOverRewind, out progress);
        }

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
            _checkpoint.Clear();
            _catHolders.Clear();
            _voiceQueue.Clear();
            _pendingIgniteFloor = -1;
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
            DispatchVoices(now);
            if (_pendingIgniteFloor >= 0 && now >= _pendingIgniteTime)
            {
                IgniteFloor(_pendingIgniteFloor);
                _pendingIgniteFloor = -1;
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
                    if (now - _failTime.Value >= MissionRules.GameOverDuration(_config)) RestoreCheckpoint(now);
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

        int FloorOf(Vector3 position) =>
            MissionRules.FloorAt(position, _footprint, _config.FloorHeight, RoofFloor, _config.FloorMargin);

        void StartEscape(double now)
        {
            _stage.Value = MissionStage.Escape;
            _segment.Value = 0;
            RecordCheckpoint();
            _deadline.Value = now + _config.FirstSegmentLead + MissionRules.SegmentTime(_config.SegmentTimes, 0);
            Say(MissionLine.CatFound, now);
            Say(MissionLine.Shaheds, now + _config.ShahedWarningDelay);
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
            int highest = HighestFloor(out bool anyAlive);
            if (!anyAlive) return;
            int target = MissionRules.TargetFloor(_segment.Value, RoofFloor);
            switch (MissionRules.Evaluate(highest, target, now, _deadline.Value))
            {
                case SegmentResult.Reached:
                    SegmentReached(now, target);
                    break;
                case SegmentResult.Failed:
                    StartGameOver(now, Mathf.Clamp(highest, 1, RoofFloor));
                    break;
            }
        }

        /// <summary>[Server] Найвищий поверх серед гравців, що стоять на ногах, і котів.</summary>
        int HighestFloor(out bool anyAlive)
        {
            int highest = 0;
            anyAlive = false;
            foreach (var client in NetworkManager.ConnectedClientsList)
            {
                var player = client.PlayerObject;
                if (player == null) continue;
                if (player.TryGetComponent<PlayerHealth>(out var health) && health.IsDown) continue;
                anyAlive = true;
                highest = Mathf.Max(highest, FloorOf(player.transform.position));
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
            _strikeTime.Value = now + _config.StrikeFlight;
            _destroyedMask.Value |= 1 << destroyed;
            _pendingIgniteFloor = destroyed;
            _pendingIgniteTime = _strikeTime.Value;

            int next = _segment.Value + 1;
            _segment.Value = (sbyte)next;
            if (next < MissionRules.SegmentCount(RoofFloor))
            {
                RecordCheckpoint();
                _deadline.Value = now + MissionRules.SegmentTime(_config.SegmentTimes, next);
                Say(MissionLine.Hurry, now + 0.5);
            }
            else
            {
                _deadline.Value = double.PositiveInfinity;
            }
            Debug.Log($"[Mission] Reached floor {target}, shahed hits floor {destroyed}");
        }

        void StartGameOver(double now, int floor)
        {
            _stage.Value = MissionStage.GameOver;
            _failTime.Value = now;
            _failFloor.Value = (sbyte)floor;
            _deadline.Value = double.PositiveInfinity;
            _voiceQueue.Clear();
            Say(MissionLine.GameOver, now + _config.GameOverStrike * 0.3);
            Debug.Log($"[Mission] Too slow — shahed hits floor {floor}, game over");
        }

        /// <summary>[Server] Перемотка: гравці на свої місця на початку відрізка, коти — знову в руках, таймер заново.</summary>
        void RestoreCheckpoint(double now)
        {
            foreach (var client in NetworkManager.ConnectedClientsList)
            {
                var player = client.PlayerObject;
                if (player == null || !_checkpoint.TryGetValue(client.ClientId, out var cp)) continue;
                if (player.TryGetComponent<PlayerHealth>(out var health)) health.ReviveAt(cp.position, cp.yaw);
            }
            for (int i = 0; i < _cats.Count && i < _catHolders.Count; i++)
            {
                var cat = _cats[i];
                if (cat == null || !NetworkManager.ConnectedClients.TryGetValue(_catHolders[i], out var client)) continue;
                if (client.PlayerObject != null && client.PlayerObject.TryGetComponent<PlayerInteractor>(out var interactor))
                    interactor.ServerGiveToHands(cat.Item);
            }
            _failTime.Value = -1;
            _failFloor.Value = -1;
            _stage.Value = MissionStage.Escape;
            _deadline.Value = now + MissionRules.SegmentTime(_config.SegmentTimes, Mathf.Max(0, _segment.Value));
            Debug.Log($"[Mission] Rewind — retry segment {_segment.Value}");
        }

        void RecordCheckpoint()
        {
            _checkpoint.Clear();
            foreach (var client in NetworkManager.ConnectedClientsList)
            {
                var player = client.PlayerObject;
                if (player == null) continue;
                _checkpoint[client.ClientId] = (player.transform.position + Vector3.up * 0.1f, player.transform.eulerAngles.y);
            }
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

        void IgniteFloor(int floor)
        {
            if (_fire == null || _config.StrikeIgniteCount <= 0) return;
            float y = (floor - 1) * _config.FloorHeight + 0.2f;
            var center = _footprint.center;
            int lit = 0;
            for (int i = 0; i < _config.StrikeIgniteCount; i++)
            {
                // Детерміновані точки біля фасаду і вглиб.
                float u = (i % 3 - 1) * 0.3f, v = (i / 3 % 2 == 0 ? -0.25f : 0.2f);
                var p = new Vector3(_footprint.xMin + 3f + (i / 3) * 4f, y, center.y + u * _footprint.height + v * 4f);
                if (_fire.IgniteAt(p, 3f)) lit++;
            }
            Debug.Log($"[Mission] Shahed set floor {floor} on fire ({lit} nodes)");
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

        /// <summary>Хост з екрана «Дякую за гру» починає заново: результати → лобі.</summary>
        [Rpc(SendTo.Server)]
        public void RequestRestartRpc(RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != NetworkManager.ServerClientId) return;
            if (_stage.Value != MissionStage.Ending || _context == null || _context.GameState == null) return;
            _context.GameState.EndRound(RoundOutcome.Victory);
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

            // Вибух шахеда — один раз на влучання.
            if (TryGetStrike(out var target, out _, out double impact) && Now >= impact && !_boomed.Contains(impact))
            {
                _boomed.Add(impact);
                sounds?.Play(SoundId.Explosion, target);
            }
            if (_stage.Value == MissionStage.None || _stage.Value == MissionStage.Intro) _boomed.Clear();

            UpdateRubble();
        }

        void UpdateRubble()
        {
            int mask = _destroyedMask.Value;
            double now = Now;
            for (int floor = 0; floor < _rubble.Length; floor++)
            {
                var rubble = _rubble[floor];
                if (rubble == null) continue;
                bool shown = (mask & (1 << floor)) != 0 && (floor != _strikeFloor.Value || now >= _strikeTime.Value);
                if (rubble.activeSelf != shown) rubble.SetActive(shown);
            }
        }

        /// <summary>Точка влучання шахеда в поверх: фасад на вулицю посередині (дах — центр даху).</summary>
        public Vector3 StrikePoint(int floor)
        {
            float h = _config != null ? _config.FloorHeight : 3.6f;
            if (floor >= RoofFloor) return new Vector3(_footprint.center.x, (RoofFloor - 1) * h + 0.8f, _footprint.center.y);
            return new Vector3(_footprint.xMin + 2f, (Mathf.Max(1, floor) - 1) * h + 1.8f, _footprint.center.y);
        }

        /// <summary>
        /// Активний удар шахеда (для візуалу): точка, звідки летить, і серверний час влучання.
        /// Поразка має пріоритет над звичайним ударом після відрізка.
        /// </summary>
        public bool TryGetStrike(out Vector3 target, out Vector3 from, out double impactTime)
        {
            target = from = Vector3.zero;
            impactTime = -1;
            if (_config == null) return false;
            int floor = -1;
            if (_stage.Value == MissionStage.GameOver && _failTime.Value >= 0)
            {
                floor = _failFloor.Value;
                impactTime = _failTime.Value + _config.GameOverStrike * 0.75;
            }
            else if (_strikeFloor.Value >= 0 && _strikeTime.Value >= 0)
            {
                floor = _strikeFloor.Value;
                impactTime = _strikeTime.Value;
            }
            if (floor < 0) return false;
            double now = Now;
            if (now < impactTime - _config.StrikeFlight || now > impactTime + _config.StrikeBlastDuration + 1.5) return false;
            target = StrikePoint(floor);
            // З боку вулиці, згори, трохи навскоси.
            from = target + new Vector3(-75f, 38f, floor % 2 == 0 ? 25f : -25f);
            return true;
        }

        // ---------- Камера поразки ----------

        void LateUpdate()
        {
            if (!OwnsCamera || _context == null || _context.MainCamera == null) return;
            int floor = Mathf.Max(1, _failFloor.Value);
            var target = StrikePoint(floor);
            var eye = target + new Vector3(-17f, 3.5f, -12f);
            var t = _context.MainCamera.transform;
            LocalGameOverPhase(out float progress);
            // Легкий наїзд камери.
            var position = Vector3.Lerp(eye, eye + (target - eye) * 0.15f, MissionRules.EaseInOut(progress));
            t.SetPositionAndRotation(position, Quaternion.LookRotation(target - position, Vector3.up));
        }

        // ---------- ICinematicState ----------
        public bool ControlsLocked => _stage.Value == MissionStage.GameOver;
        public bool OwnsCamera => _stage.Value == MissionStage.GameOver && LocalGameOverPhase(out _) != GameOverPhase.None;

        public float CameraShake
        {
            get
            {
                if (!TryGetStrike(out var target, out _, out double impact)) return 0f;
                double age = Now - impact;
                if (age < 0 || age > 2) return 0f;
                var camera = _context != null ? _context.MainCamera : null;
                float distance = camera != null ? Vector3.Distance(camera.transform.position, target) : 10f;
                float near = Mathf.Clamp01(1f - distance / 45f);
                return near * Mathf.Exp(-(float)age * 2.2f);
            }
        }
    }
}
