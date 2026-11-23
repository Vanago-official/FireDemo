using System.Collections.Generic;
using FireDemo.Core;
using FireDemo.Fire;
using FireDemo.Mission;
using FireDemo.Net;
using FireDemo.Interaction;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Місія в сцені: фінальна катсцена в рівні, префаб кота, <see cref="MissionDirector"/> і <see cref="CutscenePlayer"/>
    /// на [Game], завали знищених поверхів, візуал удару шахеда, UI місії (ціль, таймер, GAME OVER, перемотка, «Дякую за гру»).
    /// Кроки фічі — через <see cref="FeatureHooks"/>.
    /// </summary>
    public static class MissionBuilder
    {
        const string Root = "Assets/_Project";
        const string ConfigPath = Root + "/Settings/MissionConfig.asset";
        const string PrefabFolder = Root + "/Prefabs/Mission";
        const string CatPrefabPath = PrefabFolder + "/Cat.prefab";
        const string EndingCutscene = "ending";

        // ======================= Рівень =======================

        /// <summary>Фінальна катсцена: проліт над вулицею до швидкої, потім крупно — кіт і бригада.</summary>
        [LevelBuildStep(500)]
        static void BuildLevel(LevelBuildContext ctx)
        {
            var cutscenes = ctx.Group("Cutscenes");
            var old = cutscenes.Find(EndingCutscene);
            if (old != null) Object.DestroyImmediate(old.gameObject);

            var ambulance = ctx.Anchor(StreetLevelBuilder.AmbulancePointPath);
            var focus = ambulance != null ? ambulance.position : new Vector3(-3f, 0f, -10f);

            var def = new GameObject(EndingCutscene).AddComponent<CutsceneDef>();
            def.transform.SetParent(cutscenes, false);
            def.Id = EndingCutscene;
            def.ShotDurations = new[] { 5f, 4.5f };
            def.LockControls = true;
            // Кадр 0: високий проліт над вулицею, будинок у диму на тлі.
            Point(def.transform, "Shot0_From", focus + new Vector3(-22f, 24f, -32f));
            Point(def.transform, "Shot0_To", focus + new Vector3(-14f, 12f, -14f));
            Point(def.transform, "Shot0_LookAt", focus + new Vector3(4f, 4f, 2f));
            // Кадр 1: крупно біля швидкої — повільний наїзд.
            Point(def.transform, "Shot1_From", focus + new Vector3(-6f, 2.6f, -6f));
            Point(def.transform, "Shot1_To", focus + new Vector3(-3.5f, 2f, -3.5f));
            Point(def.transform, "Shot1_LookAt", focus + new Vector3(0f, 1.1f, 0f));
        }

        static Transform Point(Transform parent, string name, Vector3 position)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.position = position;
            return t;
        }

        // ======================= Сцена =======================

        [GameSetupStep(500)]
        static void SetupGame(GameSetupContext ctx)
        {
            var config = LoadOrCreate<MissionConfig>(ConfigPath);
            var street = StreetLevelBuilder.LoadOrCreateConfig();
            if (street != null)
            {
                config.FloorHeight = street.FloorHeight;
                config.RoofFloor = street.FloorCount + 1;
                EditorUtility.SetDirty(config);
            }

            var catPrefab = BuildCatPrefab(config);
            M1SceneBuilder.RegisterNetworkPrefab(catPrefab);

            var game = ctx.Game;
            var level = ctx.Level;
            var director = GetOrAdd<MissionDirector>(game);
            var player = GetOrAdd<CutscenePlayer>(game);

            var cutsceneRoot = level.Find("Cutscenes");
            Set(player, so =>
            {
                so.FindProperty("_context").objectReferenceValue = ctx.Context;
                so.FindProperty("_levelRoot").objectReferenceValue = level;
                SetArray(so.FindProperty("_defs"), cutsceneRoot != null ? cutsceneRoot.GetComponentsInChildren<CutsceneDef>(true) : new CutsceneDef[0]);
            });

            var rubble = BuildRubble(level, config.RoofFloor);
            var catAnchors = new[] { level.Find("Anchors/Roof/Cat_0"), level.Find("Anchors/Roof/Cat_1") };
            if (catAnchors[0] == null) Debug.LogWarning("[Mission] Anchors/Roof/Cat_0 not found — no cat");
            var npcRoot = level.Find("Anchors/Npc");
            int npcTotal = 0;
            if (npcRoot != null)
            {
                foreach (Transform child in npcRoot)
                    if (child.name.StartsWith("F")) npcTotal++;
            }

            Set(director, so =>
            {
                so.FindProperty("_config").objectReferenceValue = config;
                so.FindProperty("_context").objectReferenceValue = ctx.Context;
                so.FindProperty("_fire").objectReferenceValue = game.GetComponent<FireSystem>();
                so.FindProperty("_cutscenes").objectReferenceValue = player;
                so.FindProperty("_catPrefab").objectReferenceValue = catPrefab.GetComponent<NetworkObject>();
                SetArray(so.FindProperty("_catAnchors"), catAnchors);
                so.FindProperty("_ambulancePoint").objectReferenceValue = level.Find(StreetLevelBuilder.AmbulancePointPath);
                so.FindProperty("_footprint").rectValue = Footprint(level, config.RoofFloor);
                SetArray(so.FindProperty("_rubble"), rubble);
                so.FindProperty("_npcTotal").intValue = npcTotal;
                so.FindProperty("_endingCutscene").stringValue = EndingCutscene;
            });

            BuildStrikeVisual(director, ctx.Context);
            BuildUi(director, player, ctx.Context, ctx.Network.GetComponent<NetworkBootstrap>());
            Debug.Log($"[Mission] Set up (NPC: {npcTotal}, roof floor {config.RoofFloor})");
        }

        /// <summary>Обрис будинку з якорів поверхів (Bounds/Min|Max), +1.5 м на балкон і стіни; без якорів — 11..31 × −15..15.</summary>
        static UnityEngine.Rect Footprint(Transform level, int roofFloor)
        {
            bool any = false;
            float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
            for (int floor = 1; floor <= roofFloor; floor++)
            {
                var min = level.Find($"Anchors/Floor{floor}/Bounds/Min");
                var max = level.Find($"Anchors/Floor{floor}/Bounds/Max");
                if (min == null || max == null) continue;
                any = true;
                minX = Mathf.Min(minX, Mathf.Min(min.position.x, max.position.x));
                maxX = Mathf.Max(maxX, Mathf.Max(min.position.x, max.position.x));
                minZ = Mathf.Min(minZ, Mathf.Min(min.position.z, max.position.z));
                maxZ = Mathf.Max(maxZ, Mathf.Max(min.position.z, max.position.z));
            }
            if (!any) return UnityEngine.Rect.MinMaxRect(9.4f, -15.5f, 31.5f, 15.5f);
            const float pad = 0.5f;
            // Балкон 3-го поверху висить над вулицею (x 9.6..11).
            return UnityEngine.Rect.MinMaxRect(Mathf.Min(minX - pad, 9.4f), minZ - pad, maxX + pad, maxZ + pad);
        }

        // ---------- Кіт ----------

        static GameObject BuildCatPrefab(MissionConfig config)
        {
            if (!AssetDatabase.IsValidFolder(PrefabFolder)) AssetDatabase.CreateFolder(Root + "/Prefabs", "Mission");
            var interaction = AssetDatabase.LoadAssetAtPath<InteractionConfig>(Root + "/Settings/InteractionConfig.asset");

            var root = PropPrefabBuilder.NewNetworkBody("Cat", mass: 4f, pickup: true, CollisionDetectionMode.Continuous);
            var box = root.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 0.15f, 0f);
            box.size = new Vector3(0.3f, 0.3f, 0.55f);

            var visualRoot = new GameObject("Visual").transform;
            visualRoot.SetParent(root.transform, false);
            var model = HumanModelBuilder.BuildCat(visualRoot);
            if (model != null)
            {
                foreach (var c in model.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            }

            PropPrefabBuilder.AddPickup(root, interaction, "injured cat", canStow: false);
            var cat = root.AddComponent<MissionCat>();
            Set(cat, so =>
            {
                so.FindProperty("_config").objectReferenceValue = config;
                so.FindProperty("_visual").objectReferenceValue = visualRoot;
            });
            try
            {
                return PrefabUtility.SaveAsPrefabAsset(root, CatPrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        // ---------- Завали знищених поверхів ----------

        /// <summary>
        /// Купи уламків на дверях сходів униз (<c>Anchors/Floor{n}/Leave</c>) поверхів 2..дах: після удару шахеда
        /// назад нагору не піти. Спершу вимкнені — вмикає <see cref="MissionDirector"/> локально.
        /// </summary>
        static GameObject[] BuildRubble(Transform level, int roofFloor)
        {
            var old = level.Find("MissionRubble");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var group = new GameObject("MissionRubble").transform;
            group.SetParent(level, false);

            var concrete = HumanModelBuilder.Lit("Mission_Rubble", new Color(0.36f, 0.34f, 0.32f));
            var charred = HumanModelBuilder.Lit("Mission_RubbleCharred", new Color(0.12f, 0.1f, 0.09f));
            var result = new GameObject[roofFloor + 1];
            var random = new System.Random(5);
            for (int floor = 2; floor <= roofFloor; floor++)
            {
                var anchor = level.Find($"Anchors/Floor{floor}/Leave");
                if (anchor == null) continue;
                var pile = new GameObject($"Rubble_F{floor}").transform;
                pile.SetParent(group, false);
                pile.SetPositionAndRotation(anchor.position, Quaternion.LookRotation(Flat(anchor.forward), Vector3.up));
                // Брила, що закриває прохід, і кілька уламків довкола.
                Block(pile, "Main", new Vector3(0f, 0.9f, 0f), new Vector3(2.6f, 1.8f, 1.4f), new Vector3(0f, 8f, 4f), concrete, true);
                for (int i = 0; i < 6; i++)
                {
                    var p = new Vector3((float)random.NextDouble() * 3f - 1.5f, 0.2f + (float)random.NextDouble() * 1.6f, (float)random.NextDouble() * 1.6f - 0.8f);
                    var s = new Vector3(0.4f + (float)random.NextDouble() * 0.8f, 0.3f + (float)random.NextDouble() * 0.5f, 0.4f + (float)random.NextDouble() * 0.7f);
                    var e = new Vector3((float)random.NextDouble() * 60f, (float)random.NextDouble() * 180f, (float)random.NextDouble() * 60f);
                    Block(pile, $"Chunk_{i}", p, s, e, i % 2 == 0 ? charred : concrete, false);
                }
                pile.gameObject.SetActive(false);
                result[floor] = pile.gameObject;
            }
            return result;
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-4f ? v.normalized : Vector3.forward;
        }

        static void Block(Transform parent, string name, Vector3 local, Vector3 size, Vector3 euler, Material material, bool collider)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        // ---------- Удар шахеда ----------

        static void BuildStrikeVisual(MissionDirector director, GameContext context)
        {
            var old = GameObject.Find("MissionStrike");
            if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject("MissionStrike");

            // Шахед: тіло, дельта-крило, кілі (ніс — +z).
            var hull = HumanModelBuilder.Lit("Mission_ShahedHull", new Color(0.28f, 0.29f, 0.27f), 0.3f);
            var dark = HumanModelBuilder.Lit("Mission_ShahedDark", new Color(0.1f, 0.1f, 0.11f));
            var drone = new GameObject("Shahed").transform;
            drone.SetParent(root.transform, false);
            Part(drone, PrimitiveType.Cylinder, new Vector3(0f, 0f, 0f), new Vector3(0.45f, 1.6f, 0.45f), new Vector3(90f, 0f, 0f), hull);
            Part(drone, PrimitiveType.Sphere, new Vector3(0f, 0f, 1.55f), new Vector3(0.45f, 0.45f, 0.7f), Vector3.zero, hull);
            Part(drone, PrimitiveType.Cube, new Vector3(0f, 0f, -0.4f), new Vector3(2.5f, 0.06f, 1.2f), new Vector3(0f, 45f, 0f), hull);
            Part(drone, PrimitiveType.Cube, new Vector3(1.05f, 0.25f, -0.95f), new Vector3(0.05f, 0.5f, 0.45f), Vector3.zero, dark);
            Part(drone, PrimitiveType.Cube, new Vector3(-1.05f, 0.25f, -0.95f), new Vector3(0.05f, 0.5f, 0.45f), Vector3.zero, dark);
            Part(drone, PrimitiveType.Cylinder, new Vector3(0f, 0f, -1.65f), new Vector3(0.5f, 0.03f, 0.5f), new Vector3(90f, 0f, 0f), dark);

            // Пухирі вибуху: unlit-сфери, колір — через MaterialPropertyBlock.
            var puffMaterial = AssetDatabase.LoadAssetAtPath<Material>(Root + "/Materials/Mission_Blast.mat");
            if (puffMaterial == null)
            {
                puffMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = new Color(1f, 0.6f, 0.15f) };
                AssetDatabase.CreateAsset(puffMaterial, Root + "/Materials/Mission_Blast.mat");
            }
            var puffs = new List<MeshRenderer>();
            for (int i = 0; i < 14; i++)
            {
                var puff = new GameObject($"Puff_{i}", typeof(MeshFilter), typeof(MeshRenderer));
                puff.transform.SetParent(root.transform, false);
                puff.GetComponent<MeshFilter>().sharedMesh = HumanModelBuilder.Sphere;
                var r = puff.GetComponent<MeshRenderer>();
                r.sharedMaterial = puffMaterial;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.enabled = false;
                puffs.Add(r);
            }

            var lightGo = new GameObject("Flash");
            lightGo.transform.SetParent(root.transform, false);
            var flash = lightGo.AddComponent<Light>();
            flash.type = LightType.Point;
            flash.range = 30f;
            flash.color = new Color(1f, 0.6f, 0.25f);
            flash.shadows = LightShadows.None;
            flash.enabled = false;

            var visual = root.AddComponent<StrikeVisual>();
            Set(visual, so =>
            {
                so.FindProperty("_director").objectReferenceValue = director;
                so.FindProperty("_context").objectReferenceValue = context;
                so.FindProperty("_drone").objectReferenceValue = drone;
                SetArray(so.FindProperty("_puffs"), puffs.ToArray());
                so.FindProperty("_flash").objectReferenceValue = flash;
            });
        }

        static void Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 scale, Vector3 euler, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = scale;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // ---------- UI ----------

        static Font _font;

        static void BuildUi(MissionDirector director, CutscenePlayer cutscenes, GameContext context, NetworkBootstrap bootstrap)
        {
            var canvasGo = GameObject.Find("UI");
            if (canvasGo == null || canvasGo.GetComponent<Canvas>() == null)
            {
                Debug.LogError("[Mission] UI canvas not found — mission UI not built");
                return;
            }
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var canvas = canvasGo.transform;
            var old = canvas.Find("Mission");
            if (old != null) Object.DestroyImmediate(old.gameObject);

            var root = Rect(canvas, "Mission");
            Stretch(root);
            // Над HUD, під меню.
            var hud = canvas.Find("HUD");
            if (hud != null) root.SetSiblingIndex(hud.GetSiblingIndex() + 1);

            // ---- Ціль (зліва вгорі, під FPS) ----
            var objectiveRoot = Rect(root, "Objective");
            objectiveRoot.anchorMin = objectiveRoot.anchorMax = objectiveRoot.pivot = new Vector2(0f, 1f);
            objectiveRoot.anchoredPosition = new Vector2(24f, -60f);
            objectiveRoot.sizeDelta = new Vector2(720f, 110f);
            var objectiveBack = objectiveRoot.gameObject.AddComponent<Image>();
            objectiveBack.color = new Color(0f, 0f, 0f, 0.35f);
            objectiveBack.raycastTarget = false;
            var objective = Label(objectiveRoot, "Text", 30, TextAnchor.UpperLeft, new Color(1f, 0.92f, 0.6f));
            Stretch(objective.rectTransform, 14f, 10f);
            objective.rectTransform.offsetMin = new Vector2(16f, 40f);
            var rescued = Label(objectiveRoot, "Rescued", 24, TextAnchor.LowerLeft, Color.white);
            Stretch(rescued.rectTransform, 16f, 10f);

            // ---- Таймер (вгорі по центру) ----
            var timerRoot = Rect(root, "Timer");
            timerRoot.anchorMin = timerRoot.anchorMax = timerRoot.pivot = new Vector2(0.5f, 1f);
            timerRoot.anchoredPosition = new Vector2(0f, -30f);
            timerRoot.sizeDelta = new Vector2(360f, 110f);
            var timer = Label(timerRoot, "Text", 84, TextAnchor.MiddleCenter, new Color(1f, 0.85f, 0.3f));
            Stretch(timer.rectTransform);

            // ---- Кіношні смуги (катсцени посеред гри) ----
            var barTop = Bar(root, "BarTop", 1f);
            var barBottom = Bar(root, "BarBottom", 0f);

            // ---- GAME OVER ----
            var gameOver = Rect(root, "GameOver");
            Stretch(gameOver);
            var tint = gameOver.gameObject.AddComponent<Image>();
            tint.color = new Color(0.35f, 0f, 0f, 0.7f);
            tint.raycastTarget = false;
            var title = Label(gameOver, "Title", 150, TextAnchor.MiddleCenter, new Color(1f, 0.25f, 0.15f));
            Stretch(title.rectTransform);
            title.text = "GAME OVER";
            var sub = Label(gameOver, "Sub", 34, TextAnchor.MiddleCenter, Color.white);
            Stretch(sub.rectTransform);
            sub.rectTransform.offsetMax = new Vector2(0f, -240f);
            sub.rectTransform.offsetMin = new Vector2(0f, -400f);
            sub.text = "Шахед виявився швидшим. Але ж час можна відмотати…";
            gameOver.gameObject.SetActive(false);

            // ---- Перемотка ----
            var rewind = Rect(root, "Rewind");
            Stretch(rewind);
            var sepia = rewind.gameObject.AddComponent<Image>();
            sepia.color = new Color(0.45f, 0.32f, 0.18f, 0.55f);
            sepia.raycastTarget = false;
            var stripes = new List<RectTransform>();
            for (int i = 0; i < 6; i++)
            {
                var stripe = Rect(rewind, $"Stripe_{i}");
                stripe.anchorMin = new Vector2(0f, 0f);
                stripe.anchorMax = new Vector2(1f, 0f);
                stripe.pivot = new Vector2(0.5f, 0.5f);
                stripe.sizeDelta = new Vector2(40f, 6f + 10f * (i % 3));
                var image = stripe.gameObject.AddComponent<Image>();
                image.color = new Color(1f, 1f, 1f, 0.18f + 0.06f * (i % 2));
                image.raycastTarget = false;
                stripes.Add(stripe);
            }
            var timecode = Label(rewind, "Timecode", 56, TextAnchor.UpperLeft, Color.white);
            Stretch(timecode.rectTransform, 60f, 50f);
            rewind.gameObject.SetActive(false);

            // ---- Дякую за гру ----
            var thanks = Rect(root, "Thanks");
            Stretch(thanks);
            var dim = thanks.gameObject.AddComponent<Image>();
            dim.color = new Color(0.03f, 0.03f, 0.05f, 0.82f);
            var thanksTitle = Label(thanks, "Title", 110, TextAnchor.MiddleCenter, new Color(1f, 0.85f, 0.35f));
            Stretch(thanksTitle.rectTransform);
            thanksTitle.rectTransform.offsetMin = new Vector2(0f, 220f);
            thanksTitle.text = "Дякую за гру!";
            var summary = Label(thanks, "Summary", 38, TextAnchor.MiddleCenter, Color.white);
            Stretch(summary.rectTransform);
            summary.rectTransform.offsetMax = new Vector2(0f, 40f);
            summary.rectTransform.offsetMin = new Vector2(0f, -80f);
            var menu = Button(thanks, "MenuButton", "Головне меню", new Vector2(-190f, -260f));
            var again = Button(thanks, "AgainButton", "Зіграти ще", new Vector2(190f, -260f));
            thanks.gameObject.SetActive(false);

            var missionHud = root.gameObject.AddComponent<MissionHud>();
            Set(missionHud, so =>
            {
                so.FindProperty("_director").objectReferenceValue = director;
                so.FindProperty("_context").objectReferenceValue = context;
                so.FindProperty("_bootstrap").objectReferenceValue = bootstrap;
                so.FindProperty("_objectiveRoot").objectReferenceValue = objectiveRoot.gameObject;
                so.FindProperty("_objective").objectReferenceValue = objective;
                so.FindProperty("_rescued").objectReferenceValue = rescued;
                so.FindProperty("_timerRoot").objectReferenceValue = timerRoot.gameObject;
                so.FindProperty("_timer").objectReferenceValue = timer;
                so.FindProperty("_gameOverRoot").objectReferenceValue = gameOver.gameObject;
                so.FindProperty("_gameOverTint").objectReferenceValue = tint;
                so.FindProperty("_gameOverTitle").objectReferenceValue = title;
                so.FindProperty("_rewindRoot").objectReferenceValue = rewind;
                so.FindProperty("_rewindSepia").objectReferenceValue = sepia;
                SetArray(so.FindProperty("_rewindStripes"), stripes.ToArray());
                so.FindProperty("_rewindTimecode").objectReferenceValue = timecode;
                so.FindProperty("_thanksRoot").objectReferenceValue = thanks.gameObject;
                so.FindProperty("_thanksSummary").objectReferenceValue = summary;
                so.FindProperty("_menuButton").objectReferenceValue = menu;
                so.FindProperty("_againButton").objectReferenceValue = again;
            });
            objectiveRoot.gameObject.SetActive(false);
            timerRoot.gameObject.SetActive(false);

            Set(cutscenes, so =>
            {
                so.FindProperty("_barTop").objectReferenceValue = barTop;
                so.FindProperty("_barBottom").objectReferenceValue = barBottom;
            });
        }

        static RectTransform Rect(Transform parent, string name)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        static void Stretch(RectTransform rect, float padX = 0f, float padY = 0f)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(padX, padY);
            rect.offsetMax = new Vector2(-padX, -padY);
        }

        static Text Label(Transform parent, string name, int size, TextAnchor alignment, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text), typeof(Outline));
            go.transform.SetParent(parent, false);
            var text = go.GetComponent<Text>();
            text.font = _font;
            text.fontSize = size;
            text.alignment = alignment;
            text.color = color;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            var outline = go.GetComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
            outline.effectDistance = new Vector2(2f, -2f);
            return text;
        }

        static RectTransform Bar(Transform parent, string name, float y)
        {
            var bar = Rect(parent, name);
            bar.anchorMin = new Vector2(0f, y);
            bar.anchorMax = new Vector2(1f, y);
            bar.pivot = new Vector2(0.5f, y);
            bar.sizeDelta = Vector2.zero;
            var image = bar.gameObject.AddComponent<Image>();
            image.color = Color.black;
            image.raycastTarget = false;
            return bar;
        }

        static Button Button(Transform parent, string name, string caption, Vector2 position)
        {
            var rect = Rect(parent, name);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = new Vector2(340f, 80f);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = new Color(0.75f, 0.18f, 0.12f, 0.95f);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var label = Label(rect, "Label", 34, TextAnchor.MiddleCenter, Color.white);
            Stretch(label.rectTransform);
            label.text = caption;
            return button;
        }

        // ---------- Утиліти ----------

        static T GetOrAdd<T>(GameObject go) where T : Component
        {
            var c = go.GetComponent<T>();
            return c != null ? c : go.AddComponent<T>();
        }

        static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        static void Set(Object target, System.Action<SerializedObject> apply)
        {
            var so = new SerializedObject(target);
            apply(so);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetArray(SerializedProperty property, Object[] values)
        {
            property.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
                property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }
    }
}
