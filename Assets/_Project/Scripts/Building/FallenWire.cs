using System.Collections.Generic;
using FireDemo.Core;
using FireDemo.Electric;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Building
{
    /// <summary>
    /// Обірваний дріт, що лежить на підлозі (пролом фасаду, провулок). Під струмом, поки його щиток живий
    /// (порожній щиток — живий завжди): іскрить і гуде, а для <see cref="ElectricSystem"/> — джерело струму
    /// в кількох точках уздовж дроту: вода, що його торкається, б'є струмом, вогонь поруч — електричний.
    /// Статичний: мережевий стан не потрібен (живлення читається зі щитка на кожній машині).
    /// </summary>
    public sealed class FallenWire : NetworkBehaviour, IElectricSource
    {
        [Tooltip("Щиток, від якого живиться дріт. Порожньо — живий завжди (опора в провулку).")]
        [SerializeField] ElectricPanel _panel;
        [Tooltip("Точки дроту на підлозі (світові позиції).")]
        [SerializeField] Vector3[] _points = new Vector3[0];
        [Tooltip("Додаткові точки джерела (напр. центр вогню, крізь який іде дріт).")]
        [SerializeField] Vector3[] _extraPoints = new Vector3[0];
        [Tooltip("Крок точок-джерел уздовж дроту, м.")]
        [SerializeField, Min(0.2f)] float _sourceStep = 0.8f;
        [Tooltip("Іскри на оголених кінцях (локально).")]
        [SerializeField] ParticleSystem[] _sparks = new ParticleSystem[0];

        bool _shownLive;
        bool _shownOnce;
        ISoundLoop _hum;

        public bool IsLive => _panel == null || _panel.IsPowered;

        /// <summary>
        /// Дроти на 2-му поверсі б'ють струмом лише через воду; вогонь поруч лишається звичайним — інакше гравці
        /// вирішать, що його треба гасити піском. Дріт у провулку (без щитка будинку) робить вогонь синім.
        /// </summary>
        public bool ElectrifiesFire => _panel == null;

        public void CollectPoints(List<Vector3> points)
        {
            for (int i = 0; i < _points.Length; i++)
            {
                points.Add(_points[i]);
                if (i + 1 >= _points.Length) break;
                var a = _points[i];
                var b = _points[i + 1];
                int steps = Mathf.FloorToInt(Vector3.Distance(a, b) / _sourceStep);
                for (int s = 1; s < steps; s++) points.Add(Vector3.Lerp(a, b, s / (float)steps));
            }
            points.AddRange(_extraPoints);
        }

        public override void OnNetworkDespawn()
        {
            _hum?.Release();
            _hum = null;
        }

        void LateUpdate()
        {
            if (!IsSpawned) return;
            bool live = IsLive;
            if (live != _shownLive || !_shownOnce)
            {
                _shownOnce = true;
                _shownLive = live;
                foreach (var s in _sparks)
                {
                    if (s == null) continue;
                    if (live) s.Play(true);
                    else s.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }
                if (!live) this.PlaySound(SoundId.Zap, transform.position, 0.6f, 0.7f);
            }
            if (_hum == null && live) _hum = this.Sounds().StartLoopOrNull(SoundId.ElectricHumLoop, transform);
            if (_hum != null) _hum.Volume = live ? 1f : 0f;
        }
    }
}
