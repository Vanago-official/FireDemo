using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Player
{
    /// <summary>
    /// Відчуття гравця, що бачить лише він сам (тремтіння камери). Сервер шле подію власнику
    /// (<see cref="Shake"/>), локальні системи власника викликають <see cref="LocalShake"/> / <see cref="LocalHold"/> напряму.
    /// </summary>
    public sealed class PlayerFeedback : NetworkBehaviour
    {
        [SerializeField] PlayerCamera _camera;

        /// <summary>[Server] Трусонути камеру гравця: разовий поштовх (<paramref name="seconds"/> = 0) або тремтіння на час.</summary>
        public void Shake(float trauma, float frequency, float seconds = 0f)
        {
            if (!IsServer || !IsSpawned) return;
            ShakeRpc(trauma, frequency, seconds);
        }

        [Rpc(SendTo.Owner)]
        void ShakeRpc(float trauma, float frequency, float seconds)
        {
            if (seconds > 0f) LocalHold(trauma, frequency, seconds);
            else LocalShake(trauma, frequency);
        }

        /// <summary>[Owner] Разовий поштовх камери.</summary>
        public void LocalShake(float trauma, float frequency)
        {
            if (IsOwner && _camera != null) _camera.Shake?.Add(trauma, frequency);
        }

        /// <summary>[Owner] Тремтіння, що тримається <paramref name="seconds"/> с.</summary>
        public void LocalHold(float trauma, float frequency, float seconds)
        {
            if (IsOwner && _camera != null) _camera.Shake?.Hold(trauma, frequency, seconds);
        }
    }
}
