using System.Collections.Generic;
using FireDemo.Axe;
using FireDemo.Electric;
using FireDemo.Extinguish;
using FireDemo.Hose;
using FireDemo.Interaction;
using FireDemo.Rope;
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

        const string RopeConfigPath = Root + "/Settings/RopeConfig.asset";

        /// <summary>Спільний конфіг фізичних мотузок (рукав, дріт, шнур фена); створює, якщо немає.</summary>
        public static RopeConfig LoadOrCreateRopeConfig()
        {
            var config = AssetDatabase.LoadAssetAtPath<RopeConfig>(RopeConfigPath);
            if (config != null) return config;
            config = ScriptableObject.CreateInstance<RopeConfig>();
            AssetDatabase.CreateAsset(config, RopeConfigPath);
            return config;
        }

        /// <summary>Мотузку на цьому об'єкті можна схопити в будь-якій точці (<see cref="RopeHandle"/>).</summary>
        public static RopeHandle AddRopeHandle(GameObject root, string displayName)
        {
            var handle = root.AddComponent<RopeHandle>();
            var so = new SerializedObject(handle);
            so.FindProperty("_displayName").stringValue = displayName;
            so.FindProperty("_config").objectReferenceValue = LoadOrCreateRopeConfig();
            so.ApplyModifiedPropertiesWithoutUndo();
            return handle;
        }

        /// <summary>Ключ префаба уламка в словнику <see cref="BuildAll"/>.</summary>
        public const string WoodFragmentKey = "WoodFragment";
        public const string GlassFragmentKey = "GlassFragment";

        /// <summary>Будує всі префаби. Ключ — префікс імені точки в PropPoints.</summary>
        public static Dictionary<string, GameObject> BuildAll(InteractionConfig config, ElectricConfig electricConfig,
            HoseConfig hoseConfig, AxeConfig axeConfig)
        {
            if (!AssetDatabase.IsValidFolder(PrefabFolder)) AssetDatabase.CreateFolder(Root + "/Prefabs", "Props");
            SprayConfigBuilder.LoadOrCreate();
            SprayVfxBuilder.BuildAll();

            var rockMat = LitMaterial("Prop_Rock", new Color(0.36f, 0.36f, 0.38f));
            var crateMat = LitMaterial("Prop_Crate", new Color(0.66f, 0.5f, 0.32f));
            var toolMat = LitMaterial("Prop_Tool", new Color(1f, 0.5f, 0.1f));
            var markerMat = UnlitMaterial("Prop_PingMarker", new Color(1f, 0.25f, 0.2f));
            var dryerMat = LitMaterial("Prop_HairDryer", new Color(1f, 0.5f, 0.72f));
            var wireMat = LitMaterial("Prop_WireTip", new Color(0.15f, 0.15f, 0.16f));
            var copperMat = LitMaterial("Prop_Copper", new Color(0.85f, 0.5f, 0.25f));

            return new Dictionary<string, GameObject>
            {
                ["Rock"] = BuildRock(config, rockMat),
                ["Crate"] = BuildCrate(config, crateMat),
                ["TestTool"] = BuildTestTool(config, toolMat, markerMat),
                ["HairDryer"] = BuildHairDryer(config, dryerMat),
                ["LiveWire"] = BuildLiveWire(config, electricConfig, wireMat, copperMat),
                ["Sprayer"] = BuildSprayer(config),
                ["WaterExtinguisher"] = BuildExtinguisher(config, "WaterExtinguisher", "water extinguisher",
                    SprayConfigBuilder.Water, new Color(0.3f, 0.55f, 1f)),
                // Пінний вогнегасник; префаб і точки спавну лишились з назвою PowderExtinguisher.
                ["PowderExtinguisher"] = BuildExtinguisher(config, "PowderExtinguisher", "foam extinguisher",
                    SprayConfigBuilder.Foam, new Color(0.95f, 0.95f, 0.9f)),
                ["Bucket"] = BuildBucket(config),
                ["Hose"] = BuildHose(config, hoseConfig),
                ["Axe"] = BuildAxe(config, axeConfig),
                // Без точок спавну: уламки спавнить DebrisSystem.
                [WoodFragmentKey] = BuildWoodFragment(config, crateMat),
                [GlassFragmentKey] = BuildGlassFragment(config),
            };
        }

        const string RockModelPath = "Assets/ThirdParty/Kenney/NatureKit/Models/stone_smallA.fbx";
        const string RockMaterialPath = Root + "/Materials/Kenney/Kenney_stone.mat";

        /// <summary>
        /// Камінь — модель Kenney ~0.3 м з опуклим колайдером за її формою: грані не дають котитися,
        /// як котилася сфера. Без моделі — сфера-примітив (запасний варіант).
        /// </summary>
        static GameObject BuildRock(InteractionConfig config, Material material)
        {
            var root = NewNetworkBody("Rock", mass: 1.5f, pickup: true, CollisionDetectionMode.ContinuousDynamic);
            root.GetComponent<Rigidbody>().angularDamping = 0.4f;
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(RockModelPath);
            if (mesh != null)
            {
                var visual = new GameObject("Visual");
                visual.transform.SetParent(root.transform, false);
                visual.transform.localPosition = new Vector3(0f, -0.15f, 0f);
                visual.transform.localScale = new Vector3(0.29f, 0.52f, 0.29f);
                visual.AddComponent<MeshFilter>().sharedMesh = mesh;
                var stone = AssetDatabase.LoadAssetAtPath<Material>(RockMaterialPath);
                visual.AddComponent<MeshRenderer>().sharedMaterial = stone != null ? stone : material;
                var collider = visual.AddComponent<MeshCollider>();
                collider.sharedMesh = mesh;
                collider.convex = true;
            }
            else
            {
                root.AddComponent<SphereCollider>().radius = 0.15f;
                Visual(root.transform, PrimitiveType.Sphere, Vector3.zero, Vector3.one * 0.3f, material);
            }
            AddPickup(root, config, "rock");
            return Save(root);
        }

        static GameObject BuildCrate(InteractionConfig config, Material material)
        {
            var root = NewNetworkBody("Crate", mass: 15f, pickup: false, CollisionDetectionMode.Discrete);
            var collider = root.AddComponent<BoxCollider>();
            collider.size = Vector3.one * 0.8f;
            Visual(root.transform, PrimitiveType.Cube, Vector3.zero, Vector3.one * 0.8f, material);
            AddCarryable(root, config, "crate");

            // Сокирою — 3 удари, розлітається трісками і зникає (PropSpawner поверне наступного раунду).
            var breakable = root.AddComponent<Breakable>();
            var so = new SerializedObject(breakable);
            so.FindProperty("_displayName").stringValue = "crate";
            so.FindProperty("_hitsToBreak").intValue = 3;
            so.FindProperty("_despawnOnBreak").boolValue = true;
            so.FindProperty("_debris").objectReferenceValue = SprayVfxBuilder.WoodChips;
            so.FindProperty("_debrisCount").intValue = 35;
            so.FindProperty("_fragmentCount").intValue = 4;
            var renderers = so.FindProperty("_renderers");
            renderers.arraySize = 1;
            renderers.GetArrayElementAtIndex(0).objectReferenceValue = root.GetComponentInChildren<MeshRenderer>();
            var colliders = so.FindProperty("_colliders");
            colliders.arraySize = 1;
            colliders.GetArrayElementAtIndex(0).objectReferenceValue = collider;
            so.ApplyModifiedPropertiesWithoutUndo();
            return Save(root);
        }

        /// <summary>
        /// Уламок-дошка: куб 1×1×1, розмір задає масштаб при спавні (<c>DebrisSystem</c>), тож масштаб синхронізується.
        /// Можна підняти, кинути, покласти в інвентар.
        /// </summary>
        static GameObject BuildWoodFragment(InteractionConfig config, Material material)
        {
            var root = NewNetworkBody(WoodFragmentKey, mass: 1f, pickup: true, CollisionDetectionMode.ContinuousSpeculative);
            var nt = root.GetComponent<NetworkTransform>();
            nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = true;
            root.AddComponent<BoxCollider>().size = Vector3.one;
            Visual(root.transform, PrimitiveType.Cube, Vector3.zero, Vector3.one, material);
            AddPickup(root, config, "plank");
            return Save(root);
        }

        /// <summary>Великий шматок скла: тонка плитка 1×1×1 (розмір — масштаб), можна підняти й нести.</summary>
        static GameObject BuildGlassFragment(InteractionConfig config)
        {
            var root = NewNetworkBody(GlassFragmentKey, mass: 1.2f, pickup: true, CollisionDetectionMode.ContinuousSpeculative);
            var nt = root.GetComponent<NetworkTransform>();
            nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = true;
            root.AddComponent<BoxCollider>().size = Vector3.one;
            var material = AssetDatabase.LoadAssetAtPath<Material>(Root + "/Materials/Street_ShopGlass.mat")
                ?? LitMaterial("Prop_Glass", new Color(0.7f, 0.85f, 0.95f));
            Visual(root.transform, PrimitiveType.Cube, Vector3.zero, Vector3.one, material);
            AddPickup(root, config, "glass shard");
            // Трикутна форма (замість куба) — вибирається на спавні за NetworkObjectId.
            root.AddComponent<FireDemo.Axe.GlassFragmentShape>();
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

        /// <summary>Фен: корпус, ручка, сопло; шнур з вилкою звисає, коли не в розетці.</summary>
        static GameObject BuildHairDryer(InteractionConfig config, Material material)
        {
            var root = NewNetworkBody("HairDryer", mass: 0.6f, pickup: true, CollisionDetectionMode.ContinuousDynamic);
            var box = root.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, -0.02f, 0f);
            box.size = new Vector3(0.1f, 0.22f, 0.26f);
            Visual(root.transform, PrimitiveType.Cube, new Vector3(0f, 0.03f, 0f), new Vector3(0.09f, 0.09f, 0.22f), material);
            Visual(root.transform, PrimitiveType.Cube, new Vector3(0f, -0.06f, -0.05f), new Vector3(0.06f, 0.14f, 0.06f), material);
            var nozzle = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            nozzle.name = "Nozzle";
            Object.DestroyImmediate(nozzle.GetComponent<Collider>());
            nozzle.transform.SetParent(root.transform, false);
            nozzle.transform.localPosition = new Vector3(0f, 0.03f, 0.13f);
            nozzle.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            nozzle.transform.localScale = new Vector3(0.06f, 0.03f, 0.06f);
            nozzle.GetComponent<MeshRenderer>().sharedMaterial = material;
            AddPickup(root, config, "hair dryer");

            var cordAnchor = new GameObject("CordAnchor").transform;
            cordAnchor.SetParent(root.transform, false);
            cordAnchor.localPosition = new Vector3(0f, -0.13f, -0.05f);
            var cordGo = new GameObject("DanglingCord");
            cordGo.transform.SetParent(root.transform, false);
            var cord = ElectricVfxBuilder.AddCable(cordGo, 0.03f);

            var dryer = root.AddComponent<HairDryer>();
            var so = new SerializedObject(dryer);
            so.FindProperty("_cordAnchor").objectReferenceValue = cordAnchor;
            so.FindProperty("_danglingCord").objectReferenceValue = cord;
            so.ApplyModifiedPropertiesWithoutUndo();
            return Save(root);
        }

        /// <summary>Кінець дроту від опори: ізольований наконечник з мідними жилами, іскрить під струмом.</summary>
        static GameObject BuildLiveWire(InteractionConfig config, ElectricConfig electricConfig, Material material, Material copper)
        {
            var root = NewNetworkBody("LiveWire", mass: 1f, pickup: true, CollisionDetectionMode.ContinuousDynamic);
            var capsule = root.AddComponent<CapsuleCollider>();
            capsule.direction = 2;
            capsule.radius = 0.05f;
            capsule.height = 0.35f;
            var tip = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            tip.name = "Tip";
            Object.DestroyImmediate(tip.GetComponent<Collider>());
            tip.transform.SetParent(root.transform, false);
            tip.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            tip.transform.localScale = new Vector3(0.06f, 0.14f, 0.06f);
            tip.GetComponent<MeshRenderer>().sharedMaterial = material;
            Visual(root.transform, PrimitiveType.Sphere, new Vector3(0f, 0f, 0.16f), Vector3.one * 0.07f, copper);
            AddPickup(root, config, "live wire", canStow: false);

            var tail = new GameObject("Tail").transform;
            tail.SetParent(root.transform, false);
            tail.localPosition = new Vector3(0f, 0f, -0.14f);
            var lineGo = new GameObject("Line");
            lineGo.transform.SetParent(root.transform, false);
            var line = ElectricVfxBuilder.AddCable(lineGo, 0.05f);

            var sparks = (ParticleSystem)PrefabUtility.InstantiatePrefab(ElectricVfxBuilder.Sparks, root.transform);
            sparks.transform.localPosition = new Vector3(0f, 0f, 0.16f);
            var shape = sparks.shape;
            shape.radius = 0.04f;
            var emission = sparks.emission;
            emission.rateOverTime = 15f;

            var wire = root.AddComponent<LiveWire>();
            var so = new SerializedObject(wire);
            so.FindProperty("_config").objectReferenceValue = electricConfig;
            so.FindProperty("_line").objectReferenceValue = line;
            so.FindProperty("_sparks").objectReferenceValue = sparks;
            so.FindProperty("_tail").objectReferenceValue = tail;
            so.FindProperty("_rope").objectReferenceValue = LoadOrCreateRopeConfig();
            so.FindProperty("_handle").objectReferenceValue = AddRopeHandle(root, "wire");
            so.ApplyModifiedPropertiesWithoutUndo();
            return Save(root);
        }

        // ---------- Спреї ----------

        /// <summary>Пульверизатор: пляшечка з головкою і соплом уперед.</summary>
        static GameObject BuildSprayer(InteractionConfig config)
        {
            var bottleMat = LitMaterial("Prop_Sprayer", new Color(0.55f, 0.85f, 0.95f));
            var headMat = LitMaterial("Prop_SprayerHead", new Color(0.95f, 0.95f, 0.95f));

            var root = NewNetworkBody("Sprayer", mass: 0.4f, pickup: true, CollisionDetectionMode.ContinuousDynamic);
            var capsule = root.AddComponent<CapsuleCollider>();
            capsule.direction = 1;
            capsule.radius = 0.05f;
            capsule.height = 0.28f;
            Visual(root.transform, PrimitiveType.Cylinder, new Vector3(0f, -0.03f, 0f), new Vector3(0.09f, 0.1f, 0.09f), bottleMat);
            Visual(root.transform, PrimitiveType.Cube, new Vector3(0f, 0.1f, 0.01f), new Vector3(0.05f, 0.06f, 0.08f), headMat);
            Visual(root.transform, PrimitiveType.Cube, new Vector3(0f, 0.05f, -0.01f), new Vector3(0.02f, 0.06f, 0.02f), headMat);
            AddPickup(root, config, "sprayer");
            AddSpray(root, SprayConfigBuilder.Sprayer, SprayVfxBuilder.Mist, new Vector3(0f, 0.11f, 0.06f));
            return Save(root);
        }

        /// <summary>Вогнегасник: червоний балон, смуга кольору агента, головка з соплом уперед.</summary>
        static GameObject BuildExtinguisher(InteractionConfig config, string name, string displayName,
            SprayConfig sprayConfig, Color bandColor)
        {
            var bodyMat = LitMaterial("Prop_Extinguisher", new Color(0.85f, 0.1f, 0.08f));
            var headMat = LitMaterial("Prop_ExtinguisherHead", new Color(0.15f, 0.15f, 0.16f));
            var bandMat = LitMaterial($"Prop_{name}Band", bandColor);

            var root = NewNetworkBody(name, mass: 4f, pickup: true, CollisionDetectionMode.ContinuousDynamic);
            var capsule = root.AddComponent<CapsuleCollider>();
            capsule.direction = 1;
            capsule.radius = 0.09f;
            capsule.height = 0.5f;
            Visual(root.transform, PrimitiveType.Cylinder, new Vector3(0f, -0.03f, 0f), new Vector3(0.16f, 0.2f, 0.16f), bodyMat);
            Visual(root.transform, PrimitiveType.Cylinder, new Vector3(0f, 0f, 0f), new Vector3(0.165f, 0.04f, 0.165f), bandMat);
            Visual(root.transform, PrimitiveType.Cube, new Vector3(0f, 0.2f, 0.02f), new Vector3(0.05f, 0.06f, 0.1f), headMat);
            Visual(root.transform, PrimitiveType.Cube, new Vector3(0f, 0.2f, 0.1f), new Vector3(0.03f, 0.03f, 0.08f), headMat);
            AddPickup(root, config, displayName);
            var vfx = sprayConfig.FoamPerSecond > 0f ? SprayVfxBuilder.Foam : SprayVfxBuilder.Water;
            AddSpray(root, sprayConfig, vfx, new Vector3(0f, 0.2f, 0.15f));
            return Save(root);
        }

        /// <summary>Відро: оцинкований циліндр з ручкою; диск усередині показує воду чи пісок.</summary>
        static GameObject BuildBucket(InteractionConfig config)
        {
            var metal = LitMaterial("Prop_Bucket", new Color(0.62f, 0.66f, 0.7f));
            var waterMat = LitMaterial("Prop_BucketWater", new Color(0.25f, 0.5f, 0.9f));
            var sandMat = LitMaterial("Prop_BucketSand", new Color(0.86f, 0.74f, 0.45f));

            var root = NewNetworkBody("Bucket", mass: 1.5f, pickup: true, CollisionDetectionMode.ContinuousDynamic);
            // Бокс за габаритами циліндра: пласке дно, відро стоїть і не котиться, як куля (капсула r=0.15 h=0.32 нею й була).
            var box = root.AddComponent<BoxCollider>();
            box.size = new Vector3(0.28f, 0.28f, 0.28f);
            Visual(root.transform, PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.3f, 0.14f, 0.3f), metal);
            Visual(root.transform, PrimitiveType.Cube, new Vector3(0f, 0.2f, 0f), new Vector3(0.32f, 0.02f, 0.02f), metal);
            Visual(root.transform, PrimitiveType.Cube, new Vector3(-0.155f, 0.17f, 0f), new Vector3(0.02f, 0.08f, 0.02f), metal);
            Visual(root.transform, PrimitiveType.Cube, new Vector3(0.155f, 0.17f, 0f), new Vector3(0.02f, 0.08f, 0.02f), metal);

            var content = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            content.name = "Content";
            Object.DestroyImmediate(content.GetComponent<Collider>());
            content.transform.SetParent(root.transform, false);
            content.transform.localPosition = new Vector3(0f, 0.142f, 0f);
            content.transform.localScale = new Vector3(0.27f, 0.002f, 0.27f);
            var contentRenderer = content.GetComponent<MeshRenderer>();
            contentRenderer.sharedMaterial = waterMat;
            contentRenderer.enabled = false;
            AddPickup(root, config, "bucket");

            var waterSplash = (ParticleSystem)PrefabUtility.InstantiatePrefab(SprayVfxBuilder.SplashWater, root.transform);
            var sandSplash = (ParticleSystem)PrefabUtility.InstantiatePrefab(SprayVfxBuilder.SplashSand, root.transform);

            var tool = root.AddComponent<BucketTool>();
            var so = new SerializedObject(tool);
            so.FindProperty("_config").objectReferenceValue = SprayConfigBuilder.Bucket;
            so.FindProperty("_contentRenderer").objectReferenceValue = contentRenderer;
            so.FindProperty("_waterMaterial").objectReferenceValue = waterMat;
            so.FindProperty("_sandMaterial").objectReferenceValue = sandMat;
            so.FindProperty("_waterSplash").objectReferenceValue = waterSplash;
            so.FindProperty("_sandSplash").objectReferenceValue = sandSplash;
            so.ApplyModifiedPropertiesWithoutUndo();
            return Save(root);
        }

        /// <summary>
        /// Шланг: скрутка рукава (важка) з латунним наконечником уперед. Рукав до гідранта —
        /// LineRenderer, який малює <see cref="HoseTool"/>.
        /// </summary>
        static GameObject BuildHose(InteractionConfig config, HoseConfig hoseConfig)
        {
            var hoseMat = LitMaterial("Prop_Hose", new Color(0.85f, 0.78f, 0.6f));
            var brassMat = LitMaterial("Prop_HoseNozzle", new Color(0.8f, 0.62f, 0.25f));

            var root = NewNetworkBody("Hose", mass: 6f, pickup: true, CollisionDetectionMode.ContinuousDynamic);
            var box = root.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 0f, 0.05f);
            box.size = new Vector3(0.45f, 0.16f, 0.6f);
            // Скрутка — пласкі циліндри; наконечник — витягнутий циліндр уперед.
            Visual(root.transform, PrimitiveType.Cylinder, new Vector3(0f, 0f, -0.05f), new Vector3(0.45f, 0.07f, 0.45f), hoseMat);
            Visual(root.transform, PrimitiveType.Cylinder, new Vector3(0f, 0.04f, -0.05f), new Vector3(0.3f, 0.05f, 0.3f), hoseMat);
            var nozzleMesh = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            nozzleMesh.name = "NozzleMesh";
            Object.DestroyImmediate(nozzleMesh.GetComponent<Collider>());
            nozzleMesh.transform.SetParent(root.transform, false);
            nozzleMesh.transform.localPosition = new Vector3(0f, 0.05f, 0.25f);
            nozzleMesh.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            nozzleMesh.transform.localScale = new Vector3(0.07f, 0.12f, 0.07f);
            nozzleMesh.GetComponent<MeshRenderer>().sharedMaterial = brassMat;
            AddPickup(root, config, "fire hose", canStow: false);

            var nozzle = new GameObject("Nozzle").transform;
            nozzle.SetParent(root.transform, false);
            nozzle.localPosition = new Vector3(0f, 0.05f, 0.38f);
            var tail = new GameObject("Tail").transform;
            tail.SetParent(root.transform, false);
            tail.localPosition = new Vector3(0f, 0f, -0.25f);

            var particles = (ParticleSystem)PrefabUtility.InstantiatePrefab(SprayVfxBuilder.HoseJet, nozzle);
            particles.transform.localPosition = Vector3.zero;
            particles.transform.localRotation = Quaternion.identity;

            var lineGo = new GameObject("HoseLine");
            lineGo.transform.SetParent(root.transform, false);
            var line = ElectricVfxBuilder.AddCable(lineGo, 0.2f);
            line.sharedMaterial = hoseMat;

            var tool = root.AddComponent<HoseTool>();
            var so = new SerializedObject(tool);
            so.FindProperty("_config").objectReferenceValue = hoseConfig;
            so.FindProperty("_nozzle").objectReferenceValue = nozzle;
            so.FindProperty("_tail").objectReferenceValue = tail;
            so.FindProperty("_line").objectReferenceValue = line;
            so.FindProperty("_particles").objectReferenceValue = particles;
            so.FindProperty("_pickup").objectReferenceValue = root.GetComponent<PickupItem>();
            so.FindProperty("_rope").objectReferenceValue = LoadOrCreateRopeConfig();
            so.FindProperty("_handle").objectReferenceValue = AddRopeHandle(root, "hose");
            so.ApplyModifiedPropertiesWithoutUndo();
            return Save(root);
        }

        /// <summary>
        /// Сокира: руків'я вздовж Y, лезо зверху вперед (+Z). Меші — під Pivot біля низу руків'я
        /// (він обертається при змаху); колайдер — на корені.
        /// </summary>
        static GameObject BuildAxe(InteractionConfig config, AxeConfig axeConfig)
        {
            var woodMat = LitMaterial("Prop_AxeHandle", new Color(0.55f, 0.38f, 0.22f));
            var headMat = LitMaterial("Prop_AxeHead", new Color(0.8f, 0.12f, 0.1f));
            var edgeMat = LitMaterial("Prop_AxeEdge", new Color(0.78f, 0.8f, 0.82f));

            var root = NewNetworkBody("Axe", mass: 2f, pickup: true, CollisionDetectionMode.ContinuousDynamic);
            var box = root.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 0.12f, 0.04f);
            box.size = new Vector3(0.08f, 0.8f, 0.26f);

            var pivot = new GameObject("Pivot").transform;
            pivot.SetParent(root.transform, false);
            pivot.localPosition = new Vector3(0f, -0.25f, 0f);
            Visual(pivot, PrimitiveType.Cylinder, new Vector3(0f, 0.37f, 0f), new Vector3(0.045f, 0.37f, 0.045f), woodMat);
            Visual(pivot, PrimitiveType.Cube, new Vector3(0f, 0.68f, 0.05f), new Vector3(0.04f, 0.14f, 0.18f), headMat);
            Visual(pivot, PrimitiveType.Cube, new Vector3(0f, 0.68f, 0.15f), new Vector3(0.02f, 0.18f, 0.03f), edgeMat);
            AddPickup(root, config, "axe");

            var tool = root.AddComponent<AxeTool>();
            var so = new SerializedObject(tool);
            so.FindProperty("_config").objectReferenceValue = axeConfig;
            so.FindProperty("_pivot").objectReferenceValue = pivot;
            so.ApplyModifiedPropertiesWithoutUndo();
            return Save(root);
        }

        static void AddSpray(GameObject root, SprayConfig sprayConfig, ParticleSystem vfxPrefab, Vector3 nozzle)
        {
            var particles = (ParticleSystem)PrefabUtility.InstantiatePrefab(vfxPrefab, root.transform);
            particles.transform.localPosition = nozzle;
            particles.transform.localRotation = Quaternion.identity;

            var tool = root.AddComponent<SprayTool>();
            var so = new SerializedObject(tool);
            so.FindProperty("_config").objectReferenceValue = sprayConfig;
            so.FindProperty("_particles").objectReferenceValue = particles;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ---------- Спільне ----------

        internal static GameObject NewNetworkBody(string name, float mass, bool pickup, CollisionDetectionMode collisions)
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

        internal static void AddPickup(GameObject root, InteractionConfig config, string displayName, bool canStow = true)
        {
            var pickup = root.AddComponent<PickupItem>();
            var so = new SerializedObject(pickup);
            so.FindProperty("_displayName").stringValue = displayName;
            // Шланг і кінець дроту (на прив'язі) в інвентар не лягають.
            so.FindProperty("_canStow").boolValue = canStow;
            so.ApplyModifiedPropertiesWithoutUndo();
            // Предмет з руки теж можна нести перед прицілом (ЛКМ) — напр. передати другу.
            AddCarryable(root, config, displayName);
        }

        internal static void AddCarryable(GameObject root, InteractionConfig config, string displayName)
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

        const string ImpactConfigPath = Root + "/Settings/ImpactConfig.asset";

        // Пропи, що б'ють при сильному зіткненні (кинуті): ранять гравців, ламають вікна й двері.
        // Сокира — ні (у неї свій кидок), шланг — слабше по гравцях (метляється й б'є часто).
        static readonly Dictionary<string, float> ImpactProps = new()
        {
            { "Rock", 1f }, { "Crate", 1f }, { "Bucket", 1f }, { "HairDryer", 1f }, { "Hose", 0.5f },
            { "PowderExtinguisher", 1f }, { "WaterExtinguisher", 1f }, { "Sprayer", 1f }, { WoodFragmentKey, 1f },
        };

        /// <summary>Удар предметом (<see cref="FireDemo.Impact.ImpactDamage"/>) з конфігом проєкту.</summary>
        internal static void AddImpact(GameObject root, float playerHitScale = 1f)
        {
            // Не через «??»: відсутній компонент у редакторі — «фейковий null» Unity, не справжній.
            var impact = root.GetComponent<FireDemo.Impact.ImpactDamage>();
            if (impact == null) impact = root.AddComponent<FireDemo.Impact.ImpactDamage>();
            var so = new SerializedObject(impact);
            so.FindProperty("_config").objectReferenceValue = AssetDatabase.LoadAssetAtPath<FireDemo.Impact.ImpactConfig>(ImpactConfigPath);
            so.FindProperty("_playerHitScale").floatValue = playerHitScale;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static GameObject Save(GameObject root)
        {
            if (ImpactProps.TryGetValue(root.name, out float playerHitScale)) AddImpact(root, playerHitScale);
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
