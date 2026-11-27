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
    /// Будує в активній сцені головне меню (логотип, плашка DEMO, кнопки, мультиплеєр, налаштування з графікою, автори),
    /// паузу, <see cref="SettingsService"/>, фон меню (темно-сірий градієнт) і слайдшоу фото механік
    /// (<see cref="MenuSlideshow"/>, фото — <c>Art/Menu/*.png</c> від <see cref="MenuPhotoCapture"/>). Повторний запуск перебудовує все це.
    /// Стару 3D-декорацію (пожежник біля швидкої) і старе меню підключення (ConnectPanel / PausePanel) прибирає.
    /// </summary>
    public static class MainMenuBuilder
    {
        const string Root = "Assets/_Project";
        const string GradientPath = Root + "/Art/Menu/MenuGradient.png";
        const string PhotosFolder = Root + "/Art/Menu";
        const string StageName = "MenuStage";

        public const string GameTitle = "PUT IT OUT!";

        // Камера меню (за фоном її не видно, але сцена під меню має бути спокійною й дешевою).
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
            // Стара 3D-декорація меню більше не потрібна — фон тепер 2D.
            foreach (var go in scene.GetRootGameObjects())
            {
                if (go.name == StageName) Object.DestroyImmediate(go);
            }
            PlaceMenuCamera(context);

            // Старе меню підключення.
            foreach (var name in new[] { "ConnectPanel", "PausePanel", "Menu", "SettingsPage", "GraphicsPage" })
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

            // ---------- Головне меню ----------
            var menuRoot = FullScreen("Menu", canvas.transform);
            var background = MakeImage("Background", menuRoot, LoadGradientSprite(), Color.white);
            Stretch(background.rectTransform, Vector2.zero, Vector2.one);
            BuildSlideshow(menuRoot);
            var logo = BuildLogo(menuRoot);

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
            var (settingsPage, graphicsButton, settingsBack) = BuildSettingsPage(canvas.transform, settings);
            var (graphicsPage, graphicsBack) = BuildGraphicsPage(canvas.transform, settings);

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
            graphicsPage.gameObject.SetActive(false);
            mpPage.gameObject.SetActive(false);
            creditsPage.gameObject.SetActive(false);

            // Меню — над HUD, FPS — над усім.
            var fps = canvas.transform.Find("FpsCounter");
            if (fps != null) fps.SetAsLastSibling();

            Set(menu, "_menuRoot", menuRoot.gameObject);
            Set(menu, "_logo", logo.gameObject);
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
            Set(menu, "_graphicsButton", graphicsButton);
            Set(menu, "_graphicsPage", graphicsPage.gameObject);
            Set(menu, "_graphicsBackButton", graphicsBack);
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
            Set(context, "_settings", service);
            GraphicsOptionsSetup.Wire(network, service, context);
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

        static RectTransform BuildLogo(Transform parent)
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
            return logo;
        }

        // ================= Фон і слайдшоу =================

        /// <summary>
        /// Фото механік праворуч: рамка-«полароїд» з легким нахилом і тінню, всередині — два зображення для кросфейду
        /// (маска), підпис унизу рамки. Слайди підставляє <see cref="AssignSlides"/> з <c>Art/Menu/</c>.
        /// </summary>
        static void BuildSlideshow(Transform menuRoot)
        {
            const float photoW = 960f, photoH = 540f, border = 18f, captionH = 74f;
            var root = new GameObject("Slideshow", typeof(RectTransform), typeof(CanvasGroup)).GetComponent<RectTransform>();
            root.SetParent(menuRoot, false);
            root.anchorMin = root.anchorMax = root.pivot = new Vector2(0.69f, 0.47f);
            root.sizeDelta = new Vector2(photoW + border * 2f, photoH + border + captionH);
            root.localRotation = Quaternion.Euler(0f, 0f, -2.5f);

            var shadow = MakeImage("Shadow", root, _rounded, new Color(0f, 0f, 0f, 0.45f));
            shadow.type = UnityEngine.UI.Image.Type.Sliced;
            Stretch(shadow.rectTransform, Vector2.zero, Vector2.one);
            shadow.rectTransform.offsetMin = new Vector2(14f, -18f);
            shadow.rectTransform.offsetMax = new Vector2(14f, -18f);

            var frame = MakeImage("Frame", root, _rounded, new Color(0.9f, 0.88f, 0.84f, 1f));
            frame.type = UnityEngine.UI.Image.Type.Sliced;
            Stretch(frame.rectTransform, Vector2.zero, Vector2.one);

            // Маска — стенсильна (Mask + Image): RectMask2D ріже по осях екрана й не повертається разом із нахиленою рамкою.
            var window = new GameObject("Photo", typeof(RectTransform)).GetComponent<RectTransform>();
            window.SetParent(root, false);
            window.gameObject.AddComponent<UnityEngine.UI.Image>().color = Color.white;
            window.gameObject.AddComponent<UnityEngine.UI.Mask>().showMaskGraphic = false;
            window.anchorMin = window.anchorMax = window.pivot = new Vector2(0.5f, 1f);
            window.anchoredPosition = new Vector2(0f, -border);
            window.sizeDelta = new Vector2(photoW, photoH);
            MakeImage("Dark", window, null, new Color(0.08f, 0.08f, 0.09f, 1f)).rectTransform.anchorMax = Vector2.one;
            Stretch((RectTransform)window.Find("Dark"), Vector2.zero, Vector2.one);
            var back = MakeImage("Back", window, null, Color.white);
            Stretch(back.rectTransform, Vector2.zero, Vector2.one);
            var front = MakeImage("Front", window, null, new Color(1f, 1f, 1f, 0f));
            Stretch(front.rectTransform, Vector2.zero, Vector2.one);

            var caption = MakeText("Caption", root, "", 34, new Color(0.16f, 0.14f, 0.13f), TextAnchor.MiddleCenter);
            caption.fontStyle = FontStyle.Bold;
            var cr = caption.rectTransform;
            cr.anchorMin = new Vector2(0f, 0f);
            cr.anchorMax = new Vector2(1f, 0f);
            cr.pivot = new Vector2(0.5f, 0f);
            cr.sizeDelta = new Vector2(0f, captionH);
            cr.anchoredPosition = Vector2.zero;

            var slideshow = root.gameObject.AddComponent<MenuSlideshow>();
            Set(slideshow, "_back", back);
            Set(slideshow, "_front", front);
            Set(slideshow, "_caption", caption);
            Set(slideshow, "_group", root.GetComponent<CanvasGroup>());
            AssignSlides(slideshow);
        }

        /// <summary>Заповнити слайдшоу фото з <c>Art/Menu/</c> (у порядку й з підписами <see cref="MenuPhotoCapture.Shots"/>).</summary>
        public static int AssignSlides(MenuSlideshow slideshow)
        {
            var so = new SerializedObject(slideshow);
            var list = so.FindProperty("_slides");
            list.arraySize = 0;
            foreach (var shot in MenuPhotoCapture.Shots)
            {
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{PhotosFolder}/{shot.File}.png");
                if (sprite == null) continue;
                int i = list.arraySize++;
                var e = list.GetArrayElementAtIndex(i);
                e.FindPropertyRelative("Sprite").objectReferenceValue = sprite;
                e.FindPropertyRelative("Caption").stringValue = shot.Caption;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            if (list.arraySize == 0)
                Debug.LogWarning("[UI] No menu photos in Art/Menu — run FireDemo/Setup/Capture Menu Photos");
            return list.arraySize;
        }

        /// <summary>Фон меню: вертикальний градієнт від майже чорного (верх) до сірого (низ) з віньєткою.</summary>
        static Sprite LoadGradientSprite()
        {
            if (!File.Exists(GradientPath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(GradientPath));
                const int w = 256, h = 256;
                var top = new Color(0.035f, 0.035f, 0.045f);
                var bottom = new Color(0.36f, 0.37f, 0.39f);
                var texture = new Texture2D(w, h, TextureFormat.RGBA32, false);
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float v = y / (h - 1f);
                    // Сірий — знизу (v = 0), темний — згори; плавна крива.
                    var c = Color.Lerp(bottom, top, Mathf.SmoothStep(0f, 1f, v));
                    float dx = x / (w - 1f) - 0.5f, dy = v - 0.45f;
                    float vignette = 1f - 0.55f * Mathf.Clamp01((dx * dx * 1.2f + dy * dy) * 2.2f);
                    c *= vignette;
                    // Дизеринг ±0.5 рівня — без смуг на плавному градієнті.
                    float n = (Mathf.Sin(x * 12.9898f + y * 78.233f) * 43758.5453f) % 1f;
                    c += new Color(n, n, n, 0f) / 255f;
                    c.a = 1f;
                    texture.SetPixel(x, y, c);
                }
                File.WriteAllBytes(GradientPath, texture.EncodeToPNG());
                Object.DestroyImmediate(texture);
                AssetDatabase.ImportAsset(GradientPath);
                var importer = (TextureImporter)AssetImporter.GetAtPath(GradientPath);
                importer.textureType = TextureImporterType.Sprite;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.mipmapEnabled = false;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(GradientPath);
        }

        // ================= Налаштування =================

        static (RectTransform page, Button graphics, Button back) BuildSettingsPage(Transform canvas, SettingsService service)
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
            var showDeaths = ToggleRow(page, "ShowDeaths", "Лічильник смертей");
            var graphics = MenuButton(page, "GraphicsButton", "Графіка…");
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
            Set(panel, "_showDeaths", showDeaths);
            return (page, graphics, back);
        }

        // Рядки сторінки «Графіка»: параметр і підпис.
        static readonly (GraphicsOption option, string caption)[] GraphicsRows =
        {
            (GraphicsOption.RenderScale, "Масштаб рендеру"),
            (GraphicsOption.Upscaler, "Апскейлінг"),
            (GraphicsOption.Antialiasing, "Згладжування"),
            (GraphicsOption.Shadows, "Тіні"),
            (GraphicsOption.PostProcessing, "Кольорокорекція"),
            (GraphicsOption.Bloom, "Світіння (Bloom)"),
            (GraphicsOption.Ssao, "Затінення кутів (SSAO)"),
            (GraphicsOption.ParticleDensity, "Дим та іскри"),
            (GraphicsOption.ViewDistance, "Дальність огляду"),
            (GraphicsOption.HalfTextures, "Якість текстур"),
            (GraphicsOption.Anisotropic, "Анізотропна фільтрація"),
            (GraphicsOption.FpsLimit, "Ліміт FPS"),
            (GraphicsOption.VSync, "Вертикальна синхронізація"),
        };

        static (RectTransform page, Button back) BuildGraphicsPage(Transform canvas, SettingsService service)
        {
            var page = Column("GraphicsPage", canvas, new Vector2(130f, 0f), 820f);
            var bg = page.gameObject.AddComponent<Image>();
            bg.sprite = _rounded;
            bg.type = UnityEngine.UI.Image.Type.Sliced;
            bg.color = PanelColor;
            var layout = page.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(28, 28, 14, 18);
            layout.spacing = 4f;

            var title = Row(page, "Title", 60f);
            var titleText = MakeText("Label", title, "Графіка", 40, Orange, TextAnchor.MiddleLeft);
            titleText.fontStyle = FontStyle.Bold;
            Element(titleText.gameObject, 360f, 60f);
            var presetValue = MakeText("Preset", title, "", 26, new Color(1f, 1f, 1f, 0.85f), TextAnchor.MiddleRight);
            Element(presetValue.gameObject, 390f, 60f);

            var presets = Row(page, "Presets", 58f);
            var performance = SmallButton(presets, "PerformanceButton", "Продуктивність", 245f, 54f);
            var balanced = SmallButton(presets, "BalancedButton", "Баланс", 245f, 54f);
            var beautiful = SmallButton(presets, "BeautifulButton", "Красиво", 245f, 54f);

            var panel = page.gameObject.AddComponent<GraphicsPanel>();
            var so = new SerializedObject(panel);
            var rows = so.FindProperty("_rows");
            rows.arraySize = GraphicsRows.Length;
            for (int i = 0; i < GraphicsRows.Length; i++)
            {
                var (option, caption) = GraphicsRows[i];
                var row = Row(page, option.ToString(), 42f);
                var label = MakeText("Label", row, caption, 24, Color.white, TextAnchor.MiddleLeft);
                Element(label.gameObject, 430f, 42f);
                var previous = SmallButton(row, "Previous", "<", 52f, 38f);
                var value = MakeText("Value", row, "", 24, Orange, TextAnchor.MiddleCenter);
                Element(value.gameObject, 170f, 42f);
                var next = SmallButton(row, "Next", ">", 52f, 38f);
                var element = rows.GetArrayElementAtIndex(i);
                element.FindPropertyRelative("Option").enumValueIndex = (int)option;
                element.FindPropertyRelative("Previous").objectReferenceValue = previous;
                element.FindPropertyRelative("Next").objectReferenceValue = next;
                element.FindPropertyRelative("Value").objectReferenceValue = value;
            }
            so.FindProperty("_service").objectReferenceValue = service;
            so.FindProperty("_performance").objectReferenceValue = performance;
            so.FindProperty("_balanced").objectReferenceValue = balanced;
            so.FindProperty("_beautiful").objectReferenceValue = beautiful;
            so.FindProperty("_presetValue").objectReferenceValue = presetValue;
            so.ApplyModifiedPropertiesWithoutUndo();

            var back = MenuButton(page, "BackButton", "Назад");
            return (page, back);
        }

        // Компактна кнопка з підписом по центру (пресети, «< >»).
        static Button SmallButton(Transform parent, string name, string text, float width, float height)
        {
            var button = MenuButton(parent, name, text);
            Element(button.gameObject, width, height);
            var label = button.GetComponentInChildren<Text>();
            label.fontSize = 24;
            label.alignment = TextAnchor.MiddleCenter;
            label.rectTransform.offsetMin = Vector2.zero;
            return button;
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
