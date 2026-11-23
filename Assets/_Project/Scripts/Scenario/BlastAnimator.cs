using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FireDemo.Scenario
{
    /// <summary>
    /// Локальна анімація вибуху за <see cref="BlastSequence"/>: мультяшний гриб з пом'ятих клубів з контуром (ядро,
    /// спідниця по землі, ніжка, кільце-шапка; вторинні вибухи з сусідніх вікон), гострі язики полум'я, палаючі уламки
    /// з димними хвостами, темна хмара диму, що розвіюється, і кільце ударної хвилі по землі. Вік вибуху — з <see cref="ScenarioBeats.BlastAge"/>, тож у повторі катсцени все
    /// сповільнене. Нічого не синхронізує. Меші й об'єкти створює сам у Awake (дочірні до себе).
    /// Рамка — точка вибуху (z — назовні від стіни).
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class BlastAnimator : MonoBehaviour
    {
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        const int LumpVariants = 4, SpikeVariants = 3, RingSegments = 48;

        [SerializeField] ScenarioDirector _director;
        [Tooltip("Вибух ведуть ззовні через Drive (напр. ракети спуску) — без режисера вступу, без кільця й вторинних вибухів.")]
        [SerializeField] bool _external;
        [Tooltip("Налаштування вибуху для зовнішнього режиму (у вступі — з режисера).")]
        [SerializeField] ScenarioConfig _config;
        [Tooltip("Масштаб вибуху в зовнішньому режимі.")]
        [SerializeField, Min(0.05f)] float _scale = 1f;
        [Tooltip("Непрозорий unlit-матеріал клубів (колір задається з коду).")]
        [SerializeField] Material _puffMaterial;
        [Tooltip("Матеріал контуру (unlit, рендер задніх граней).")]
        [SerializeField] Material _outlineMaterial;
        [Tooltip("Матеріал кільця ударної хвилі.")]
        [SerializeField] Material _ringMaterial;
        [Tooltip("Матеріал частинок диму (хвости палаючих уламків).")]
        [SerializeField] Material _smokeMaterial;

        enum Kind { Puff, Cap, Spike, Ember }

        sealed class View
        {
            public Kind Kind;
            public int Index;
            public int Blast; // −1 — основний, інакше індекс у SecondaryBlasts
            public Transform Body, Outline;
            public MeshRenderer BodyRenderer, OutlineRenderer;
            public ParticleSystem Trail;
            public bool Visible = true;
        }

        readonly List<View> _views = new();
        readonly List<Mesh> _meshes = new();
        Mesh[] _lumps, _spikes;
        MaterialPropertyBlock _block;
        Transform _ring;
        MeshRenderer _ringRenderer;
        Mesh _ringMesh;
        Vector3[] _ringVertices;
        bool _visible = true;

        void Awake()
        {
            _block = new MaterialPropertyBlock();
            BuildMeshes();
            var config = _external ? _config : _director != null ? _director.Config : null;
            int secondary = !_external && config != null && config.SecondaryBlasts != null ? config.SecondaryBlasts.Length : 0;
            for (int i = 0; i < BlastSequence.PuffCount; i++) _views.Add(Create(Kind.Puff, i, -1));
            for (int s = 0; s < secondary; s++)
                for (int i = 0; i < BlastSequence.SecondaryPuffCount; i++) _views.Add(Create(Kind.Puff, i, s));
            for (int i = 0; i < BlastSequence.CapCount; i++) _views.Add(Create(Kind.Cap, i, -1));
            for (int i = 0; i < BlastSequence.SpikeCount; i++) _views.Add(Create(Kind.Spike, i, -1));
            for (int i = 0; i < BlastSequence.EmberCount; i++) _views.Add(Create(Kind.Ember, i, -1));
            CreateRing();
            SetVisible(false);
        }

        void OnDestroy()
        {
            foreach (var mesh in _meshes) Destroy(mesh);
        }

        void BuildMeshes()
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            _lumps = new Mesh[LumpVariants];
            for (int i = 0; i < LumpVariants; i++)
            {
                BlastShapes.Lumpy(1000 + i * 37, 9, 0.55f, vertices, triangles);
                _lumps[i] = MakeMesh($"BlastLump_{i}", vertices, triangles);
            }
            _spikes = new Mesh[SpikeVariants];
            for (int i = 0; i < SpikeVariants; i++)
            {
                BlastShapes.Spike(2000 + i * 53, 7, 0.55f, vertices, triangles);
                _spikes[i] = MakeMesh($"BlastSpike_{i}", vertices, triangles);
            }
        }

        Mesh MakeMesh(string name, List<Vector3> vertices, List<int> triangles)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            _meshes.Add(mesh);
            return mesh;
        }

        View Create(Kind kind, int index, int blast)
        {
            var view = new View { Kind = kind, Index = index, Blast = blast };
            var mesh = kind == Kind.Spike ? _spikes[index % SpikeVariants] : _lumps[(index + blast + 2) % LumpVariants];
            view.Body = Part($"{kind}_{blast}_{index}", mesh, _puffMaterial, transform, out view.BodyRenderer);
            view.Outline = Part("Outline", mesh, _outlineMaterial, view.Body, out view.OutlineRenderer);
            if (kind == Kind.Ember) view.Trail = CreateTrail(view.Body);
            return view;
        }

        static Transform Part(string name, Mesh mesh, Material material, Transform parent, out MeshRenderer renderer)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return go.transform;
        }

        // Димний хвіст: частинки за відстанню у світових координатах.
        ParticleSystem CreateTrail(Transform parent)
        {
            var go = new GameObject("SmokeTrail");
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Shape;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0f, 0.3f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.12f, 0.1f, 0.1f, 0.85f), new Color(0.25f, 0.22f, 0.2f, 0.7f));
            main.gravityModifier = -0.05f;
            main.maxParticles = 60;
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.rateOverDistance = 2.5f;
            var shape = ps.shape;
            shape.enabled = false;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 2.2f));
            var color = ps.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            color.color = gradient;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = _smokeMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return ps;
        }

        void CreateRing()
        {
            _ringMesh = new Mesh { name = "Shockwave" };
            _meshes.Add(_ringMesh);
            _ringVertices = new Vector3[RingSegments * 2];
            var triangles = new int[RingSegments * 12];
            for (int i = 0; i < RingSegments; i++)
            {
                int a = i * 2, b = ((i + 1) % RingSegments) * 2;
                int t = i * 12;
                // Дві сторони — кільце видно і зсередини будинку, і з вулиці.
                triangles[t] = a; triangles[t + 1] = b; triangles[t + 2] = a + 1;
                triangles[t + 3] = a + 1; triangles[t + 4] = b; triangles[t + 5] = b + 1;
                triangles[t + 6] = a; triangles[t + 7] = a + 1; triangles[t + 8] = b;
                triangles[t + 9] = a + 1; triangles[t + 10] = b + 1; triangles[t + 11] = b;
            }
            UpdateRing(1f, 0.2f);
            _ringMesh.triangles = triangles;
            _ringMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2.2f);
            _ring = Part("Shockwave", _ringMesh, _ringMaterial, transform, out _ringRenderer);
        }

        // Кільце радіуса 1 у площині xy з шириною width (частка радіуса).
        void UpdateRing(float outer, float width)
        {
            float inner = Mathf.Max(0f, outer - width);
            for (int i = 0; i < RingSegments; i++)
            {
                float a = i * Mathf.PI * 2f / RingSegments;
                var d = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                _ringVertices[i * 2] = d * outer;
                _ringVertices[i * 2 + 1] = d * inner;
            }
            _ringMesh.vertices = _ringVertices;
        }

        /// <summary>Тривалість, після якої вибух уже не видно, с.</summary>
        public static float MaxAge(ScenarioConfig config) =>
            Mathf.Max(config.FireballLifetime * 1.5f + 1f, config.CapDelay + config.CapLifetime + 1.5f);

        /// <summary>
        /// Зовнішній режим: вибух у точці <paramref name="position"/> (z рамки — назовні від стіни) віком
        /// <paramref name="age"/> с (від'ємний чи завеликий — сховати).
        /// </summary>
        public void Drive(Vector3 position, Quaternion rotation, float age)
        {
            if (!_external || _config == null) return;
            bool show = age >= 0f && age < MaxAge(_config);
            SetVisible(show);
            if (!show) return;
            transform.SetPositionAndRotation(position, rotation);
            transform.localScale = Vector3.one * _scale;
            foreach (var view in _views) UpdateView(view, age, _config);
            if (_ringRenderer.enabled) _ringRenderer.enabled = false;
        }

        void Update()
        {
            if (_external) return;
            if (_director == null || _director.Config == null || _director.ExplosionPoint == null) return;
            var config = _director.Config;
            float age = ScenarioBeats.BlastAge(_director.Frame, config, out _);
            bool show = age >= 0f && age < MaxAge(config);
            SetVisible(show);
            if (!show) return;

            var point = _director.ExplosionPoint;
            transform.SetPositionAndRotation(point.position, point.rotation);
            foreach (var view in _views) UpdateView(view, age, config);

            bool ring = BlastSequence.Shockwave(age, config, out float radius, out float thickness);
            if (_ringRenderer.enabled != ring) _ringRenderer.enabled = ring;
            if (ring)
            {
                // Кільце пилу по землі (площина кільця xy → горизонталь).
                _ring.localPosition = new Vector3(0f, -BlastSequence.ImpactHeight + 0.15f, config.MushroomOutset);
                _ring.localRotation = Quaternion.Euler(90f, 0f, 0f);
                _ring.localScale = Vector3.one * radius;
                UpdateRing(1f, 0.04f + 0.22f * thickness);
            }
        }

        void UpdateView(View view, float age, ScenarioConfig config)
        {
            bool on;
            Color color;
            switch (view.Kind)
            {
                case Kind.Spike:
                {
                    on = BlastSequence.Spike(view.Index, age, config, out var spike);
                    if (!SetOn(view, on)) return;
                    view.Body.localPosition = Vector3.zero;
                    view.Body.localRotation = Quaternion.LookRotation(spike.Direction, Vector3.up);
                    view.Body.localScale = new Vector3(spike.Width, spike.Width, spike.Length);
                    color = config.FireballColor.Evaluate(spike.Cool);
                    break;
                }
                case Kind.Ember:
                {
                    on = BlastSequence.Ember(view.Index, age, config, out var offset, out float size);
                    // Поза — до ввімкнення хвоста, щоб він не протягнувся від старого місця.
                    if (on)
                    {
                        view.Body.localPosition = offset;
                        view.Body.localRotation = Quaternion.Euler(age * 300f + view.Index * 40f, age * 170f, 0f);
                        view.Body.localScale = Vector3.one * size;
                    }
                    if (!SetOn(view, on)) return;
                    color = config.FireballColor.Evaluate(0.25f + 0.1f * Mathf.Sin(age * 30f + view.Index));
                    break;
                }
                default:
                {
                    BlastPuff puff;
                    var origin = Vector3.zero;
                    if (view.Kind == Kind.Cap) on = BlastSequence.Cap(view.Index, age, config, out puff);
                    else if (view.Blast < 0) on = BlastSequence.Puff(view.Index, age, 1f, config, out puff);
                    else
                    {
                        var s = config.SecondaryBlasts[view.Blast];
                        origin = new Vector3(s.x, 0f, 0f);
                        on = BlastSequence.Puff(view.Index, age - s.y, s.z, config, out puff);
                    }
                    if (!SetOn(view, on)) return;
                    view.Body.localPosition = origin + puff.Offset;
                    view.Body.localRotation = puff.Rotation;
                    view.Body.localScale = puff.Stretch * puff.Size;
                    // Хмара — темний дим; клуби гриба: вогонь → дим, а остиглі — тягнуться до кольору хмари.
                    color = view.Kind == Kind.Cap ? config.CapColor
                        : Color.Lerp(config.FireballColor.Evaluate(puff.Cool), config.CapColor, Mathf.InverseLerp(0.85f, 1f, puff.Cool) * 0.6f);
                    break;
                }
            }
            // Контур — однакової товщини на нерівномірному масштабі не буде, але для мультяшності досить.
            view.Outline.localScale = Vector3.one * (1f + config.FireballOutlineWidth);
            _block.SetColor(BaseColor, color);
            view.BodyRenderer.SetPropertyBlock(_block);
            _block.SetColor(BaseColor, config.FireballOutline);
            view.OutlineRenderer.SetPropertyBlock(_block);
        }

        // Вмикає/вимикає вигляд (і хвіст уламка). true — видно, треба оновити позу.
        static bool SetOn(View view, bool on)
        {
            if (view.Visible == on) return on;
            view.Visible = on;
            view.BodyRenderer.enabled = on;
            view.OutlineRenderer.enabled = on;
            if (view.Trail != null)
            {
                if (on) view.Trail.Play(true);
                else view.Trail.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
            return on;
        }

        void SetVisible(bool value)
        {
            if (_visible == value) return;
            _visible = value;
            // Показ вмикає кожен вигляд окремо (UpdateView); тут — лише сховати все.
            if (value) return;
            foreach (var view in _views)
            {
                SetOn(view, false);
                // Між вибухами (повтор) — хвости з нуля.
                if (view.Trail != null) view.Trail.Clear(true);
            }
            if (_ringRenderer != null) _ringRenderer.enabled = false;
        }
    }
}
