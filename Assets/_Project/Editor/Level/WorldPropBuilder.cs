using System.Collections.Generic;
using FireDemo.Interaction;
using UnityEditor;
using UnityEngine;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Префаби фізичних предметів локації (<c>Prefabs/Props/World/&lt;Key&gt;.prefab</c>): мережеве тіло
    /// (NetworkObject, NetworkTransform, Rigidbody, NetworkRigidbody) + <see cref="CarryableBody"/>, легкі — ще й
    /// <see cref="PickupItem"/>. Модель Kenney або процедурна — дочірній Visual; півот — по центру низу, тож
    /// точка спавну стоїть на підлозі. Колайдер — коробка за габаритами; у столів — стільниця + опора
    /// (щоб стільці під столом не перетиналися з ним). Префаби реєструються в NetworkPrefabsList.
    /// </summary>
    public sealed class WorldPropBuilder
    {
        const string Root = "Assets/_Project";
        const string Folder = Root + "/Prefabs/Props/World";
        const string ConfigPath = Root + "/Settings/WorldPropsConfig.asset";
        public const string MergedMeshesPath = Root + "/Art/Props/WorldPropMergedMeshes.asset";
        const string FurnitureKit = "Assets/ThirdParty/Kenney/FurnitureKit/Models/";

        static readonly Dictionary<string, string> SpecialModels = new()
        {
            { "cone", "Assets/ThirdParty/Kenney/CarKit/Models/cone.fbx" },
            { "dumpster", "Assets/ThirdParty/Kenney/CityKitRoads/Models/dumpster.fbx" },
        };

        readonly WorldPropsConfig _config;
        readonly InteractionConfig _interaction;
        readonly Dictionary<string, GameObject> _built = new();
        readonly Dictionary<string, Material> _materials = new();

        public WorldPropBuilder()
        {
            _config = AssetDatabase.LoadAssetAtPath<WorldPropsConfig>(ConfigPath);
            if (_config == null)
            {
                _config = ScriptableObject.CreateInstance<WorldPropsConfig>();
                AssetDatabase.CreateAsset(_config, ConfigPath);
            }
            _interaction = AssetDatabase.LoadAssetAtPath<InteractionConfig>(Root + "/Settings/InteractionConfig.asset");
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder(Root + "/Prefabs/Props", "World");
        }

        /// <summary>Чи предмет фізичний (є в <see cref="WorldPropsConfig"/>).</summary>
        public bool IsPhysical(string key) => _config.TryGet(key, out _);

        /// <summary>Префаб фізичного предмета (збирається один раз за побудову рівня) або null, якщо предмет статичний.</summary>
        public GameObject Get(string key)
        {
            if (_built.TryGetValue(key, out var cached)) return cached;
            if (!_config.TryGet(key, out var entry)) return null;

            var root = PropPrefabBuilder.NewNetworkBody(key, entry.Mass, entry.Pickup,
                entry.Mass < 10f ? CollisionDetectionMode.ContinuousSpeculative : CollisionDetectionMode.Discrete);
            root.GetComponent<Rigidbody>().angularDamping = 0.5f;
            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            if (!BuildProcedural(key, visual) && !BuildModel(key, visual))
            {
                Object.DestroyImmediate(root);
                _built[key] = null;
                return null;
            }

            // Півот — центр низу габаритів.
            var bounds = LocalBounds(visual.gameObject, root.transform);
            visual.localPosition = new Vector3(-bounds.center.x, -bounds.min.y, -bounds.center.z);
            bounds.center += visual.localPosition;
            AddColliders(root, key, bounds);
            // Центр мас низько (третина висоти): меблі не перекидаються від дотику, а встають, як неваляйки.
            var body = root.GetComponent<Rigidbody>();
            body.automaticCenterOfMass = false;
            body.centerOfMass = new Vector3(bounds.center.x, bounds.size.y * 0.3f, bounds.center.z);

            if (entry.Powered) root.AddComponent<FireDemo.Electric.PoweredDevice>();
            // Кинутий стілець чи тумба б'є: ламає вікна й двері, ранить гравців.
            PropPrefabBuilder.AddImpact(root);
            string display = Display(key);
            if (entry.Pickup) PropPrefabBuilder.AddPickup(root, _interaction, display, canStow: false);
            else PropPrefabBuilder.AddCarryable(root, _interaction, display);
            // Горить — стан вогню на мережевому тілі (метал, кераміка, скло — ні).
            var fireMaterial = FireMaterialPresets.ForModel(key);
            if (fireMaterial != null)
            {
                root.AddComponent<FireDemo.Fire.Flammable>().Setup(fireMaterial);
                root.AddComponent<FireDemo.Fire.FlammableBody>();
            }

            // Процедурні частини (ніжки, дошки) — один меш на матеріал; меші — у спільному асеті.
            PartMerger.Merge(visual, PartMerger.MeshStore(MergedMeshesPath));
            GameObject prefab;
            try { prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{Folder}/{key}.prefab"); }
            finally { Object.DestroyImmediate(root); }
            M1SceneBuilder.RegisterNetworkPrefab(prefab);
            _built[key] = prefab;
            return prefab;
        }

        bool BuildModel(string key, Transform visual)
        {
            string path = SpecialModels.TryGetValue(key, out var special) ? special : $"{FurnitureKit}{key}.fbx";
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (model == null)
            {
                Debug.LogWarning($"[Setup] World prop model not found: {path}");
                return false;
            }
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model, visual);
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            foreach (var c in instance.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            return true;
        }

        // Процедурні предмети вулиці.
        bool BuildProcedural(string key, Transform visual)
        {
            var metal = Mat("Tower_EscapeMetal", new Color(0.16f, 0.17f, 0.18f));
            var wood = Mat("Street_BenchWood", new Color(0.5f, 0.34f, 0.2f));
            switch (key)
            {
                case "StreetBin":
                    Part(visual, PrimitiveType.Cylinder, new Vector3(0f, 0.45f, 0f), new Vector3(0.5f, 0.45f, 0.5f), metal);
                    Part(visual, PrimitiveType.Cylinder, new Vector3(0f, 0.92f, 0f), new Vector3(0.54f, 0.03f, 0.54f), Mat("Street_Metal", new Color(0.25f, 0.27f, 0.29f)));
                    return true;
                case "StreetBench":
                    Part(visual, PrimitiveType.Cube, new Vector3(0f, 0.45f, 0f), new Vector3(1.8f, 0.06f, 0.45f), wood);
                    Part(visual, PrimitiveType.Cube, new Vector3(0f, 0.8f, -0.22f), new Vector3(1.8f, 0.4f, 0.05f), wood);
                    foreach (float x in new[] { -0.75f, 0.75f })
                        Part(visual, PrimitiveType.Cube, new Vector3(x, 0.22f, 0f), new Vector3(0.06f, 0.45f, 0.45f), metal);
                    return true;
                case "Pallet":
                    for (int i = 0; i < 5; i++)
                        Part(visual, PrimitiveType.Cube, new Vector3(-0.5f + i * 0.25f, 0.11f, 0f), new Vector3(0.14f, 0.02f, 1f), wood);
                    foreach (float z in new[] { -0.42f, 0f, 0.42f })
                        Part(visual, PrimitiveType.Cube, new Vector3(0f, 0.05f, z), new Vector3(1.2f, 0.1f, 0.12f), wood);
                    return true;
                case "Sawhorse":
                    var red = Mat("Street_BarrierRed", new Color(0.8f, 0.14f, 0.1f));
                    var white = Mat("Street_MarkingWhite", new Color(0.86f, 0.86f, 0.84f));
                    foreach (float x in new[] { -1.4f, 1.4f })
                    {
                        Part(visual, PrimitiveType.Cube, new Vector3(x, 0.55f, 0.18f), new Vector3(0.08f, 1.1f, 0.08f), metal, Quaternion.Euler(-12f, 0f, 0f));
                        Part(visual, PrimitiveType.Cube, new Vector3(x, 0.55f, -0.18f), new Vector3(0.08f, 1.1f, 0.08f), metal, Quaternion.Euler(12f, 0f, 0f));
                    }
                    foreach (float y in new[] { 0.6f, 1.0f })
                    for (int i = 0; i < 8; i++)
                        Part(visual, PrimitiveType.Cube, new Vector3(-1.4f + i * 0.4f, y, 0f), new Vector3(0.4f, 0.22f, 0.05f), i % 2 == 0 ? red : white);
                    return true;
            }
            return false;
        }

        static void AddColliders(GameObject root, string key, Bounds b)
        {
            bool table = key.StartsWith("table") || key == "desk" || key == "sideTable";
            if (!table)
            {
                var box = root.AddComponent<BoxCollider>();
                box.center = b.center;
                box.size = b.size;
                return;
            }
            // Стільниця на всю площу + чотири ніжки по кутах — стоїть стійко, а під столом місце для стільців.
            const float top = 0.08f, leg = 0.08f;
            var slab = root.AddComponent<BoxCollider>();
            slab.center = new Vector3(b.center.x, b.max.y - top * 0.5f, b.center.z);
            slab.size = new Vector3(b.size.x, top, b.size.z);
            float legHeight = b.max.y - top;
            foreach (float sx in new[] { -1f, 1f })
            foreach (float sz in new[] { -1f, 1f })
            {
                var c = root.AddComponent<BoxCollider>();
                c.center = new Vector3(b.center.x + sx * (b.extents.x - leg), legHeight * 0.5f, b.center.z + sz * (b.extents.z - leg));
                c.size = new Vector3(leg * 2f, legHeight, leg * 2f);
            }
        }

        static void Part(Transform parent, PrimitiveType type, Vector3 position, Vector3 scale, Material material, Quaternion? rotation = null)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = "Part";
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localRotation = rotation ?? Quaternion.identity;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        Material Mat(string name, Color color)
        {
            if (_materials.TryGetValue(name, out var m)) return m;
            string path = $"{Root}/Materials/{name}.mat";
            m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find(MaterialShaders.Lit));
                m.SetColor("_BaseColor", color);
                AssetDatabase.CreateAsset(m, path);
            }
            _materials[name] = m;
            return m;
        }

        // «chairDesk» → «chair desk» для підказки.
        static string Display(string key)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in key)
            {
                if (char.IsUpper(c) && sb.Length > 0) sb.Append(' ');
                sb.Append(char.ToLowerInvariant(c));
            }
            return sb.ToString().Replace("street ", "");
        }

        static Bounds LocalBounds(GameObject go, Transform space)
        {
            var bounds = new Bounds();
            bool first = true;
            foreach (var filter in go.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.sharedMesh == null) continue;
                var b = filter.sharedMesh.bounds;
                var m = space.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = m.MultiplyPoint3x4(corner);
                    if (first) { bounds = new Bounds(p, Vector3.zero); first = false; }
                    else bounds.Encapsulate(p);
                }
            }
            return bounds;
        }
    }
}
