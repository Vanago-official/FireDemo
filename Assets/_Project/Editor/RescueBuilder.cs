using FireDemo.Rescue;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEditor;
using UnityEngine;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// NPC для порятунку (поверхи 3–5): ставить у якорі <c>Anchors/Npc/F{поверх}_{i}</c> мережеве тіло з
    /// <see cref="RescueNpc"/> і моделлю цивільного (<see cref="HumanModelBuilder.BuildCivilian"/>).
    /// NPC — in-scene NetworkObject; група <c>Level/RescueNpcs</c> (статичні меші туди не зливаються — мережеві об'єкти).
    /// </summary>
    public static class RescueBuilder
    {
        const string ConfigPath = "Assets/_Project/Settings/RescueConfig.asset";
        const string AnchorsPath = "Anchors/Npc";

        public static RescueConfig LoadOrCreateConfig()
        {
            var config = AssetDatabase.LoadAssetAtPath<RescueConfig>(ConfigPath);
            if (config != null) return config;
            config = ScriptableObject.CreateInstance<RescueConfig>();
            AssetDatabase.CreateAsset(config, ConfigPath);
            return config;
        }

        [LevelBuildStep(400)]
        static void PlaceNpcs(LevelBuildContext ctx)
        {
            var anchors = ctx.Anchor(AnchorsPath);
            if (anchors == null)
            {
                Debug.LogWarning($"[Npc] No {AnchorsPath} anchors in level — rescue NPCs not placed");
                return;
            }
            var config = LoadOrCreateConfig();
            var group = ctx.Group("RescueNpcs");
            int index = 0;
            foreach (Transform anchor in anchors)
            {
                if (!TryParseFloor(anchor.name, out int floor))
                {
                    Debug.LogWarning($"[Npc] Anchor {anchor.name}: expected name F<floor>_<i>");
                    continue;
                }
                BuildNpc(group, anchor, floor, ctx.FloorBase(floor), index++, config);
            }
            Debug.Log($"[Npc] Placed {index} rescue NPCs");
        }

        /// <summary>«F3_0» → 3.</summary>
        public static bool TryParseFloor(string name, out int floor)
        {
            floor = 0;
            if (string.IsNullOrEmpty(name) || name[0] != 'F') return false;
            int end = name.IndexOf('_');
            if (end < 0) end = name.Length;
            return int.TryParse(name.Substring(1, end - 1), out floor) && floor >= 1;
        }

        static void BuildNpc(Transform parent, Transform anchor, int floor, float floorY, int index, RescueConfig config)
        {
            var root = new GameObject($"RescueNpc_{anchor.name}");
            root.transform.SetParent(parent, false);
            var yaw = Quaternion.Euler(0f, anchor.eulerAngles.y, 0f);
            root.transform.SetPositionAndRotation(new Vector3(anchor.position.x, floorY, anchor.position.z), yaw);

            root.AddComponent<NetworkObject>();
            var nt = root.AddComponent<NetworkTransform>();
            nt.AuthorityMode = NetworkTransform.AuthorityModes.Server;
            nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
            nt.Interpolate = true;

            var body = root.AddComponent<Rigidbody>();
            body.mass = 70f;
            body.isKinematic = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.linearDamping = 0.1f;
            body.angularDamping = 0.8f;
            root.AddComponent<NetworkRigidbody>();

            var capsule = root.AddComponent<CapsuleCollider>();
            capsule.center = new Vector3(0f, 0.9f, 0f);
            capsule.height = 1.8f;
            capsule.radius = 0.3f;

            // Варіант одягу — від поверху й номера (детерміновано, сусіди різні).
            var rig = HumanModelBuilder.BuildCivilian(root.transform, floor * 7 + index * 3);
            // Модель — лише візуал: колайдери частин (якщо є) не потрібні, тіло — капсула.
            foreach (var c in rig.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);

            var npc = root.AddComponent<RescueNpc>();
            var so = new SerializedObject(npc);
            so.FindProperty("_config").objectReferenceValue = config;
            so.FindProperty("_rig").objectReferenceValue = rig;
            so.FindProperty("_floor").intValue = floor;
            so.FindProperty("_floorY").floatValue = floorY;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
