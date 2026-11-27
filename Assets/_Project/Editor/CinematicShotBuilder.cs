using System.Collections.Generic;
using System.IO;
using FireDemo.Core;
using UnityEditor;
using UnityEngine;

namespace FireDemo.EditorTools
{
    /// <summary>Опис кадру катсцени для білдерів: шлях камери, погляд (панорама) і «об'єктив».</summary>
    public sealed class ShotSpec
    {
        /// <summary>From, Via…, To (мінімум одна точка).</summary>
        public Vector3[] Path;
        public Vector3 LookAt;
        /// <summary>Куди погляд доходить у кінці кадру (null — весь кадр на LookAt).</summary>
        public Vector3? LookAtTo;
        public float FovFrom, FovTo, RollFrom, RollTo, Handheld;
        public CinematicEase Ease = CinematicEase.InOut;
        public CinematicEase LookEase = CinematicEase.InOut;
    }

    /// <summary>
    /// Розставляє точки кадрів <see cref="CinematicShot"/> під батьком: знаходить наявні за іменем або створює
    /// (посилання з компонентів на From/To/LookAt не ламаються), зайві Via/LookAtTo прибирає, <see cref="ShotLens"/>
    /// — на From. Плюс прев'ю: кадри катсцени в PNG без Play Mode.
    /// </summary>
    public static class CinematicShotBuilder
    {
        public static void Apply(Transform parent, int index, ShotSpec spec)
        {
            string prefix = $"Shot{index}";
            var path = spec.Path;
            Point(parent, prefix + "_From", path[0]);
            Point(parent, prefix + "_To", path[path.Length - 1]);
            int via = Mathf.Max(0, path.Length - 2);
            for (int i = 0; i < via; i++) Point(parent, $"{prefix}_Via{i}", path[i + 1]);
            for (int i = via; ; i++)
            {
                var stale = parent.Find($"{prefix}_Via{i}");
                if (stale == null) break;
                Object.DestroyImmediate(stale.gameObject);
            }
            Point(parent, prefix + "_LookAt", spec.LookAt);
            if (spec.LookAtTo.HasValue) Point(parent, prefix + "_LookAtTo", spec.LookAtTo.Value);
            else Remove(parent, prefix + "_LookAtTo");

            var from = parent.Find(prefix + "_From");
            var lens = from.GetComponent<ShotLens>();
            if (lens == null) lens = from.gameObject.AddComponent<ShotLens>();
            lens.FovFrom = spec.FovFrom;
            lens.FovTo = spec.FovTo;
            lens.RollFrom = spec.RollFrom;
            lens.RollTo = spec.RollTo;
            lens.Handheld = spec.Handheld;
            lens.Ease = spec.Ease;
            lens.LookEase = spec.LookEase;
            EditorUtility.SetDirty(lens);
        }

        /// <summary>Прибрати точки кадрів від <paramref name="count"/> і далі.</summary>
        public static void RemoveShotsFrom(Transform parent, int count)
        {
            var doomed = new List<GameObject>();
            foreach (Transform child in parent)
            {
                if (!child.name.StartsWith("Shot")) continue;
                int end = child.name.IndexOf('_');
                if (end > 4 && int.TryParse(child.name.Substring(4, end - 4), out int i) && i >= count) doomed.Add(child.gameObject);
            }
            foreach (var go in doomed) Object.DestroyImmediate(go);
        }

        static void Point(Transform parent, string name, Vector3 position)
        {
            var t = parent.Find(name);
            if (t == null)
            {
                t = new GameObject(name).transform;
                t.SetParent(parent, false);
            }
            t.position = position;
        }

        static void Remove(Transform parent, string name)
        {
            var t = parent.Find(name);
            if (t != null) Object.DestroyImmediate(t.gameObject);
        }

        // ---------- Прев'ю ----------

