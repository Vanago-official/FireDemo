using System.Collections.Generic;
using FireDemo.Avatar;
using FireDemo.EditorTools;
using FireDemo.Health;
using FireDemo.Impact;
using FireDemo.Interaction;
using FireDemo.Player;
using UnityEditor;
using UnityEngine;

namespace FireDemo.Editor
{
    /// <summary>
    /// Будує модель желейного пожежника в <c>Player.prefab</c>: тулуб, голова з шоломом, «літаючі»
    /// рукавиці й чоботи (без рук і ніг). Замінює стару капсулу (Body, Visor, Fist) і підключає
    /// <see cref="PlayerAvatar"/>. Повторний запуск перебудовує модель. Меші — low-poly, flat shading.
    /// </summary>
    public static class PlayerModelBuilder
    {
        const string Root = "Assets/_Project";
        const string PrefabPath = Root + "/Prefabs/Player.prefab";
        const string MeshFolder = Root + "/Art/Player";
        const string ConfigPath = Root + "/Settings/AvatarConfig.asset";

        static Mesh _sphere, _cylinder;

        [MenuItem("FireDemo/Build Player Model")]
        public static void Build()
        {
            _sphere = LoadOrCreateMesh("LowPolySphere", CreateIcosphere);
            _cylinder = LoadOrCreateMesh("LowPolyCylinder", () => CreateCylinder(8));
            var config = LoadOrCreateConfig();

            var jacket = AssetDatabase.LoadAssetAtPath<Material>(Root + "/Materials/Player.mat");
            var pants = Lit("Player_Pants", new Color(0.18f, 0.2f, 0.26f));
            var stripe = Lit("Player_Stripe", new Color(0.85f, 0.95f, 0.2f));
            var skin = Lit("Player_Skin", new Color(1f, 0.78f, 0.62f));
            var nose = Lit("Player_Nose", new Color(0.95f, 0.55f, 0.45f));
            var dark = Lit("Player_Dark", new Color(0.08f, 0.08f, 0.1f));
            var mustache = Lit("Player_Mustache", new Color(0.35f, 0.2f, 0.1f));
            var badge = Lit("Player_Badge", new Color(1f, 0.8f, 0.2f));
            var glove = Lit("Player_Glove", new Color(0.55f, 0.4f, 0.2f));
            var tank = Lit("Player_Tank", new Color(0.75f, 0.78f, 0.8f));

            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                var head = root.transform.Find("Head");
                // Стара капсула, козирок, кулак і попередня модель — геть.
                foreach (var path in new[] { "Body", "Head/Visor", "Head/Fist", "Model", "HandL", "HandR", "FootL", "FootR" })
                {
                    var old = root.transform.Find(path);
                    if (old != null) Object.DestroyImmediate(old.gameObject);
                }

                var colored = new List<Renderer>();
                var body = new List<Renderer>();

                var model = Node("Model", root.transform, Vector3.zero);
                Part(body, "Pants", model, _sphere, new Vector3(0f, 0.5f, 0f), new Vector3(0.56f, 0.4f, 0.46f), pants);
                // Верх тіла з опорою в поясі — нахиляється за поглядом.
                const float waist = 0.65f;
                var upper = Node("Upper", model, new Vector3(0f, waist, 0f));
                colored.Add(Part(body, "Torso", upper, _sphere, new Vector3(0f, 0.88f - waist, 0f), new Vector3(0.66f, 0.78f, 0.52f), jacket));
                Part(body, "StripeLow", upper, _sphere, new Vector3(0f, 0.72f - waist, 0f), new Vector3(0.68f, 0.07f, 0.54f), stripe);
                Part(body, "StripeHigh", upper, _sphere, new Vector3(0f, 1.0f - waist, 0f), new Vector3(0.68f, 0.07f, 0.54f), stripe);
                Part(body, "Tank", upper, _cylinder, new Vector3(0f, 0.95f - waist, -0.31f), new Vector3(0.2f, 0.5f, 0.2f), tank);

                var headPivot = Node("HeadPivot", upper, new Vector3(0f, 1.3f - waist, 0f));
                Part(body, "Face", headPivot, _sphere, new Vector3(0f, 0.18f, 0.02f), new Vector3(0.36f, 0.36f, 0.34f), skin);
                Part(body, "EyeL", headPivot, _sphere, new Vector3(-0.07f, 0.22f, 0.18f), Vector3.one * 0.06f, dark);
                Part(body, "EyeR", headPivot, _sphere, new Vector3(0.07f, 0.22f, 0.18f), Vector3.one * 0.06f, dark);
                Part(body, "Nose", headPivot, _sphere, new Vector3(0f, 0.15f, 0.2f), Vector3.one * 0.08f, nose);
                Part(body, "Mustache", headPivot, _sphere, new Vector3(0f, 0.1f, 0.18f), new Vector3(0.18f, 0.05f, 0.06f), mustache);
                colored.Add(Part(body, "Helmet", headPivot, _sphere, new Vector3(0f, 0.32f, 0f), new Vector3(0.42f, 0.3f, 0.44f), jacket));
                colored.Add(Part(body, "Brim", headPivot, _cylinder, new Vector3(0f, 0.27f, -0.04f), new Vector3(0.56f, 0.03f, 0.62f), jacket));
                Part(body, "Badge", headPivot, _sphere, new Vector3(0f, 0.36f, 0.215f), new Vector3(0.1f, 0.1f, 0.03f), badge);

                var hands = new List<Renderer>();
                var handL = Hand("HandL", root.transform, -1, glove, hands);
                var handR = Hand("HandR", root.transform, 1, glove, hands);
                var footL = Node("FootL", root.transform, Vector3.zero);
                Part(body, "Boot", footL, _sphere, new Vector3(0f, 0.01f, 0.04f), new Vector3(0.21f, 0.16f, 0.34f), dark);
                var footR = Node("FootR", root.transform, Vector3.zero);
                Part(body, "Boot", footR, _sphere, new Vector3(0f, 0.01f, 0.04f), new Vector3(0.21f, 0.16f, 0.34f), dark);

                var avatar = root.GetComponent<PlayerAvatar>();
                if (avatar == null) avatar = root.AddComponent<PlayerAvatar>();
                Set(avatar, so =>
                {
                    so.FindProperty("_config").objectReferenceValue = config;
                    so.FindProperty("_model").objectReferenceValue = model;
                    so.FindProperty("_upperBody").objectReferenceValue = upper;
                    so.FindProperty("_headPivot").objectReferenceValue = headPivot;
                    so.FindProperty("_handLeft").objectReferenceValue = handL;
                    so.FindProperty("_handRight").objectReferenceValue = handR;
                    so.FindProperty("_footLeft").objectReferenceValue = footL;
                    so.FindProperty("_footRight").objectReferenceValue = footR;
                    so.FindProperty("_eyes").objectReferenceValue = head;
                    so.FindProperty("_controller").objectReferenceValue = root.GetComponent<PlayerController>();
                    so.FindProperty("_physicsBody").objectReferenceValue = root.GetComponent<PlayerPhysicsBody>();
                    so.FindProperty("_input").objectReferenceValue = root.GetComponent<PlayerInputReader>();
                    so.FindProperty("_interactor").objectReferenceValue = root.GetComponent<PlayerInteractor>();
                    so.FindProperty("_carrier").objectReferenceValue = root.GetComponent<PlayerCarrier>();
                    so.FindProperty("_punch").objectReferenceValue = root.GetComponent<PlayerPunch>();
                });

                // Колір гравця — куртка й шолом; власник бачить лише свої рукавиці, решту — тінню.
                Set(root.GetComponent<PlayerAppearance>(), so =>
                {
                    SetArray(so.FindProperty("_coloredRenderers"), colored);
                    SetArray(so.FindProperty("_hiddenForOwner"), body);
                });

                // Капсули більше немає — присід показує PlayerAvatar; кулак — права рукавиця.
                Set(root.GetComponent<PlayerController>(), so => so.FindProperty("_body").objectReferenceValue = null);
                Set(root.GetComponent<PlayerPunch>(), so => so.FindProperty("_fist").objectReferenceValue = null);

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                Debug.Log("[Avatar] Player model built");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        static Transform Hand(string name, Transform parent, int side, Material glove, List<Renderer> renderers)
        {
            var hand = Node(name, parent, Vector3.zero);
            Part(renderers, "Glove", hand, _sphere, Vector3.zero, new Vector3(0.2f, 0.17f, 0.22f), glove);
            Part(renderers, "Thumb", hand, _sphere, new Vector3(-side * 0.09f, 0.04f, 0.04f), new Vector3(0.09f, 0.09f, 0.11f), glove);
            return hand;
        }

        static Transform Node(string name, Transform parent, Vector3 position)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            return go.transform;
        }

