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
        public const string EndingCutscene = "ending";

        // ======================= Рівень =======================

        /// <summary>Фінальна катсцена: кран над вулицею від руїни до швидкої, герої знизу, кран угору й геть.</summary>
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
            def.LockControls = true;
            ApplyEndingShots(def, focus);
        }

        /// <summary>
        /// Кадри фіналу відносно точки швидкої <paramref name="focus"/>. Камера лише над вулицею (між фасадами
        /// x −11…9) — у будинках навпроти occlusion culling ховав усе.
        /// </summary>
        internal static void ApplyEndingShots(CutsceneDef def, Vector3 focus)
        {
            var root = def.transform;
            def.ShotDurations = new[] { 5f, 4f, 4.5f };
            // 0: кран — високо з півдня над вулицею вниз до швидкої; погляд з руїни (дим, пил) панорамою на швидку.
            CinematicShotBuilder.Apply(root, 0, new ShotSpec
            {
                Path = new[] { focus + new Vector3(-3.5f, 24f, -48f), focus + new Vector3(-6.5f, 15f, -30f), focus + new Vector3(-5.5f, 6f, -12f) },
                LookAt = focus + new Vector3(16f, 8f, -10f),
                LookAtTo = focus + new Vector3(0f, 1.5f, 0f),
                FovFrom = 55f, FovTo = 45f, RollFrom = 0f, RollTo = -2f,
            });
            // 1: герої знизу — камера біля землі з тротуару (конуси на дорозі не заступають) повільно йде вбік
            // (паралакс), трохи «з рук».
            CinematicShotBuilder.Apply(root, 1, new ShotSpec
            {
                Path = new[] { focus + new Vector3(2.7f, 0.55f, -4.3f), focus + new Vector3(3.1f, 0.6f, -3f), focus + new Vector3(3.2f, 0.65f, -1.7f) },
                LookAt = focus + new Vector3(0f, 1.6f, 0f),
                LookAtTo = focus + new Vector3(0f, 1.9f, 1f),
                FovFrom = 40f, FovTo = 36f, RollFrom = 3f, RollTo = 1f, Handheld = 0.5f,
                Ease = CinematicEase.Linear,
            });
            // 2: кран угору й геть — швидка меншає, у кадр входить руїна й вулиця; ширше в кінці.
            CinematicShotBuilder.Apply(root, 2, new ShotSpec
            {
                Path = new[] { focus + new Vector3(2.5f, 1.5f, -4.5f), focus + new Vector3(-1f, 8f, -12f), focus + new Vector3(-6.5f, 20f, -24f) },
                LookAt = focus + new Vector3(0f, 1.2f, 0f),
                LookAtTo = focus + new Vector3(10f, 3f, -8f),
                FovFrom = 45f, FovTo = 60f, RollFrom = -2f, RollTo = 0f,
                Ease = CinematicEase.InOut, LookEase = CinematicEase.In,
            });
            CinematicShotBuilder.RemoveShotsFrom(root, def.ShotDurations.Length);
            EditorUtility.SetDirty(def);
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

            // Завали на сходах (старий спуск) — поверхи тепер зносить ракета цілком.
            var oldRubble = level.Find("MissionRubble");
            if (oldRubble != null) Object.DestroyImmediate(oldRubble.gameObject);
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
                so.FindProperty("_fireGroups").objectReferenceValue = game.GetComponent<FireGroupSystem>();
                so.FindProperty("_cutscenes").objectReferenceValue = player;
                so.FindProperty("_catPrefab").objectReferenceValue = catPrefab.GetComponent<NetworkObject>();
                SetArray(so.FindProperty("_catAnchors"), catAnchors);
                so.FindProperty("_ambulancePoint").objectReferenceValue = level.Find(StreetLevelBuilder.AmbulancePointPath);
                so.FindProperty("_footprint").rectValue = Footprint(level, config.RoofFloor);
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
            // Кота беруть лише на E: без «нести на ЛКМ» (і кидка з ним), тримається міцно.
            Object.DestroyImmediate(root.GetComponent<CarryableBody>());
            var pickupSo = new SerializedObject(root.GetComponent<PickupItem>());
            pickupSo.FindProperty("_keepInHands").boolValue = true;
            pickupSo.ApplyModifiedPropertiesWithoutUndo();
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

        // ---------- Удар ракети й знесення поверхів ----------

        static void BuildStrikeVisual(MissionDirector director, GameContext context)
        {
            var old = GameObject.Find("MissionStrike");
            if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject("MissionStrike");

            // Ракета (ніс — +z) зі слідом вогню й диму; спільна модель зі ScenarioBuilder.
            var drone = ScenarioBuilder.BuildMissileModel(root.transform, "Missile");
            drone.localScale = Vector3.one * 0.6f;
            // Видно лише в польоті (вмикає StrikeVisual) — у сцені не лежить посеред вулиці.
            foreach (var r in drone.GetComponentsInChildren<MeshRenderer>(true)) r.enabled = false;

            // Вибух — той самий мультяшний гриб, що й у шахеда (BlastAnimator у зовнішньому режимі), менший.
            var blastGo = new GameObject("BlastAnimation");
            blastGo.transform.SetParent(root.transform, false);
            var blast = blastGo.AddComponent<FireDemo.Scenario.BlastAnimator>();
            Set(blast, so =>
            {
                so.FindProperty("_external").boolValue = true;
                so.FindProperty("_config").objectReferenceValue =
                    AssetDatabase.LoadAssetAtPath<FireDemo.Scenario.ScenarioConfig>(Root + "/Settings/ScenarioConfig.asset");
                so.FindProperty("_scale").floatValue = 1.6f; // ракети спуску — у рази більші за вибух шахеда
                so.FindProperty("_smokeMaterial").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Material>(Root + "/VFX/FireSmoke.mat");
                so.FindProperty("_puffMaterial").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Material>(Root + "/VFX/BlastPuff.mat");
                so.FindProperty("_outlineMaterial").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Material>(Root + "/VFX/BlastOutline.mat");
                so.FindProperty("_ringMaterial").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Material>(Root + "/VFX/BlastRing.mat");
            });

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
                so.FindProperty("_missile").objectReferenceValue = drone;
                SetArray(so.FindProperty("_puffs"), new MeshRenderer[0]);
                so.FindProperty("_blast").objectReferenceValue = blast;
                so.FindProperty("_flash").objectReferenceValue = flash;
            });
            BuildFloorRemoval(root.transform, director);
        }

        /// <summary>Знесення поверхів після ракети: пил (щільний, сірий) і марево (довгий світлий серпанок).</summary>
        static void BuildFloorRemoval(Transform root, MissionDirector director)
        {
            var go = new GameObject("FloorRemoval");
            go.transform.SetParent(root, false);
            var smoke = AssetDatabase.LoadAssetAtPath<Material>(Root + "/VFX/FireSmoke.mat");

            var dust = ScenarioBuilder.System(go.transform, "Dust", smoke, loop: false);
            ScenarioBuilder.Configure(dust, lifetime: (4f, 7f), speed: (0.5f, 3f), size: (4f, 8f), max: 160,
                color: (new Color(0.55f, 0.52f, 0.48f, 0.9f), new Color(0.38f, 0.36f, 0.34f, 0.85f)), gravity: -0.03f);
            ScenarioBuilder.Grow(dust, 0.7f, 2.2f);
            var dustShape = dust.shape;
            dustShape.shapeType = ParticleSystemShapeType.Box;

            var haze = ScenarioBuilder.System(go.transform, "Haze", smoke, loop: false);
            ScenarioBuilder.Configure(haze, lifetime: (10f, 15f), speed: (0.1f, 0.5f), size: (7f, 12f), max: 60,
                color: (new Color(0.78f, 0.74f, 0.68f, 0.35f), new Color(0.65f, 0.62f, 0.58f, 0.3f)), gravity: -0.01f);
            ScenarioBuilder.Grow(haze, 0.8f, 1.6f);
            var hazeShape = haze.shape;
            hazeShape.shapeType = ParticleSystemShapeType.Box;

            var removal = go.AddComponent<FloorRemoval>();
            Set(removal, so =>
            {
                so.FindProperty("_director").objectReferenceValue = director;
                so.FindProperty("_dust").objectReferenceValue = dust;
                so.FindProperty("_haze").objectReferenceValue = haze;
                SetArray(so.FindProperty("_keep"), new[] { root });
            });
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
            // Лише лічильник урятованих (текст цілі прибрано) — компактна плашка.
            objectiveRoot.sizeDelta = new Vector2(330f, 46f);
            var objectiveBack = objectiveRoot.gameObject.AddComponent<Image>();
            objectiveBack.color = new Color(0f, 0f, 0f, 0.35f);
            objectiveBack.raycastTarget = false;
            var objective = Label(objectiveRoot, "Text", 30, TextAnchor.UpperLeft, new Color(1f, 0.92f, 0.6f));
            Stretch(objective.rectTransform, 14f, 10f);
            objective.rectTransform.offsetMin = new Vector2(16f, 40f);
            objective.gameObject.SetActive(false);
            var rescued = Label(objectiveRoot, "Rescued", 24, TextAnchor.MiddleLeft, Color.white);
            Stretch(rescued.rectTransform, 16f, 6f);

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
