using System.Collections.Generic;
using FireDemo.Core;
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
            ApplyIntroShots(cutscene, impact != null ? impact.position : new Vector3(FacadeX, 1.8f, 0f));
        }

        /// <summary>
        /// Кінокадри вступу відносно точки влучання <paramref name="p"/> (фасад, x ≈ 9). Камера лише над дорогою
        /// (x ≈ −9…7), не в сусідніх будинках.
        /// </summary>
        internal static void ApplyIntroShots(Transform cutscene, Vector3 p)
        {
            // 0, повтор: «погляд хробака» з тротуару біля фасаду — шахед пікірує згори, погляд іде за ним у вікно;
            // завалений горизонт вирівнюється, зум відкочується, коли вибух росте.
            CinematicShotBuilder.Apply(cutscene, 0, new ShotSpec
            {
                Path = new[] { p + new Vector3(-9f, -1.1f, -14f), p + new Vector3(-8.5f, -1f, -12f), p + new Vector3(-8.8f, -0.6f, -10f) },
                LookAt = p + new Vector3(-3f, 12f, 0f),
                LookAtTo = p + new Vector3(0f, 0.8f, 0f),
                FovFrom = 40f, FovTo = 52f, RollFrom = 7f, RollTo = 0f, Handheld = 0.4f,
                Ease = CinematicEase.Out, LookEase = CinematicEase.Out,
            });
            // 1, загальний план: кран з висоти над вулицею вниз — дим над будинком, під'їжджають машини.
            CinematicShotBuilder.Apply(cutscene, 1, new ShotSpec
            {
                Path = new[] { p + new Vector3(-17f, 20f, -38f), p + new Vector3(-18f, 12f, -26f), p + new Vector3(-17f, 5f, -16f) },
                LookAt = p + new Vector3(-2f, 10f, 0f),
                LookAtTo = p + new Vector3(-7f, 0.5f, 2f),
                FovFrom = 55f, FovTo = 48f, RollFrom = -3f, RollTo = 0f,
            });
            // 2, пролом зблизька: «з рук» з-за пожежної машини (вона — край кадру ліворуч), люди вибігають з пролому;
            // ліхтар і пожежна скринька на тротуарі — поза кадром.
            CinematicShotBuilder.Apply(cutscene, 2, new ShotSpec
            {
                Path = new[] { p + new Vector3(-4.6f, -0.7f, -7.5f), p + new Vector3(-4.4f, -0.6f, -6f), p + new Vector3(-4.5f, -0.5f, -4.8f) },
                LookAt = p + new Vector3(-0.5f, -0.3f, -1f),
                LookAtTo = p + new Vector3(-1f, -0.3f, 1.5f),
                FovFrom = 45f, FovTo = 42f, RollFrom = 2f, RollTo = -1f, Handheld = 0.8f,
                Ease = CinematicEase.Linear,
            });
            CinematicShotBuilder.RemoveShotsFrom(cutscene, 3);
        }

        // ---------- Утиліти ----------

        static Material Lit(string name, Color color, float smoothness)
        {
            string path = $"{Root}/Materials/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find(MaterialShaders.Lit));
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