        static Renderer Part(List<Renderer> list, string name, Transform parent, Mesh mesh, Vector3 position, Vector3 scale, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            list.Add(r);
            return r;
        }

        static void Set(Object target, System.Action<SerializedObject> edit)
        {
            if (target == null) return;
            var so = new SerializedObject(target);
            edit(so);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetArray(SerializedProperty property, List<Renderer> values)
        {
            property.arraySize = values.Count;
            for (int i = 0; i < values.Count; i++) property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }

        static AvatarConfig LoadOrCreateConfig()
        {
            var config = AssetDatabase.LoadAssetAtPath<AvatarConfig>(ConfigPath);
            if (config != null) return config;
            config = ScriptableObject.CreateInstance<AvatarConfig>();
            AssetDatabase.CreateAsset(config, ConfigPath);
            return config;
        }

        static Material Lit(string name, Color color)
        {
            string path = $"{Root}/Materials/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", 0.25f);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        static Mesh LoadOrCreateMesh(string name, System.Func<Mesh> create)
        {
            string path = $"{MeshFolder}/{name}.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh != null)
            {
                // Меші, створені до появи UV, — дописати (текстури тканини й шкіри).
                if (mesh.uv.Length == 0)
                {
                    SurfaceTextureBaker.ApplyWorldUv(mesh, Matrix4x4.identity);
                    EditorUtility.SetDirty(mesh);
                }
                return mesh;
            }
            if (!AssetDatabase.IsValidFolder(MeshFolder)) AssetDatabase.CreateFolder(Root + "/Art", "Player");
            mesh = create();
            mesh.name = name;
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        /// <summary>Ікосфера (1 поділ, 80 граней) діаметром 1 м, плоске затінення.</summary>
        static Mesh CreateIcosphere()
        {
            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            var v = new List<Vector3>
            {
                new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0),
                new(0, -1, t), new(0, 1, t), new(0, -1, -t), new(0, 1, -t),
                new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1),
            };
            int[] f =
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11,
                1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9,
                4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
            };
            var tris = new List<Vector3>();
            for (int i = 0; i < f.Length; i += 3)
            {
                Vector3 a = v[f[i]].normalized, b = v[f[i + 1]].normalized, c = v[f[i + 2]].normalized;
                Vector3 ab = (a + b).normalized, bc = (b + c).normalized, ca = (c + a).normalized;
                tris.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
            }
            for (int i = 0; i < tris.Count; i++) tris[i] *= 0.5f;
            return FlatMesh(tris);
        }

