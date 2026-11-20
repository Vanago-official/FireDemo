using System.Collections.Generic;
using FireDemo.Player;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Interaction
{
    /// <summary>
    /// Гравець штовхає тілом те, у що вбіг: ящики, уламки, предмети, двері, інших гравців.
    /// Рух owner-authoritative, тому зіткнення бачить лише власник (<c>OnControllerColliderHit</c>) —
    /// він шле серверу намір, а сервер перевіряє відстань і штовхає. На префабі гравця.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerShove : NetworkBehaviour
    {
        [SerializeField] InteractionConfig _config;
        [SerializeField] PlayerController _controller;

        // [Owner] Коли востаннє штовхали ціль (id NetworkObject) — щоб не слати RPC щокадру.
        readonly Dictionary<ulong, float> _lastSent = new();

        // [Owner] Викликається з CharacterController.Move, тобто лише там, де гравця симулюють.
        void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (!IsSpawned || !IsOwner || _controller == null || _controller.Motor == null) return;
            // Стоїмо згори — не штовхаємо те, на чому стоїмо.
            if (hit.normal.y > 0.7f) return;

            var target = hit.collider.GetComponentInParent<NetworkObject>();
            if (target == null || target == NetworkObject || !target.IsSpawned) return;
            if (_lastSent.TryGetValue(target.NetworkObjectId, out float last) && Time.time - last < _config.ShoveInterval) return;

            var direction = Vector3.ProjectOnPlane(hit.moveDirection, Vector3.up);
            if (direction.sqrMagnitude < 1e-4f) return;
            direction.Normalize();

            var motor = _controller.Motor;
            var momentum = motor.HorizontalVelocity;
            var intent = motor.TargetVelocity;
            if (ShoveRules.ClosingSpeed(momentum, intent, Vector3.zero, direction) < _config.ShoveMinSpeed) return;

            _lastSent[target.NetworkObjectId] = Time.time;
            if (_lastSent.Count > 64) _lastSent.Clear();
            ShoveRpc(target, hit.point, direction, momentum, intent);
        }

        [Rpc(SendTo.Server)]
        void ShoveRpc(NetworkObjectReference targetRef, Vector3 point, Vector3 direction, Vector3 momentum, Vector3 intent)
        {
            if (!IsServer || !targetRef.TryGet(out var target)) return;
            if ((point - transform.position).sqrMagnitude > _config.ShoveReach * _config.ShoveReach) return;
            direction = Vector3.ProjectOnPlane(direction, Vector3.up);
            if (direction.sqrMagnitude < 1e-4f) return;
            direction.Normalize();

            var shoveable = target.GetComponentInChildren<IShoveable>();
            if (shoveable != null)
            {
                float closing = ShoveRules.ClosingSpeed(momentum, intent, Vector3.zero, direction);
                var impulse = ShoveRules.Impulse(shoveable.Mass, closing, direction, _config.ShoveMaxImpulse, _config.ShoveMinSpeed);
                shoveable.Shove(OwnerClientId, impulse, point, momentum);
                return;
            }

            var body = target.GetComponent<Rigidbody>();
            if (body == null || body.isKinematic) return;
            float speed = ShoveRules.ClosingSpeed(momentum, intent, body.linearVelocity, direction);
            var push = ShoveRules.Impulse(body.mass, speed, direction, _config.ShoveMaxImpulse, _config.ShoveMinSpeed);
            if (push == Vector3.zero) return;
            body.AddForceAtPosition(push, point, ForceMode.Impulse);
        }
    }
}
