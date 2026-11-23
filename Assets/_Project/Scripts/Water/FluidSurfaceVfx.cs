using System.Collections.Generic;
using FireDemo.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace FireDemo.Water
{
    /// <summary>
    /// Локальний вигляд рідини (нічого не синхронізує; бере частинки з <see cref="PuddleSystem"/> — на сервері
    /// з симуляції, на клієнті зі згладжених мережевих позицій). Щокадру будує одну поверхню води
    /// (<see cref="FluidSurfaceMesh"/>) з двома матеріалами: мокра підлога (FluidWet) і вода (FluidWater).
    /// Частинки в польоті — окремі краплі. Над наелектризованою водою — іскри.
    /// Лежить на <c>[Game]</c> поряд із <see cref="PuddleSystem"/>.
    /// </summary>
    public sealed class FluidSurfaceVfx : MonoBehaviour
    {
        static readonly int ThresholdId = Shader.PropertyToID("_Threshold");

        [SerializeField] PuddleSystem _puddles;
        [SerializeField] WaterVfxConfig _config;
        [Tooltip("Мокра підлога (FireDemo/FluidWet).")]
        [SerializeField] Material _wetMaterial;
        [Tooltip("Вода (FireDemo/FluidWater).")]
        [SerializeField] Material _waterMaterial;
        [Tooltip("Краплі в польоті: частинки без емісії, позиції ставляться щокадру.")]
        [SerializeField] ParticleSystem _dropletsPrefab;
        [Tooltip("Іскри над наелектризованою водою.")]
        [SerializeField] ParticleSystem _sparksPrefab;

        FluidSurfaceMesh _surface;
        Mesh _mesh;
        MeshRenderer _renderer;
        ParticleSystem _droplets;
        ParticleSystem.Particle[] _dropletBuffer = new ParticleSystem.Particle[256];
        ParticleSystem[] _sparks = new ParticleSystem[0];
        readonly List<Vector3> _sparkPoints = new();
        float _sinceSurface = float.MaxValue;

        void Start()
        {
            _surface = new FluidSurfaceMesh(new FluidSurfaceMesh.Settings
            {
                Spacing = _config.SurfaceSpacing,
                Radius = _config.SurfaceRadius,
                RestThickness = _config.SurfaceRestThickness,
                Threshold = _config.SurfaceThreshold,
                LevelHeight = _config.SurfaceLevelHeight,
                TrailSeconds = _config.WetTrailSeconds,
                Bulge = _config.SurfaceBulge,
                Lift = 0.008f,
            });

            var go = new GameObject("FluidSurface");
            go.transform.SetParent(transform, false);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            _mesh = new Mesh { name = "FluidSurface", indexFormat = IndexFormat.UInt32 };
            _mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = go.AddComponent<MeshRenderer>();
            _renderer.sharedMaterials = new[] { _wetMaterial, _waterMaterial };
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.lightProbeUsage = LightProbeUsage.Off;
            _renderer.sortingOrder = WaterSorting.Order;
            _renderer.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
            var block = new MaterialPropertyBlock();
            block.SetFloat(ThresholdId, _config.SurfaceThreshold);
            _renderer.SetPropertyBlock(block);

            if (_dropletsPrefab != null)
            {
                _droplets = Instantiate(_dropletsPrefab, transform);
                _droplets.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                WaterSorting.Apply(_droplets);
                _droplets.Play();
            }
            if (_sparksPrefab != null)
            {
                _sparks = new ParticleSystem[_config.MaxElectricSparks];
                for (int i = 0; i < _sparks.Length; i++)
                {
                    _sparks[i] = Instantiate(_sparksPrefab, transform);
                    _sparks[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                }
            }
        }

        void OnEnable() => GameEvents.RoundReset += ClearTrail;

        void OnDisable() => GameEvents.RoundReset -= ClearTrail;

        void ClearTrail()
        {
            _surface?.ClearTrail();
            _sinceSurface = float.MaxValue;
        }

        void LateUpdate()
        {
            if (_surface == null) return;
            int count = _puddles != null ? _puddles.ParticleCount : 0;

            // Поверхня — з фіксованою частотою (краї калюж рухаються повільно); краплі — щокадру.
            _sinceSurface += Time.deltaTime;
            bool rebuild = _sinceSurface >= 1f / _config.SurfaceRate;
            if (rebuild)
            {
                _surface.Begin();
                _sparkPoints.Clear();
            }
            int airborne = 0;
            for (int i = 0; i < count; i++)
            {
                var p = _puddles.ParticlePosition(i);
                if (_puddles.ParticleAirborne(i))
                {
                    AddDroplet(airborne++, p, _puddles.ParticleVolume(i));
                    continue;
                }
                if (!rebuild) continue;
                bool electrified = _puddles.ParticleElectrified(i);
                _surface.Splat(p, _puddles.ParticleVolume(i), electrified);
                if (electrified) TryAddSpark(p);
            }
            if (rebuild)
            {
                // Перший кадр: _sinceSurface ще «нескінченний» — слід не висихає миттєво.
                _surface.Build(Mathf.Min(_sinceSurface, 0.5f));
                _sinceSurface = 0f;
                UploadMesh();
                UpdateSparks();
            }

            if (_droplets != null) _droplets.SetParticles(_dropletBuffer, airborne);
        }

        void UploadMesh()
        {
            _mesh.Clear();
            if (_surface.Triangles.Count == 0) return;
            _mesh.SetVertices(_surface.Vertices);
            _mesh.SetNormals(_surface.Normals);
            _mesh.SetUVs(0, _surface.Uv0);
            _mesh.SetUVs(1, _surface.Uv1);
            _mesh.SetTriangles(_surface.Triangles, 0, false);
            _mesh.RecalculateBounds();
        }

        // Крапля в польоті: розмір — з об'єму, швидкість (для витягнутих частинок) — з руху між кадрами.
        void AddDroplet(int index, Vector3 position, float volume)
        {
            if (index >= _dropletBuffer.Length) System.Array.Resize(ref _dropletBuffer, _dropletBuffer.Length * 2);
            float size = Mathf.Clamp(_config.DropletSize * Mathf.Pow(volume / 0.04f, 1f / 3f),
                _config.DropletSize * 0.5f, _config.DropletMaxSize);
            _dropletBuffer[index] = new ParticleSystem.Particle
            {
                position = position,
                velocity = Vector3.zero,
                startSize = size,
                startColor = Color.white,
                remainingLifetime = 1f,
                startLifetime = 1f,
            };
        }

        void TryAddSpark(Vector3 point)
        {
            if (_sparkPoints.Count >= _sparks.Length) return;
            foreach (var other in _sparkPoints)
            {
                if ((other - point).sqrMagnitude < 1.5f * 1.5f) return;
            }
            _sparkPoints.Add(point);
        }

        void UpdateSparks()
        {
            for (int i = 0; i < _sparks.Length; i++)
            {
                var sparks = _sparks[i];
                if (i < _sparkPoints.Count)
                {
                    sparks.transform.position = _sparkPoints[i] + Vector3.up * 0.05f;
                    if (!sparks.isPlaying) sparks.Play(true);
                }
                else if (sparks.isPlaying)
                {
                    sparks.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }
            }
        }

        void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
        }
    }
}
