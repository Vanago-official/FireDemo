using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Interaction
{
    /// <summary>
    /// Двері, вікно, дверцята шафки: стулка обертається навколо шарніра.
    /// Двері (pushAway) відчиняються від гравця — у той бік, куди він дивиться.
    /// Стан і напрямок синхронізуються; анімацію рахує кожен клієнт локально.
    /// </summary>
    public sealed class Openable : ToggleInteractable
    {
        [SerializeField] OpenableConfig _config;
        [Tooltip("Шарнір: його локальний поворот анімується. Стулка — дочірній об'єкт.")]
        [SerializeField] Transform _hinge;
        [Tooltip("Кут відчинення, градуси. Без pushAway знак задає напрямок.")]
        [SerializeField] float _openAngle = 95f;
        [Tooltip("Відчиняти від гравця (двері). Інакше — завжди в один бік (вікна, шафки).")]
        [SerializeField] bool _pushAway;
        [Tooltip("Назва для підказки: door, window, cabinet.")]
        [SerializeField] string _displayName = "door";

        readonly NetworkVariable<sbyte> _direction = new(1);

        Quaternion _closedRotation;
        float _angle;

        public override string Prompt => (IsOn ? "Close " : "Open ") + _displayName;

        float TargetAngle => _pushAway
            ? OpenableMotion.TargetAngle(IsOn, Mathf.Abs(_openAngle) * _direction.Value)
            : OpenableMotion.TargetAngle(IsOn, _openAngle);

        void Awake() => _closedRotation = _hinge.localRotation;

        protected override void OnBeforeToggle(InteractionContext context, bool willBeOn)
        {
            // Напрямок вибираємо лише при відчиненні; зачиняються двері туди ж, звідки відчинились.
            if (!_pushAway || !willBeOn) return;
            float userLocalZ = transform.InverseTransformPoint(context.EyePosition).z;
            _direction.Value = (sbyte)OpenableMotion.PushAwayDirection(userLocalZ);
        }

        protected override void OnStateChanged(bool isOn, bool instant)
        {
            if (instant) Apply(TargetAngle);
        }

        void Update()
        {
            // Ціль рахуємо щокадру зі стану і напрямку: порядок їх оновлення по мережі не важливий.
            float target = TargetAngle;
            if (Mathf.Approximately(_angle, target)) return;
            Apply(OpenableMotion.Step(_angle, target, _config.OpenSpeed, Time.deltaTime));
        }

        void Apply(float angle)
        {
            _angle = angle;
            _hinge.localRotation = _closedRotation * Quaternion.AngleAxis(angle, Vector3.up);
        }
    }
}
