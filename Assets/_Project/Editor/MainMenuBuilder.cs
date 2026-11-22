using System.IO;
using FireDemo.Core;
using FireDemo.Net;
using FireDemo.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using SettingsService = FireDemo.Core.SettingsService;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Будує в активній сцені головне меню (логотип, плашка DEMO, кнопки, мультиплеєр, налаштування, автори),
    /// паузу, <see cref="SettingsService"/> і декорацію меню — пожежника з цигаркою біля швидкої
    /// (<see cref="MenuFirefighterIdle"/>), камеру меню. Повторний запуск перебудовує все це.
    /// Старе меню підключення (ConnectPanel / PausePanel) прибирає.
    /// </summary>
    public static class MainMenuBuilder
    {
        const string Root = "Assets/_Project";
        const string ConfigPath = Root + "/Settings/MenuFirefighterConfig.asset";
        const string FadePath = Root + "/Art/UI/MenuFade.png";
        const string StageName = "MenuStage";

        public const string GameTitle = "PUT IT OUT!";

        // Декорація: пожежник спирається на швидку, камера дивиться на будинок, пожежник — у правій третині кадру.
        static readonly Vector3 FirefighterPosition = new(2.05f, -0.15f, 12.2f);
        const float FirefighterYaw = -40f;
        const float FirefighterLeanBack = 7f;
        static readonly Vector3 CameraPosition = new(-1.5f, 1.4f, 18.5f);
        static readonly Vector3 CameraEuler = new(-8f, 150f, 0f);

        static readonly Color ButtonNormal = new(0.08f, 0.08f, 0.1f, 0.78f);
        static readonly Color ButtonHighlight = new(0.95f, 0.42f, 0.1f, 0.95f);
        static readonly Color ButtonPressed = new(0.75f, 0.3f, 0.06f, 1f);
        static readonly Color PanelColor = new(0.06f, 0.06f, 0.08f, 0.82f);
        static readonly Color Orange = new(1f, 0.62f, 0.12f);

        static Font _font;
        static Sprite _rounded;

        [MenuItem("FireDemo/Build Main Menu")]
        public static void BuildMenu()
        {
            var scene = EditorSceneManager.GetActiveScene();
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _rounded = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");

            var network = GameObject.Find("[Network]");
            var canvas = GameObject.Find("UI");
            if (network == null || canvas == null)
            {
                Debug.LogError("[UI] Build Main Menu: [Network] or UI not found in the active scene");
                return;
            }
            var bootstrap = network.GetComponent<NetworkBootstrap>();
            var context = network.GetComponent<GameContext>();

            var settings = BuildSettingsService(network, context);
            var stage = BuildStage(scene);
            PlaceMenuCamera(context);

            // Старе меню підключення.
            foreach (var name in new[] { "ConnectPanel", "PausePanel", "Menu", "SettingsPage" })
            {
                var old = canvas.transform.Find(name);
                if (old != null) Object.DestroyImmediate(old.gameObject);
            }
            GameObjectUtility.RemoveMonoBehavioursWithMissingScript(canvas);
            var oldMenu = canvas.GetComponent<MainMenu>();
            if (oldMenu != null) Object.DestroyImmediate(oldMenu);

            var menu = canvas.AddComponent<MainMenu>();
            Set(menu, "_bootstrap", bootstrap);
            Set(menu, "_context", context);
            Set(menu, "_stage", stage);

            // ---------- Головне меню ----------
            var menuRoot = FullScreen("Menu", canvas.transform);
            var fade = MakeImage("Fade", menuRoot, LoadFadeSprite(), Color.white);
            Stretch(fade.rectTransform, new Vector2(0f, 0f), new Vector2(0.62f, 1f));
            BuildLogo(menuRoot);

            var mainPage = Column("MainPage", menuRoot, new Vector2(130f, -110f), 440f);
            var play = MenuButton(mainPage, "PlayDemoButton", "Зіграти демо", accent: true);
            var multiplayer = MenuButton(mainPage, "MultiplayerButton", "Мультиплеєр");
            var settingsButton = MenuButton(mainPage, "SettingsButton", "Налаштування");
            var credits = MenuButton(mainPage, "CreditsButton", "Автори");
            var quit = MenuButton(mainPage, "QuitButton", "Вихід");

            var mpPage = Column("MultiplayerPage", menuRoot, new Vector2(130f, -110f), 440f);
            Label(mpPage, "Title", "Мультиплеєр", 40, Orange, TextAnchor.MiddleLeft);
            Label(mpPage, "Hint", "LAN: хост створює гру, решта підключаються за його IP.", 22,
                new Color(1f, 1f, 1f, 0.8f), TextAnchor.MiddleLeft, 60f);
            var address = AddressField(mpPage);
            var host = MenuButton(mpPage, "HostButton", "Створити гру (Host)", accent: true);
            var join = MenuButton(mpPage, "JoinButton", "Приєднатися");
            var status = Label(mpPage, "Status", "Offline", 22, new Color(1f, 1f, 1f, 0.75f), TextAnchor.MiddleLeft);
            var mpBack = MenuButton(mpPage, "BackButton", "Назад");

            var creditsPage = Column("CreditsPage", menuRoot, new Vector2(130f, -110f), 560f);
            Label(creditsPage, "Title", "Автори", 40, Orange, TextAnchor.MiddleLeft);
            Label(creditsPage, "Body",
                GameTitle + " — кооперативне демо про незграбних пожежників\n\n" +
                "Розробка: Vanago-official\n" +
                "3D-моделі: Kenney (kenney.nl), CC0\n" +
                "Рушій: Unity 6 · Netcode for GameObjects\n\n" +
                "Дякуємо, що граєте!", 24, Color.white, TextAnchor.UpperLeft, 260f);
            var creditsBack = MenuButton(creditsPage, "BackButton", "Назад");

            // ---------- Налаштування (спільні для меню й паузи) ----------
            var (settingsPage, settingsBack) = BuildSettingsPage(canvas.transform, settings);

            // ---------- Пауза ----------
            var pause = FullScreen("PausePanel", canvas.transform);
            MakeImage("Backdrop", pause, null, new Color(0f, 0f, 0f, 0.55f)).rectTransform.SetAsFirstSibling();
            Stretch((RectTransform)pause.Find("Backdrop"), Vector2.zero, Vector2.one);
            var pauseColumn = Column("Column", pause, Vector2.zero, 420f);
            var pc = (RectTransform)pauseColumn;
            pc.anchorMin = pc.anchorMax = pc.pivot = new Vector2(0.5f, 0.5f);
            pc.anchoredPosition = Vector2.zero;
            Label(pauseColumn, "Title", "Пауза", 52, Orange, TextAnchor.MiddleCenter, 80f);
            var resume = MenuButton(pauseColumn, "ResumeButton", "Продовжити", accent: true);
            var pauseSettings = MenuButton(pauseColumn, "SettingsButton", "Налаштування");
            var leave = MenuButton(pauseColumn, "LeaveButton", "Вийти в меню");
            pause.gameObject.SetActive(false);
            settingsPage.gameObject.SetActive(false);
            mpPage.gameObject.SetActive(false);
            creditsPage.gameObject.SetActive(false);

            // Меню — над HUD, FPS — над усім.
            var fps = canvas.transform.Find("FpsCounter");
            if (fps != null) fps.SetAsLastSibling();

            Set(menu, "_menuRoot", menuRoot.gameObject);
            Set(menu, "_mainPage", mainPage.gameObject);
            Set(menu, "_playDemoButton", play);
            Set(menu, "_multiplayerButton", multiplayer);
            Set(menu, "_settingsButton", settingsButton);
            Set(menu, "_creditsButton", credits);
            Set(menu, "_quitButton", quit);
            Set(menu, "_multiplayerPage", mpPage.gameObject);
            Set(menu, "_addressInput", address);
            Set(menu, "_hostButton", host);
            Set(menu, "_joinButton", join);
            Set(menu, "_multiplayerBackButton", mpBack);
            Set(menu, "_statusText", status);
            Set(menu, "_settingsPage", settingsPage.gameObject);
            Set(menu, "_settingsBackButton", settingsBack);
            Set(menu, "_creditsPage", creditsPage.gameObject);
            Set(menu, "_creditsBackButton", creditsBack);
            Set(menu, "_pausePanel", pause.gameObject);
            Set(menu, "_resumeButton", resume);
            Set(menu, "_pauseSettingsButton", pauseSettings);
            Set(menu, "_leaveButton", leave);

            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log("[UI] Main menu built");
        }

        // ================= Сервіс налаштувань =================

        static SettingsService BuildSettingsService(GameObject network, GameContext context)
        {
            var service = network.GetComponent<SettingsService>();
            if (service == null) service = network.AddComponent<SettingsService>();
            Set(service, "_context", context);
            Set(service, "_sun", RenderSettings.sun != null ? RenderSettings.sun : GameObject.Find("Directional Light")?.GetComponent<Light>());
            Set(context, "_settings", service);
            return service;
        }

        static void PlaceMenuCamera(GameContext context)
        {
            var camera = context.MainCamera;
            if (camera == null) return;
            camera.transform.SetPositionAndRotation(CameraPosition, Quaternion.Euler(CameraEuler));
            camera.fieldOfView = GameSettings.DefaultFov;
        }

        // ================= Логотип =================

        static void BuildLogo(Transform parent)
        {
            var logo = new GameObject("Logo", typeof(RectTransform)).GetComponent<RectTransform>();
            logo.SetParent(parent, false);
            logo.anchorMin = logo.anchorMax = logo.pivot = new Vector2(0f, 1f);
            logo.anchoredPosition = new Vector2(110f, -70f);
            logo.sizeDelta = new Vector2(820f, 230f);
            logo.localRotation = Quaternion.Euler(0f, 0f, 3f);

            var ribbon = MakeImage("Ribbon", logo, _rounded, new Color(0.55f, 0.1f, 0.06f, 0.92f));
            ribbon.type = UnityEngine.UI.Image.Type.Sliced;
            var rr = ribbon.rectTransform;
            rr.anchorMin = rr.anchorMax = rr.pivot = new Vector2(0f, 0.5f);
            rr.anchoredPosition = new Vector2(-30f, -6f);
            rr.sizeDelta = new Vector2(780f, 150f);
            rr.localRotation = Quaternion.Euler(0f, 0f, -2f);

            var title = MakeText("Title", logo, GameTitle, 128, new Color(1f, 0.78f, 0.2f), TextAnchor.MiddleLeft);
            title.fontStyle = FontStyle.Bold;
            title.horizontalOverflow = HorizontalWrapMode.Overflow;
            Stretch(title.rectTransform, Vector2.zero, Vector2.one);
            title.rectTransform.offsetMin = new Vector2(10f, 0f);
            var outline = title.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0.25f, 0.04f, 0.02f, 1f);
            outline.effectDistance = new Vector2(4f, -4f);
            var shadow = title.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.6f);
            shadow.effectDistance = new Vector2(8f, -8f);

            // Плашка DEMO — зелена, навскіс у правому нижньому куті логотипа.
            var badge = MakeImage("DemoBadge", logo, _rounded, new Color(0.2f, 0.72f, 0.28f, 1f));
            badge.type = UnityEngine.UI.Image.Type.Sliced;
            var br = badge.rectTransform;
            br.anchorMin = br.anchorMax = br.pivot = new Vector2(0.5f, 0.5f);
            br.anchoredPosition = new Vector2(330f, -92f);
            br.sizeDelta = new Vector2(200f, 66f);
            br.localRotation = Quaternion.Euler(0f, 0f, -9f);
            var badgeShadow = badge.gameObject.AddComponent<Shadow>();
            badgeShadow.effectColor = new Color(0f, 0f, 0f, 0.5f);
            badgeShadow.effectDistance = new Vector2(5f, -5f);
            var demo = MakeText("Label", br, "DEMO", 46, Color.white, TextAnchor.MiddleCenter);
            demo.fontStyle = FontStyle.Bold;
            Stretch(demo.rectTransform, Vector2.zero, Vector2.one);
            var demoOutline = demo.gameObject.AddComponent<Outline>();
            demoOutline.effectColor = new Color(0.05f, 0.3f, 0.1f, 1f);
            demoOutline.effectDistance = new Vector2(2f, -2f);
        }

        // ================= Налаштування =================

        static (RectTransform page, Button back) BuildSettingsPage(Transform canvas, SettingsService service)
        {
            var page = Column("SettingsPage", canvas, new Vector2(130f, -110f), 640f);
            var bg = page.gameObject.AddComponent<Image>();
            bg.sprite = _rounded;
            bg.type = UnityEngine.UI.Image.Type.Sliced;
            bg.color = PanelColor;
            var layout = page.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(28, 28, 22, 26);

            Label(page, "Title", "Налаштування", 40, Orange, TextAnchor.MiddleLeft);
            var (sensitivity, sensitivityValue) = SliderRow(page, "Sensitivity", "Чутливість миші");
            var (fov, fovValue) = SliderRow(page, "Fov", "Поле зору");
            var (volume, volumeValue) = SliderRow(page, "Volume", "Гучність");
            var (water, waterValue) = SliderRow(page, "Water", "Вода на карті (хост)");
            var fullscreen = ToggleRow(page, "Fullscreen", "Повний екран");
            var shadows = ToggleRow(page, "Shadows", "Тіні");
            var vSync = ToggleRow(page, "VSync", "Вертикальна синхронізація");
            var back = MenuButton(page, "BackButton", "Назад");

            var panel = page.gameObject.AddComponent<SettingsPanel>();
            Set(panel, "_service", service);
            Set(panel, "_sensitivity", sensitivity);
            Set(panel, "_sensitivityValue", sensitivityValue);
            Set(panel, "_fov", fov);
            Set(panel, "_fovValue", fovValue);
            Set(panel, "_volume", volume);
            Set(panel, "_volumeValue", volumeValue);
            Set(panel, "_water", water);
            Set(panel, "_waterValue", waterValue);
            Set(panel, "_fullscreen", fullscreen);
            Set(panel, "_shadows", shadows);
            Set(panel, "_vSync", vSync);
            return (page, back);
        }

        static (Slider, Text) SliderRow(Transform parent, string name, string caption)
        {
            var row = Row(parent, name, 54f);
            var label = MakeText("Label", row, caption, 26, Color.white, TextAnchor.MiddleLeft);
            Element(label.gameObject, 250f, 54f);

            var slider = DefaultControls.CreateSlider(new DefaultControls.Resources { standard = _rounded, background = _rounded, knob = _rounded });
            slider.name = "Slider";
            slider.transform.SetParent(row, false);
            Element(slider, 250f, 24f);
            var s = slider.GetComponent<Slider>();
            s.transform.Find("Background").GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.2f);
            s.fillRect.GetComponent<Image>().color = Orange;
            s.handleRect.GetComponent<Image>().color = Color.white;
            var colors = s.colors;
            colors.highlightedColor = new Color(1f, 0.85f, 0.6f);
            s.colors = colors;

            var value = MakeText("Value", row, "", 24, new Color(1f, 1f, 1f, 0.85f), TextAnchor.MiddleRight);
            Element(value.gameObject, 70f, 54f);
            return (s, value);
        }

        static Toggle ToggleRow(Transform parent, string name, string caption)
        {
            var row = Row(parent, name, 48f);
            var label = MakeText("Label", row, caption, 26, Color.white, TextAnchor.MiddleLeft);
            Element(label.gameObject, 500f, 48f);

            var go = DefaultControls.CreateToggle(new DefaultControls.Resources { standard = _rounded, checkmark = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Checkmark.psd") });
            go.name = "Toggle";
            go.transform.SetParent(row, false);
            Object.DestroyImmediate(go.transform.Find("Label").gameObject);
            Element(go, 40f, 40f);
            var toggle = go.GetComponent<Toggle>();
            var box = (RectTransform)go.transform.Find("Background");
            box.anchorMin = Vector2.zero;
            box.anchorMax = Vector2.one;
            box.offsetMin = box.offsetMax = Vector2.zero;
            box.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.9f);
            var check = (RectTransform)box.Find("Checkmark");
            check.anchorMin = Vector2.zero;
            check.anchorMax = Vector2.one;
            check.offsetMin = new Vector2(4f, 4f);
            check.offsetMax = new Vector2(-4f, -4f);
            check.GetComponent<Image>().color = new Color(0.85f, 0.35f, 0.05f);
            return toggle;
        }

        static InputField AddressField(Transform parent)
        {
            var go = DefaultControls.CreateInputField(new DefaultControls.Resources { inputField = _rounded });
            go.name = "AddressInput";
            go.transform.SetParent(parent, false);
            Element(go, 440f, 60f);
            var input = go.GetComponent<InputField>();
            foreach (var t in go.GetComponentsInChildren<Text>(true))
            {
                t.font = _font;
                t.fontSize = 26;
                t.alignment = TextAnchor.MiddleLeft;
            }
            ((Text)input.placeholder).text = "IP хоста (напр. 192.168.1.10)";
            return input;
        }

        // ================= Декорація: пожежник =================

        static GameObject BuildStage(UnityEngine.SceneManagement.Scene scene)
        {
            foreach (var go in scene.GetRootGameObjects())
            {
                if (go.name == StageName) Object.DestroyImmediate(go);
            }
            var stage = new GameObject(StageName);
            var config = LoadOrCreateConfig();

            var firefighter = new GameObject("Firefighter").transform;
            firefighter.SetParent(stage.transform, false);
            firefighter.SetPositionAndRotation(FirefighterPosition, Quaternion.Euler(0f, FirefighterYaw, 0f));

            // Модель — копія частин процедурного пожежника з Player.prefab (без мережі й фізики).
            var body = new GameObject("Body").transform;
            body.SetParent(firefighter, false);
            body.localRotation = Quaternion.Euler(-FirefighterLeanBack, 0f, 0f);
            var player = PrefabUtility.LoadPrefabContents(Root + "/Prefabs/Player.prefab");
            Transform model, handL, handR, footL, footR;
            try
            {
                model = CopyPart(player, "Model", body);
                handL = CopyPart(player, "HandL", body);
                handR = CopyPart(player, "HandR", body);
                footL = CopyPart(player, "FootL", firefighter);
                footR = CopyPart(player, "FootR", firefighter);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(player);
            }

            // Куртку й шолом гравцю фарбує PlayerAppearance під час гри; у меню — класичний червоний.
            var jacket = Lit("Player_MenuJacket", new Color(0.78f, 0.2f, 0.14f));
            foreach (var r in model.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.name is "Torso" or "Helmet" or "Brim") r.sharedMaterial = jacket;
            }
            footL.localPosition = new Vector3(-0.17f, 0.08f, 0.12f);
            footL.localRotation = Quaternion.Euler(0f, -12f, 0f);
            footR.localPosition = new Vector3(0.17f, 0.08f, 0.16f);
            footR.localRotation = Quaternion.Euler(0f, 14f, 0f);
            // Ліва рука — на поясі.
            handL.localPosition = new Vector3(-0.42f, 0.78f, 0.02f);
            handL.localRotation = Quaternion.Euler(0f, 30f, 70f);

            var tip = BuildCigarette(handR);
            var upper = model.Find("Upper");
            var headPivot = upper != null ? upper.Find("HeadPivot") : null;
            var exhale = BuildSmoke("Exhale", headPivot != null ? headPivot : model, new Vector3(0f, 0.1f, 0.22f),
                Quaternion.Euler(-25f, 0f, 0f), 0f, 0.5f, 0.06f, 0.45f, 120);
            BuildSmoke("Wisp", tip.transform, Vector3.zero, Quaternion.Euler(-90f, 0f, 0f), 5f, 0.05f, 0.025f, 0.28f, 40);

            var idle = firefighter.gameObject.AddComponent<MenuFirefighterIdle>();
            Set(idle, "_config", config);
            Set(idle, "_upperBody", upper);
            Set(idle, "_headPivot", headPivot);
            Set(idle, "_handRight", handR);
            Set(idle, "_footRight", footR);
            Set(idle, "_tip", tip);
            Set(idle, "_exhale", exhale);
            // Поза руки — у локальних осях Body (нахиленого тіла).
            var so = new SerializedObject(idle);
            so.FindProperty("_handRestPosition").vector3Value = new Vector3(0.34f, 0.84f, 0.2f);
            so.FindProperty("_handRestEuler").vector3Value = new Vector3(-20f, -40f, 0f);
            so.FindProperty("_handMouthPosition").vector3Value = new Vector3(0.1f, 1.38f, 0.3f);
            so.FindProperty("_handMouthEuler").vector3Value = new Vector3(-5f, -75f, 0f);
            so.ApplyModifiedPropertiesWithoutUndo();
            handR.localPosition = new Vector3(0.34f, 0.84f, 0.2f);
            handR.localRotation = Quaternion.Euler(-20f, -40f, 0f);

            return stage;
        }

        static Transform CopyPart(GameObject player, string name, Transform parent)
        {
            var source = player.transform.Find(name);
            var copy = Object.Instantiate(source.gameObject, parent, false);
            copy.name = name;
            foreach (var c in copy.GetComponentsInChildren<Component>(true))
            {
                if (c is Transform || c is MeshFilter || c is MeshRenderer) continue;
                Object.DestroyImmediate(c);
            }
            return copy.transform;
        }

        // Цигарка між пальцями правої рукавиці: фільтр — до рота (коли рука біля обличчя), вогник — назовні.
        static Renderer BuildCigarette(Transform hand)
        {
            var cylinder = AssetDatabase.LoadAssetAtPath<Mesh>(Root + "/Art/Player/LowPolyCylinder.asset");
            var white = Lit("Prop_Cigarette", new Color(0.95f, 0.93f, 0.88f));
            var filter = Lit("Prop_CigaretteFilter", new Color(0.85f, 0.55f, 0.25f));
            var tipMaterial = Unlit("Prop_CigaretteTip", new Color(0.55f, 0.12f, 0.05f));

            var cigarette = new GameObject("Cigarette").transform;
            cigarette.SetParent(hand, false);
            cigarette.localPosition = new Vector3(-0.05f, 0.04f, 0.11f);
            // Вісь Y циліндра — уздовж цигарки: від рукавиці вперед і трохи вбік.
            cigarette.localRotation = Quaternion.Euler(90f, -35f, 0f);

            Part("Paper", cigarette, cylinder, new Vector3(0f, 0.05f, 0f), new Vector3(0.032f, 0.15f, 0.032f), white);
            Part("Filter", cigarette, cylinder, new Vector3(0f, -0.055f, 0f), new Vector3(0.034f, 0.06f, 0.034f), filter);
            var tip = Part("Tip", cigarette, cylinder, new Vector3(0f, 0.135f, 0f), new Vector3(0.034f, 0.02f, 0.034f), tipMaterial);
            return tip;
        }

        static ParticleSystem BuildSmoke(string name, Transform parent, Vector3 position, Quaternion rotation,
            float rate, float speed, float size, float alpha, int maxParticles)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetLocalPositionAndRotation(position, rotation);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.duration = 5f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.8f, 2.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.7f, speed * 1.3f);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.8f, size * 1.2f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new Color(0.92f, 0.92f, 0.92f, alpha);
            main.gravityModifier = -0.04f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = maxParticles;

            var emission = ps.emission;
            emission.rateOverTime = rate;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 12f;
            shape.radius = 0.01f;

            var sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 5f));

            var color = ps.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0f, 1f) });
            color.color = gradient;

            var velocity = ps.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(-0.04f, 0.04f);
            velocity.y = new ParticleSystem.MinMaxCurve(0.08f, 0.14f);
            velocity.z = new ParticleSystem.MinMaxCurve(-0.04f, 0.04f);

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.08f;
            noise.frequency = 0.6f;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(Root + "/VFX/FireSmoke.mat");
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return ps;
        }

        static MenuFirefighterConfig LoadOrCreateConfig()
        {
            var config = AssetDatabase.LoadAssetAtPath<MenuFirefighterConfig>(ConfigPath);
            if (config != null) return config;
            config = ScriptableObject.CreateInstance<MenuFirefighterConfig>();
            AssetDatabase.CreateAsset(config, ConfigPath);
            return config;
        }

        // ================= UI-утиліти =================

        static RectTransform FullScreen(string name, Transform parent)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            Stretch(rt, Vector2.zero, Vector2.one);
            return rt;
        }

        static RectTransform Column(string name, Transform parent, Vector2 position, float width)
        {
            var rt = new GameObject(name, typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = position;
            rt.sizeDelta = new Vector2(width, 0f);
            var layout = rt.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 12f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            rt.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return rt;
        }

        static RectTransform Row(Transform parent, string name, float height)
        {
            var rt = new GameObject(name, typeof(RectTransform), typeof(HorizontalLayoutGroup)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            var layout = rt.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 14f;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            Element(rt.gameObject, -1f, height);
            return rt;
        }

        static Button MenuButton(Transform parent, string name, string text, bool accent = false)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            Element(go, -1f, 68f);
            var image = go.GetComponent<Image>();
            image.sprite = _rounded;
            image.type = UnityEngine.UI.Image.Type.Sliced;
            image.color = Color.white;
            var button = go.GetComponent<Button>();
            var colors = button.colors;
            colors.normalColor = accent ? new Color(0.85f, 0.32f, 0.08f, 0.92f) : ButtonNormal;
            colors.highlightedColor = ButtonHighlight;
            colors.pressedColor = ButtonPressed;
            colors.selectedColor = colors.normalColor;
            colors.disabledColor = new Color(0.2f, 0.2f, 0.2f, 0.5f);
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.08f;
            button.colors = colors;

            var label = MakeText("Label", go.transform, text, 32, Color.white, TextAnchor.MiddleLeft);
            label.fontStyle = FontStyle.Bold;
            Stretch(label.rectTransform, Vector2.zero, Vector2.one);
            label.rectTransform.offsetMin = new Vector2(28f, 0f);
            var shadow = label.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.45f);
            shadow.effectDistance = new Vector2(2f, -2f);
            return button;
        }

        static Text Label(Transform parent, string name, string text, int size, Color color, TextAnchor anchor, float height = -1f)
        {
            var label = MakeText(name, parent, text, size, color, anchor);
            if (size >= 36) label.fontStyle = FontStyle.Bold;
            Element(label.gameObject, -1f, height > 0f ? height : size + 22f);
            return label;
        }

        static Text MakeText(string name, Transform parent, string text, int size, Color color, TextAnchor anchor)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.font = _font;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = anchor;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }

        static Image MakeImage(string name, Transform parent, Sprite sprite, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        static void Element(GameObject go, float width, float height)
        {
            var e = go.GetComponent<LayoutElement>();
            if (e == null) e = go.AddComponent<LayoutElement>();
            if (width > 0f) e.preferredWidth = width;
            if (height > 0f) e.preferredHeight = height;
        }

        static void Stretch(RectTransform rt, Vector2 min, Vector2 max)
        {
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        // Затемнення лівої частини екрана під кнопками: горизонтальний градієнт прозорості.
        static Sprite LoadFadeSprite()
        {
            if (!File.Exists(FadePath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FadePath));
                var texture = new Texture2D(256, 4, TextureFormat.RGBA32, false);
                for (int x = 0; x < texture.width; x++)
                {
                    float t = x / (texture.width - 1f);
                    float a = 0.72f * (1f - t * t * (3f - 2f * t));
                    for (int y = 0; y < texture.height; y++) texture.SetPixel(x, y, new Color(0.03f, 0.02f, 0.02f, a));
                }
                File.WriteAllBytes(FadePath, texture.EncodeToPNG());
                Object.DestroyImmediate(texture);
                AssetDatabase.ImportAsset(FadePath);
                var importer = (TextureImporter)AssetImporter.GetAtPath(FadePath);
                importer.textureType = TextureImporterType.Sprite;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.mipmapEnabled = false;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(FadePath);
        }

        // ================= 3D-утиліти =================

        static Renderer Part(string name, Transform parent, Mesh mesh, Vector3 position, Vector3 scale, Material material)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            return renderer;
        }

        static Material Lit(string name, Color color) => LoadOrCreateMaterial(name, "Universal Render Pipeline/Lit", color);

        static Material Unlit(string name, Color color) => LoadOrCreateMaterial(name, "Universal Render Pipeline/Unlit", color);

        static Material LoadOrCreateMaterial(string name, string shader, Color color)
        {
            var path = $"{Root}/Materials/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find(shader));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.1f);
            EditorUtility.SetDirty(material);
            return material;
        }

        static void Set(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field);
            if (prop == null)
            {
                Debug.LogError($"[UI] {target.GetType().Name}.{field} not found");
                return;
            }
            prop.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
