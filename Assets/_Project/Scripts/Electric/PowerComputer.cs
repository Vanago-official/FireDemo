using FireDemo.Interaction;
using UnityEngine;

namespace FireDemo.Electric
{
    /// <summary>
    /// Статичний комп'ютер: E — увімкнути/вимкнути. Увімкнений (і щиток зі струмом) — живе джерело:
    /// вогонь поруч стає електричним.
    /// </summary>
    public sealed class PowerComputer : ToggleInteractable
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [SerializeField] ElectricPanel _panel;
        [Tooltip("Екран: світиться, коли комп'ютер працює.")]
        [SerializeField] Renderer _screen;

        MaterialPropertyBlock _block;
        bool _shownLive;

        public bool IsLive => IsOn && _panel != null && _panel.IsPowered;
        public override string Prompt => IsOn ? "Turn off computer" : "Turn on computer";

        protected override void OnStateChanged(bool isOn, bool instant) => UpdateScreen();

        // Щиток може вимкнутись окремо — стежимо за ним щокадру (дешево).
        void Update()
        {
            if (IsSpawned && _shownLive != IsLive) UpdateScreen();
        }

        void UpdateScreen()
        {
            _shownLive = IsLive;
            if (_screen == null) return;
            _block ??= new MaterialPropertyBlock();
            _block.SetColor(BaseColorId, _shownLive ? new Color(0.35f, 0.75f, 1f) : new Color(0.05f, 0.05f, 0.06f));
            _screen.SetPropertyBlock(_block);
        }
    }
}
