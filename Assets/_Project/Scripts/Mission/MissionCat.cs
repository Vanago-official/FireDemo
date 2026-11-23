using FireDemo.Core;
using FireDemo.Interaction;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Mission
{
    /// <summary>
    /// Поранений кіт на даху: предмет, який несуть у руках (не в інвентарі). Стан «у руках» — у <see cref="PickupItem"/>;
    /// місія сама стежить, хто його тримає. Тут — лише локальний вигляд: жалібно нявкає й тремтить.
    /// </summary>
    [RequireComponent(typeof(PickupItem))]
    public sealed class MissionCat : NetworkBehaviour
    {
        [SerializeField] MissionConfig _config;
        [Tooltip("Модель (тремтить, поки кота несуть).")]
        [SerializeField] Transform _visual;

        PickupItem _item;
        float _nextMeow;
        Vector3 _visualLocal;

        public PickupItem Item => _item != null ? _item : _item = GetComponent<PickupItem>();

        void Awake()
        {
            _item = GetComponent<PickupItem>();
            if (_visual != null) _visualLocal = _visual.localPosition;
            _nextMeow = Time.time + Random.Range(1f, 3f);
        }

        void Update()
        {
            if (!IsSpawned) return;
            bool held = Item.IsHeld;
            if (_visual != null)
            {
                // Тремтить від болю й страху.
                float shiver = held ? 0.006f : 0.003f;
                _visual.localPosition = _visualLocal + new Vector3(Mathf.Sin(Time.time * 41f), Mathf.Sin(Time.time * 37f + 1f), 0f) * shiver;
            }
            if (Time.time < _nextMeow) return;
            var range = _config != null ? _config.MeowInterval : new Vector2(4f, 9f);
            _nextMeow = Time.time + Random.Range(range.x, range.y) * (held ? 1f : 0.6f);
            this.PlaySound(SoundId.CatMeow, transform.position);
        }
    }
}
