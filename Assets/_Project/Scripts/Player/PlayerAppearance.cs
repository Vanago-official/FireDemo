using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;
using FireDemo.Core;

namespace FireDemo.Player
{
    /// <summary>
    /// Проста модель гравця: колір тіла за <c>OwnerClientId</c> (рахується локально на кожній
    /// машині однаково, тому не синхронізується). Власник свою модель не бачить —
    /// лише тінь, щоб капсула й козирок не заважали камері; у катсценах (камера не в голові) — бачить.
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

        GameContext _context;
        bool _shownToOwner;

        public override void OnNetworkSpawn()
        {
            _context = NetworkManager != null ? NetworkManager.GetComponent<GameContext>() : null;
            if (_colors.Length > 0)
            {
                var block = new MaterialPropertyBlock();
                block.SetColor(BaseColorId, _colors[(int)(OwnerClientId % (ulong)_colors.Length)]);
                foreach (var r in _coloredRenderers) r.SetPropertyBlock(block);
            }

            if (IsOwner)
            {
                SetShownToOwner(false);
            }
        }

        // Локально: камеру веде катсцена — власник бачить себе в кадрі.
        void LateUpdate()
        {
            if (!IsSpawned || !IsOwner) return;
            var cinematic = _context != null ? _context.Cinematic : null;
            bool show = cinematic != null && cinematic.OwnsCamera;
            if (show != _shownToOwner) SetShownToOwner(show);
        }

        void SetShownToOwner(bool show)
        {
            _shownToOwner = show;
            foreach (var r in _hiddenForOwner)
                if (r != null) r.shadowCastingMode = show ? ShadowCastingMode.On : ShadowCastingMode.ShadowsOnly;
        }
    }
}
