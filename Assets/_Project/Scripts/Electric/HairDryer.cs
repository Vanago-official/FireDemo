using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Electric
{
    /// <summary>
    /// Фен — фізичний предмет (лежить на ньому разом з <c>PickupItem</c>). Вмикається в розетку
    /// (<see cref="PowerSocket"/>); живий, коли вставлений і щиток розетки зі струмом.
    /// Невставлений — малює шнур, що звисає з вилкою.
    /// </summary>
    public sealed class HairDryer : NetworkBehaviour
    {
        const int CordPoints = 6;

        [Tooltip("Звідки виходить шнур.")]
        [SerializeField] Transform _cordAnchor;
        [Tooltip("Шнур, що звисає, коли фен не в розетці.")]
        [SerializeField] LineRenderer _danglingCord;
        [SerializeField, Min(0.1f)] float _danglingLength = 0.7f;

        readonly NetworkVariable<bool> _plugged = new();
        readonly Vector3[] _points = new Vector3[CordPoints];

        public bool IsPlugged => _plugged.Value;
        public Vector3 CordAnchor => _cordAnchor != null ? _cordAnchor.position : transform.position;

        /// <summary>[Server] Вставили / вилка вискочила.</summary>
        public void SetPlugged(bool value)
        {
            if (IsServer) _plugged.Value = value;
        }

        void LateUpdate()
        {
            if (_danglingCord == null) return;
            bool show = IsSpawned && !_plugged.Value;
            if (_danglingCord.enabled != show) _danglingCord.enabled = show;
            if (!show) return;

            // Вилка звисає трохи позаду й донизу (у світових координатах, щоб не крутилася з феном).
            var a = CordAnchor;
            var b = a - transform.forward * 0.25f + Vector3.down * (_danglingLength * 0.8f);
            CableMath.Fill(a, b, _danglingLength, _points);
            _danglingCord.positionCount = CordPoints;
            _danglingCord.SetPositions(_points);
        }
    }
}
