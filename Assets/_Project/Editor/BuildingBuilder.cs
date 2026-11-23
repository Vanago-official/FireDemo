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
        static Material _wood, _darkWood, _red, _metal, _rubber, _sand, _signYellow, _signDark, _signRed, _white, _ghost, _brass, _door;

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
                var wire = Wire(wires, $"Wire_{i}", a.position, b.position, panel, null, i, fromWall: true);
                Pool(wires, i, wire, group.GetComponentInChildren<AnsulLever>(true));
            }
        }

        /// <summary>Калюжа Ansul навколо дроту i (якір <c>F2/Pool_i</c>: Min/Max — прямокутник між стінами).</summary>
        static void Pool(Transform parent, int index, FallenWire wire, AnsulLever lever)
        {
            var anchor = Anchor($"F2/Pool_{index}", warn: false);
            var min = anchor != null ? anchor.Find("Min") : null;
            var max = anchor != null ? anchor.Find("Max") : null;
            if (min == null || max == null || lever == null) return;
            var lo = Vector3.Min(min.position, max.position);
            var hi = Vector3.Max(min.position, max.position);
            var go = new GameObject($"AnsulPool_{index}");
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3((lo.x + hi.x) * 0.5f, FloorBaseAt(lo.y + 0.1f), (lo.z + hi.z) * 0.5f);
            var pool = go.AddComponent<AnsulPool>();
            Set(pool, so =>
            {
                so.FindProperty("_config").objectReferenceValue = _config;
                so.FindProperty("_lever").objectReferenceValue = lever;
                so.FindProperty("_wire").objectReferenceValue = wire;
                // Еліпс трохи більший за прямокутник: заокруглені краї обрізають стіни.
                so.FindProperty("_radius").vector2Value = new Vector2((hi.x - lo.x) * 0.62f, (hi.z - lo.z) * 0.62f);
                so.FindProperty("_clipMin").vector2Value = new Vector2(lo.x, lo.z);
                so.FindProperty("_clipMax").vector2Value = new Vector2(hi.x, hi.z);
                so.FindProperty("_seed").intValue = index + 1;
            });
        }

        /// <summary>
        /// Розподільча коробка на найближчій стіні над кінцем дроту й кабель від неї вниз до підлоги —
        /// видно, звідки дріт під струмом.
        /// </summary>
        static void JunctionBox(Transform parent, Vector3 floorEnd)
        {
            Physics.SyncTransforms();
            // Простінок між вікнами фасаду (центри вікон — z −13.75 + 2.5·i, тож простінки — на −15 + 2.5·k):
            // інакше коробка висіла б у прорізі вікна.
            // Лише біля фасаду (x ≈ 11); у глибині поверху коробка — над кінцем дроту.
            float pierZ = floorEnd.x < 13f ? Mathf.Round((floorEnd.z + 15f) / 2.5f) * 2.5f - 15f : floorEnd.z;
            var origin = new Vector3(floorEnd.x, floorEnd.y + 1.25f, pierZ);
            Vector3 wallPoint = origin + Vector3.left * 0.55f, normal = Vector3.right;
            float best = float.MaxValue;
            foreach (var dir in new[] { Vector3.left, Vector3.right, Vector3.forward, Vector3.back })
            {
                if (!Physics.Raycast(origin, dir, out var hit, 1.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                if (hit.distance >= best) continue;
                best = hit.distance;
                wallPoint = hit.point;
                normal = hit.normal;
            }
            normal.y = 0f;
            normal = normal.sqrMagnitude > 1e-4f ? normal.normalized : Vector3.right;
            var rotation = Quaternion.LookRotation(normal, Vector3.up);
            var box = BoxAt(parent, "JunctionBox", Vector3.zero, new Vector3(0.28f, 0.34f, 0.1f), _signDark, false);
            box.transform.SetPositionAndRotation(new Vector3(wallPoint.x, floorEnd.y + 1.25f, wallPoint.z) + normal * 0.05f, rotation);
            var cover = BoxAt(parent, "Cover", Vector3.zero, new Vector3(0.22f, 0.28f, 0.02f), _metal, false);
            cover.transform.SetPositionAndRotation(box.transform.position + normal * 0.06f, rotation);
            // Кабель по стіні від коробки вниз і по підлозі до кінця дроту.
            var down = new Vector3(wallPoint.x, floorEnd.y + 0.03f, wallPoint.z) + normal * 0.04f;
            var top = box.transform.position - Vector3.up * 0.17f + normal * -0.01f;
            Cable(parent, "Riser", top, down);
            Cable(parent, "Lead", down, floorEnd);
        }

        /// <summary>
        /// Траверса на верхівці опори: ізолятори, лінія до стіни будинку й обірваний дріт, що звисає з траверси, —
        /// видно, звідки струм.
        /// </summary>
        static void PoleCrossarm(Transform parent, Vector3 top)
        {
            var arm = BoxAt(parent, "Crossarm", Vector3.zero, new Vector3(1.6f, 0.1f, 0.1f), _darkWood, false);
            arm.transform.position = top + Vector3.up * 0.12f;
            foreach (float x in new[] { -0.65f, 0f, 0.65f })
            {
                var insulator = BoxAt(parent, "Insulator", Vector3.zero, new Vector3(0.07f, 0.16f, 0.07f), _white, false);
                insulator.transform.position = top + new Vector3(x, 0.25f, 0f);
            }
            // Цілі лінії — від траверси до гака на стіні будинку (стіна — на x 31).
            var hook = new Vector3(31.05f, top.y + 0.2f, top.z);
            foreach (float x in new[] { -0.65f, 0.65f })
            {
                var from = top + new Vector3(x, 0.33f, 0f);
                var sag = Vector3.Lerp(from, hook, 0.5f) + Vector3.down * 0.25f;
                Cable(parent, "Span", from, sag);
                Cable(parent, "Span", sag, hook + Vector3.forward * x * 0.3f);
            }
            var bracket = BoxAt(parent, "WallHook", Vector3.zero, new Vector3(0.12f, 0.12f, 0.5f), _metal, false);
            bracket.transform.position = hook;
            // Обірваний дріт: від ізолятора до кінця a (звідки починається звисла частина).
            Cable(parent, "Drop", top + new Vector3(0f, 0.33f, 0f), top);
        }

        static void Cable(Transform parent, string name, Vector3 from, Vector3 to)
        {
            if ((to - from).sqrMagnitude < 1e-4f) return;
            var seg = BoxAt(parent, name, Vector3.zero, new Vector3(0.035f, 0.035f, Vector3.Distance(from, to) + 0.03f), _rubber, false);
            seg.transform.SetPositionAndRotation((from + to) * 0.5f, Quaternion.LookRotation(to - from, Mathf.Abs((to - from).normalized.y) > 0.9f ? Vector3.forward : Vector3.up));
        }

        /// <summary>
        /// Дріт на підлозі: ламана з кількох відрізків, іскри на кінцях, <see cref="FallenWire"/>.
        /// <paramref name="fromWall"/> — кінець a підключено до розподільчої коробки на стіні (іскрить лише обірваний b).
        /// </summary>
        static FallenWire Wire(Transform parent, string name, Vector3 a, Vector3 b, ElectricPanel panel, Vector3[] extra, int seed,
            bool fromWall = false, bool fromPole = false)
        {
            var random = new System.Random(1000 + seed);
            float floorA = FloorBaseAt(a.y), floorB = FloorBaseAt(b.y);
            // З опори дріт звисає з траверси (кінець a — нагорі), інакше лежить на підлозі.
            if (!fromPole) a.y = floorA + 0.03f;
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
            // Мідні оголені кінці (підключений до коробки — без іскор).
            var sparks = new List<ParticleSystem>();
            if (fromWall) JunctionBox(root.transform, points[0]);
            if (fromPole) PoleCrossarm(root.transform, points[0]);
            foreach (var end in fromWall || fromPole ? new[] { points[segments] } : new[] { points[0], points[segments] })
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

        // ---------- Провулок: синій вогонь, пісок, відро в колі зі стрілками ----------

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
                if (a != null && b != null) Wire(alley, "AlleyWire", a.position, b.position, null, extra, 77, fromPole: true);
                else Debug.LogWarning("[Building] Anchors/Alley/Wire needs children A and B — skipped");
            }

            // Купка піску — гостра піраміда (обводиться під прицілом, набирається одним кліком).
            var sand = Anchor("Alley/Sand");
            if (sand != null)
            {
                var heap = new GameObject("SandHeap");
                heap.transform.SetParent(alley, false);
                heap.transform.position = new Vector3(sand.position.x, FloorBaseAt(sand.position.y), sand.position.z);
                heap.AddComponent<SandSource>();
                var pile = new GameObject("Pile");
                pile.transform.SetParent(heap.transform, false);
                var mesh = SandPileMesh();
                pile.AddComponent<MeshFilter>().sharedMesh = mesh;
                pile.AddComponent<MeshRenderer>().sharedMaterial = _sand;
                var collider = pile.AddComponent<MeshCollider>();
                collider.sharedMesh = mesh;
                collider.convex = true;
            }

            // Відро в червоному колі на землі, і купа червоних стрілок, що на нього тицяють (насмішка над підказками).
            var bucket = Anchor("Alley/Bucket");
            if (bucket != null)
            {
                var floor = new Vector3(bucket.position.x, FloorBaseAt(bucket.position.y), bucket.position.z);
                PropPoint("Bucket", 5, floor + Vector3.up * 0.3f, bucket.eulerAngles.y);
                var spot = new GameObject("BucketSpot").transform;
                spot.SetParent(alley, false);
                spot.position = floor;
                GroundRing(spot, 0.75f, 0.12f, _signRed);
                BucketSigns(spot, floor);
            }
        }

        // Купка-піраміда: 9 граней з нерівним краєм, гострий верх (зберігається в Art/Level/SandPile.asset).
        static Mesh SandPileMesh()
        {
            const string path = Root + "/Art/Level/SandPile.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh == null)
            {
                mesh = new Mesh { name = "SandPile" };
                AssetDatabase.CreateAsset(mesh, path);
            }
            const int sides = 9;
            const float radius = 0.8f, height = 0.85f;
            var random = new System.Random(5);
            var rim = new Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                float angle = i * Mathf.PI * 2f / sides;
                float r = radius * (0.82f + 0.3f * (float)random.NextDouble());
                rim[i] = new Vector3(Mathf.Cos(angle) * r, 0.02f + 0.04f * (float)random.NextDouble(), Mathf.Sin(angle) * r);
            }
            var top = new Vector3(0.06f, height, -0.04f);
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            // Грані плоскі (окремі вершини) — low-poly. Обхід за годинниковою (з боку грані), щоб нормалі дивились назовні.
            for (int i = 0; i < sides; i++)
            {
                int k = vertices.Count;
                vertices.Add(rim[i]);
                vertices.Add(top);
                vertices.Add(rim[(i + 1) % sides]);
                triangles.Add(k);
                triangles.Add(k + 1);
                triangles.Add(k + 2);
            }
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            return mesh;
        }

        // Пласке кільце на землі (без світіння й анімації) — просто «обвели фарбою».
        static void GroundRing(Transform parent, float radius, float width, Material material)
        {
            const string path = Root + "/Art/Level/GroundRing.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh == null)
            {
                mesh = new Mesh { name = "GroundRing" };
                AssetDatabase.CreateAsset(mesh, path);
            }
            const int segments = 40;
            var vertices = new Vector3[segments * 2];
            var triangles = new int[segments * 6];
            for (int i = 0; i < segments; i++)
            {
                float angle = i * Mathf.PI * 2f / segments;
                var dir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                vertices[i * 2] = dir * (1f - width);
                vertices[i * 2 + 1] = dir;
                int n = (i + 1) % segments;
                int t = i * 6;
                triangles[t] = i * 2;
                triangles[t + 1] = n * 2;
                triangles[t + 2] = i * 2 + 1;
                triangles[t + 3] = i * 2 + 1;
                triangles[t + 4] = n * 2;
                triangles[t + 5] = n * 2 + 1;
            }
            mesh.Clear();
            mesh.vertices = vertices;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            var go = new GameObject("RedRing");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.up * 0.015f;
            go.transform.localScale = new Vector3(radius, 1f, radius);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        // Червоні таблички у формі стрілки навколо відра (без написів): усі тицяють у нього, кожна по-своєму (різна висота, нахил, розмір).
        static void BucketSigns(Transform parent, Vector3 bucket)
        {
            // (кут навколо відра, градусів; відстань, м; висота таблички, м; нахил, градусів; масштаб).
            var layout = new (float angle, float distance, float height, float tilt, float scale)[]
            {
                (-160f, 1.4f, 1.1f, 6f, 1f), (-125f, 2.1f, 1.6f, -8f, 1.1f), (-95f, 1.5f, 0.6f, 12f, 0.8f), (-60f, 2.6f, 1.9f, -4f, 1.3f),
                (-30f, 1.7f, 1.2f, 9f, 0.9f), (5f, 2.2f, 0.4f, -14f, 0.7f), (35f, 1.6f, 1.4f, 5f, 1f), (70f, 2.4f, 2.1f, -10f, 1.2f),
                (110f, 1.8f, 0.9f, 15f, 0.9f), (150f, 2.8f, 1.5f, -6f, 1.4f), (175f, 3.4f, 2.4f, 3f, 1.6f), (90f, 3.6f, 1.2f, -3f, 1f),
            };
            for (int i = 0; i < layout.Length; i++)
            {
                var (angle, distance, height, tilt, scale) = layout[i];
                var dir = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
                var position = bucket + dir * distance;
                // Не в стіні будинку й не за межами провулку.
                position.x = Mathf.Clamp(position.x, 31.6f, 37.6f);
                var root = new GameObject($"BucketSign_{i}").transform;
                root.SetParent(parent, false);
                root.position = position;
                var toBucket = Flat(bucket - position);
                // Площина таблички містить напрям на відро: її локальна +x — у бік відра.
                root.rotation = Quaternion.LookRotation(Vector3.Cross(toBucket, Vector3.up), Vector3.up);
                float s = scale;
                float boardY = Mathf.Max(0.25f, height);
                if (height > 0.7f)
                    BoxAt(root, "Post", new Vector3(0f, height * 0.5f, 0f), new Vector3(0.06f, height, 0.06f), _metal, true);
                var board = new GameObject("Board").transform;
                board.SetParent(root, false);
                board.localPosition = new Vector3(0f, boardY + 0.15f * s, 0f);
                // Висока табличка нахилена стрілкою вниз — «тицяє» просто у відро.
                float down = Mathf.Clamp(Mathf.Atan2(boardY, Vector3.Distance(position, bucket)) * Mathf.Rad2Deg, 0f, 60f);
                board.localRotation = Quaternion.Euler(0f, 0f, -down + tilt);
                var arrow = new GameObject("Arrow");
                arrow.transform.SetParent(board, false);
                arrow.transform.localScale = new Vector3(0.95f * s, 0.95f * s, 1f);
                arrow.AddComponent<MeshFilter>().sharedMesh = SignArrowMesh();
                var arrowRenderer = arrow.AddComponent<MeshRenderer>();
                arrowRenderer.sharedMaterial = _signRed;
                arrowRenderer.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        /// <summary>
        /// Пласка стрілка завтовшки 5 см, вістря — +x, довжина 1 м, ширина голови 0.5 м (Art/Level/SignArrow.asset).
        /// Кожна грань — окремі вершини (чіткі мультяшні ребра).
        /// </summary>
        static Mesh SignArrowMesh()
        {
            const string path = Root + "/Art/Level/SignArrow.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh == null)
            {
                mesh = new Mesh { name = "SignArrow" };
                AssetDatabase.CreateAsset(mesh, path);
            }
            // Контур проти годинникової стрілки (дивлячись з −z).
            var outline = new[]
            {
                new Vector2(-0.5f, -0.1f), new Vector2(0.08f, -0.1f), new Vector2(0.08f, -0.25f), new Vector2(0.5f, 0f),
                new Vector2(0.08f, 0.25f), new Vector2(0.08f, 0.1f), new Vector2(-0.5f, 0.1f),
            };
            // Опуклі частини: стрижень (0,1,5,6) і голова (2,3,4).
            int[][] faces = { new[] { 0, 1, 5, 6 }, new[] { 2, 3, 4 } };
            const float half = 0.025f;
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            foreach (var face in faces)
            {
                // Передня (−z) і задня (+z) сторони.
                int front = vertices.Count;
                foreach (int i in face) vertices.Add(new Vector3(outline[i].x, outline[i].y, -half));
                for (int i = 1; i + 1 < face.Length; i++) { triangles.Add(front); triangles.Add(front + i + 1); triangles.Add(front + i); }
                int back = vertices.Count;
                foreach (int i in face) vertices.Add(new Vector3(outline[i].x, outline[i].y, half));
                for (int i = 1; i + 1 < face.Length; i++) { triangles.Add(back); triangles.Add(back + i); triangles.Add(back + i + 1); }
            }
            for (int i = 0; i < outline.Length; i++)
            {
                var a = outline[i];
                var b = outline[(i + 1) % outline.Length];
                int k = vertices.Count;
                vertices.Add(new Vector3(a.x, a.y, -half));
                vertices.Add(new Vector3(b.x, b.y, -half));
                vertices.Add(new Vector3(b.x, b.y, half));
                vertices.Add(new Vector3(a.x, a.y, half));
                triangles.Add(k); triangles.Add(k + 1); triangles.Add(k + 2);
                triangles.Add(k); triangles.Add(k + 2); triangles.Add(k + 3);
            }
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            return mesh;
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
            // Ignore Raycast: заглушка тримає гравців, але не перехоплює промінь сокири — інакше дошки всередині не дістати.
            blockerGo.layer = LayerMask.NameToLayer("Ignore Raycast");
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
                    // Без фізичних уламків: половинки дошки довші за ширину коридору й заклинюють прохід.
                    so.FindProperty("_fragmentCount").intValue = 0;
                });
                board.AddComponent<RubbleBoard>().Setup(collapse, ceilPos, ceilRot, restCenter, restRot, i * 0.035f);
                boards.Add(breakable);
            }

            // Ще уламки — дрібніші дошки й рейки вздовж стін: теж рубаються (з одного удару), але прохід не тримають.
            for (int i = 0; i < 8; i++)
            {
                float t = (i + 0.5f) / 8f - 0.5f;
                float sideSign = i % 2 == 0 ? 1f : -1f;
                var size = new Vector3(0.9f + (float)random.NextDouble() * 1.1f, 0.06f + (float)random.NextDouble() * 0.06f,
                    0.12f + (float)random.NextDouble() * 0.12f);
                var restCenter = center + along * (t * length * 0.95f) + across * sideSign * width * (0.25f + (float)random.NextDouble() * 0.15f);
                restCenter.y = floorY + 0.05f + (float)random.NextDouble() * 0.35f;
                var restRot = Quaternion.Euler(((float)random.NextDouble() - 0.5f) * 50f, (float)random.NextDouble() * 360f,
                    ((float)random.NextDouble() - 0.5f) * 40f);
                var ceilPos = new Vector3(restCenter.x, ceilingY, restCenter.z);
                var ceilRot = Quaternion.Euler(0f, restRot.eulerAngles.y, 0f);
                var chip = new GameObject($"RubbleChip_{i}");
                chip.transform.SetParent(rubbleGroup, false);
                chip.transform.SetPositionAndRotation(ceilPos, ceilRot);
                chip.AddComponent<NetworkObject>();
                var chipMesh = BoxAt(chip.transform, "Mesh", Vector3.zero, size, i % 3 == 1 ? _darkWood : _wood, true);
                var chipBreakable = chip.AddComponent<Breakable>();
                Set(chipBreakable, so =>
                {
                    so.FindProperty("_displayName").stringValue = "rubble chip";
                    so.FindProperty("_hitsToBreak").intValue = 1;
                    SetArray(so.FindProperty("_renderers"), new[] { chipMesh.GetComponent<Renderer>() });
                    SetArray(so.FindProperty("_colliders"), new[] { chipMesh.GetComponent<Collider>() });
                    so.FindProperty("_debris").objectReferenceValue = chips;
                    so.FindProperty("_debrisCount").intValue = 10;
                    so.FindProperty("_fragmentCount").intValue = 0;
                });
                chip.AddComponent<RubbleBoard>().Setup(collapse, ceilPos, ceilRot, restCenter, restRot, 0.02f + i * 0.03f);
            }

            // Пил і марево обвалу.
            var smoke = AssetDatabase.LoadAssetAtPath<Material>(Root + "/VFX/FireSmoke.mat");
            var dust = ScenarioBuilder.System(controllerGo.transform, "Dust", smoke, loop: false);
            ScenarioBuilder.Configure(dust, lifetime: (2f, 4f), speed: (0.4f, 2.2f), size: (1.2f, 2.6f), max: 120,
                color: (new Color(0.62f, 0.58f, 0.52f, 0.85f), new Color(0.48f, 0.45f, 0.42f, 0.8f)), gravity: 0.02f);
            ScenarioBuilder.Grow(dust, 0.6f, 2f);
            var dustShape = dust.shape;
            dustShape.shapeType = ParticleSystemShapeType.Box;
            dustShape.scale = corridorAlongZ ? new Vector3(width, 0.6f, length) : new Vector3(length, 0.6f, width);
            var haze = ScenarioBuilder.System(controllerGo.transform, "Haze", smoke, loop: false);
            ScenarioBuilder.Configure(haze, lifetime: (8f, 12f), speed: (0.05f, 0.3f), size: (2.5f, 4f), max: 40,
                color: (new Color(0.75f, 0.72f, 0.66f, 0.3f), new Color(0.68f, 0.65f, 0.6f, 0.25f)), gravity: -0.005f);
            ScenarioBuilder.Grow(haze, 0.8f, 1.5f);
            var hazeShape = haze.shape;
            hazeShape.shapeType = ParticleSystemShapeType.Box;
            hazeShape.scale = corridorAlongZ ? new Vector3(width, 1.6f, length * 1.4f) : new Vector3(length * 1.4f, 1.6f, width);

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
                so.FindProperty("_dust").objectReferenceValue = dust;
                so.FindProperty("_haze").objectReferenceValue = haze;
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

        // Калюжам Ansul — електрика, вигляд води (як у FluidSurfaceVfx) і список для важеля.
        static void SetupAnsulPools(GameSetupContext ctx)
        {
            var electric = ctx.Game.GetComponent<ElectricSystem>();
            var surface = ctx.Game.GetComponentInChildren<FluidSurfaceVfx>(true);
            var surfaceSo = surface != null ? new SerializedObject(surface) : null;
            var pools = ctx.Level.GetComponentsInChildren<AnsulPool>(true);
            foreach (var pool in pools)
            {
                Set(pool, so =>
                {
                    so.FindProperty("_electric").objectReferenceValue = electric;
                    if (surfaceSo == null) return;
                    so.FindProperty("_vfx").objectReferenceValue = surfaceSo.FindProperty("_config").objectReferenceValue;
                    so.FindProperty("_wetMaterial").objectReferenceValue = surfaceSo.FindProperty("_wetMaterial").objectReferenceValue;
                    so.FindProperty("_waterMaterial").objectReferenceValue = surfaceSo.FindProperty("_waterMaterial").objectReferenceValue;
                });
            }
            foreach (var lever in ctx.Level.GetComponentsInChildren<AnsulLever>(true))
                Set(lever, so => SetArray(so.FindProperty("_pools"), pools));
            if (surface == null) Debug.LogWarning("[Building] No FluidSurfaceVfx — Ansul pools will be invisible");
        }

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
            SetupAnsulPools(ctx);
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
            _signRed = Mat("Building_SignRed", new Color(0.85f, 0.08f, 0.06f), 0.3f);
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
