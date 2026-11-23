using UnityEngine;
using UnityEngine.UI;

namespace FireDemo.UI
{
    /// <summary>
    /// Лічильник FPS у кутку екрана (dev-інфо). Схований; F3 — показати / сховати. Лише в редакторі й
    /// development-білді; у релізному білді вимикає себе. Локальний, нічого не синхронізує.
    /// </summary>
    public sealed class FpsCounter : MonoBehaviour
    {
        [SerializeField] Text _label;
        [Tooltip("Як часто оновлювати значення, с.")]
        [SerializeField, Min(0.1f)] float _interval = 0.5f;

        FpsMeter _meter;

        void Awake()
        {
            if (!Debug.isDebugBuild)
            {
                gameObject.SetActive(false);
                return;
            }
            _meter = new FpsMeter(_interval);
            _label.text = "FPS --";
            _label.enabled = false;
        }

        void Update()
        {
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard != null && keyboard.f3Key.wasPressedThisFrame) _label.enabled = !_label.enabled;
            if (_meter.Tick(Time.unscaledDeltaTime))
                _label.text = $"FPS {_meter.Fps:0}  max {_meter.WorstFrameMs:0} ms";
        }
    }
}
