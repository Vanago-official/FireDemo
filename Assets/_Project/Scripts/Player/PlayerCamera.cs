using FireDemo.Core;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Player
{
    /// <summary>
    /// Локальний гравець забирає камеру сцени собі в голову, а при despawn повертає її.
    /// Також керує курсором (Esc — меню). Працює лише на власнику, нічого не синхронізує.
    /// </summary>
    public sealed class PlayerCamera : NetworkBehaviour
    {
        [SerializeField] PlayerController _controller;
        [SerializeField] PlayerInputReader _input;

        [SerializeField] PlayerMovementConfig _config;

        Camera _camera;
        GameContext _context;
        CameraSpring _spring;
        CameraShake _shake;
        PlayerPhysicsBody _physicsBody;
        // Камера в нокдауні: згладжений поворот і плавне повернення після підйому.
        Quaternion _smoothRotation = Quaternion.identity;
        Quaternion _returnOffset = Quaternion.identity;
        bool _wasDown;

        /// <summary>[Owner] Тремтіння камери (null до спавну власника).</summary>
        public CameraShake Shake => _shake;
        Transform _originalParent;
        Vector3 _originalPosition;
        Quaternion _originalRotation;

        public override void OnNetworkSpawn()
        {
            if (!IsOwner) return;

            var context = NetworkManager.GetComponent<GameContext>();
            if (context == null || context.MainCamera == null)
            {
                Debug.LogError("[Player] GameContext with MainCamera not found on NetworkManager");
                return;
            }

            _context = context;
            _camera = context.MainCamera;
            var t = _camera.transform;
            _originalParent = t.parent;
            _originalPosition = t.position;
            _originalRotation = t.rotation;
            t.SetParent(_controller.Head, false);
            t.localPosition = Vector3.zero;
            t.localRotation = Quaternion.identity;
            _spring = _config != null ? new CameraSpring(_config) : null;
            _shake = _config != null ? new CameraShake(_config, OwnerClientId) : null;
            _physicsBody = _controller.GetComponent<PlayerPhysicsBody>();
            if (_physicsBody != null) _physicsBody.Impacted += HandleBodyImpact;

            CursorLock.Lock();
        }

        public override void OnNetworkDespawn() => ReleaseCamera();

        public override void OnDestroy()
        {
            // Страховка: якщо despawn не прийшов, не знищуємо камеру сцени разом із гравцем.
            ReleaseCamera();
            base.OnDestroy();
        }

        void Update()
        {
            if (!IsSpawned || !IsOwner || _camera == null) return;
            if (_input.PausePressed) CursorLock.Toggle();
        }

        // Після руху контролера: пружинна камера (нахил, присідання при приземленні, похитування), тремтіння,
        // а в нокдауні — камера наздоганяє тіло, що кувиркається, згладжено.
        void LateUpdate()
        {
            if (!IsSpawned || !IsOwner || _camera == null || _spring == null) return;
            // Камеру веде катсцена; вибух трусить голову, поки дивимося своїми очима.
            var cinematic = _context != null ? _context.Cinematic : null;
            if (cinematic != null)
            {
                if (cinematic.OwnsCamera) return;
                if (cinematic.CameraShake > 0f) _shake.Hold(cinematic.CameraShake, 14f, 0.1f);
            }
            var t = _camera.transform;
            var head = _controller.Head;
            float dt = Time.deltaTime;
            float follow = 1f - Mathf.Exp(-_config.RagdollCameraFollow * dt);
            _shake.Step(dt);
            var shakeRotation = Quaternion.Euler(_shake.Angles);
            var motor = _controller.Motor;

            if (motor == null || !_controller.IsWalking)
            {
                _spring.Reset();
                if (!_wasDown)
                {
                    _wasDown = true;
                    _smoothRotation = t.rotation;
                }
                _smoothRotation = Quaternion.Slerp(_smoothRotation, head.rotation, follow);
                t.localPosition = _shake.Offset;
                t.rotation = _smoothRotation * shakeRotation;
                return;
            }

            if (_wasDown)
            {
                // Встали: камера доїжджає з того, куди дивилась у нокдауні, у звичайне положення.
                _wasDown = false;
                _returnOffset = Quaternion.Inverse(head.rotation) * _smoothRotation;
            }
            _returnOffset = Quaternion.Slerp(_returnOffset, Quaternion.identity, follow);

            var local = _controller.transform.InverseTransformDirection(motor.HorizontalVelocity);
            _spring.Step(local, motor.Skid, motor.LandingSpeed, _controller.IsGrounded, dt);
            t.localPosition = _spring.Offset + _shake.Offset;
            t.localRotation = _returnOffset * Quaternion.Euler(0f, 0f, _spring.Roll) * shakeRotation;
        }

        // Тіло в нокдауні вдарилось — трусимо пропорційно силі удару.
        void HandleBodyImpact(float speed)
        {
            if (_shake != null && _config != null) _shake.Add(speed * _config.RagdollImpactShake, 12f);
        }

        void ReleaseCamera()
        {
            if (_physicsBody != null) _physicsBody.Impacted -= HandleBodyImpact;
            if (_camera == null) return;
            var t = _camera.transform;
            t.SetParent(_originalParent, false);
            t.SetPositionAndRotation(_originalPosition, _originalRotation);
            _camera = null;
            CursorLock.Unlock();
        }
    }
}
