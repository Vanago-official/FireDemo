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
    /// Будує модель пожежника в <c>Player.prefab</c> на спільній базі <see cref="HumanModelBuilder"/>: таз, тулуб-куртка
    /// зі смугами, балон, голова з шоломом (козирок, щиток, забрало), руки й ноги, з'єднані з рукавицями й чоботами
    /// двокістковою IK (<see cref="LimbChain"/>). Рукавиці й чоботи, як і раніше, рухає <see cref="PlayerAvatar"/>.
    /// Від першої особи власник бачить рукави (передпліччя) з рукавицями — <c>Head/ViewArms</c>.
    /// Повторний запуск перебудовує модель. Меші — low-poly, flat shading.
    /// </summary>
    public static class PlayerModelBuilder
    {
        const string Root = "Assets/_Project";
        const string PrefabPath = Root + "/Prefabs/Player.prefab";
        const string ConfigPath = Root + "/Settings/AvatarConfig.asset";

        // Рукави від першої особи: плече — нижче й позаду камери, кістки — під рукавиці в кадрі.
        const float ViewUpperArm = 0.22f, ViewForearm = 0.3f;
        static readonly Vector3 ViewShoulder = new(0.22f, -0.38f, -0.08f);

        [MenuItem("FireDemo/Build Player Model")]
        public static void Build()
        {
            var config = LoadOrCreateConfig();
            var outfit = HumanModelBuilder.FirefighterOutfit();
            // Куртка, шолом і рукави — матеріал гравця (колір ставить PlayerAppearance).
            var jacket = AssetDatabase.LoadAssetAtPath<Material>(Root + "/Materials/Player.mat");
            outfit.Top = jacket;
            outfit.Helmet = jacket;
            outfit.Sleeve = jacket;

            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                var head = root.transform.Find("Head");
                // Стара капсула, козирок, кулак і попередня модель — геть.
                foreach (var path in new[] { "Body", "Head/Visor", "Head/Fist", "Head/ViewArms", "Model", "Limbs", "HandL", "HandR", "FootL", "FootR", "Firefighter" })
                {
                    var old = root.transform.Find(path);
                    if (old != null) Object.DestroyImmediate(old.gameObject);
                }
                var oldChain = root.GetComponent<LimbChain>();
                if (oldChain != null) Object.DestroyImmediate(oldChain);

                // Тіло будуємо в тимчасовому корені, потім переносимо частини прямо під корінь префаба
                // (шляхи Model, HandL, HandR, FootL, FootR, Limbs — як і раніше).
                var body = HumanModelBuilder.BuildBody(root.transform, "Firefighter", HumanModelBuilder.Kind.Player, outfit, "Player");
                var temp = body.Root;
                foreach (var child in new[] { body.Model, body.Limbs, body.HandLeft, body.HandRight, body.FootLeft, body.FootRight })
                    child.SetParent(root.transform, false);
                Object.DestroyImmediate(temp.gameObject);
                body.Root = root.transform;

                var chain = root.AddComponent<LimbChain>();
                chain.Configure(HumanModelBuilder.Chains(body), 1.6f, false);
                HumanModelBuilder.PoseAtRest(body, config);

                var viewArms = BuildViewArms(head, outfit, body.Colored, out var viewRenderers);

                var avatar = root.GetComponent<PlayerAvatar>();
                if (avatar == null) avatar = root.AddComponent<PlayerAvatar>();
                Set(avatar, so =>
                {
                    so.FindProperty("_config").objectReferenceValue = config;
                    so.FindProperty("_model").objectReferenceValue = body.Model;
                    so.FindProperty("_upperBody").objectReferenceValue = body.Upper;
                    so.FindProperty("_headPivot").objectReferenceValue = body.HeadPivot;
                    so.FindProperty("_handLeft").objectReferenceValue = body.HandLeft;
                    so.FindProperty("_handRight").objectReferenceValue = body.HandRight;
                    so.FindProperty("_footLeft").objectReferenceValue = body.FootLeft;
                    so.FindProperty("_footRight").objectReferenceValue = body.FootRight;
                    so.FindProperty("_eyes").objectReferenceValue = head;
                    so.FindProperty("_viewArms").objectReferenceValue = viewArms;
                    so.FindProperty("_controller").objectReferenceValue = root.GetComponent<PlayerController>();
                    so.FindProperty("_physicsBody").objectReferenceValue = root.GetComponent<PlayerPhysicsBody>();
                    so.FindProperty("_input").objectReferenceValue = root.GetComponent<PlayerInputReader>();
                    so.FindProperty("_interactor").objectReferenceValue = root.GetComponent<PlayerInteractor>();
                    so.FindProperty("_carrier").objectReferenceValue = root.GetComponent<PlayerCarrier>();
                    so.FindProperty("_punch").objectReferenceValue = root.GetComponent<PlayerPunch>();
                });

                // Колір гравця — куртка, шолом, рукави (і рукави від першої особи); власник бачить лише свої
                // рукавиці й рукави в кадрі, решту — тінню.
                Set(root.GetComponent<PlayerAppearance>(), so =>
                {
                    SetArray(so.FindProperty("_coloredRenderers"), body.Colored);
                    SetArray(so.FindProperty("_hiddenForOwner"), body.BodyRenderers);
                });

                // Капсули більше немає — присід показує PlayerAvatar; кулак — права рукавиця.
                Set(root.GetComponent<PlayerController>(), so => so.FindProperty("_body").objectReferenceValue = null);
                Set(root.GetComponent<PlayerPunch>(), so => so.FindProperty("_fist").objectReferenceValue = null);

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                AssetDatabase.SaveAssets();
                Debug.Log("[Avatar] Player model built");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>
        /// Рукави від першої особи під <c>Head</c>: плечі під камерою, видно лише передпліччя (рукав + смуга),
        /// що тягнуться до рукавиць. Вимкнені в префабі — вмикає <see cref="PlayerAvatar"/> лише власнику.
        /// </summary>
        static GameObject BuildViewArms(Transform head, HumanModelBuilder.Outfit outfit, List<Renderer> colored, out List<Renderer> renderers)
        {
            renderers = new List<Renderer>();
            var root = HumanModelBuilder.Node("ViewArms", head, Vector3.zero);
            var chains = new LimbChain.Chain[2];
            for (int i = 0; i < 2; i++)
            {
                int side = i == 0 ? -1 : 1;
                string suffix = side < 0 ? "L" : "R";
                var shoulder = HumanModelBuilder.Node("Shoulder" + suffix, root, new Vector3(ViewShoulder.x * side, ViewShoulder.y, ViewShoulder.z));
                var upper = HumanModelBuilder.Node("UpperArm" + suffix, root, Vector3.zero);
                var forearm = HumanModelBuilder.Node("Forearm" + suffix, root, Vector3.zero);
                var sleeve = HumanModelBuilder.Segment(forearm, "Sleeve", "Player_ViewSleeve", Vector3.zero,
                    HumanModelBuilder.P(HumanModelBuilder.Sphere, new Vector3(0f, 0f, ViewForearm * 0.5f),
                        new Vector3(0.13f, 0.13f, ViewForearm + 0.07f), outfit.Top));
                var stripe = HumanModelBuilder.Segment(forearm, "Stripe", "Player_ViewSleeveStripe", Vector3.zero,
                    HumanModelBuilder.P(HumanModelBuilder.Cylinder, new Vector3(0f, 0f, ViewForearm * 0.78f),
                        new Vector3(0.138f, 0.04f, 0.138f), outfit.Stripe, new Vector3(90f, 0f, 0f)));
                foreach (var r in new Renderer[] { sleeve, stripe })
                {
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    renderers.Add(r);
                }
                colored.Add(sleeve);
                // Ціль — зап'ясток рукавиці цього боку.
                var hand = head.root.Find(side < 0 ? "HandL" : "HandR");
                var wrist = hand != null ? hand.Find("Wrist") : null;
                chains[i] = HumanModelBuilder.Chain(shoulder, wrist, upper, forearm, head,
                    new Vector3(side * 0.7f, -1f, 0f), ViewUpperArm, ViewForearm);
            }
            root.gameObject.AddComponent<LimbChain>().Configure(chains, 1.6f, false);
            root.gameObject.SetActive(false);
            return root.gameObject;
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

    }
}
