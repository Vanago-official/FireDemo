using System;
using System.Collections.Generic;
using FireDemo.Fire;
using FireDemo.Interaction;
using FireDemo.Water;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Налаштування сцени для груп вогню, ковзання на піні й обведення:
    /// <list type="bullet">
    /// <item><see cref="FireGroup"/> на маркерах <c>Level/FireGroups/*</c> і <see cref="FireGroupSystem"/> на <c>[Game]</c>;</item>
    /// <item><see cref="PuddleSlip"/> ковзає й на піні (інші <see cref="PuddleSystem"/> у дітях <c>[Game]</c>);</item>
    /// <item><see cref="HoverOutline"/> на <c>[Network]</c>; матеріали контуру й маркера — у <c>VFX/Resources</c>
    /// (їх вантажать <see cref="OutlineDrawer"/> і <see cref="AttentionMarker"/> в грі).</item>
    /// </list>
    /// </summary>
    public static class FireUxSetup
    {
        const string ResourcesDir = "Assets/_Project/VFX/Resources";
        public const string FireGroupsName = "FireGroups";

        [GameSetupStep(200)]
        static void Setup(GameSetupContext ctx)
        {
            EnsureMaterials();
            SetupFireGroups(ctx);
            SetupSlip(ctx);
            SetupOutline(ctx);
        }

        [MenuItem("FireDemo/Setup/Create Outline Materials")]
        public static void EnsureMaterials()
        {
            if (!AssetDatabase.IsValidFolder(ResourcesDir)) AssetDatabase.CreateFolder("Assets/_Project/VFX", "Resources");
            Ensure(OutlineDrawer.OutlineMaterialResource, "FireDemo/Outline", m => m.SetColor("_Color", new Color(1f, 0.9f, 0.55f, 0.95f)));
            Ensure(OutlineDrawer.MarkerMaterialResource, "FireDemo/MarkerUnlit", m => m.SetColor("_Color", new Color(1f, 0.8f, 0.1f, 1f)));
        }

        static void Ensure(string name, string shaderName, Action<Material> init)
        {
            string path = $"{ResourcesDir}/{name}.mat";
            var shader = Shader.Find(shaderName);
            if (shader == null)
            {
                Debug.LogError($"[Setup] Shader {shaderName} not found");
                return;
            }
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader) { name = name };
                init(material);
                AssetDatabase.CreateAsset(material, path);
            }
            else if (material.shader != shader)
            {
                material.shader = shader;
                EditorUtility.SetDirty(material);
            }
        }

        static void SetupFireGroups(GameSetupContext ctx)
        {
            var fire = ctx.Game.GetComponent<FireSystem>();
            if (fire == null)
            {
                Debug.LogError("[Setup] FireSystem not found on [Game]");
                return;
            }
            var groups = new List<FireGroup>();
            var root = ctx.Level != null ? ctx.Level.Find(FireGroupsName) : null;
            if (root != null)
            {
                foreach (Transform child in root)
                {
                    if (!child.TryGetComponent<FireGroup>(out var group)) group = child.gameObject.AddComponent<FireGroup>();
                    groups.Add(group);
                }
            }
            if (!ctx.Game.TryGetComponent<FireGroupSystem>(out var system)) system = ctx.Game.AddComponent<FireGroupSystem>();
            SetRef(system, "_fire", fire);
            SetRefs(system, "_groups", groups.ToArray());
            Debug.Log($"[Setup] Fire groups: {groups.Count}");
        }

        static void SetupSlip(GameSetupContext ctx)
        {
            var slip = ctx.Game.GetComponent<PuddleSlip>();
            if (slip == null) return;
            var main = ctx.Game.GetComponent<PuddleSystem>();
            var others = new List<Object>();
            foreach (var p in ctx.Game.GetComponentsInChildren<PuddleSystem>(true))
                if (p != main) others.Add(p);
            SetRefs(slip, "_otherLiquids", others.ToArray());
        }

        static void SetupOutline(GameSetupContext ctx)
        {
            if (ctx.Network == null) return;
            if (!ctx.Network.TryGetComponent<HoverOutline>(out var outline)) outline = ctx.Network.AddComponent<HoverOutline>();
            SetRef(outline, "_context", ctx.Context);
        }

        static void SetRef(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field) ?? throw new ArgumentException($"{target.GetType().Name}.{field} not found");
            prop.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetRefs(Object target, string field, Object[] values)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field) ?? throw new ArgumentException($"{target.GetType().Name}.{field} not found");
            prop.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
