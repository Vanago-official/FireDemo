using FireDemo.Core;
using FireDemo.Interaction;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Audio
{
    /// <summary>
    /// Стук предмета, що вдарився (впав, кинутий, збитий). Фізику рахує сервер, а клієнти бачать лише рух,
    /// тож кожна машина сама ловить різке гальмування за зміною позиції — без мережевих подій.
    /// Компонент — на корені фізичного (мережевого) предмета. Тікає через <see cref="GameTicker"/>: предмет, що
    /// лежить, перевіряє позицію лише раз на <see cref="IdleCheckFrames"/> кадрів.
    /// </summary>
    public sealed class ImpactAudio : NetworkBehaviour, ILateTickable
    {
        /// <summary>Кадрів без руху, після яких предмет вважається спокійним.</summary>
        const int StillFrames = 10;
        /// <summary>Спокійний предмет перевіряє, чи зрушив, раз на стільки кадрів.</summary>
        const int IdleCheckFrames = 8;

        [Tooltip("Металевий предмет (балон, сокира): дзенькає замість глухого стуку.")]
        [SerializeField] bool _metal;
        [Tooltip("Свій звук удару (None — стук або дзенькіт за _metal). Напр. уламки бетону.")]
        [SerializeField] SoundId _sound = SoundId.None;
        [Tooltip("Слабше гальмування не звучить, м/с.")]
        [SerializeField, Min(0.1f)] float _minImpactSpeed = 2.2f;
        [Tooltip("Гальмування, за якого звук на повну, м/с.")]
        [SerializeField, Min(0.2f)] float _loudImpactSpeed = 9f;
        [Tooltip("Швидше за це — телепорт (повернення на точку спавну), не удар, м/с.")]
        [SerializeField, Min(1f)] float _teleportSpeed = 40f;

        PickupItem _pickup;
        GameTicker _ticker;
        Vector3 _lastPosition, _lastVelocity;
        int _frames, _still;

        void Awake() => _pickup = GetComponent<PickupItem>();

        public override void OnNetworkSpawn()
        {
            _ticker = this.Ticker();
            if (isActiveAndEnabled) Register();
        }

        public override void OnNetworkDespawn() => _ticker?.Remove(this);

        void OnEnable()
        {
            if (IsSpawned) Register();
        }

        void OnDisable() => _ticker?.Remove(this);

        void Register()
        {
            _frames = 0;
            _still = 0;
            _ticker?.Add(this);
        }

        public void LateTick(float dt)
        {
            // Лежить: раз на кілька кадрів — чи не зрушив (зі своїм зсувом, щоб предмети не перевіряли в один кадр).
            if (_still >= StillFrames && (Time.frameCount + (int)NetworkObjectId) % IdleCheckFrames != 0) return;
            var position = transform.position;
            if (dt <= 0f) return;
            if (_still >= StillFrames)
            {
                if ((position - _lastPosition).sqrMagnitude < 1e-8f) return;
                // Зрушив — швидкість знову невідома, рахуємо з нуля.
                _still = 0;
                _frames = 0;
                _lastPosition = position;
                return;
            }
            _still = (position - _lastPosition).sqrMagnitude < 1e-8f ? _still + 1 : 0;
            var velocity = (position - _lastPosition) / dt;
            _lastPosition = position;
            var previous = _lastVelocity;
            _lastVelocity = velocity;
            // Перші кадри після появи — швидкість ще не відома.
            if (++_frames < 3) return;
            // У руках предмет рухає гравець — це не удари.
            if (_pickup != null && _pickup.IsHeld)
            {
                _frames = 0;
                return;
            }
            if (velocity.magnitude > _teleportSpeed || previous.magnitude > _teleportSpeed) return;

            // Удар — швидкість різко впала (а не зросла, як від поштовху).
            float drop = previous.magnitude - velocity.magnitude;
            float change = (velocity - previous).magnitude;
            if (drop < _minImpactSpeed * 0.5f || change < _minImpactSpeed) return;

            var sounds = this.Sounds();
            if (sounds == null) return;
            float volume = Mathf.InverseLerp(_minImpactSpeed * 0.5f, _loudImpactSpeed, change);
            var id = _sound != SoundId.None ? _sound : _metal ? SoundId.PropImpactMetal : SoundId.PropImpact;
            sounds.Play(id, position, Mathf.Lerp(0.25f, 1f, volume),
                _metal ? 1f : Random.Range(0.9f, 1.15f));
        }
    }
}
