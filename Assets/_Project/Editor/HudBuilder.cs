using System;
using System.IO;
using FireDemo.Interaction;
using FireDemo.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Стилізований HUD: матові смужки здоров'я й костюма з іконками (зліва внизу) і три слоти інвентаря з іконками
    /// предметів (внизу по центру). Генерує спрайти (серце, шолом, м'яке світіння), рендерить іконки префабів
    /// пропів у PNG і прописує їх у <see cref="PickupItem"/>. Повторний запуск перебудовує все це.
    /// </summary>
    public static class HudBuilder
    {
        const string Root = "Assets/_Project";
        const string UiArt = Root + "/Art/UI";
        const string IconFolder = UiArt + "/Icons";
        const string PropsFolder = Root + "/Prefabs/Props";
        const int IconSize = 128;


        static Font _font;
        static Sprite _rounded, _circle, _pill;
        const float BarWidth = 380f, BarHeight = 46f;
        // Суцільні матові кольори смужок (градієнт прибрано на прохання користувача).
        static readonly Color HealthColor = new(0.86f, 0.3f, 0.32f);
        static readonly Color SuitColor = new(0.95f, 0.7f, 0.28f);

        [MenuItem("FireDemo/Build HUD")]
        public static void Build()
        {
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _rounded = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
            _circle = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");

            var canvas = GameObject.Find("UI");
            var hud = canvas != null ? canvas.GetComponent<Hud>() : null;
            var root = canvas != null ? canvas.transform.Find("HUD") : null;
            if (hud == null || root == null)
            {
                Debug.LogError("[UI] Build HUD: UI with Hud and HUD root not found in the active scene");
                return;
            }

            var heart = GenerateSprite("IconHeart", 128, Heart, 0);
            var shield = GenerateSprite("IconShield", 128, Shield, 0);
            var glow = GenerateSprite("SoftGlow", 64, SoftRect, 24);
            _pill = GenerateSprite("BarRounded", 64, BarRounded, 16);
            var healthGradient = GenerateGradient("BarHealth", HealthColor, HealthColor);
            var suitGradient = GenerateGradient("BarSuit", SuitColor, SuitColor);
            RenderItemIcons();

            foreach (var name in new[] { "Vitals", "Inventory" })
            {
                var old = root.Find(name);
                if (old != null) Object.DestroyImmediate(old.gameObject);
            }

            // ---------- Смужки зліва внизу ----------
            var vitals = Rect("Vitals", root);
            vitals.anchorMin = vitals.anchorMax = vitals.pivot = Vector2.zero;
            vitals.anchoredPosition = new Vector2(28f, 26f);
            vitals.sizeDelta = new Vector2(BarWidth, BarHeight * 2f + 14f);
            var protection = Bar(vitals, "SuitProtection", BarHeight + 14f, shield, suitGradient, Color.white, 0f);
            var health = Bar(vitals, "Health", 0f, heart, healthGradient, new Color(1f, 0.92f, 0.9f), 0.3f);

            // ---------- Слоти внизу по центру ----------
            var inventory = Rect("Inventory", root);
            inventory.anchorMin = inventory.anchorMax = inventory.pivot = new Vector2(0.5f, 0f);
            inventory.anchoredPosition = new Vector2(0f, 28f);
            const float size = 104f, gap = 18f;
            inventory.sizeDelta = new Vector2(3 * size + 2 * gap, size + 30f);
            var slots = new HudSlot[3];
            for (int i = 0; i < 3; i++) slots[i] = Slot(inventory, i, new Vector2(i * (size + gap), 0f), size, glow);

            // Підказка для предмета в руках — над слотами (раніше стояла внизу по центру).
            var heldPrompt = root.Find("HeldPrompt") as RectTransform;
            if (heldPrompt != null) heldPrompt.anchoredPosition = new Vector2(0f, 28f + size + 40f);

            Set(hud, "_vitalsRoot", vitals.gameObject);
            Set(hud, "_health", health);
            Set(hud, "_protection", protection);
            Set(hud, "_inventoryRoot", inventory.gameObject);
            var so = new SerializedObject(hud);
            var array = so.FindProperty("_slots");
            array.arraySize = slots.Length;
            for (int i = 0; i < slots.Length; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = slots[i];
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(canvas.scene);
            Debug.Log("[UI] HUD built");
        }

        // ================= Смужка =================

        static HudBar Bar(RectTransform parent, string name, float y, Sprite icon, Sprite gradient, Color pulse, float lowThreshold)
        {
            var row = Rect(name, parent);
            row.anchorMin = row.anchorMax = row.pivot = Vector2.zero;
            row.anchoredPosition = new Vector2(0f, y);
            row.sizeDelta = new Vector2(BarWidth, BarHeight);

            // Body тремтить від шкоди; усе інше — всередині.
            var body = Rect("Body", row);
            Stretch(body);
            var back = Img("Back", body, _pill, new Color(0.05f, 0.05f, 0.06f, 0.6f), sliced: true);
            Stretch(back.rectTransform);

            var ghost = Img("Ghost", body, _pill, new Color(0.85f, 0.82f, 0.78f, 0.55f), sliced: true);
            LeftPart(ghost.rectTransform);

            // Заливка: маска змінної ширини, під нею градієнт на всю ширину смужки —
            // кольори не стискаються, правий край заокруглений.
            var fillMask = Img("Fill", body, _pill, Color.white, sliced: true);
            LeftPart(fillMask.rectTransform);
            fillMask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            var grad = Img("Gradient", fillMask.rectTransform, gradient, Color.white);
            FullBarWidth(grad.rectTransform);
            var flash = Img("Flash", fillMask.rectTransform, null, new Color(1f, 1f, 1f, 0f));
            FullBarWidth(flash.rectTransform);

            var iconImage = Img("Icon", body, icon, Color.white);
            var ir = iconImage.rectTransform;
            ir.anchorMin = ir.anchorMax = ir.pivot = new Vector2(0f, 0.5f);
            ir.anchoredPosition = new Vector2(14f, 0f);
            ir.sizeDelta = new Vector2(BarHeight - 14f, BarHeight - 14f);
            iconImage.preserveAspect = true;
            var shadow = iconImage.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.35f);
            shadow.effectDistance = new Vector2(1.5f, -1.5f);

            var hudBar = row.gameObject.AddComponent<HudBar>();
            Set(hudBar, "_body", body);
            Set(hudBar, "_fill", fillMask.rectTransform);
            Set(hudBar, "_ghost", ghost.rectTransform);
            Set(hudBar, "_gradient", grad);
            Set(hudBar, "_flash", flash);
            Set(hudBar, "_icon", ir);
            var so = new SerializedObject(hudBar);
            so.FindProperty("_pulseColor").colorValue = pulse;
            so.FindProperty("_lowThreshold").floatValue = lowThreshold;
            so.ApplyModifiedPropertiesWithoutUndo();
            return hudBar;
        }

        // Ліва частина смужки: ширину задає HudBar через anchorMax.x.
        static void LeftPart(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        // Дитина маски завжди на всю ширину смужки (від лівого краю маски).
        static void FullBarWidth(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = new Vector2(BarWidth, 0f);
        }

        // ================= Слот =================

        static HudSlot Slot(RectTransform parent, int index, Vector2 position, float size, Sprite glow)
        {
            var slot = Rect($"Slot{index + 1}", parent);
            slot.anchorMin = slot.anchorMax = slot.pivot = Vector2.zero;
            slot.anchoredPosition = position;
            slot.sizeDelta = new Vector2(size, size);

            var content = Rect("Content", slot);
            content.anchorMin = content.anchorMax = content.pivot = new Vector2(0.5f, 0.5f);
            content.sizeDelta = new Vector2(size, size);

            var glowImage = Img("Glow", content, glow, new Color(1f, 0.55f, 0.12f, 0f), sliced: true);
            Stretch(glowImage.rectTransform, -16f);
            var frame = Img("Frame", content, _rounded, new Color(1f, 1f, 1f, 0.22f), sliced: true);
            Stretch(frame.rectTransform);
            var background = Img("Background", content, _rounded, new Color(0.07f, 0.07f, 0.09f, 0.72f), sliced: true);
            Stretch(background.rectTransform, 3f);

            var icon = Img("Icon", content, null, Color.white);
            var ir = icon.rectTransform;
            ir.anchorMin = ir.anchorMax = ir.pivot = new Vector2(0.5f, 0.5f);
            ir.anchoredPosition = new Vector2(0f, 7f);
            ir.sizeDelta = new Vector2(size * 0.72f, size * 0.72f);
            icon.preserveAspect = true;
            icon.enabled = false;

            // Підпис унизу слота: довгі назви ("powder extinguisher") — у два рядки дрібнішим шрифтом.
            var label = Label("Label", content, "", 15, new Color(1f, 1f, 1f, 0.9f), TextAnchor.LowerCenter);
            var lr = label.rectTransform;
            lr.anchorMin = Vector2.zero;
            lr.anchorMax = new Vector2(1f, 0f);
            lr.pivot = new Vector2(0.5f, 0f);
            lr.anchoredPosition = new Vector2(0f, 4f);
            lr.sizeDelta = new Vector2(-8f, 32f);
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.lineSpacing = 0.85f;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 10;
            label.resizeTextMaxSize = 15;
            Shadowed(label.gameObject);

            var hudSlot = slot.gameObject.AddComponent<HudSlot>();
            Set(hudSlot, "_content", content);
            Set(hudSlot, "_background", background);
            Set(hudSlot, "_frame", frame);
            Set(hudSlot, "_glow", glowImage);
            Set(hudSlot, "_icon", icon);
            Set(hudSlot, "_label", label);
            return hudSlot;
        }

        // ================= Іконки предметів =================

        // Кожен префаб пропа з PickupItem рендеримо ортокамерою в PNG з прозорим тлом.
        static void RenderItemIcons()
        {
            Directory.CreateDirectory(IconFolder);
            bool fog = RenderSettings.fog;
            RenderSettings.fog = false;
            var rt = new RenderTexture(IconSize * 2, IconSize * 2, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            var cameraGo = new GameObject("IconCamera") { hideFlags = HideFlags.HideAndDontSave };
            var camera = cameraGo.AddComponent<Camera>();
            camera.enabled = false;
            camera.orthographic = true;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            camera.nearClipPlane = 0.01f;
            camera.farClipPlane = 20f;
            camera.targetTexture = rt;
            camera.allowHDR = false;

            try
            {
                foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { PropsFolder }))
                {
                    var path = AssetDatabase.GUIDToAssetPath(guid);
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (prefab.GetComponent<PickupItem>() == null) continue;
                    var sprite = RenderIcon(prefab, camera, rt);
                    if (sprite == null) continue;

                    var contents = PrefabUtility.LoadPrefabContents(path);
                    try
                    {
                        Set(contents.GetComponent<PickupItem>(), "_icon", sprite);
                        PrefabUtility.SaveAsPrefabAsset(contents, path);
                    }
                    finally
                    {
                        PrefabUtility.UnloadPrefabContents(contents);
                    }
                }
            }
            finally
            {
                RenderSettings.fog = fog;
                camera.targetTexture = null;
                Object.DestroyImmediate(cameraGo);
                rt.Release();
                Object.DestroyImmediate(rt);
            }
        }

        static Sprite RenderIcon(GameObject prefab, Camera camera, RenderTexture rt)
        {
            var origin = new Vector3(0f, -300f, 0f);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            instance.hideFlags = HideFlags.HideAndDontSave;
            instance.transform.SetPositionAndRotation(origin, Quaternion.identity);
            try
            {
                var bounds = new Bounds();
                bool any = false;
                foreach (var r in instance.GetComponentsInChildren<Renderer>(true))
                {
                    bool mesh = r is MeshRenderer || r is SkinnedMeshRenderer;
                    if (!mesh || !r.enabled || !r.gameObject.activeInHierarchy)
                    {
                        r.enabled = false;
                        continue;
                    }
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    if (!any) bounds = r.bounds;
                    else bounds.Encapsulate(r.bounds);
                    any = true;
                }
                if (!any) return null;

                // Погляд згори-збоку; ортокамера вміщає всю коробку предмета.
                var rotation = Quaternion.Euler(28f, -38f, 0f);
                camera.transform.SetPositionAndRotation(bounds.center - rotation * Vector3.forward * 10f, rotation);
                float extent = 0f;
                var inv = Quaternion.Inverse(rotation);
                for (int i = 0; i < 8; i++)
                {
                    var corner = bounds.center + Vector3.Scale(bounds.extents,
                        new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var local = inv * (corner - bounds.center);
                    extent = Mathf.Max(extent, Mathf.Abs(local.x), Mathf.Abs(local.y));
                }
                camera.orthographicSize = extent * 1.08f;
                camera.Render();

                var previous = RenderTexture.active;
                RenderTexture.active = rt;
                var big = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
                big.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                big.Apply();
                RenderTexture.active = previous;

                var file = $"{IconFolder}/{prefab.name}.png";
                File.WriteAllBytes(file, Downsample(big).EncodeToPNG());
                Object.DestroyImmediate(big);
                return ImportSprite(file, 0);
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        // 2× → 1× (усереднення 2×2): м'якші краї. Колір домножений на альфу, щоб краї не темніли.
        static Texture2D Downsample(Texture2D big)
        {
            var small = new Texture2D(IconSize, IconSize, TextureFormat.RGBA32, false);
            for (int y = 0; y < IconSize; y++)
            for (int x = 0; x < IconSize; x++)
            {
                Color sum = Color.clear;
                float alpha = 0f;
                for (int dy = 0; dy < 2; dy++)
                for (int dx = 0; dx < 2; dx++)
                {
                    var c = big.GetPixel(x * 2 + dx, y * 2 + dy);
                    sum += new Color(c.r * c.a, c.g * c.a, c.b * c.a, 0f);
                    alpha += c.a;
                }
                var result = alpha > 1e-4f ? new Color(sum.r / alpha, sum.g / alpha, sum.b / alpha, alpha / 4f) : Color.clear;
                small.SetPixel(x, y, result);
            }
            small.Apply();
            return small;
        }

        // ================= Згенеровані спрайти =================

        delegate float Shape(float x, float y);

        // Біла фігура (зафарбовує Image) з згладженими краями: 4×4 вибірки на піксель.
        static Sprite GenerateSprite(string name, int size, Shape shape, int border)
        {
            Directory.CreateDirectory(UiArt);
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float a = 0f;
                for (int sy = 0; sy < 4; sy++)
                for (int sx = 0; sx < 4; sx++)
                {
                    float u = (x + (sx + 0.5f) / 4f) / size;
                    float v = (y + (sy + 0.5f) / 4f) / size;
                    a += shape(u, v);
                }
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, a / 16f));
            }
            texture.Apply();
            var file = $"{UiArt}/{name}.png";
            File.WriteAllBytes(file, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            return ImportSprite(file, border);
        }

        // Серце: класична крива (x² + y² − 1)³ − x²y³ ≤ 0.
        static float Heart(float u, float v)
        {
            float x = (u - 0.5f) * 2.6f;
            float y = (v - 0.45f) * 2.6f;
            float a = x * x + y * y - 1f;
            return a * a * a - x * x * y * y * y <= 0f ? 1f : 0f;
        }

        // Щит: пласкуватий верх, прямі боки, донизу звужується до вістря.
        static float Shield(float u, float v)
        {
            float x = Mathf.Abs(u - 0.5f);
            float top = 0.86f - 0.08f * (x / 0.36f) * (x / 0.36f);
            if (v > top || v < 0.08f) return 0f;
            float half = v > 0.5f ? 0.36f : 0.36f * Mathf.Sqrt((v - 0.08f) / 0.42f);
            return x <= half ? 1f : 0f;
        }

        // Прямокутник з невеликим заокругленням (радіус 10 px із 64); 9-slice з межею 16 px.
        static float BarRounded(float u, float v)
        {
            const float radius = 10f / 64f;
            float dx = Mathf.Max(0f, Mathf.Abs(u - 0.5f) - (0.5f - radius));
            float dy = Mathf.Max(0f, Mathf.Abs(v - 0.5f) - (0.5f - radius));
            return dx * dx + dy * dy <= radius * radius ? 1f : 0f;
        }

        // Заливка смужки: горизонтальний градієнт від left до right (однакові кольори — суцільна).
        static Sprite GenerateGradient(string name, Color left, Color right)
        {
            Directory.CreateDirectory(UiArt);
            const int width = 256, height = 4;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            for (int x = 0; x < width; x++)
            {
                var c = Color.Lerp(left, right, Mathf.SmoothStep(0f, 1f, x / (width - 1f)));
                for (int y = 0; y < height; y++) texture.SetPixel(x, y, c);
            }
            texture.Apply();
            var file = $"{UiArt}/{name}.png";
            File.WriteAllBytes(file, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            return ImportSprite(file, 0);
        }

        // М'яке світіння: заокруглений прямокутник з гаусовим спадом; 9-slice з межею 24 px.
        static float SoftRect(float u, float v)
        {
            float dx = Mathf.Max(0f, Mathf.Abs(u - 0.5f) - 0.1f);
            float dy = Mathf.Max(0f, Mathf.Abs(v - 0.5f) - 0.1f);
            float d = Mathf.Sqrt(dx * dx + dy * dy) / 0.4f;
            return Mathf.Clamp01(Mathf.Exp(-d * d * 6f) * (1f - d));
        }

        static Sprite ImportSprite(string file, int border)
        {
            AssetDatabase.ImportAsset(file, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(file);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.spriteBorder = new Vector4(border, border, border, border);
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(file);
        }

        // ================= UI-утиліти =================

        static RectTransform Rect(string name, Transform parent)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            return rt;
        }

        static Image Img(string name, Transform parent, Sprite sprite, Color color, bool sliced = false)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            if (sliced) image.type = Image.Type.Sliced;
            return image;
        }

        static void Filled(Image image)
        {
            image.type = Image.Type.Filled;
            image.fillMethod = Image.FillMethod.Horizontal;
            image.fillOrigin = (int)Image.OriginHorizontal.Left;
            image.fillAmount = 1f;
        }

        static Text Label(string name, Transform parent, string text, int size, Color color, TextAnchor anchor)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.font = _font;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = anchor;
            t.raycastTarget = false;
            return t;
        }

        static void Shadowed(GameObject go)
        {
            var shadow = go.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.7f);
            shadow.effectDistance = new Vector2(1.5f, -1.5f);
        }

        static void Stretch(RectTransform rt, float inset = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(inset, inset);
            rt.offsetMax = new Vector2(-inset, -inset);
        }

        static void Set(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field) ?? throw new ArgumentException($"{target.GetType().Name}.{field} not found");
            prop.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
