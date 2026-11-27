using FireDemo.Core;
using FireDemo.Interaction;
using FireDemo.Player;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Health
{
    /// <summary>
    /// Здоров'я і стан гравця (<see cref="ConditionMachine"/>) + захист костюма від вогню
    /// (<see cref="SuitHeat"/>). Змінює лише сервер; стан іде всім через NetworkVariable,
    /// і з нього кожна машина ставить режим тіла (<see cref="PlayerPhysicsBody"/>).
    /// Збитий гравець — <see cref="IInteractable"/>: товариш піднімає його на E.
    /// </summary>
    public sealed class PlayerHealth : NetworkBehaviour, IInteractable, IMovementModifier, ILocalPlayerStatus
    {
        [SerializeField] HealthConfig _config;
        [SerializeField] PlayerPhysicsBody _physicsBody;
        [SerializeField] PlayerController _controller;
        [SerializeField] PlayerInteractor _interactor;
        [SerializeField] PlayerCarrier _carrier;

        readonly NetworkVariable<float> _health = new(100f);
        readonly NetworkVariable<PlayerCondition> _condition = new(PlayerCondition.Normal);
        readonly NetworkVariable<float> _protection = new(1f);
        readonly NetworkVariable<NetworkObjectReference> _carriedBy = new();
        readonly NetworkVariable<bool> _burning = new();
        // Жар від вогню поруч (0..1) — для екранних ефектів власника; пишеться лише при помітній зміні.
        readonly NetworkVariable<float> _heat = new();
        // Скільки разів гравець падав без сил (Downed) за раунд — для лічильника смертей на HUD.
        readonly NetworkVariable<int> _deaths = new();

        /// <summary>[Server] Гравця підняли (повне здоров'я) у точці — HealthSystem гасить вогонь довкола.</summary>
        public static event System.Action<PlayerHealth, Vector3> Revived;

        // Сервер
        float _graceUntil = float.NegativeInfinity;
        ConditionMachine _machine;
        readonly SuitHeat _suit = new();
        // Чити гравця (безсмертя) — компонент на тому самому префабі, якщо є.
        IPlayerCheats _cheats;

        // Власник
        GameContext _context;

        public PlayerCondition Condition => _condition.Value;

        /// <summary>Поточне здоров'я, HP (на будь-якій машині).</summary>
        public float Health => _health.Value;

        public float MaxHealth => _config != null ? _config.MaxHealth : 100f;
        public bool IsDown => ConditionMachine.IsDownCondition(_condition.Value);

        /// <summary>Гравець горить (на будь-якій машині): не гасне, доки не залізе у воду чи його не погасять.</summary>
        public bool IsBurning => _burning.Value;

        /// <summary>Скільки разів гравець падав без сил за раунд.</summary>
        public int Deaths => _deaths.Value;

        /// <summary>[Server] Безсмертя (чит): не ранить, не збиває, не підпалює.</summary>
        bool Immortal => _cheats != null && _cheats.Immortal;

        /// <summary>[Server] Може діяти сам.</summary>
        public bool CanAct => _machine != null ? _machine.CanAct : !IsDown && _condition.Value != PlayerCondition.Knocked;

        public override void OnNetworkSpawn()
        {
            _condition.OnValueChanged += HandleConditionChanged;
            ApplyBodyMode(_condition.Value);
            TryGetComponent(out _cheats);

            if (IsServer)
            {
                _machine = new ConditionMachine(_config.MaxHealth, _config.StunDuration);
                GameEvents.RoundReset += HandleRoundReset;
                Publish();
            }

            if (IsOwner)
            {
                _context = NetworkManager.GetComponent<GameContext>();
                if (_context != null) _context.LocalStatus = this;
            }
        }

        public override void OnNetworkDespawn()
        {
            _condition.OnValueChanged -= HandleConditionChanged;
            if (IsServer) GameEvents.RoundReset -= HandleRoundReset;
            if (IsOwner && _context != null && ReferenceEquals(_context.LocalStatus, this)) _context.LocalStatus = null;
        }

        void Update()
        {
            if (!IsSpawned) return;

            if (IsServer && _machine.Tick(Time.deltaTime)) Publish();
        }

        void LateUpdate()
        {
            // Несуть на плечі: кожна машина сама ставить тіло на свого (інтерпольованого) носія.
            if (!IsSpawned || _condition.Value != PlayerCondition.Carried) return;
            if (!_carriedBy.Value.TryGet(out NetworkObject carrier, NetworkManager)) return;
            var c = carrier.transform;
            // Лежить поперек плечей: «вгору» тіла — вліво від носія, центр — на плечах.
            var rotation = c.rotation * Quaternion.Euler(0f, 0f, 90f);
            var position = c.TransformPoint(_config.CarryOffset) + c.right * 0.9f;
            transform.SetPositionAndRotation(position, rotation);
        }

        // ================= Сервер =================

        /// <summary>[Server] Відняти здоров'я.</summary>
        public void ApplyDamage(float amount)
        {
            if (!IsServer || InGrace || Immortal) return;
            if (_machine.Damage(amount)) OnDowned();
            Publish();
        }

        /// <summary>[Server] Додати здоров'я (аптечка). true — здоров'я зросло.</summary>
        public bool Heal(float amount)
        {
            if (!IsServer || !_machine.Heal(amount)) return false;
            Publish();
            return true;
        }

        /// <summary>
        /// [Server] Збити з ніг: фізичний стан на <paramref name="seconds"/>, поштовх, далі оглушення.
        /// Щойно піднятого не збиває (<see cref="InGrace"/>) — інакше після перемотки гравець падав би знову.
        /// </summary>
        public void Knock(Vector3 impulse, float seconds)
        {
            if (!IsServer || InGrace || Immortal || !_machine.Knock(seconds)) return;
            _carrier.DropCarried();
            Publish();
            _physicsBody.SendImpulse(impulse);
        }

        /// <summary>[Server] Нагрів від вогню (0..1) за <paramref name="dt"/> с.</summary>
        public void TickHeat(float exposure, float dt)
        {
            if (!IsServer) return;
            bool inFire = exposure >= 1f;
            // Поки горить — костюм не відновлюється (наче стоїть у вогні).
            float fireDamage = _suit.Step(_burning.Value ? 1f : exposure, dt,
                _config.SuitDrainRate, _config.SuitRecoverRate, _config.FireDamagePerSecond);
            float damage = _burning.Value ? BurnRules.Damage(inFire, fireDamage, _config.BurnDamagePerSecond, dt) : fireDamage;
            // Вогонь почав віднімати здоров'я — гравець займається.
            if (!_burning.Value && inFire && fireDamage > 0f) Ignite();
            if (damage > 0f) ApplyDamage(damage);
            if (Mathf.Abs(_protection.Value - _suit.Protection) > 0.004f) _protection.Value = _suit.Protection;
            if (Mathf.Abs(_heat.Value - exposure) > 0.02f || (exposure == 0f && _heat.Value != 0f)) _heat.Value = exposure;
        }

        /// <summary>[Server] Гравець займається.</summary>
        public void Ignite()
        {
            if (!IsServer || _burning.Value || IsDown || InGrace || Immortal) return;
            _burning.Value = true;
            Debug.Log($"[Health] Player {OwnerClientId} is on fire");
        }

        /// <summary>[Server] Погасити гравця.</summary>
        public void Extinguish(string reason)
        {
            if (!IsServer || !_burning.Value) return;
            _burning.Value = false;
            Debug.Log($"[Health] Player {OwnerClientId} extinguished ({reason})");
        }

        /// <summary>[Server] Товариш підняв збитого.</summary>
        public bool PickUpBy(NetworkObject carrier)
        {
            if (!IsServer || !_machine.PickUp()) return false;
            _carriedBy.Value = new NetworkObjectReference(carrier);
            Publish();
            return true;
        }

        /// <summary>[Server] Товариш поклав збитого.</summary>
        public void PutDown()
        {
            if (!IsServer || !_machine.PutDown()) return;
            _carriedBy.Value = default;
            Publish();
        }

        /// <summary>[Server] Швидка або чекпойнт: повне здоров'я, гравець стоїть у вказаній точці.</summary>
        public void ReviveAt(Vector3 position, float yaw)
        {
            if (!IsServer) return;
            ReviveState();
            ReviveRpc(position, yaw);
            Revived?.Invoke(this, position);
            Debug.Log($"[Health] Player {OwnerClientId} revived at {position}");
        }

        /// <summary>
        /// [Server] Чит HESOYAM: повне здоров'я і костюм, вогонь гасне; хто лежить чи оглушений — встає на місці.
        /// </summary>
        public void CheatRestore()
        {
            if (!IsServer) return;
            if (_condition.Value != PlayerCondition.Normal)
            {
                ReviveAt(transform.position + Vector3.up * 0.3f, transform.eulerAngles.y);
                return;
            }
            Extinguish("cheat");
            _machine.Heal(MaxHealth);
            _suit.Reset();
            _protection.Value = 1f;
            Publish();
        }

        void OnDowned()
        {
            _deaths.Value++;
            Extinguish("down");
            _interactor.ForceDropAll(evenKept: true);
            _carrier.DropCarried();
            Debug.Log($"[Health] Player {OwnerClientId} is down");
        }

        void HandleRoundReset()
        {
            _deaths.Value = 0;
            ReviveState();
        }

        /// <summary>[Server] Щойно підняли — не ранять і не підпалюють (щоб не лягти знову посеред вогню).</summary>
        public bool InGrace => Time.time < _graceUntil;

        void ReviveState()
        {
            _machine.Revive();
            _graceUntil = Time.time + (_config != null ? _config.ReviveGraceSeconds : 0f);
            _suit.Reset();
            _protection.Value = 1f;
            _heat.Value = 0f;
            _burning.Value = false;
            _carriedBy.Value = default;
            Publish();
        }

        void Publish()
        {
            _health.Value = _machine.Health;
            _condition.Value = _machine.Condition;
        }

        // RPC може прийти раніше за зміну стану (тіло ще в ragdoll) — PlayerController сам відкладе телепорт.
        [Rpc(SendTo.Owner)]
        void ReviveRpc(Vector3 position, float yaw) => _controller.TeleportLocal(position, yaw);

        // ================= Усі машини =================

        void HandleConditionChanged(PlayerCondition previous, PlayerCondition current) => ApplyBodyMode(current);

        void ApplyBodyMode(PlayerCondition condition)
        {
            var mode = condition switch
            {
                PlayerCondition.Knocked or PlayerCondition.Downed => BodyMode.Ragdoll,
                PlayerCondition.Carried => BodyMode.Attached,
                _ => BodyMode.Walking,
            };
            _physicsBody.SetMode(mode);
        }

        // ---------- IInteractable (товариш піднімає збитого) ----------

        public string Prompt => "Pick up teammate";
        public bool CanInteract => _condition.Value == PlayerCondition.Downed;

        public void Interact(InteractionContext context)
        {
            if (!IsServer || context.ClientId == OwnerClientId) return;
            if (!NetworkManager.ConnectedClients.TryGetValue(context.ClientId, out var client) || client.PlayerObject == null) return;
            var carrier = client.PlayerObject.GetComponent<PlayerCarrier>();
            if (carrier != null) carrier.TryCarry(this);
        }

        // ---------- IMovementModifier ----------

        public float SpeedMultiplier => _condition.Value == PlayerCondition.Stunned ? _config.StunSpeedMultiplier : 1f;
        public bool CanSprint => _condition.Value != PlayerCondition.Stunned;

        // ---------- ILocalPlayerStatus ----------

        public float Health01 => _config != null ? Mathf.Clamp01(_health.Value / _config.MaxHealth) : 0f;
        public float Protection01 => _protection.Value;
        public float Heat01 => _burning.Value ? 1f : _heat.Value;
        public bool Burning => _burning.Value;

        public string Message => _condition.Value switch
        {
            PlayerCondition.Downed => "You're down! Wait for a teammate to carry you to the ambulance",
            PlayerCondition.Carried => "A teammate is carrying you to the ambulance",
            PlayerCondition.Stunned => "Stunned...",
            _ when _burning.Value => "You're on fire! Jump into the pond or the well — or get a teammate to put you out",
            _ => _carrier != null && _carrier.IsCarrying ? "Carry your teammate to the ambulance · Q — Put down" : string.Empty,
        };
    }
}
