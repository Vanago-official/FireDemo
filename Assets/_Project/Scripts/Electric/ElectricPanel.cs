using FireDemo.Interaction;
using UnityEngine;

namespace FireDemo.Electric
{
    /// <summary>
    /// Щиток: E — увімкнути/вимкнути живлення. Вимкнений щиток знеструмлює все, що від нього живиться
    /// (розетки з фенами, комп'ютер, дріт, прилади, світло, проводка). Щиток поверху живиться від
    /// головного рубильника (<c>upstream</c>): струм є, лише коли увімкнені обидва.
    /// Стан синхронізує <see cref="ToggleInteractable"/>; індикатор показує, чи є струм.
    /// </summary>
    public sealed class ElectricPanel : ToggleInteractable
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [Tooltip("Важіль: повертається вгору/вниз.")]
        [SerializeField] Transform _lever;
        [SerializeField] float _leverAngle = 35f;
        [Tooltip("Лампочка-індикатор: зелена — є струм, червона — немає.")]
        [SerializeField] Renderer _indicator;
        [Tooltip("Щиток вище за ланцюгом (головний рубильник) або порожньо.")]
        [SerializeField] ElectricPanel _upstream;
        [Tooltip("Підказка: main breaker, panel.")]
        [SerializeField] string _displayName = "power";

        MaterialPropertyBlock _block;
        int _shownPowered = -1;

        /// <summary>Чи є струм за щитком: він увімкнений і все вище за ланцюгом — теж.</summary>
        public bool IsPowered => IsOn && (_upstream == null || _upstream.IsPowered);

        public override string Prompt => IsOn ? $"Turn off {_displayName}" : $"Turn on {_displayName}";

        protected override void OnStateChanged(bool isOn, bool instant)
        {
            if (_lever != null) _lever.localRotation = Quaternion.Euler(isOn ? -_leverAngle : _leverAngle, 0f, 0f);
            UpdateIndicator();
        }

        // Головний рубильник міг змінитися — індикатор стежить за ним.
        void LateUpdate()
        {
            if (IsSpawned) UpdateIndicator();
        }

        void UpdateIndicator()
        {
            if (_indicator == null) return;
            int powered = IsPowered ? 1 : 0;
            if (powered == _shownPowered) return;
            _shownPowered = powered;
            _block ??= new MaterialPropertyBlock();
            _block.SetColor(BaseColorId, powered == 1 ? new Color(0.2f, 1f, 0.3f) : new Color(1f, 0.15f, 0.1f));
            _indicator.SetPropertyBlock(_block);
        }
    }
}
