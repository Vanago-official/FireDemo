using System.Collections.Generic;
using FireDemo.Interaction;
using FireDemo.Tools;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEditor;
using UnityEngine;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Префаби динамічних предметів (камінь, ящик, тестовий інструмент) з примітивів.
    /// Фізика — серверна: NetworkTransform (Server) + NetworkRigidbody.
    /// </summary>
    public static class PropPrefabBuilder
    {
        const string Root = "Assets/_Project";
        const string PrefabFolder = Root + "/Prefabs/Props";

        /// <summary>Будує всі префаби. Ключ — префікс імені точки в PropPoints.</summary>
        public static Dictionary<string, GameObject> BuildAll(InteractionConfig config)
        {
            if (!AssetDatabase.IsValidFolder(PrefabFolder)) AssetDatabase.CreateFolder(Root + "/Prefabs", "Props");

            var rockMat = LitMaterial("Prop_Rock", new Color(0.36f, 0.36f, 0.38f));
            var crateMat = LitMaterial("Prop_Crate", new Color(0.66f, 0.5f, 0.32f));
            var toolMat = LitMaterial("Prop_Tool", new Color(1f, 0.5f, 0.1f));
            var markerMat = UnlitMaterial("Prop_PingMarker", new Color(1f, 0.25f, 0.2f));

            return new Dictionary<string, GameObject>
            {
                ["Rock"] = BuildRock(config, rockMat),
                ["Crate"] = BuildCrate(config, crateMat),
                ["TestTool"] = BuildTestTool(config, toolMat, markerMat),
            };
        }

        static GameObject BuildRock(InteractionConfig config, Material material)
        {
            var root = NewNetworkBody("Rock", mass: 1.5f, pickup: true, CollisionDetectionMode.ContinuousDynamic);
            root.AddComponent<SphereCollider>().radius = 0.15f;
            Visual(root.transform, PrimitiveType.Sphere, Vector3.zero, Vector3.one * 0.3f, material);
            AddPickup(root, config, "rock");
            return Save(root);
        }

        static GameObject BuildCrate(InteractionConfig config, Material material)
        {
            var root = NewNetworkBody("Crate", mass: 15f, pickup: false, CollisionDetectionMode.Discrete);
            root.AddComponent<BoxCollider>().size = Vector3.one * 0.8f;
            Visual(root.transform, PrimitiveType.Cube, Vector3.zero, Vector3.one * 0.8f, material);
            AddCarryable(root, config, "crate");
            return Save(root);
        }

        static GameObject BuildTestTool(InteractionConfig config, Material material, Material markerMaterial)
        {
            var root = NewNetworkBody("TestTool", mass: 2f, pickup: true, CollisionDetectionMode.ContinuousDynamic);
            var box = root.AddComponent<BoxCollider>();
            box.size = new Vector3(0.12f, 0.12f, 0.55f);
            Visual(root.transform, PrimitiveType.Cube, Vector3.zero, new Vector3(0.1f, 0.1f, 0.45f), material);
            Visual(root.transform, PrimitiveType.Sphere, new Vector3(0f, 0f, 0.24f), Vector3.one * 0.12f, markerMaterial);
            AddPickup(root, config, "test tool");

            var tool = root.AddComponent<TestTool>();
            var so = new SerializedObject(tool);
            so.FindProperty("_markerMaterial").objectReferenceValue = markerMaterial;
            so.ApplyModifiedPropertiesWithoutUndo();
            return Save(root);
        }

        // ---------- Спільне ----------

        static GameObject NewNetworkBody(string name, float mass, bool pickup, CollisionDetectionMode collisions)
        {
            var root = new GameObject(name);
            root.AddComponent<NetworkObject>();

            var nt = root.AddComponent<NetworkTransform>();
            nt.AuthorityMode = NetworkTransform.AuthorityModes.Server;
            nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
            nt.Interpolate = true;
            // Предмет у руках — дитина гравця: синхронізуємо локальні координати.
            nt.SwitchTransformSpaceWhenParented = pickup;

            var body = root.AddComponent<Rigidbody>();
            body.mass = mass;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = collisions;

            root.AddComponent<NetworkRigidbody>();
            return root;
        }

        static void AddPickup(GameObject root, InteractionConfig config, string displayName)
        {
            var pickup = root.AddComponent<PickupItem>();
            var so = new SerializedObject(pickup);
            so.FindProperty("_displayName").stringValue = displayName;
            so.ApplyModifiedPropertiesWithoutUndo();
            // Предмет з руки теж можна нести перед прицілом (ЛКМ) — напр. передати другу.
            AddCarryable(root, config, displayName);
        }

        static void AddCarryable(GameObject root, InteractionConfig config, string displayName)
        {
            var carryable = root.AddComponent<CarryableBody>();
            var so = new SerializedObject(carryable);
            so.FindProperty("_config").objectReferenceValue = config;
            so.FindProperty("_displayName").stringValue = displayName;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void Visual(Transform parent, PrimitiveType type, Vector3 position, Vector3 scale, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = "Mesh";
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        static GameObject Save(GameObject root)
        {
            try
            {
                return PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabFolder}/{root.name}.prefab");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        static Material LitMaterial(string name, Color color) => MaterialWithShader(name, color, "Universal Render Pipeline/Lit");

        static Material UnlitMaterial(string name, Color color) => MaterialWithShader(name, color, "Universal Render Pipeline/Unlit");

        static Material MaterialWithShader(string name, Color color, string shader)
        {
            string path = $"{Root}/Materials/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            material = new Material(Shader.Find(shader));
            material.SetColor("_BaseColor", color);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }
    }
}
