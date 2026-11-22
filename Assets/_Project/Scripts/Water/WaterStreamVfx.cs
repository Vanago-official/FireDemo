using System.Collections.Generic;
using FireDemo.Core;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Water
{
    /// <summary>
    /// На частинках води (струмінь, бризки, гейзер): краплі б'ються об світ (модуль Collision,
    /// Send Collision Messages), і кожне влучання передається в <see cref="WaterImpactVfx"/> —
    /// бризки, кола, мокрі плями. Суто локально. Систему влучань бере з <c>[Game]</c>
    /// через <see cref="GameContext"/> мережевого об'єкта, на якому висить.
    /// </summary>
    [RequireComponent(typeof(ParticleSystem))]
    public sealed class WaterStreamVfx : MonoBehaviour
    {
        readonly List<ParticleCollisionEvent> _events = new();
        ParticleSystem _particles;
        WaterImpactVfx _impacts;
        Transform _ownerRoot;
        bool _searched;

        void Awake() => _particles = GetComponent<ParticleSystem>();

        void OnParticleCollision(GameObject other)
        {
            var impacts = Impacts();
            if (impacts == null) return;
            int count = _particles.GetCollisionEvents(other, _events);
            for (int i = 0; i < count; i++)
            {
                var e = _events[i];
                var collider = e.colliderComponent as Collider;
                // Свій інструмент (сопло всередині колайдера) не мочимо.
                if (collider != null && _ownerRoot != null && collider.transform.IsChildOf(_ownerRoot)) continue;
                impacts.Impact(e.intersection, e.normal, e.velocity, collider);
            }
        }

        WaterImpactVfx Impacts()
        {
            if (_impacts != null) return _impacts;
            if (_searched && Time.frameCount % 30 != 0) return null;
            _searched = true;
            var owner = GetComponentInParent<NetworkObject>();
            _ownerRoot = owner != null ? owner.transform : null;
            var manager = owner != null ? owner.NetworkManager : null;
            var context = manager != null ? manager.GetComponent<GameContext>() : null;
            var game = context != null ? context.GameState : null;
            _impacts = game != null ? game.GetComponent<WaterImpactVfx>() : null;
            return _impacts;
        }
    }
}