        /// <summary>
        /// Відрендерити кадр <paramref name="shot"/> на прогресах <paramref name="progresses"/> у PNG (головна камера
        /// сцени як зразок налаштувань). Повертає шляхи файлів.
        /// </summary>
        public static List<string> Preview(CinematicShot shot, float[] progresses, string folder, string name, int width = 480, int height = 270)
        {
            var files = new List<string>();
            foreach (float p in progresses)
            {
                var pose = shot.Evaluate(p, 0f, out float fov);
                string file = Path.Combine(folder, $"{name}_{Mathf.RoundToInt(p * 100):000}.png");
                RenderPose(pose, fov > 0f ? fov : 60f, file, width, height);
                files.Add(file);
            }
            return files;
        }

        /// <summary>Відрендерити одну позу камери в PNG.</summary>
        public static void RenderPose(Pose pose, float fov, string file, int width = 480, int height = 270)
        {
            var main = Camera.main;
            var go = new GameObject("CinematicPreviewCamera") { hideFlags = HideFlags.HideAndDontSave };
            var camera = go.AddComponent<Camera>();
            if (main != null) camera.CopyFrom(main);
            camera.transform.SetPositionAndRotation(pose.position, pose.rotation);
            camera.fieldOfView = fov;
            var rt = RenderTexture.GetTemporary(width, height, 24);
            camera.targetTexture = rt;
            try
            {
                camera.Render();
                var previous = RenderTexture.active;
                RenderTexture.active = rt;
                var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
                texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                texture.Apply();
                RenderTexture.active = previous;
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllBytes(file, texture.EncodeToPNG());
                Object.DestroyImmediate(texture);
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.ReleaseTemporary(rt);
                Object.DestroyImmediate(go);
            }
        }

        /// <summary>Колайдери на шляху камери (камера не має пролітати крізь стіни): імена перших влучань.</summary>
        public static List<string> PathHits(CinematicShot shot, int steps = 60)
        {
            var hits = new List<string>();
            var prev = shot.Evaluate(0f, 0f, out _).position;
            for (int i = 1; i <= steps; i++)
            {
                var p = shot.Evaluate(i / (float)steps, 0f, out _).position;
                var d = p - prev;
                if (d.sqrMagnitude > 1e-6f && Physics.Raycast(prev, d, out var hit, d.magnitude, ~0, QueryTriggerInteraction.Ignore))
                    hits.Add($"{i / (float)steps:0.00}: {hit.collider.name}");
                if (Physics.CheckSphere(p, 0.2f, ~0, QueryTriggerInteraction.Ignore))
                    hits.Add($"{i / (float)steps:0.00}: inside collider");
                prev = p;
            }
            return hits;
        }

        // ---------- Застосувати до відкритої сцени ----------

        /// <summary>Розставити кінокадри вступу й фіналу у відкритій сцені, не перебудовуючи рівень.</summary>
        [MenuItem("FireDemo/Cutscenes/Apply Cinematic Shots")]
        public static void ApplyToOpenScene()
        {
            var level = GameObject.Find("Level");
            if (level == null)
            {
                Debug.LogError("[Setup] Cinematic shots: no Level");
                return;
            }
            var root = level.transform;
            var intro = root.Find(IntroLevelBuilder.CutscenePath);
            var impact = root.Find(IntroLevelBuilder.ImpactPath);
            if (intro != null && impact != null) IntroLevelBuilder.ApplyIntroShots(intro, impact.position);
            else Debug.LogWarning("[Setup] Cinematic shots: intro cutscene or impact anchor not found");
            var ending = root.Find("Cutscenes/" + MissionBuilder.EndingCutscene);
            var ambulance = root.Find(StreetLevelBuilder.AmbulancePointPath);
            if (ending != null && ambulance != null) MissionBuilder.ApplyEndingShots(ending.GetComponent<Mission.CutsceneDef>(), ambulance.position);
            else Debug.LogWarning("[Setup] Cinematic shots: ending cutscene or ambulance point not found");
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(level.scene);
            Debug.Log("[Setup] Cinematic shots applied");
        }
    }
}
