using UnityEngine;

namespace FireDemo.Interaction
{
    /// <summary>
    /// Вимикач світла. Стан синхронізується, лампи вмикає кожен клієнт локально.
    /// </summary>
    public sealed class LightSwitch : ToggleInteractable
    {
        [SerializeField] Light[] _lights = new Light[0];
        [Tooltip("Клавіша вимикача: нахиляється вгору/вниз.")]
        [SerializeField] Transform _rocker;
        [SerializeField] float _rockerAngle = 15f;

        public override string Prompt => IsOn ? "Turn off light" : "Turn on light";

        protected override void OnStateChanged(bool isOn, bool instant)
        {
            foreach (var l in _lights)
            {
                if (l != null) l.enabled = isOn;
            }
            if (_rocker != null) _rocker.localRotation = Quaternion.Euler(isOn ? -_rockerAngle : _rockerAngle, 0f, 0f);
        }
    }
}
