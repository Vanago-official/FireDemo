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
        CameraSpring _spring;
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

            _camera = context.MainCamera;
            var t = _camera.transform;
            _originalParent = t.parent;
            _originalPosition = t.position;
            _originalRotation = t.rotation;
            t.SetParent(_controller.Head, false);
            t.localPosition = Vector3.zero;
            t.localRotation = Quaternion.identity;
            _spring = _config != null ? new CameraSpring(_config) : null;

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

        // Після руху контролера: пружинна камера (нахил, присідання при приземленні, похитування).
        void LateUpdate()
        {
            if (!IsSpawned || !IsOwner || _camera == null || _spring == null) return;
            var t = _camera.transform;
            var motor = _controller.Motor;
            if (motor == null || !_controller.IsWalking)
            {
                _spring.Reset();
            }
            else
            {
                var local = _controller.transform.InverseTransformDirection(motor.HorizontalVelocity);
                _spring.Step(local, motor.Skid, motor.LandingSpeed, _controller.IsGrounded, Time.deltaTime);
            }
            t.localPosition = _spring.Offset;
            t.localRotation = Quaternion.Euler(0f, 0f, _spring.Roll);
        }

        void ReleaseCamera()
        {
            if (_camera == null) return;
            var t = _camera.transform;
            t.SetParent(_originalParent, false);
            t.SetPositionAndRotation(_originalPosition, _originalRotation);
            _camera = null;
            CursorLock.Unlock();
        }
    }
}