        /// <summary>Циліндр діаметром 1 м і висотою 1 м (центр у нулі), плоске затінення.</summary>
        static Mesh CreateCylinder(int sides)
        {
            var tris = new List<Vector3>();
            var top = Vector3.up * 0.5f;
            var bottom = Vector3.down * 0.5f;
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
                var p0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * 0.5f;
                var p1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * 0.5f;
                tris.AddRange(new[] { top, top + p1, top + p0 });
                tris.AddRange(new[] { bottom, bottom + p0, bottom + p1 });
                tris.AddRange(new[] { bottom + p0, top + p0, top + p1, bottom + p0, top + p1, bottom + p1 });
            }
            return FlatMesh(tris);
        }

        // Опуклий меш із центром у нулі: кожну грань розвертаємо назовні (Unity — за годинниковою).
        static Mesh FlatMesh(List<Vector3> vertices)
        {
            for (int i = 0; i < vertices.Count; i += 3)
            {
                Vector3 a = vertices[i], b = vertices[i + 1], c = vertices[i + 2];
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), a + b + c) < 0f)
                {
                    vertices[i + 1] = c;
                    vertices[i + 2] = b;
                }
            }
            var indices = new int[vertices.Count];
            for (int i = 0; i < indices.Length; i++) indices[i] = i;
            var mesh = new Mesh();
            mesh.SetVertices(vertices);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            // UV у метрах box-проєкцією (грані окремі) — під текстури тканини, шкіри, фарби.
            SurfaceTextureBaker.ApplyWorldUv(mesh, Matrix4x4.identity);
            return mesh;
        }
    }
}
