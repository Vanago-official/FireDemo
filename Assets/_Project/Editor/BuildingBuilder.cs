using System.Collections.Generic;
using FireDemo.Axe;
using FireDemo.Building;
using FireDemo.Electric;
using FireDemo.Extinguish;
using FireDemo.Fire;
using FireDemo.Hose;
using FireDemo.Interaction;
using FireDemo.Mission;
using FireDemo.Water;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Механіки поверхів у рівні (за якорями <c>Level/Anchors/…</c>, які кладе білдер будинку):
    /// важіль Ansul і спринклери (2-й поверх), обірвані дроти під струмом, щиток будинку, синій вогонь з дротом,
    /// пісок і відро з виділенням та знаками (провулок), обвал стелі із завалом і кооп-балкою (3-й),
    /// дірка з дошками, кооп-балка й замкнені двері (4-й), замкнені двері кімнат (5-й), аптечки, катсцени.
    /// Немає якоря — попередження в Console, механіка пропускається.
    /// </summary>
    public static class BuildingBuilder
    {
        const string Root = "Assets/_Project";
        const string ConfigPath = Root + "/Settings/BuildingConfig.asset";
        const string InteractionConfigPath = Root + "/Settings/InteractionConfig.asset";
        const string WorldPrefabFolder = Root + "/Prefabs/Props/World";
        const string GroupName = "Building";
        /// <summary>Наш щиток будинку в провулку (якщо не знайшли готовий головний рубильник біля якоря).</summary>
        const string AlleyBreakerPath = GroupName + "/AlleyBreaker";
        const string MainBreakerPath = "Electric/MainBreaker";
        const string PlankKey = "Plank", MedkitKey = "Medkit";

        static BuildingConfig _config;
        static LevelBuildContext _ctx;
        static Material _wood, _darkWood, _red, _metal, _rubber, _sand, _signYellow, _signDark, _white, _ghost, _brass, _door;

        public static BuildingConfig LoadOrCreateConfig()
        {
            var config = AssetDatabase.LoadAssetAtPath<BuildingConfig>(ConfigPath);
            if (config != null) return config;
            config = ScriptableObject.CreateInstance<BuildingConfig>();
            AssetDatabase.CreateAsset(config, ConfigPath);
            return config;
        }

        // ================= Рівень =================

        [LevelBuildStep(300)]
        static void BuildLevel(LevelBuildContext ctx)
        {
            _ctx = ctx;
            _config = LoadOrCreateConfig();
            InitMaterials();
            var group = ctx.Group(GroupName);

            BuildAnsul(group);
            var buildingPanel = BuildAlleyPanel(group);
            BuildFloor2Wires(group, buildingPanel);
            BuildAlley(group);
            BuildCollapse(group);
            BuildPlanks(group);
            BuildLockedDoors(group);
            BuildMedkits();
            _ctx = null;
        }

        static Transform Anchor(string path, bool warn = true)
        {
            var t = _ctx.Anchor("Anchors/" + path);
            if (t == null && warn) Debug.LogWarning($"[Building] Anchor Anchors/{path} not found — skipped");
            return t;
        }

        /// <summary>Висота підлоги поверху, на якому точка.</summary>
        static float FloorBaseAt(float y)
        {
            float h = _ctx.Config.FloorHeight;
            return Mathf.Floor((y + 0.5f) / h) * h;
        }

        // ---------- Поверх 2: Ansul і спринклери ----------

        static void BuildAnsul(Transform group)
        {
            var anchor = Anchor("F2/Ansul");
            if (anchor == null) return;
            float floorY = FloorBaseAt(anchor.position.y);
            var forward = Flat(anchor.forward);
            var position = new Vector3(anchor.position.x, Mathf.Max(anchor.position.y, floorY + 1.3f), anchor.position.z);

            var root = new GameObject("AnsulLever");
            root.transform.SetParent(group, false);
            root.transform.SetPositionAndRotation(position, Quaternion.LookRotation(forward, Vector3.up));
            root.AddComponent<NetworkObject>();

            BoxAt(root.transform, "Cabinet", new Vector3(0f, 0f, 0.08f), new Vector3(0.55f, 0.8f, 0.16f), _red, true);
            BoxAt(root.transform, "Label", new Vector3(0f, 0.28f, 0.165f), new Vector3(0.4f, 0.12f, 0.01f), _white, false);
            var pivot = new GameObject("Handle").transform;
            pivot.SetParent(root.transform, false);
            pivot.localPosition = new Vector3(0f, -0.05f, 0.2f);
            BoxAt(pivot, "Grip", new Vector3(0f, 0.18f, 0f), new Vector3(0.06f, 0.36f, 0.06f), _metal, false);
            BoxAt(pivot, "Knob", new Vector3(0f, 0.37f, 0f), new Vector3(0.12f, 0.08f, 0.1f), _signYellow, false);
            // Труба від шафки до стелі — видно, що це система.
            float pipeTop = floorY + _ctx.Config.FloorHeight - _ctx.Config.SlabThickness;
            BoxAt(root.transform, "Pipe", new Vector3(0.2f, (pipeTop - position.y) * 0.5f + 0.2f, 0.06f),
                new Vector3(0.06f, pipeTop - position.y - 0.4f, 0.06f), _red, false);

            var markerGo = new GameObject("AttentionMarker");
            markerGo.transform.SetParent(root.transform, false);
            markerGo.transform.position = new Vector3(position.x, floorY + 0.02f, position.z) + forward * 0.6f;
            var marker = markerGo.AddComponent<AttentionMarker>();
            marker.Color = new Color(1f, 0.3f, 0.08f);
            marker.RingRadius = 1.1f;

            // Спринклери: сітка головок під стелею над зоною поверху.
            var min = Anchor("F2/Sprinklers/Min");
            var max = Anchor("F2/Sprinklers/Max");
            var heads = new List<Transform>();
            var drops = new List<ParticleSystem>();
            if (min != null && max != null)
            {
                var lo = Vector3.Min(min.position, max.position);
                var hi = Vector3.Max(min.position, max.position);
                float ceiling = hi.y - lo.y > 1.5f ? hi.y - 0.15f : floorY + _ctx.Config.FloorHeight - _ctx.Config.SlabThickness - 0.15f;
                var headsGroup = new GameObject("Sprinklers").transform;
                headsGroup.SetParent(root.transform, true);
                const int nx = 3, nz = 3;
                for (int i = 0; i < nx; i++)
                for (int k = 0; k < nz; k++)
                {
                    var p = new Vector3(Mathf.Lerp(lo.x, hi.x, (i + 0.5f) / nx), ceiling, Mathf.Lerp(lo.z, hi.z, (k + 0.5f) / nz));
                    var head = new GameObject($"Head_{i}_{k}").transform;
                    head.SetParent(headsGroup, true);
                    head.position = p;
                    BoxAt(head, "Body", Vector3.zero, new Vector3(0.08f, 0.12f, 0.08f), _brass, false);
                    BoxAt(head, "Deflector", new Vector3(0f, -0.07f, 0f), new Vector3(0.16f, 0.015f, 0.16f), _brass, false);
                    heads.Add(head);
                    drops.Add(SprinklerDrops(head));
                }
            }
            else Debug.LogWarning("[Building] Anchors/F2/Sprinklers/Min|Max not found — Ansul without sprinklers");

            var lever = root.AddComponent<AnsulLever>();
            Set(lever, so =>
            {
                so.FindProperty("_config").objectReferenceValue = _config;
                so.FindProperty("_floor").intValue = 2;
                so.FindProperty("_cutsceneId").stringValue = "ansul_f2";
                so.FindProperty("_handle").objectReferenceValue = pivot;
                so.FindProperty("_marker").objectReferenceValue = marker;
                SetArray(so.FindProperty("_heads"), heads);
                SetArray(so.FindProperty("_drops"), drops);
                so.FindProperty("_areaMin").objectReferenceValue = min;
                so.FindProperty("_areaMax").objectReferenceValue = max;
            });

            // Катсцена: важіль крупно → огляд залу, спринклери заливають вогонь.
            if (min != null && max != null)
            {
                var lo = Vector3.Min(min.position, max.position);
                var hi = Vector3.Max(min.position, max.position);
                float camY = floorY + _ctx.Config.FloorHeight - 0.8f;
                var center = new Vector3((lo.x + hi.x) * 0.5f, floorY + 0.8f, (lo.z + hi.z) * 0.5f);
                Cutscene("ansul_f2", new[] { 2.2f, 3.8f }, 0.15f,
                    (position + forward * 2.2f + Vector3.up * 0.3f, position + forward * 1.3f + Vector3.up * 0.1f, position),
                    (new Vector3(lo.x + 1f, camY, lo.z + 1f), new Vector3(lo.x + 1.5f, camY - 0.3f, hi.z - 1.5f), center));
            }
        }

        static ParticleSystem SprinklerDrops(Transform head)
        {
            var go = new GameObject("Drops");
            go.transform.SetParent(head, false);
            go.transform.localPosition = new Vector3(0f, -0.08f, 0f);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2f, 4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.06f);
            main.startColor = new Color(0.7f, 0.85f, 1f, 0.8f);
            main.gravityModifier = 1f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 90;
            var emission = ps.emission;
            emission.rateOverTime = 70f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 55f;
            shape.radius = 0.05f;
            shape.rotation = new Vector3(90f, 0f, 0f); // конус дивиться вниз
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.05f;
            renderer.lengthScale = 1.5f;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            var spray = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/VFX/SprayWater.prefab");
            var sprayRenderer = spray != null ? spray.GetComponentInChildren<ParticleSystemRenderer>() : null;
            if (sprayRenderer != null) renderer.sharedMaterial = sprayRenderer.sharedMaterial;
            return ps;
        }

        // ---------- Щиток будинку в провулку ----------

        /// <summary>
        /// Щиток, що вимикає струм у будинку. Готовий головний рубильник біля якоря — беремо його;
        /// інакше ставимо свій і робимо його вищим за ланцюгом для головного рубильника.
        /// </summary>
        static ElectricPanel BuildAlleyPanel(Transform group)
        {
            var anchor = Anchor("Alley/Panel");
            var main = _ctx.Root.Find(MainBreakerPath);
            var mainPanel = main != null ? main.GetComponent<ElectricPanel>() : null;
            if (anchor == null) return mainPanel;
            if (mainPanel != null && Vector3.Distance(main.position, anchor.position) < 2f) return mainPanel;

            var normal = Flat(anchor.forward);
            float floorY = FloorBaseAt(anchor.position.y);
            var position = new Vector3(anchor.position.x, Mathf.Max(anchor.position.y, floorY + 1.2f), anchor.position.z);
            var panel = Panel(group, "AlleyBreaker", position, normal, 1.8f, "building power");
            if (mainPanel != null)
            {
                Set(mainPanel, so => so.FindProperty("_upstream").objectReferenceValue = panel);
                Debug.Log("[Building] Main breaker now fed from the alley panel");
            }
            // Табличка «ЩИТОК».
            Label(panel.transform, "ЩИТОК", new Vector3(0f, 0.42f, 0.06f), 0.05f, Color.white, _signDark, new Vector2(0.45f, 0.14f));
            return panel;
        }

        static ElectricPanel Panel(Transform parent, string name, Vector3 position, Vector3 normal, float scale, string displayName)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(position, Quaternion.LookRotation(normal, Vector3.up));
            root.transform.localScale = Vector3.one * scale;
            root.AddComponent<NetworkObject>();
            BoxAt(root.transform, "Box", Vector3.zero, new Vector3(0.4f, 0.5f, 0.1f), _signDark, true);
            var lever = new GameObject("Lever").transform;
            lever.SetParent(root.transform, false);
            lever.localPosition = new Vector3(-0.05f, 0f, 0.06f);
            BoxAt(lever, "Handle", new Vector3(0f, 0.07f, 0.02f), new Vector3(0.05f, 0.15f, 0.04f), _red, false);
            var lamp = BoxAt(root.transform, "Indicator", new Vector3(0.12f, 0.17f, 0.055f), new Vector3(0.06f, 0.06f, 0.02f), _white, false);
            var panel = root.AddComponent<ElectricPanel>();
            Set(panel, so =>
            {
                so.FindProperty("_initialState").boolValue = true;
                so.FindProperty("_lever").objectReferenceValue = lever;
                so.FindProperty("_indicator").objectReferenceValue = lamp.GetComponent<MeshRenderer>();
                so.FindProperty("_upstream").objectReferenceValue = null;
                so.FindProperty("_displayName").stringValue = displayName;
            });
            return panel;
        }

        // ---------- Поверх 2: обірвані дроти ----------

        static void BuildFloor2Wires(Transform group, ElectricPanel panel)
        {
            var wires = new GameObject("F2Wires").transform;
            wires.SetParent(group, false);
            for (int i = 0; i < 8; i++)
            {
                var anchor = Anchor($"F2/Wire_{i}", warn: i == 0);
                if (anchor == null) break;
                var a = anchor.Find("A");
                var b = anchor.Find("B");
                if (a == null || b == null)
                {
                    Debug.LogWarning($"[Building] Anchors/F2/Wire_{i} needs children A and B — skipped");
                    continue;
                }
                Wire(wires, $"Wire_{i}", a.position, b.position, panel, null, i);
            }
        }

        /// <summary>Дріт на підлозі: ламана з кількох відрізків, іскри на кінцях, <see cref="FallenWire"/>.</summary>
        static FallenWire Wire(Transform parent, string name, Vector3 a, Vector3 b, ElectricPanel panel, Vector3[] extra, int seed)
        {
            var random = new System.Random(1000 + seed);
            float floorA = FloorBaseAt(a.y), floorB = FloorBaseAt(b.y);
            a.y = floorA + 0.03f;
            b.y = floorB + 0.03f;
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.position = a;
            root.AddComponent<NetworkObject>();

            const int segments = 5;
            var points = new Vector3[segments + 1];
            var side = Vector3.Cross(Vector3.up, (b - a).normalized);
            for (int s = 0; s <= segments; s++)
            {
                float t = s / (float)segments;
                float wiggle = s == 0 || s == segments ? 0f : ((float)random.NextDouble() - 0.5f) * 0.9f;
                points[s] = Vector3.Lerp(a, b, t) + side * wiggle;
            }
            for (int s = 0; s < segments; s++)
            {
                var p0 = points[s];
                var p1 = points[s + 1];
                var seg = BoxAt(root.transform, $"Segment_{s}", Vector3.zero, new Vector3(0.035f, 0.035f, Vector3.Distance(p0, p1) + 0.03f), _rubber, false);
                seg.transform.SetPositionAndRotation((p0 + p1) * 0.5f, Quaternion.LookRotation(p1 - p0, Vector3.up));
            }
            // Мідні оголені кінці.
            var sparks = new List<ParticleSystem>();
            foreach (var end in new[] { points[0], points[segments] })
            {
                var tip = BoxAt(root.transform, "Tip", Vector3.zero, new Vector3(0.05f, 0.05f, 0.12f), _brass, false);
                tip.transform.position = end;
                var s = Sparks(root.transform, end);
                if (s != null) sparks.Add(s);
            }

            var wire = root.AddComponent<FallenWire>();
            Set(wire, so =>
            {
                so.FindProperty("_panel").objectReferenceValue = panel;
                SetVectors(so.FindProperty("_points"), points);
                SetVectors(so.FindProperty("_extraPoints"), extra ?? new Vector3[0]);
                SetArray(so.FindProperty("_sparks"), sparks);
            });
            return wire;
        }

        static ParticleSystem Sparks(Transform parent, Vector3 position)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<ParticleSystem>(Root + "/VFX/Sparks.prefab");
            if (prefab == null) return null;
            var sparks = (ParticleSystem)PrefabUtility.InstantiatePrefab(prefab, parent);
            sparks.transform.position = position + Vector3.up * 0.05f;
            var shape = sparks.shape;
            shape.radius = 0.12f;
            var emission = sparks.emission;
            emission.rateOverTime = 14f;
            return sparks;
        }

        // ---------- Провулок: синій вогонь, пісок, відро, знаки ----------

        static void BuildAlley(Transform group)
        {
            var alley = new GameObject("Alley").transform;
            alley.SetParent(group, false);

            // Дріт від опори через синій вогонь — живий завжди (щиток будинку його не вимикає).
            var wireAnchor = Anchor("Alley/Wire");
            var fireMin = Anchor("Alley/BlueFire/Min");
            var fireMax = Anchor("Alley/BlueFire/Max");
            Vector3[] extra = null;
            if (fireMin != null && fireMax != null)
            {
                var c = (fireMin.position + fireMax.position) * 0.5f;
                c.y = FloorBaseAt(c.y) + 0.1f;
                extra = new[] { c };
            }
            if (wireAnchor != null)
            {
                var a = wireAnchor.Find("A");
                var b = wireAnchor.Find("B");
                if (a != null && b != null) Wire(alley, "AlleyWire", a.position, b.position, null, extra, 77);
                else Debug.LogWarning("[Building] Anchors/Alley/Wire needs children A and B — skipped");
            }

            // Купка піску.
            var sand = Anchor("Alley/Sand");
            if (sand != null)
            {
                var heap = new GameObject("SandHeap");
                heap.transform.SetParent(alley, false);
                heap.transform.position = new Vector3(sand.position.x, FloorBaseAt(sand.position.y), sand.position.z);
                heap.AddComponent<SandSource>();
                Primitive(heap.transform, PrimitiveType.Sphere, "Heap", new Vector3(0f, 0.05f, 0f), new Vector3(1.3f, 0.55f, 1.1f), _sand, true);
                Primitive(heap.transform, PrimitiveType.Sphere, "Heap2", new Vector3(0.35f, 0.02f, 0.3f), new Vector3(0.7f, 0.35f, 0.6f), _sand, true);
                Label(heap.transform, "ПІСОК", new Vector3(0f, 0.9f, 0f), 0.07f, new Color(0.15f, 0.1f, 0.05f), _signYellow, new Vector2(0.6f, 0.22f));
                Marker(heap.transform, heap.transform.position + Vector3.up * 0.02f, new Color(1f, 0.85f, 0.15f), 1.1f);
            }

            // Відро біля піску: точка спавну + яскраве виділення.
            var bucket = Anchor("Alley/Bucket");
            if (bucket != null)
            {
                var floor = new Vector3(bucket.position.x, FloorBaseAt(bucket.position.y), bucket.position.z);
                PropPoint("Bucket", 5, floor + Vector3.up * 0.3f, bucket.eulerAngles.y);
                var spot = new GameObject("BucketMarker").transform;
                spot.SetParent(alley, false);
                Marker(spot, floor + Vector3.up * 0.02f, new Color(1f, 0.85f, 0.15f), 0.8f);
            }

            // Знаки-стрілки «ПІСОК →» від проходу.
            for (int i = 0; i < 6; i++)
            {
                var sign = Anchor($"Alley/Sign_{i}", warn: i == 0);
                if (sign == null) break;
                Sign(alley, sign, i);
            }
        }

        /// <summary>Стовпчик з табличкою «ПІСОК» і стрілкою вздовж forward якоря (видно з обох боків).</summary>
        static void Sign(Transform parent, Transform anchor, int index)
        {
            var forward = Flat(anchor.forward);
            var right = Vector3.Cross(Vector3.up, forward);
            var root = new GameObject($"SandSign_{index}").transform;
            root.SetParent(parent, false);
            root.position = new Vector3(anchor.position.x, FloorBaseAt(anchor.position.y), anchor.position.z);
            // Площина таблички містить напрям стрілки: нормаль таблички — right якоря.
            root.rotation = Quaternion.LookRotation(right, Vector3.up);
            BoxAt(root, "Post", new Vector3(0f, 0.75f, 0f), new Vector3(0.08f, 1.5f, 0.08f), _metal, true);
            // Куди дивиться стрілка в локальних осях таблички (±x).
            var arrowLocal = root.InverseTransformDirection(forward);
            float sign = arrowLocal.x >= 0f ? 1f : -1f;
            BoxAt(root, "Board", new Vector3(0f, 1.45f, 0f), new Vector3(0.9f, 0.5f, 0.04f), _signYellow, false);
            // Стрілка: древко + два «вуса».
            BoxAt(root, "ArrowShaft", new Vector3(-0.08f * sign, 1.33f, 0f), new Vector3(0.45f, 0.07f, 0.05f), _signDark, false);
            var w1 = BoxAt(root, "ArrowWing1", new Vector3(0.18f * sign, 1.37f, 0f), new Vector3(0.2f, 0.06f, 0.05f), _signDark, false);
            w1.transform.localRotation = Quaternion.Euler(0f, 0f, -40f * sign);
            var w2 = BoxAt(root, "ArrowWing2", new Vector3(0.18f * sign, 1.29f, 0f), new Vector3(0.2f, 0.06f, 0.05f), _signDark, false);
            w2.transform.localRotation = Quaternion.Euler(0f, 0f, 40f * sign);
            // Текст з обох боків.
            Text(root, "ПІСОК", new Vector3(0f, 1.57f, 0.03f), Quaternion.Euler(0f, 180f, 0f), 0.055f, _signDark.color);
            Text(root, "ПІСОК", new Vector3(0f, 1.57f, -0.03f), Quaternion.identity, 0.055f, _signDark.color);
        }

        static void Marker(Transform parent, Vector3 position, Color color, float radius)
        {
            var go = new GameObject("AttentionMarker");
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            var marker = go.AddComponent<AttentionMarker>();
            marker.Color = color;
            marker.RingRadius = radius;
        }

        // ---------- Поверх 3: обвал стелі ----------

        static void BuildCollapse(Transform group)
        {
            var rMin = Anchor("F3/Rubble/Min");
            var rMax = Anchor("F3/Rubble/Max");
            var tMin = Anchor("F3/CollapseTrigger/Min");
            var tMax = Anchor("F3/CollapseTrigger/Max");
            if (rMin == null || rMax == null) return;
            var lo = Vector3.Min(rMin.position, rMax.position);
            var hi = Vector3.Max(rMin.position, rMax.position);
            float floorY = FloorBaseAt(lo.y);
            float ceilingY = floorY + _ctx.Config.FloorHeight - _ctx.Config.SlabThickness - 0.12f;
            var center = new Vector3((lo.x + hi.x) * 0.5f, floorY, (lo.z + hi.z) * 0.5f);
            // Коридор уздовж довшої сторони прорізу; дошки лежать поперек проходу.
            float sizeX = hi.x - lo.x, sizeZ = hi.z - lo.z;
            bool corridorAlongZ = sizeZ >= sizeX * 0.5f;
            var across = corridorAlongZ ? Vector3.right : Vector3.forward;
            var along = corridorAlongZ ? Vector3.forward : Vector3.right;
            float width = corridorAlongZ ? sizeX : sizeZ;
            float length = corridorAlongZ ? sizeZ : sizeX;

            var controllerGo = new GameObject("F3Collapse");
            controllerGo.transform.SetParent(group, false);
            controllerGo.transform.position = center;
            controllerGo.AddComponent<NetworkObject>();
            var blockerGo = new GameObject("Blocker");
            blockerGo.transform.SetParent(controllerGo.transform, false);
            blockerGo.transform.position = center + Vector3.up * 1.4f;
            var blocker = blockerGo.AddComponent<BoxCollider>();
            blocker.size = corridorAlongZ ? new Vector3(width, 2.8f, Mathf.Max(0.6f, length * 0.6f)) : new Vector3(Mathf.Max(0.6f, length * 0.6f), 2.8f, width);
            blocker.enabled = false;

            // Кооп-балка над завалом.
            var beamAnchor = Anchor("F3/Beam", warn: false);
            var beamPos = beamAnchor != null ? beamAnchor.position : center + Vector3.up * 2.3f;
            var beamGo = new GameObject("SaggingBeam");
            beamGo.transform.SetParent(group, false);
            beamGo.transform.position = beamPos;
            beamGo.AddComponent<NetworkObject>();
            var beamVisual = new GameObject("Visual").transform;
            beamVisual.SetParent(beamGo.transform, false);
            var beamBox = BoxAt(beamVisual, "Beam", Vector3.zero, new Vector3(0.28f, 0.3f, width + 0.4f), _darkWood, true);
            beamBox.transform.rotation = Quaternion.LookRotation(across, Vector3.up) * Quaternion.Euler(8f, 0f, 0f);
            var beam = beamGo.AddComponent<SaggingBeam>();
            Set(beam, so =>
            {
                so.FindProperty("_config").objectReferenceValue = _config;
                so.FindProperty("_visual").objectReferenceValue = beamVisual;
            });

            // Дошки завалу: окремі мережеві Breakable у своїй групі (не діти контролера).
            var rubbleGroup = new GameObject("F3Rubble").transform;
            rubbleGroup.SetParent(group, false);
            var chips = AssetDatabase.LoadAssetAtPath<ParticleSystem>(Root + "/VFX/WoodChips.prefab");
            var random = new System.Random(33);
            var boards = new List<Breakable>();
            const int count = 6;
            var collapse = controllerGo.AddComponent<CeilingCollapse>();
            for (int i = 0; i < count; i++)
            {
                float t = (i + 0.5f) / count - 0.5f;
                float boardLength = width + 0.3f + (float)random.NextDouble() * 0.4f;
                var size = new Vector3(boardLength, 0.12f, 0.28f);
                var restCenter = center + along * (t * length * 0.8f) + across * (((float)random.NextDouble() - 0.5f) * 0.3f);
                // Похило: один кінець на підлозі, інший — вище (сперлися на стіну / купу).
                float tilt = 12f + (float)random.NextDouble() * 22f;
                float yaw = ((float)random.NextDouble() - 0.5f) * 40f;
                restCenter.y = floorY + 0.15f + Mathf.Sin(tilt * Mathf.Deg2Rad) * boardLength * 0.3f + (i % 2) * 0.2f;
                var restRot = Quaternion.LookRotation(along, Vector3.up) * Quaternion.Euler(0f, yaw, (i % 2 == 0 ? 1f : -1f) * tilt);
                var ceilPos = new Vector3(restCenter.x, ceilingY, restCenter.z);
                // Локальний x дошки (довжина) — поперек коридору: LookRotation(along) · x = across.
                var ceilRot = Quaternion.LookRotation(along, Vector3.up);

                var board = new GameObject($"RubbleBoard_{i}");
                board.transform.SetParent(rubbleGroup, false);
                board.transform.SetPositionAndRotation(ceilPos, ceilRot);
                board.AddComponent<NetworkObject>();
                var mesh = BoxAt(board.transform, "Mesh", Vector3.zero, size, i % 3 == 0 ? _darkWood : _wood, true);
                var breakable = board.AddComponent<Breakable>();
                Set(breakable, so =>
                {
                    so.FindProperty("_displayName").stringValue = "rubble";
                    so.FindProperty("_hitsToBreak").intValue = _config.RubbleHits;
                    SetArray(so.FindProperty("_renderers"), new[] { mesh.GetComponent<Renderer>() });
                    SetArray(so.FindProperty("_colliders"), new[] { mesh.GetComponent<Collider>() });
                    so.FindProperty("_debris").objectReferenceValue = chips;
                    so.FindProperty("_debrisCount").intValue = 20;
                    so.FindProperty("_fragmentCount").intValue = 2;
                });
                board.AddComponent<RubbleBoard>().Setup(collapse, ceilPos, ceilRot, restCenter, restRot, i * 0.07f);
                boards.Add(breakable);
            }

            Set(collapse, so =>
            {
                so.FindProperty("_config").objectReferenceValue = _config;
                so.FindProperty("_floor").intValue = 3;
                so.FindProperty("_cutsceneId").stringValue = "collapse_f3";
                so.FindProperty("_triggerMin").objectReferenceValue = tMin;
                so.FindProperty("_triggerMax").objectReferenceValue = tMax;
                so.FindProperty("_rubbleMin").objectReferenceValue = rMin;
                so.FindProperty("_rubbleMax").objectReferenceValue = rMax;
                SetArray(so.FindProperty("_boards"), boards);
                so.FindProperty("_blocker").objectReferenceValue = blocker;
                so.FindProperty("_beam").objectReferenceValue = beam;
            });
            if (tMin == null || tMax == null) Debug.LogWarning("[Building] No F3 collapse trigger — ceiling will never collapse");

            // Катсцена: камера біля входу в коридор дивиться на завал, стеля падає.
            var eye = tMin != null && tMax != null ? (tMin.position + tMax.position) * 0.5f : center - along * 6f;
            eye.y = floorY + 1.6f;
            var look = center + Vector3.up * 1.2f;
            var back = Flat(eye - look);
            Cutscene("collapse_f3", new[] { 3.2f }, 0.7f,
                (eye + back * 0.6f + Vector3.up * 0.2f, Vector3.Lerp(eye, look, 0.25f), look));
        }

        // ---------- Поверх 4: дірка й дошки ----------

        static void BuildPlanks(Transform group)
        {
            var hMin = Anchor("F4/Hole/Min");
            var hMax = Anchor("F4/Hole/Max");
            EnsurePrefab(PlankKey, BuildPlankPrefab);
            if (hMin != null && hMax != null) BuildBridge(group, hMin, hMax);

            // Дошки (соло — біля дірки; кооп — за замкненими дверима на тому боці).
            var planks = Anchor("F4/Planks");
            if (planks != null) PlankPile(planks, 0);
            var coopPlanks = Anchor("F4/CoopPlanks", warn: false);
            if (coopPlanks != null) PlankPile(coopPlanks, 10);
            else Debug.LogWarning("[Building] Anchors/F4/CoopPlanks not found — coop floor 4 has no planks");
        }

        static void PlankPile(Transform anchor, int firstIndex)
        {
            float floorY = FloorBaseAt(anchor.position.y);
            var forward = Flat(anchor.forward);
            var right = Vector3.Cross(Vector3.up, forward);
            for (int i = 0; i < 4; i++)
            {
                var p = new Vector3(anchor.position.x, floorY + 0.1f, anchor.position.z) + right * ((i - 1.5f) * 0.95f);
                PropPoint(PlankKey, firstIndex + i, p, Quaternion.LookRotation(forward).eulerAngles.y);
            }
        }

        static void BuildBridge(Transform group, Transform hMin, Transform hMax)
        {
            var lo = Vector3.Min(hMin.position, hMax.position);
            var hi = Vector3.Max(hMin.position, hMax.position);
            float floorY = FloorBaseAt(hi.y);
            float sizeX = hi.x - lo.x, sizeZ = hi.z - lo.z;
            // Дошки перекривають проліт уздовж коридору (вісь z — за планом будинку; інакше — коротша сторона).
            bool spanZ = sizeZ <= sizeX + 0.01f;
            var span = spanZ ? Vector3.forward : Vector3.right;
            var across = spanZ ? Vector3.right : Vector3.forward;
            float gap = spanZ ? sizeZ : sizeX;
            float width = spanZ ? sizeX : sizeZ;
            var center = new Vector3((lo.x + hi.x) * 0.5f, floorY, (lo.z + hi.z) * 0.5f);

            var root = new GameObject("F4PlankBridge");
            root.transform.SetParent(group, false);
            root.transform.position = center;
            root.AddComponent<NetworkObject>();

            // Краї дірки (поріжок): за них «чіпляється» E.
            foreach (float side in new[] { -1f, 1f })
            {
                var edge = BoxAt(root.transform, side < 0 ? "EdgeNear" : "EdgeFar", Vector3.zero,
                    Vector3.zero, _darkWood, true);
                edge.transform.position = center + span * (side * (gap * 0.5f + 0.15f)) + Vector3.up * 0.04f;
                edge.transform.rotation = Quaternion.LookRotation(span, Vector3.up);
                edge.transform.localScale = new Vector3(width, 0.08f, 0.3f);
            }

            const int slots = 3;
            var placed = new List<Renderer>();
            var colliders = new List<Collider>();
            var ghosts = new List<Renderer>();
            float slotWidth = width / slots;
            for (int i = 0; i < slots; i++)
            {
                var pos = center + across * ((i + 0.5f) * slotWidth - width * 0.5f) + Vector3.up * 0.045f;
                var rot = Quaternion.LookRotation(span, Vector3.up);
                var size = new Vector3(slotWidth - 0.06f, 0.08f, gap + 0.6f);
                var plank = BoxAt(root.transform, $"Plank_{i}", Vector3.zero, size, _wood, true);
                plank.transform.SetPositionAndRotation(pos, rot);
                placed.Add(plank.GetComponent<Renderer>());
                colliders.Add(plank.GetComponent<Collider>());
                var ghost = BoxAt(root.transform, $"Ghost_{i}", Vector3.zero, size + new Vector3(0.02f, 0.02f, 0f), _ghost, false);
                ghost.transform.SetPositionAndRotation(pos, rot);
                ghost.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                ghosts.Add(ghost.GetComponent<Renderer>());
            }
            var bridge = root.AddComponent<PlankBridge>();
            Set(bridge, so =>
            {
                SetArray(so.FindProperty("_placed"), placed);
                SetArray(so.FindProperty("_placedColliders"), colliders);
                SetArray(so.FindProperty("_ghosts"), ghosts);
            });

            // Кооп: вузька балка через дірку.
            var beamAnchor = Anchor("F4/CoopBeam", warn: false);
            var beamPos = beamAnchor != null ? beamAnchor.position : center + across * (width * 0.5f - 0.3f);
            beamPos.y = floorY;
            var beamGo = new GameObject("F4BalanceBeam");
            beamGo.transform.SetParent(group, false);
            beamGo.transform.SetPositionAndRotation(beamPos, Quaternion.LookRotation(span, Vector3.up));
            beamGo.AddComponent<NetworkObject>();
            var beamBox = BoxAt(beamGo.transform, "Beam", new Vector3(0f, -0.07f, 0f), new Vector3(0.2f, 0.14f, gap + 1f), _darkWood, true);
            var zoneMin = new GameObject("ZoneMin").transform;
            zoneMin.SetParent(beamGo.transform, false);
            zoneMin.localPosition = new Vector3(-0.7f, -0.2f, -gap * 0.5f);
            var zoneMax = new GameObject("ZoneMax").transform;
            zoneMax.SetParent(beamGo.transform, false);
            zoneMax.localPosition = new Vector3(0.7f, 2f, gap * 0.5f);
            var balance = beamGo.AddComponent<BalanceBeam>();
            Set(balance, so =>
            {
                so.FindProperty("_config").objectReferenceValue = _config;
                SetArray(so.FindProperty("_renderers"), new[] { beamBox.GetComponent<Renderer>() });
                SetArray(so.FindProperty("_colliders"), new[] { beamBox.GetComponent<Collider>() });
                so.FindProperty("_zoneMin").objectReferenceValue = zoneMin;
                so.FindProperty("_zoneMax").objectReferenceValue = zoneMax;
            });
        }

        static GameObject BuildPlankPrefab()
        {
            var config = AssetDatabase.LoadAssetAtPath<InteractionConfig>(InteractionConfigPath);
            var root = PropPrefabBuilder.NewNetworkBody(PlankKey, mass: 8f, pickup: true, CollisionDetectionMode.ContinuousDynamic);
            var collider = root.AddComponent<BoxCollider>();
            collider.size = new Vector3(0.85f, 0.08f, 3.4f);
            PrimitiveLocal(root.transform, "Mesh", collider.size, _wood);
            PrimitiveLocal(root.transform, "Stripe", new Vector3(0.87f, 0.085f, 0.1f), _darkWood, new Vector3(0f, 0f, 1.2f));
            PrimitiveLocal(root.transform, "Stripe2", new Vector3(0.87f, 0.085f, 0.1f), _darkWood, new Vector3(0f, 0f, -1.2f));
            PropPrefabBuilder.AddPickup(root, config, "plank", canStow: false);
            root.AddComponent<Plank>();
            return root;
        }

        // ---------- Замкнені двері (4-й кооп, 5-й) ----------

        static void BuildLockedDoors(Transform group)
        {
            var doors = new GameObject("LockedDoors").transform;
            doors.SetParent(group, false);
            var coop = Anchor("F4/CoopDoor", warn: false);
            if (coop != null) LockedDoor(doors, coop, "F4_CoopDoor");
            for (int i = 0; i < 6; i++)
            {
                var anchor = Anchor($"F5/Door_{i}", warn: i == 0);
                if (anchor == null) break;
                LockedDoor(doors, anchor, $"F5_Door_{i}");
            }
        }

        /// <summary>Двері кімнати, забиті навхрест дошками: рубати сокирою (<see cref="BuildingConfig.DoorHits"/> ударів).</summary>
        static void LockedDoor(Transform parent, Transform anchor, string name)
        {
            float floorY = FloorBaseAt(anchor.position.y);
            float w = _ctx.Config.DoorWidth - 0.04f, h = _ctx.Config.DoorHeight - 0.02f;
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(new Vector3(anchor.position.x, floorY, anchor.position.z),
                Quaternion.LookRotation(Flat(anchor.forward), Vector3.up));
            root.AddComponent<NetworkObject>();
            var renderers = new List<Renderer>();
            var leaf = BoxAt(root.transform, "Leaf", new Vector3(0f, h * 0.5f, 0f), new Vector3(w, h, 0.06f), _door, true);
            renderers.Add(leaf.GetComponent<Renderer>());
            // Дошки навхрест з боку коридору (−z) — видно, що зачинено.
            foreach (float angle in new[] { 35f, -35f })
            {
                var board = BoxAt(root.transform, "Board", new Vector3(0f, h * 0.5f, -0.06f), new Vector3(w * 1.15f, 0.16f, 0.04f), _wood, false);
                board.transform.localRotation = Quaternion.Euler(0f, 0f, angle);
                renderers.Add(board.GetComponent<Renderer>());
            }
            var knob = BoxAt(root.transform, "Knob", new Vector3(w * 0.38f, 1.0f, -0.05f), new Vector3(0.06f, 0.06f, 0.05f), _brass, false);
            renderers.Add(knob.GetComponent<Renderer>());
            var breakable = root.AddComponent<Breakable>();
            var chips = AssetDatabase.LoadAssetAtPath<ParticleSystem>(Root + "/VFX/WoodChips.prefab");
            Set(breakable, so =>
            {
                so.FindProperty("_displayName").stringValue = "locked door";
                so.FindProperty("_hitsToBreak").intValue = _config.DoorHits;
                SetArray(so.FindProperty("_renderers"), renderers);
                SetArray(so.FindProperty("_colliders"), new[] { leaf.GetComponent<Collider>() });
                so.FindProperty("_debris").objectReferenceValue = chips;
                so.FindProperty("_debrisCount").intValue = 30;
                so.FindProperty("_fragmentCount").intValue = 3;
            });
        }

        // ---------- Аптечки ----------

        static void BuildMedkits()
        {
            EnsurePrefab(MedkitKey, BuildMedkitPrefab);
            for (int i = 0; i < 12; i++)
            {
                var anchor = Anchor($"Medkit_{i}", warn: i == 0);
                if (anchor == null) break;
                PropPoint(MedkitKey, i, new Vector3(anchor.position.x, FloorBaseAt(anchor.position.y) + 0.25f, anchor.position.z),
                    anchor.eulerAngles.y);
            }
        }

        static GameObject BuildMedkitPrefab()
        {
            var config = AssetDatabase.LoadAssetAtPath<InteractionConfig>(InteractionConfigPath);
            var root = PropPrefabBuilder.NewNetworkBody(MedkitKey, mass: 1.2f, pickup: true, CollisionDetectionMode.ContinuousDynamic);
            var collider = root.AddComponent<BoxCollider>();
            collider.size = new Vector3(0.4f, 0.26f, 0.16f);
            PrimitiveLocal(root.transform, "Case", collider.size, _white);
            PrimitiveLocal(root.transform, "CrossV", new Vector3(0.07f, 0.18f, 0.165f), _red);
            PrimitiveLocal(root.transform, "CrossH", new Vector3(0.18f, 0.07f, 0.165f), _red);
            PrimitiveLocal(root.transform, "Handle", new Vector3(0.16f, 0.04f, 0.04f), _signDark, new Vector3(0f, 0.15f, 0f));
            PropPrefabBuilder.AddPickup(root, config, "medkit");
            var tool = root.AddComponent<MedkitTool>();
            Set(tool, so => so.FindProperty("_config").objectReferenceValue = _config);
            return root;
        }

        // ================= Сцена: системи =================

        [GameSetupStep(300)]
        static void SetupGame(GameSetupContext ctx)
        {
            var config = LoadOrCreateConfig();
            if (!ctx.Game.TryGetComponent<BuildingDirector>(out var director)) director = ctx.Game.AddComponent<BuildingDirector>();
            var fire = ctx.Game.GetComponent<FireSystem>();
            var puddles = PuddleSystem.Find(ctx.Game, FluidKind.Water);

            ElectricPanel alleyPanel = null;
            var mine = ctx.Level.Find(AlleyBreakerPath);
            if (mine != null) alleyPanel = mine.GetComponent<ElectricPanel>();
            if (alleyPanel == null)
            {
                var main = ctx.Level.Find(MainBreakerPath);
                if (main != null) alleyPanel = main.GetComponent<ElectricPanel>();
            }
            var connectorsGroup = ctx.Level.Find(StreetLevelBuilder.HoseConnectorsName);
            var connectors = connectorsGroup != null ? connectorsGroup.GetComponentsInChildren<HoseConnector>(true) : new HoseConnector[0];

            Set(director, so =>
            {
                so.FindProperty("_config").objectReferenceValue = config;
                so.FindProperty("_alleyPanel").objectReferenceValue = alleyPanel;
                SetArray(so.FindProperty("_connectors"), connectors);
                so.FindProperty("_floor2Min").objectReferenceValue = ctx.Level.Find("Anchors/Floor2/Bounds/Min");
                so.FindProperty("_floor2Max").objectReferenceValue = ctx.Level.Find("Anchors/Floor2/Bounds/Max");
                so.FindProperty("_soloPlanks").objectReferenceValue = ctx.Level.Find("Anchors/F4/Planks");
            });

            foreach (var lever in ctx.Level.GetComponentsInChildren<AnsulLever>(true))
            {
                Set(lever, so =>
                {
                    so.FindProperty("_fire").objectReferenceValue = fire;
                    so.FindProperty("_puddles").objectReferenceValue = puddles;
                });
            }
            if (alleyPanel == null) Debug.LogWarning("[Building] No alley panel — power cut will not be detected");
            if (puddles == null) Debug.LogWarning("[Building] No water PuddleSystem — sprinklers will not pour water");
            Debug.Log($"[Building] Setup: {connectors.Length} hose connectors, Ansul {(ctx.Level.GetComponentInChildren<AnsulLever>(true) != null ? "yes" : "no")}");
        }

        // ================= Допоміжне =================

        static void InitMaterials()
        {
            _wood = Mat("Building_Wood", new Color(0.62f, 0.45f, 0.28f));
            _darkWood = Mat("Building_DarkWood", new Color(0.36f, 0.25f, 0.16f));
            _red = Mat("Building_AnsulRed", new Color(0.82f, 0.1f, 0.08f), 0.4f);
            _metal = Mat("Building_Metal", new Color(0.55f, 0.57f, 0.6f), 0.5f);
            _rubber = Mat("Building_Rubber", new Color(0.08f, 0.08f, 0.09f), 0.3f);
            _sand = Mat("Building_Sand", new Color(0.86f, 0.72f, 0.45f));
            _signYellow = Mat("Building_SignYellow", new Color(1f, 0.82f, 0.1f), 0.3f);
            _signDark = Mat("Building_SignDark", new Color(0.12f, 0.12f, 0.13f));
            _white = Mat("Building_White", new Color(0.95f, 0.95f, 0.93f), 0.3f);
            _brass = Mat("Building_Brass", new Color(0.8f, 0.62f, 0.25f), 0.6f);
            _door = Mat("Building_LockedDoor", new Color(0.5f, 0.38f, 0.3f));
            _ghost = StreetLevelBuilder.GlassMat("Building_PlankGhost", new Color(1f, 0.85f, 0.35f, 0.35f), 0.2f);
        }

        static Material Mat(string name, Color color, float smoothness = 0.1f)
        {
            string path = $"{Root}/Materials/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward;
        }

        static GameObject BoxAt(Transform parent, string name, Vector3 local, Vector3 size, Material material, bool collider) =>
            Primitive(parent, PrimitiveType.Cube, name, local, size, material, collider);

        static GameObject Primitive(Transform parent, PrimitiveType type, string name, Vector3 local, Vector3 size, Material material, bool collider)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            return go;
        }

        /// <summary>Візуал префаба без колайдера.</summary>
        static void PrimitiveLocal(Transform parent, string name, Vector3 size, Material material, Vector3 local = default) =>
            BoxAt(parent, name, local, size, material, false);

        /// <summary>Табличка з текстом (TextMesh) над/на об'єкті.</summary>
        static void Label(Transform parent, string text, Vector3 local, float charSize, Color textColor, Material board, Vector2 boardSize)
        {
            var go = new GameObject("Label");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            BoxAt(go.transform, "Board", Vector3.zero, new Vector3(boardSize.x, boardSize.y, 0.02f), board, false);
            Text(go.transform, text, new Vector3(0f, 0f, -0.015f), Quaternion.identity, charSize, textColor);
            Text(go.transform, text, new Vector3(0f, 0f, 0.015f), Quaternion.Euler(0f, 180f, 0f), charSize, textColor);
        }

        static void Text(Transform parent, string text, Vector3 local, Quaternion rotation, float charSize, Color color)
        {
            var go = new GameObject("Text");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localRotation = rotation;
            var mesh = go.AddComponent<TextMesh>();
            mesh.text = text;
            mesh.anchor = TextAnchor.MiddleCenter;
            mesh.alignment = TextAlignment.Center;
            mesh.characterSize = charSize;
            mesh.fontSize = 48;
            mesh.fontStyle = FontStyle.Bold;
            mesh.color = color;
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font != null)
            {
                mesh.font = font;
                go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            }
        }

        static void PropPoint(string key, int index, Vector3 position, float yaw)
        {
            var group = _ctx.Root.Find(StreetLevelBuilder.PropPointsName);
            if (group == null)
            {
                Debug.LogWarning($"[Building] {StreetLevelBuilder.PropPointsName} not found — no prop point {key}_{index}");
                return;
            }
            var p = new GameObject($"{key}_{index}").transform;
            p.SetParent(group, false);
            p.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        }

        /// <summary>Префаб світового предмета (<c>Prefabs/Props/World/&lt;key&gt;</c>): створює, якщо немає (хеш стабільний).</summary>
        static void EnsurePrefab(string key, System.Func<GameObject> build)
        {
            string path = $"{WorldPrefabFolder}/{key}.prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                if (!AssetDatabase.IsValidFolder(WorldPrefabFolder)) AssetDatabase.CreateFolder(Root + "/Prefabs/Props", "World");
                var root = build();
                try
                {
                    prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
                }
                finally
                {
                    Object.DestroyImmediate(root);
                }
                Debug.Log($"[Building] Prefab created: {path}");
            }
            M1SceneBuilder.RegisterNetworkPrefab(prefab);
        }

        /// <summary>Катсцена в Level/Cutscenes/&lt;id&gt;: кадри (From, To, LookAt) і тривалості.</summary>
        static void Cutscene(string id, float[] durations, float shake, params (Vector3 from, Vector3 to, Vector3 lookAt)[] shots)
        {
            var group = _ctx.Group("Cutscenes");
            var existing = group.Find(id);
            if (existing != null) Object.DestroyImmediate(existing.gameObject);
            var root = new GameObject(id);
            root.transform.SetParent(group, false);
            for (int i = 0; i < shots.Length; i++)
            {
                Point(root.transform, $"Shot{i}_From", shots[i].from);
                Point(root.transform, $"Shot{i}_To", shots[i].to);
                Point(root.transform, $"Shot{i}_LookAt", shots[i].lookAt);
            }
            var def = root.AddComponent<CutsceneDef>();
            def.Id = id;
            def.ShotDurations = durations;
            def.LockControls = true;
            def.Shake = shake;
        }

        static void Point(Transform parent, string name, Vector3 position)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.position = position;
        }

        static void Set(Object target, System.Action<SerializedObject> apply)
        {
            var so = new SerializedObject(target);
            apply(so);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetArray<T>(SerializedProperty property, IReadOnlyList<T> items) where T : Object
        {
            property.arraySize = items.Count;
            for (int i = 0; i < items.Count; i++) property.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
        }

        static void SetVectors(SerializedProperty property, Vector3[] items)
        {
            property.arraySize = items.Length;
            for (int i = 0; i < items.Length; i++) property.GetArrayElementAtIndex(i).vector3Value = items[i];
        }
    }
}
