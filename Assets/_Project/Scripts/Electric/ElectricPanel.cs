using FireDemo.Interaction;
using UnityEngine;

namespace FireDemo.Electric
{
    /// <summary>
    /// Щиток: E — увімкнути/вимкнути живлення. Вимкнений щиток знеструмлює все, що від нього живиться
    /// (розетки з фенами, комп'ютер, дріт). Стан синхронізує <see cref="ToggleInteractable"/>.
    /// </summary>
    public sealed class ElectricPanel : ToggleInteractable
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [Tooltip("Важіль: повертається вгору/вниз.")]
        [SerializeField] Transform _lever;
        [SerializeField] float _leverAngle = 35f;
        [Tooltip("Лампочка-індикатор: зелена — є струм, червона — немає.")]
        [SerializeField] Renderer _indicator;

        MaterialPropertyBlock _block;

        public override string Prompt => IsOn ? "Turn off power" : "Turn on power";

        protected override void OnStateChanged(bool isOn, bool instant)
        {
            if (_lever != null) _lever.localRotation = Quaternion.Euler(isOn ? -_leverAngle : _leverAngle, 0f, 0f);
            if (_indicator != null)
            {
                _block ??= new MaterialPropertyBlock();
                _block.SetColor(BaseColorId, isOn ? new Color(0.2f, 1f, 0.3f) : new Color(1f, 0.15f, 0.1f));
                _indicator.SetPropertyBlock(_block);
            }
        }
    }
}
