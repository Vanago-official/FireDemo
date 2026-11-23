using System.Collections.Generic;
using FireDemo.Avatar;
using FireDemo.Intro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Об'єкти вступу в рівні (крок <see cref="LevelBuildStepAttribute"/>, порядок 100): якорі вступу (якщо їх не поставив
    /// будинок), кратер перед проломом (<see cref="IntroCrater"/>), натовп цивільних (<see cref="IntroCrowd"/>: ті, що гуляють,
    /// і ті, що вибігають з будинку) і точки камери катсцени вступу. Посилання на режисера ставить <see cref="ScenarioBuilder"/>.
    /// </summary>
    public static class IntroLevelBuilder
    {
        /// <summary>Точка влучання ракети (шлях від кореня Level).</summary>
        public const string ImpactPath = "Anchors/MissileImpact";
        public const string CraterPath = "Anchors/Crater";
        public const string CrowdMinPath = "Anchors/Crowd/Min";
        public const string CrowdMaxPath = "Anchors/Crowd/Max";
        public const string BuildingExitPath = "Anchors/Crowd/BuildingExit";
        /// <summary>Група вступу і точки камери катсцени в ній.</summary>
        public const string GroupName = "Intro";
        public const string CutscenePath = GroupName + "/Cutscene";

        const string Root = "Assets/_Project";
        const string CraterMeshPath = Root + "/Art/Level/IntroCrater.asset";
        const int WalkerCount = 24, RunnerCount = 7;
        /// <summary>Фасад будинку (x), до якого кратер не дістає.</summary>
        const float FacadeX = 11f;

        [LevelBuildStep(100)]
        static void Build(LevelBuildContext ctx)
        {
            EnsureAnchors(ctx);
            var old = ctx.Root.Find(GroupName);
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var group = ctx.Group(GroupName);
            // Кратера немає: шахед влучає у вікно 2-го поверху, не в землю (BuildCrater лишено для можливого
            // повернення).
            BuildCrowd(group, ctx);
            BuildCutscenePoints(group, ctx.Anchor(ImpactPath));
        }

        // ---------- Якорі ----------

        static void EnsureAnchors(LevelBuildContext ctx)
        {
            Ensure(ctx, ImpactPath, new Vector3(FacadeX - 0.3f, 1.8f, 0f), Vector3.left);
            Ensure(ctx, CraterPath, new Vector3(7.5f, 0f, 0f), Vector3.left);
            Ensure(ctx, CrowdMinPath, new Vector3(-11f, 0f, -30f), Vector3.forward);
            Ensure(ctx, CrowdMaxPath, new Vector3(11f, 0f, 30f), Vector3.forward);
            Ensure(ctx, BuildingExitPath, new Vector3(FacadeX + 0.5f, 0f, 0f), Vector3.left);
        }

        static Transform Ensure(LevelBuildContext ctx, string path, Vector3 position, Vector3 forward)
        {
            var existing = ctx.Anchor(path);
            if (existing != null) return existing;
            var parent = ctx.Root;
            var parts = path.Split('/');
            for (int i = 0; i < parts.Length; i++)
            {
                var child = parent.Find(parts[i]);
                if (child == null)
                {
                    child = new GameObject(parts[i]).transform;
                    child.SetParent(parent, false);
                }
                parent = child;
            }
            parent.SetPositionAndRotation(position, Quaternion.LookRotation(forward, Vector3.up));
            return parent;
        }

        // ---------- Кратер ----------

        /// <summary>
        /// Воронка: обвуглене дно (чорна пляма) і рваний вал з асфальту й бетону навколо. Землю не вирізаємо —
        /// вал піднятий над тротуаром, тож здалеку читається як яма. Колайдер — сітка валу (на нього можна вийти).
        /// </summary>
        static void BuildCrater(Transform group, Transform anchor)
        {
            var center = anchor != null ? anchor.position : new Vector3(7.5f, 0f, 0f);
            float radius = Mathf.Clamp(FacadeX - 0.4f - center.x, 2f, 3.8f);
            var mesh = CraterMesh(center, radius, 7);
            AssetDatabase.DeleteAsset(CraterMeshPath);
            AssetDatabase.CreateAsset(mesh, CraterMeshPath);

            var go = new GameObject("Crater");
            go.transform.SetParent(group, false);
            go.transform.position = center;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = new[]
            {
                Lit("Intro_CraterSoot", new Color(0.07f, 0.06f, 0.06f), 0.05f),
                Lit("Intro_CraterRubble", new Color(0.36f, 0.34f, 0.32f), 0.1f),
            };
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            var collider = go.AddComponent<MeshCollider>();
            collider.sharedMesh = mesh;
            go.AddComponent<IntroCrater>();
        }

        /// <summary>
        /// Сітка воронки в локальних координатах (центр — 0): кільця × сектори; висота — профіль «дно → вал → земля»
        /// з шумом по куту. Підмеш 0 — обвуглене дно, 1 — вал. Під дорогою (x світу &lt; 7) основа на 0.15 нижче.
        /// </summary>
        public static Mesh CraterMesh(Vector3 center, float radius, int seed)
        {
            const int rings = 10, sectors = 32;
            var random = new System.Random(seed);
            var noise = new float[sectors];
            for (int i = 0; i < sectors; i++) noise[i] = (float)random.NextDouble();
            var vertices = new List<Vector3>();
            for (int r = 0; r <= rings; r++)
            for (int s = 0; s < sectors; s++)
            {
                float u = r / (float)rings;
                float a = s * Mathf.PI * 2f / sectors;
                float jag = 1f + (noise[s] - 0.5f) * 0.25f * u;
                var flat = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius * u * jag;
                float baseY = center.x + flat.x < 7f ? -0.15f : 0f;
                vertices.Add(new Vector3(flat.x, baseY + CraterProfile(u, noise[s], noise[(s + 7) % sectors]), flat.z));
            }
            var soot = new List<int>();
            var rubble = new List<int>();
            for (int r = 0; r < rings; r++)
            for (int s = 0; s < sectors; s++)
            {
                int a = r * sectors + s, b = r * sectors + (s + 1) % sectors;
                int c = a + sectors, d = b + sectors;
                var list = r < rings * 0.45f ? soot : rubble;
                list.AddRange(new[] { a, c, b, b, c, d });
            }
            var mesh = new Mesh { name = "IntroCrater", subMeshCount = 2 };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(soot, 0);
            mesh.SetTriangles(rubble, 1);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Висота воронки на частці радіуса <paramref name="u"/> (0 — центр): дно, рваний вал, спуск до землі.</summary>
        public static float CraterProfile(float u, float noiseA, float noiseB)
        {
            const float floor = 0.03f;
            float peak = 0.35f + 0.3f * noiseA;
            float crest = 0.72f + 0.08f * (noiseB - 0.5f);
            if (u <= 0.45f) return floor;
            if (u <= crest) return Mathf.Lerp(floor, peak, Mathf.SmoothStep(0f, 1f, (u - 0.45f) / (crest - 0.45f)));
            if (u >= 1f) return 0f;
            return Mathf.Lerp(peak, 0f, Mathf.SmoothStep(0f, 1f, (u - crest) / (1f - crest)));
        }

        // ---------- Натовп ----------

        static void BuildCrowd(Transform group, LevelBuildContext ctx)
        {
            var crowdGo = new GameObject("Crowd");
            crowdGo.transform.SetParent(group, false);
            var walkers = new HumanRig[WalkerCount];
            for (int i = 0; i < WalkerCount; i++)
            {
                walkers[i] = HumanModelBuilder.BuildCivilian(crowdGo.transform, i);
                walkers[i].name = $"Walker_{i}";
                StripColliders(walkers[i]);
            }
            var runners = new HumanRig[RunnerCount];
            for (int i = 0; i < RunnerCount; i++)
            {
                runners[i] = HumanModelBuilder.BuildCivilian(crowdGo.transform, 100 + i);
                runners[i].name = $"Runner_{i}";
                StripColliders(runners[i]);
                runners[i].gameObject.SetActive(false);
            }
            var crowd = crowdGo.AddComponent<IntroCrowd>();
            var so = new SerializedObject(crowd);
            SetArray(so.FindProperty("_walkers"), walkers);
            SetArray(so.FindProperty("_runners"), runners);
            so.FindProperty("_areaMin").objectReferenceValue = ctx.Anchor(CrowdMinPath);
            so.FindProperty("_areaMax").objectReferenceValue = ctx.Anchor(CrowdMaxPath);
            so.FindProperty("_buildingExit").objectReferenceValue = ctx.Anchor(BuildingExitPath);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // Натовп — лише візуал: без колайдерів (не штовхає гравців, не блокує рух і промені взаємодії).
        static void StripColliders(HumanRig rig)
        {
            foreach (var c in rig.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            foreach (var r in rig.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.gameObject.isStatic = false;
            }
        }

        // ---------- Камера катсцени ----------

        /// <summary>
        /// Кадри (порядок — <see cref="Scenario.ScenarioConfig.ShotDurations"/>): 0 — повтор влучання збоку з тротуару навпроти,
        /// 1 — загальний план (дим розвіюється, машини приїжджають), 2 — пролом зблизька: люди вибігають з будинку.
        /// </summary>
        static void BuildCutscenePoints(Transform group, Transform impact)
        {
            var cutscene = new GameObject("Cutscene").transform;
            cutscene.SetParent(group, false);
            var p = impact != null ? impact.position : new Vector3(FacadeX, 1.8f, 0f);
            void Shot(int i, Vector3 from, Vector3 to, Vector3 lookAt)
            {
                Point($"Shot{i}_From", from);
                Point($"Shot{i}_To", to);
                Point($"Shot{i}_LookAt", lookAt);
            }
            void Point(string name, Vector3 position)
            {
                var t = new GameObject(name).transform;
                t.SetParent(cutscene, false);
                t.position = position;
            }
            // Повтор: низько з дороги, вздовж вулиці — видно, як шахед пікірує з-над дахів навпроти у фасад.
            Shot(0, p + new Vector3(-16f, -0.2f, -27f), p + new Vector3(-15f, 0.2f, -23f), p + new Vector3(-8f, 7.2f, 0f));
            Shot(1, p + new Vector3(-16f, 9f, -30f), p + new Vector3(-14f, 7f, -24f), p + new Vector3(-4f, 4f, 0f)); // x ≈ −5..−3 — над дорогою, не в сусідніх будинках
            Shot(2, p + new Vector3(-15f, 0f, 14f), p + new Vector3(-14f, 0.2f, 9f), p + new Vector3(-1f, -0.6f, 0f));
        }

        // ---------- Утиліти ----------

        static Material Lit(string name, Color color, float smoothness)
        {
            string path = $"{Root}/Materials/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(material);
            return material;
        }

        static void SetArray(SerializedProperty property, Object[] values)
        {
            property.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }
    }
}
