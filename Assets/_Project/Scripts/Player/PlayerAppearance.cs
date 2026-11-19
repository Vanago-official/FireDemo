using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;

namespace FireDemo.Player
{
    /// <summary>
    /// Проста модель гравця: колір тіла за <c>OwnerClientId</c> (рахується локально на кожній
    /// машині однаково, тому не синхронізується). Власник свою модель не бачить —
    /// лише тінь, щоб капсула й козирок не заважали камері.
    /// </summary>
    public sealed class PlayerAppearance : NetworkBehaviour
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [Tooltip("Рендерери, які фарбуються в колір гравця.")]
        [SerializeField] Renderer[] _coloredRenderers = new Renderer[0];
        [Tooltip("Рендерери, які власник не бачить (тіло, козирок).")]
        [SerializeField] Renderer[] _hiddenForOwner = new Renderer[0];
        [Tooltip("Колір тіла для кожного гравця (по колу за OwnerClientId).")]
        [SerializeField] Color[] _colors =
        {
            new Color(0.9f, 0.25f, 0.2f),
            new Color(0.2f, 0.5f, 0.95f),
            new Color(0.95f, 0.8f, 0.2f),
            new Color(0.3f, 0.8f, 0.35f),
        };

        public override void OnNetworkSpawn()
        {
            if (_colors.Length > 0)
            {
                var block = new MaterialPropertyBlock();
                block.SetColor(BaseColorId, _colors[(int)(OwnerClientId % (ulong)_colors.Length)]);
                foreach (var r in _coloredRenderers) r.SetPropertyBlock(block);
            }

            if (IsOwner)
            {
                foreach (var r in _hiddenForOwner) r.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            }
        }
    }
}
