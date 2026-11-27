using UnityEngine;

namespace FireDemo.Core
{
    /// <summary>
    /// Зміщення FOV камери дельтою (як <c>BlastAftermath</c>): кілька систем можуть зсувати FOV одночасно,
    /// і кожна прибирає рівно своє. Базовий FOV — той, що без нашого зсуву (налаштування гравця тощо).
    /// </summary>
    public sealed class CameraFovOffset
    {
        Camera _camera;
        float _applied;

        /// <summary>Поточний зсув, градуси.</summary>
        public float Applied => _applied;

        /// <summary>FOV камери без нашого зсуву.</summary>
        public float BaseOf(Camera camera) => camera.fieldOfView - (camera == _camera ? _applied : 0f);

        /// <summary>Зсунути FOV на <paramref name="offset"/> від базового.</summary>
        public void Set(Camera camera, float offset)
        {
            if (camera != _camera)
            {
                Clear();
                _camera = camera;
            }
            if (_camera == null) return;
            _camera.fieldOfView += offset - _applied;
            _applied = offset;
        }

        /// <summary>Поставити FOV рівно <paramref name="fov"/> (через зсув).</summary>
        public void SetAbsolute(Camera camera, float fov) => Set(camera, fov - BaseOf(camera));

        /// <summary>Прибрати наш зсув.</summary>
        public void Clear()
        {
            if (_camera != null) _camera.fieldOfView -= _applied;
            _camera = null;
            _applied = 0f;
        }
    }
}
