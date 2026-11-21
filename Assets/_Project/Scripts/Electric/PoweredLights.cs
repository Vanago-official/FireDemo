using FireDemo.Interaction;
using UnityEngine;

namespace FireDemo.Electric
{
    /// <summary>
    /// Світло поверху живиться від щитка: без струму гасне, навіть якщо вимикач увімкнений.
    /// Кожна машина рахує сама зі синхронізованих станів щитків і вимикачів.
    /// </summary>
    public sealed class PoweredLights : MonoBehaviour
    {
        [SerializeField] ElectricPanel _panel;
        [SerializeField] Light[] _lights = new Light[0];
        [Tooltip("Вимикач кожної лампи (той самий індекс) або порожньо — світить завжди, поки є струм.")]
        [SerializeField] LightSwitch[] _switches = new LightSwitch[0];

        // Після LightSwitch (він вмикає лампи у своїй події) — струм має останнє слово.
        void LateUpdate()
        {
            bool powered = _panel == null || !_panel.IsSpawned || _panel.IsPowered;
            for (int i = 0; i < _lights.Length; i++)
            {
                var light = _lights[i];
                if (light == null) continue;
                var sw = i < _switches.Length ? _switches[i] : null;
                bool on = powered && (sw == null || !sw.IsSpawned || sw.IsOn);
                if (light.enabled != on) light.enabled = on;
            }
        }
    }
}
