using FireDemo.Core;
using FireDemo.Interaction;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Audio
{
    /// <summary>
    /// Стук предмета, що вдарився (впав, кинутий, збитий). Фізику рахує сервер, а клієнти бачать лише рух,
    /// тож кожна машина сама ловить різке гальмування за зміною позиції — без мережевих подій.
    /// Компонент — на корені фізичного предмета.
    /// </summary>
    public sealed class ImpactAudio : MonoBehaviour
    {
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

        NetworkBehaviour _owner;
        PickupItem _pickup;
        Vector3 _lastPosition, _lastVelocity;
        int _frames;

        void Awake()
        {
            _owner = GetComponent<NetworkBehaviour>();
            _pickup = GetComponent<PickupItem>();
        }

        void OnEnable() => _frames = 0;

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            var position = transform.position;
            if (dt <= 0f) return;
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

            var sounds = _owner != null ? _owner.Sounds() : null;
            if (sounds == null) return;
            float volume = Mathf.InverseLerp(_minImpactSpeed * 0.5f, _loudImpactSpeed, change);
            var id = _sound != SoundId.None ? _sound : _metal ? SoundId.PropImpactMetal : SoundId.PropImpact;
            sounds.Play(id, position, Mathf.Lerp(0.25f, 1f, volume),
                _metal ? 1f : Random.Range(0.9f, 1.15f));
        }
    }
}
