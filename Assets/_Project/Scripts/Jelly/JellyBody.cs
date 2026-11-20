using System.Collections.Generic;
using FireDemo.Interaction;
using UnityEngine;

namespace FireDemo.Jelly
{
    /// <summary>
    /// Желе: різка зміна швидкості (удар, приземлення, поштовх) стискає меші вздовж удару, і вони пружно
    /// розгойдуються. Рахується локально на кожній машині з руху самого об'єкта — нічого не синхронізується.
    /// Трансформи й колайдери не чіпаємо (фізика та інші системи бачать незмінні розміри): поки желе
    /// труситься, оригінальні рендерери приховано (<c>forceRenderingOff</c>), а їхні меші малюються
    /// з матрицею деформації через <see cref="Graphics.RenderMesh"/>. Стан рендерера (увімкнено, матеріали,
    /// колір, тіні) копіюється щокадру, тож <c>Breakable</c>, колір гравця тощо працюють як раніше.
    /// </summary>
    [DefaultExecutionOrder(10000)] // Після всіх, хто рухає й анімує меші в LateUpdate.
    public sealed class JellyBody : MonoBehaviour
    {
        [SerializeField] JellyConfig _config;
        [Tooltip("Які меші трусити. Порожньо — усі MeshRenderer у дочірніх (крім тих, що під іншим JellyBody).")]
        [SerializeField] MeshRenderer[] _renderers = new MeshRenderer[0];
        [Tooltip("Множник сили желе для цього об'єкта.")]
        [SerializeField, Min(0f)] float _amount = 1f;

        struct Part
        {
            public MeshRenderer Renderer;
            public MeshFilter Filter;
        }

        readonly List<Part> _parts = new();
        readonly List<Material> _materials = new();
        MaterialPropertyBlock _block;
        Rigidbody _body;
        PickupItem _pickup;

        Sym3 _deform, _rate;
        ImpactDetector _detector;
        Vector3 _lastCenter, _velocity;
        bool _hasLast, _drawing;

        void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _pickup = GetComponent<PickupItem>();
            _block = new MaterialPropertyBlock();

            var source = _renderers != null && _renderers.Length > 0 ? _renderers : GetComponentsInChildren<MeshRenderer>(true);
            foreach (var r in source)
            {
                if (r == null) continue;
                // Меш під іншим JellyBody трусить той.
                if (_renderers.Length == 0 && r.GetComponentInParent<JellyBody>(true) != this) continue;
                var filter = r.GetComponent<MeshFilter>();
                if (filter != null) _parts.Add(new Part { Renderer = r, Filter = filter });
            }
        }

        void OnDisable()
        {
            StopDrawing();
            _hasLast = false;
            _deform = _rate = default;
        }

        void LateUpdate()
        {
            if (_config == null || _parts.Count == 0) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            var center = Center();
            if (!_hasLast)
            {
                _hasLast = true;
                _lastCenter = center;
                _velocity = Vector3.zero;
                _detector.Reset(Vector3.zero);
                return;
            }

            var displacement = center - _lastCenter;
            _lastCenter = center;
            if (JellyRules.IsTeleport(displacement, dt, _config.TeleportSpeed))
            {
                _velocity = Vector3.zero;
                _detector.Reset(Vector3.zero);
            }
            else
            {
                var raw = displacement / dt;
                float smooth = _config.VelocitySmoothing > 0f ? 1f - Mathf.Exp(-dt / _config.VelocitySmoothing) : 1f;
                _velocity = Vector3.Lerp(_velocity, raw, smooth);
                if (_detector.Step(_velocity, dt, _config.FollowSeconds, _config.Threshold, out var delta))
                {
                    float scale = _amount * (_pickup != null && _pickup.IsHeld ? _config.HeldScale : 1f);
                    float kick = JellyRules.KickRate(delta.magnitude, _config.Threshold, _config.Sensitivity * scale,
                        _config.MaxDeform, _config.Stiffness);
                    JellyRules.Kick(ref _rate, delta, kick);
                }
            }

            JellyRules.Step(ref _deform, ref _rate, _config.Stiffness, _config.Damping, dt);
            _deform = JellyRules.Clamp(_deform, _config.MaxDeform);

            if (JellyRules.IsAtRest(_deform, _rate, _config.RestEpsilon))
            {
                _deform = _rate = default;
                StopDrawing();
                return;
            }

            Draw(JellyRules.DeformMatrix(_deform, center));
        }

        Vector3 Center()
        {
            if (_body != null) return _body.worldCenterOfMass;
            var first = _parts[0].Renderer;
            return first != null ? first.bounds.center : transform.position;
        }

        void Draw(Matrix4x4 deform)
        {
            _drawing = true;
            foreach (var part in _parts)
            {
                var r = part.Renderer;
                if (r == null) continue;
                r.forceRenderingOff = true;
                var mesh = part.Filter != null ? part.Filter.sharedMesh : null;
                if (mesh == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;

                r.GetSharedMaterials(_materials);
                r.GetPropertyBlock(_block);
                var matrix = deform * r.localToWorldMatrix;
                int count = Mathf.Min(_materials.Count, mesh.subMeshCount);
                for (int i = 0; i < count; i++)
                {
                    if (_materials[i] == null) continue;
                    var rp = new RenderParams(_materials[i])
                    {
                        layer = r.gameObject.layer,
                        shadowCastingMode = r.shadowCastingMode,
                        receiveShadows = r.receiveShadows,
                        renderingLayerMask = r.renderingLayerMask,
                        matProps = _block.isEmpty ? null : _block,
                    };
                    Graphics.RenderMesh(rp, mesh, i, matrix);
                }
            }
        }

        void StopDrawing()
        {
            if (!_drawing) return;
            _drawing = false;
            foreach (var part in _parts)
            {
                if (part.Renderer != null) part.Renderer.forceRenderingOff = false;
            }
        }
    }
}
