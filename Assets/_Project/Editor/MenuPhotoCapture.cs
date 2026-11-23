using System.Collections.Generic;
using System.IO;
using FireDemo.Electric;
using FireDemo.Extinguish;
using FireDemo.Hose;
using FireDemo.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// «Фото» механік для слайдшоу головного меню. Меню <c>FireDemo/Setup/Capture Menu Photos</c>: у відкритій сцені Main
    /// тимчасова камера знімає об'єкти рівня (гідрант, щиток, Ansul, пісок, кіт) там, де вони стоять, а предмети
    /// (сокира, вогнегасники, відро, рукав) і пожежника — на тротуарі навпроти будинку, щоб на фоні був будинок.
    /// Кадри — PNG у <c>Art/Menu/</c> (спрайти); після зйомки слайдшоу меню оновлюється (<see cref="MainMenuBuilder.AssignSlides"/>).
    /// Об'єкти, яких немає в сцені, пропускаються. Тимчасове прибирається; сцена зберігається лише зі зміною слайдшоу.
    /// </summary>
    public static class MenuPhotoCapture
    {
        const string Root = "Assets/_Project";
        const string ScenePath = Root + "/Scenes/Main.unity";
        const string Folder = Root + "/Art/Menu";
        const string PropsFolder = Root + "/Prefabs/Props";
        const int Width = 1600, Height = 900;
        const float Fov = 38f;

        /// <summary>Кадр слайдшоу: файл (без .png) і підпис.</summary>
        public readonly struct Shot
        {
            public readonly string File, Caption;

            public Shot(string file, string caption)
            {
                File = file;
                Caption = caption;
            }
        }

        /// <summary>Порядок слайдів у меню.</summary>
        public static readonly Shot[] Shots =
        {
            new("photo_firefighter", "Найгірша пожежна бригада міста"),
            new("photo_hose", "Рукав від машини й гідранта"),
            new("photo_panel", "Електрощиток: спершу вимкни струм"),
            new("photo_axe", "Сокира: двері, завали, дошки"),
            new("photo_extinguisher", "Вогнегасники: вода й порошок"),
            new("photo_sand", "Пісок — проти синього вогню"),
            new("photo_ansul", "Ansul: спринклери на весь поверх"),
            new("photo_cat", "Врятуй кота!"),
        };

        // «Студія» далеко за містом: підлога, задник і підсвітка — предмети знімаються без перешкод на нейтральному фоні.
        static readonly Vector3 StudioPoint = new(400f, 0f, 400f);
        // Звідки дивиться камера (від предмета до камери): трохи збоку, задник — за предметом (+z).
        static readonly Vector3 StudioView = new Vector3(-0.45f, 0f, -1f).normalized;

        [MenuItem("FireDemo/Setup/Capture Menu Photos")]
        public static void Capture()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath)
            {
                Debug.LogError($"[UI] Open {ScenePath} first");
                return;
            }
            Directory.CreateDirectory(Folder);
            var temp = new List<GameObject>();
            var cameraGo = new GameObject("MenuPhotoCamera") { hideFlags = HideFlags.DontSave };
            temp.Add(cameraGo);
            var camera = cameraGo.AddComponent<Camera>();
            camera.fieldOfView = Fov;
            camera.nearClipPlane = 0.03f;
            camera.farClipPlane = 400f;
            camera.enabled = false;
            var data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

            int saved = 0;
            var shotTemp = new List<GameObject>();
            try
            {
                BuildStudio(temp);
                Physics.SyncTransforms();
                foreach (var shot in Shots)
                {
                    // Об'єкти кадру — окремо, прибираються одразу після знімка (студія спільна).
                    foreach (var go in shotTemp) if (go != null) Object.DestroyImmediate(go);
                    shotTemp.Clear();
                    var subject = Stage(shot.File, shotTemp, out var preferredDir, out float pitch, out float fill);
                    if (subject == null || subject.Count == 0)
                    {
                        Debug.LogWarning($"[UI] Menu photo {shot.File}: subject not found in scene — skipped");
                        continue;
                    }
                    Physics.SyncTransforms();
                    if (!TryBounds(subject, out var bounds))
                    {
                        Debug.LogWarning($"[UI] Menu photo {shot.File}: subject has no renderers — skipped");
                        continue;
                    }
                    Frame(camera, bounds, preferredDir, pitch, fill, subject);
                    if (Render(camera, $"{Folder}/{shot.File}.png")) saved++;
                }
            }
            finally
            {
                temp.AddRange(shotTemp);
                foreach (var go in temp)
                {
                    if (go != null) Object.DestroyImmediate(go);
                }
            }

            AssetDatabase.Refresh();
            foreach (var shot in Shots)
                ConfigureSprite($"{Folder}/{shot.File}.png");

            var slideshow = Object.FindFirstObjectByType<MenuSlideshow>(FindObjectsInactive.Include);
            if (slideshow != null)
            {
                MainMenuBuilder.AssignSlides(slideshow);
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            else
            {
                Debug.LogWarning("[UI] MenuSlideshow not found — run FireDemo/Build Main Menu");
            }
            Debug.Log($"[UI] Menu photos captured: {saved}/{Shots.Length}");
        }

        // ---------- Що знімаємо ----------

        /// <summary>
        /// Ставить/знаходить об'єкти кадру. preferredDir — звідки дивиться камера (від об'єкта до камери, горизонтально);
        /// zero — обрати найвільніший бік. fill — запас кадру навколо об'єкта (більше — дрібніше).
        /// </summary>
        static List<GameObject> Stage(string file, List<GameObject> temp, out Vector3 preferredDir, out float pitch, out float fill)
        {
            preferredDir = StudioView;
            pitch = 10f;
            fill = 1.2f;
            var p = StudioPoint;
            switch (file)
            {
                case "photo_firefighter":
                {
                    pitch = 4f;
                    fill = 1.05f;
                    var parent = Temp("MenuPhotoFirefighter", temp);
                    // Пожежник дивиться трохи повз камеру.
                    parent.transform.SetPositionAndRotation(p, Quaternion.LookRotation(Quaternion.Euler(0f, 20f, 0f) * StudioView));
                    HumanModelBuilder.BuildFirefighter(parent.transform);
                    var axe = Prop("Axe", p + new Vector3(0.75f, 0f, 0.2f), Quaternion.Euler(0f, 30f, 80f), temp);
                    return List(parent, axe);
                }
                case "photo_hose":
                {
                    pitch = 14f;
                    fill = 1.3f;
                    var hydrant = FindNamed<HoseConnector>("Hydrant");
                    var copy = hydrant != null ? SceneCopy(hydrant.gameObject, p, temp) : null;
                    var hose = Prop("Hose", p + new Vector3(-0.8f, 0f, -0.2f), Quaternion.Euler(0f, 60f, 90f), temp);
                    return List(copy, hose);
                }
                case "photo_panel":
                {
                    var anchor = LevelAnchor("Alley/Panel");
                    var panel = FindNamed<ElectricPanel>("Breaker") ?? Object.FindFirstObjectByType<ElectricPanel>();
                    if (panel == null) return null;
                    pitch = 6f;
                    fill = 2.4f;
                    preferredDir = anchor != null ? Flat(anchor.forward) : Vector3.zero;
                    return List(panel.gameObject);
                }
                case "photo_axe":
                {
                    pitch = 22f;
                    fill = 1.25f;
                    var crate = Prop("Crate", p + new Vector3(0.3f, 0f, 0.4f), Quaternion.Euler(0f, 25f, 0f), temp);
                    var axe = Prop("Axe", p + new Vector3(-0.35f, 0f, -0.2f), Quaternion.Euler(0f, -20f, 75f), temp);
                    return List(axe, crate);
                }
                case "photo_extinguisher":
                {
                    pitch = 8f;
                    fill = 1.2f;
                    var powder = Prop("PowderExtinguisher", p + new Vector3(-0.25f, 0f, 0f), Quaternion.Euler(0f, 200f, 0f), temp);
                    var water = Prop("WaterExtinguisher", p + new Vector3(0.3f, 0f, 0.15f), Quaternion.Euler(0f, 160f, 0f), temp);
                    return List(powder, water);
                }
                case "photo_sand":
                {
                    pitch = 20f;
                    fill = 1.3f;
                    var sand = Object.FindFirstObjectByType<SandSource>();
                    var copy = sand != null ? SceneCopy(sand.gameObject, p + new Vector3(0.3f, 0f, 0.3f), temp) : null;
                    var bucket = Prop("Bucket", p + new Vector3(-0.7f, 0f, -0.3f), Quaternion.Euler(0f, 30f, 0f), temp);
                    return List(copy, bucket);
                }
                case "photo_ansul":
                {
                    // Важіль з 2-го поверху — копією в студії, на задній стіні.
                    var anchor = LevelAnchor("F2/Ansul");
                    var ansul = anchor != null ? NearestNamed(anchor.position, "Ansul") : null;
                    if (ansul == null) return null;
                    pitch = 4f;
                    fill = 1.5f;
                    var copy = Temp("MenuPhoto_Ansul", temp);
                    copy.transform.SetPositionAndRotation(StudioPoint + new Vector3(0f, 1.4f, 3.85f),
                        Quaternion.LookRotation(Vector3.back) * Quaternion.Inverse(Quaternion.LookRotation(Flat(anchor.forward))) * ansul.transform.rotation);
                    var local = Quaternion.Inverse(ansul.transform.rotation);
                    foreach (var mf in ansul.GetComponentsInChildren<MeshFilter>())
                    {
                        var mr = mf.GetComponent<MeshRenderer>();
                        if (mr == null || mf.sharedMesh == null || !mr.enabled) continue;
                        // Лише сам важіль і щиток (спринклери на стелі — теж діти AnsulLever).
                        if (mr.bounds.SqrDistance(ansul.transform.position) > 1.5f * 1.5f) continue;
                        var part = new GameObject(mf.name, typeof(MeshFilter), typeof(MeshRenderer));
                        part.transform.SetParent(copy.transform, false);
                        part.transform.localPosition = local * (mf.transform.position - ansul.transform.position);
                        part.transform.localRotation = local * mf.transform.rotation;
                        part.transform.localScale = mf.transform.lossyScale;
                        part.GetComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                        part.GetComponent<MeshRenderer>().sharedMaterials = mr.sharedMaterials;
                    }
                    preferredDir = new Vector3(-0.25f, 0f, -1f).normalized;
                    return List(copy);
                }
                case "photo_cat":
                {
                    pitch = 18f;
                    fill = 1.15f;
                    var parent = Temp("MenuPhotoCat", temp);
                    parent.transform.SetPositionAndRotation(p, Quaternion.LookRotation(Quaternion.Euler(0f, -50f, 0f) * StudioView));
                    HumanModelBuilder.BuildCat(parent.transform);
                    return List(parent);
                }
            }
            return null;
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 0.0001f ? v.normalized : Vector3.zero;
        }

        static Transform LevelAnchor(string path) => GameObject.Find("Level")?.transform.Find("Anchors/" + path);

        /// <summary>Найближчий до точки об'єкт з такою частиною імені (корінь із рендерерами).</summary>
        static GameObject NearestNamed(Vector3 point, string namePart)
        {
            GameObject best = null;
            float bestDistance = 4f;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.InstanceID))
            {
                if (!t.name.Contains(namePart) || t.GetComponentInChildren<Renderer>() == null) continue;
                if (t.parent != null && t.parent.name.Contains(namePart)) continue;
                float d = Vector3.Distance(t.position, point);
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = t.gameObject;
                }
            }
            return best;
        }

        /// <summary>Візуальна копія об'єкта сцени в студії (низом на підлогу, центром у точці).</summary>
        static GameObject SceneCopy(GameObject source, Vector3 groundPoint, List<GameObject> temp)
        {
            var go = Temp($"MenuPhoto_{source.name}", temp);
            go.transform.SetPositionAndRotation(groundPoint, Quaternion.Euler(0f, source.transform.eulerAngles.y, 0f));
            VisualCopy(source, go.transform);
            if (TryBounds(new List<GameObject> { go }, out var b))
                go.transform.position += new Vector3(groundPoint.x - b.center.x, groundPoint.y + 0.01f - b.min.y, groundPoint.z - b.center.z);
            return go;
        }

        /// <summary>Підлога, задник і світло студії.</summary>
        static void BuildStudio(List<GameObject> temp)
        {
            var root = Temp("MenuPhotoStudio", temp);
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(0.32f, 0.33f, 0.36f) };
            mat.SetFloat("_Smoothness", 0.1f);
            void Box(Vector3 center, Vector3 size)
            {
                var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
                b.hideFlags = HideFlags.DontSave;
                b.transform.SetParent(root.transform, false);
                b.transform.position = center;
                b.transform.localScale = size;
                b.GetComponent<Renderer>().sharedMaterial = mat;
            }
            Box(StudioPoint + new Vector3(0f, -0.05f, 0f), new Vector3(40f, 0.1f, 40f));
            Box(StudioPoint + new Vector3(0f, 6f, 4f), new Vector3(40f, 12f, 0.2f));
            Box(StudioPoint + new Vector3(4f, 6f, 0f), new Vector3(0.2f, 12f, 40f));
            var key = new GameObject("Key", typeof(Light));
            key.hideFlags = HideFlags.DontSave;
            key.transform.SetParent(root.transform, false);
            key.transform.position = StudioPoint + new Vector3(-2.5f, 3f, -3f);
            var light = key.GetComponent<Light>();
            light.type = LightType.Point;
            light.range = 12f;
            light.intensity = 6f;
            light.color = new Color(1f, 0.92f, 0.82f);
            light.shadows = LightShadows.None;
        }

        static List<GameObject> List(params GameObject[] items)
        {
            var list = new List<GameObject>();
            foreach (var i in items)
            {
                if (i != null) list.Add(i);
            }
            return list;
        }

        static GameObject Temp(string name, List<GameObject> temp)
        {
            var go = new GameObject(name) { hideFlags = HideFlags.DontSave };
            temp.Add(go);
            return go;
        }

        /// <summary>Копія префаба предмета (без зв'язку з префабом), стоїть низом на землі в точці.</summary>
        static GameObject Prop(string prefabName, Vector3 groundPoint, Quaternion rotation, List<GameObject> temp)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PropsFolder}/{prefabName}.prefab");
            if (prefab == null) return null;
            var go = Temp($"MenuPhoto_{prefabName}", temp);
            go.transform.SetPositionAndRotation(groundPoint, rotation);
            VisualCopy(prefab, go.transform);
            if (TryBounds(new List<GameObject> { go }, out var b))
                go.transform.position += new Vector3(groundPoint.x - b.center.x, groundPoint.y + 0.01f - b.min.y, groundPoint.z - b.center.z);
            return go;
        }

        /// <summary>Лише меші (MeshFilter + MeshRenderer) з префаба — без мережі, фізики й скриптів.</summary>
        static void VisualCopy(GameObject prefab, Transform parent)
        {
            foreach (var mf in prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                var mr = mf.GetComponent<MeshRenderer>();
                if (mr == null || mf.sharedMesh == null || !mf.gameObject.activeInHierarchy && !mf.gameObject.activeSelf) continue;
                var part = new GameObject(mf.name, typeof(MeshFilter), typeof(MeshRenderer));
                part.transform.SetParent(parent, false);
                // Поза частини відносно кореня префаба.
                var local = prefab.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                part.transform.localPosition = local.GetColumn(3);
                part.transform.localRotation = local.rotation;
                part.transform.localScale = local.lossyScale;
                part.GetComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                part.GetComponent<MeshRenderer>().sharedMaterials = mr.sharedMaterials;
            }
        }

        static T FindNamed<T>(string namePart) where T : Component
        {
            foreach (var c in Object.FindObjectsByType<T>(FindObjectsInactive.Exclude, FindObjectsSortMode.InstanceID))
            {
                if (c.name.Contains(namePart)) return c;
            }
            return null;
        }

        static GameObject FindByName(string namePart, string exclude = null)
        {
            GameObject best = null;
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.InstanceID))
            {
                // Піднімаємося до найвищого предка з такою назвою (сам об'єкт, а не одна його деталь).
                Transform hit = null;
                for (var t = r.transform; t != null; t = t.parent)
                {
                    if (t.name.Contains(namePart) && (exclude == null || !t.name.Contains(exclude))) hit = t;
                }
                if (hit != null && (best == null || hit.GetComponentsInChildren<Renderer>().Length > best.GetComponentsInChildren<Renderer>().Length))
                    best = hit.gameObject;
            }
            return best;
        }

        // ---------- Кадрування й рендер ----------

        static bool TryBounds(List<GameObject> objects, out Bounds bounds)
        {
            bounds = default;
            bool any = false;
            foreach (var go in objects)
            {
                foreach (var r in go.GetComponentsInChildren<Renderer>())
                {
                    if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer || !r.enabled) continue;
                    if (!any) bounds = r.bounds;
                    else bounds.Encapsulate(r.bounds);
                    any = true;
                }
            }
            return any;
        }

        /// <summary>
        /// Камера дивиться на центр об'єктів під кутом <paramref name="pitch"/> згори з такої відстані, щоб сфера навколо
        /// них займала кадр із запасом <paramref name="fill"/>. Бік — заданий або найвільніший (найдовший промінь без перешкод).
        /// </summary>
        static void Frame(Camera camera, Bounds bounds, Vector3 preferredDir, float pitch, float fill, List<GameObject> subject)
        {
            float radius = Mathf.Max(0.25f, bounds.extents.magnitude);
            float halfFov = Fov * 0.5f * Mathf.Deg2Rad;
            float distance = radius * fill / Mathf.Sin(halfFov);
            var dir = preferredDir.sqrMagnitude > 0.01f ? preferredDir.normalized : FreestSide(bounds.center, distance, subject);
            var pitchRot = Quaternion.AngleAxis(pitch, Vector3.Cross(Vector3.up, dir).normalized * -1f);
            var offset = pitchRot * dir * distance;
            // Невелике зміщення вгору — щоб об'єкт стояв у нижній частині кадру, а над ним був фон.
            var target = bounds.center + Vector3.up * radius * 0.15f;
            camera.transform.position = target + offset;
            camera.transform.rotation = Quaternion.LookRotation(target - camera.transform.position, Vector3.up);
        }

        static Vector3 FreestSide(Vector3 center, float distance, List<GameObject> subject)
        {
            var best = Vector3.left;
            float bestFree = -1f;
            for (int i = 0; i < 16; i++)
            {
                float a = i * Mathf.PI * 2f / 16f;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float free = distance * 1.2f;
                foreach (var hit in Physics.RaycastAll(center + Vector3.up * 0.3f, dir, distance * 1.2f, ~0, QueryTriggerInteraction.Ignore))
                {
                    bool own = false;
                    foreach (var go in subject)
                    {
                        if (hit.transform.IsChildOf(go.transform)) own = true;
                    }
                    if (!own) free = Mathf.Min(free, hit.distance);
                }
                // За рівної вільності — ближче до заходу (на вулицю, світліше).
                free += Vector3.Dot(dir, Vector3.left) * 0.01f;
                if (free > bestFree)
                {
                    bestFree = free;
                    best = dir;
                }
            }
            return best;
        }

        static bool Render(Camera camera, string path)
        {
            var rt = RenderTexture.GetTemporary(new RenderTextureDescriptor(Width, Height, RenderTextureFormat.ARGB32, 24)
            {
                msaaSamples = 4,
                sRGB = true,
            });
            try
            {
                camera.aspect = (float)Width / Height;
                var request = new RenderPipeline.StandardRequest { destination = rt };
                if (RenderPipeline.SupportsRenderRequest(camera, request))
                {
                    RenderPipeline.SubmitRenderRequest(camera, request);
                }
                else
                {
                    camera.targetTexture = rt;
                    camera.Render();
                    camera.targetTexture = null;
                }

                var previous = RenderTexture.active;
                RenderTexture.active = rt;
                var texture = new Texture2D(Width, Height, TextureFormat.RGB24, false);
                texture.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                texture.Apply();
                RenderTexture.active = previous;
                File.WriteAllBytes(path, texture.EncodeToPNG());
                Object.DestroyImmediate(texture);
                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[UI] Menu photo {path} failed: {e.Message}");
                return false;
            }
            finally
            {
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        static void ConfigureSprite(string path)
        {
            if (AssetImporter.GetAtPath(path) is not TextureImporter importer) return;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.maxTextureSize = 2048;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
        }
    }
}
