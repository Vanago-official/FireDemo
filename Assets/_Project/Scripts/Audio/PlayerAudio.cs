using FireDemo.Core;
using FireDemo.Health;
using FireDemo.Player;
using FireDemo.Water;
using UnityEngine;

namespace FireDemo.Audio
{
    /// <summary>
    /// Звуки гравця на кожній машині з уже синхронізованого стану: кроки (за зміною позиції, у калюжі — хлюпають),
    /// падіння (нокдаун; у калюжі — мультяшне підсковзування), петля горіння костюма. Лише власнику —
    /// удари тіла об підлогу в нокдауні і серцебиття, коли здоров'я мало.
    /// </summary>
    public sealed class PlayerAudio : MonoBehaviour
    {
        [SerializeField] PlayerHealth _health;
        [SerializeField] PlayerPhysicsBody _physicsBody;
        [Tooltip("Відстань між кроками, м (на бігу кроки частішають самі — більша швидкість).")]
        [SerializeField, Min(0.3f)] float _strideLength = 1.3f;
        [Tooltip("Повільніше за це кроків не чути, м/с.")]
        [SerializeField, Min(0f)] float _minStepSpeed = 0.6f;
        [Tooltip("Вертикальна швидкість, більша за яку — гравець у повітрі (без кроків), м/с.")]
        [SerializeField, Min(0.1f)] float _airborneSpeed = 2f;
        [Tooltip("Серцебиття — коли здоров'я нижче цієї частки (лише власнику).")]
        [SerializeField, Range(0f, 1f)] float _heartbeatHealth = 0.35f;
        [Tooltip("Швидкість удару тіла (нокдаун), за якої звук на повну, м/с.")]
        [SerializeField, Min(0.1f)] float _loudImpactSpeed = 8f;

        ISoundLoop _burning, _heartbeat;
        PuddleSystem _water;
        Vector3 _lastPosition;
        bool _hasLast;
        float _strideProgress;
        PlayerCondition _lastCondition;

        void OnEnable()
        {
            if (_physicsBody != null) _physicsBody.Impacted += HandleImpact;
        }

        void OnDisable()
        {
            if (_physicsBody != null) _physicsBody.Impacted -= HandleImpact;
            _burning?.Release();
            _heartbeat?.Release();
            _burning = _heartbeat = null;
            _hasLast = false;
        }

        ISoundPlayer Sounds => _health != null ? _health.Sounds() : null;

        void LateUpdate()
        {
            if (_health == null || !_health.IsSpawned) return;
            var sounds = Sounds;
            if (sounds == null) return;
            if (_water == null)
            {
                var context = _health.NetworkManager.GetComponent<GameContext>();
                var game = context != null ? context.GameState : null;
                if (game != null) _water = PuddleSystem.Find(game.gameObject, FluidKind.Water);
            }

            Footsteps(sounds);
            ConditionSounds(sounds);
            Loops(sounds);
        }

        void Footsteps(ISoundPlayer sounds)
        {
            var position = transform.position;
            float dt = Time.deltaTime;
            if (!_hasLast || dt <= 0f)
            {
                _lastPosition = position;
                _hasLast = true;
                return;
            }
            var delta = position - _lastPosition;
            _lastPosition = position;

            bool walking = _health.Condition == PlayerCondition.Normal || _health.Condition == PlayerCondition.Stunned;
            if (_physicsBody != null) walking &= _physicsBody.IsWalking;
            float vertical = Mathf.Abs(delta.y) / dt;
            delta.y = 0f;
            float distance = delta.magnitude;
            // Телепорт (спавн, швидка) — не кроки.
            if (!walking || vertical > _airborneSpeed || distance / dt < _minStepSpeed || distance > 2f)
            {
                _strideProgress = Mathf.Min(_strideProgress, 0.5f);
                return;
            }

            _strideProgress += distance / _strideLength;
            if (_strideProgress < 1f) return;
            _strideProgress -= 1f;
            bool wet = _water != null && _water.WaterAt(position);
            float volume = _health.IsOwner ? 0.6f : 1f;
            sounds.Play(wet ? SoundId.FootstepWet : SoundId.Footstep, position, volume);
        }

        void ConditionSounds(ISoundPlayer sounds)
        {
            var condition = _health.Condition;
            if (condition == _lastCondition) return;
            bool fell = _lastCondition is PlayerCondition.Normal or PlayerCondition.Stunned &&
                        condition is PlayerCondition.Knocked or PlayerCondition.Downed;
            _lastCondition = condition;
            if (!fell) return;
            var position = transform.position + Vector3.up;
            bool inWater = _water != null && _water.WaterAt(transform.position);
            sounds.Play(inWater ? SoundId.Slip : SoundId.Knockdown, position);
        }

        void Loops(ISoundPlayer sounds)
        {
            bool burning = _health.IsBurning;
            if (_burning == null && burning) _burning = sounds.StartLoop(SoundId.PlayerBurningLoop, transform);
            if (_burning != null) _burning.Volume = burning ? 1f : 0f;

            if (!_health.IsOwner) return;
            float health = _health.Health01;
            bool weak = health < _heartbeatHealth && _health.Condition != PlayerCondition.Downed;
            if (_heartbeat == null && weak) _heartbeat = sounds.StartLoop(SoundId.HeartbeatLoop, transform);
            if (_heartbeat == null) return;
            float danger = Mathf.InverseLerp(_heartbeatHealth, 0f, health);
            _heartbeat.Volume = weak ? Mathf.Lerp(0.4f, 1f, danger) : 0f;
            _heartbeat.Pitch = Mathf.Lerp(1f, 1.5f, danger);
        }

        // [Owner] Тіло в нокдауні вдарилось.
        void HandleImpact(float speed)
        {
            Sounds?.Play(SoundId.BodyThud, transform.position, Mathf.Clamp01(speed / _loudImpactSpeed));
        }
    }
}
