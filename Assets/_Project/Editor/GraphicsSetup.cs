using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Рівень графіки: post-processing (tonemapping, кольорокорекція, базова віньєтка),
    /// глобальні Volume у сцені й запечені reflection probes (по одній на поверх вежі + вулиця).
    /// Ідемпотентно: повторний запуск оновлює наявне.
    /// </summary>
    public static class GraphicsSetup
    {
        const string Root = "Assets/_Project";
        const string PipelinePath = Root + "/Settings/URP_Pipeline.asset";
        public const string RendererPath = Root + "/Settings/URP_Renderer.asset";
        const string LookProfilePath = Root + "/Settings/PostProcess_Look.asset";
        const string EffectsProfilePath = Root + "/Settings/PostProcess_ScreenEffects.asset";
        const string ProbesFolder = Root + "/Art/Probes";
        const string PostProcessDataPath = "Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset";

        public const string LookVolumeName = "PostProcess";
        public const string EffectsVolumeName = "ScreenEffectsVolume";
        public const string ProbesRootName = "ReflectionProbes";

        // Вежа (див. StreetLevelBuilder.Tower): x 11..31, z −15..15, 9 поверхів по 3.6 м.
        const float TowerMinX = 11f, TowerMaxX = 31f, TowerMinZ = -15f, TowerMaxZ = 15f;
        const float FloorPitch = 3.6f;
        const int FloorCount = 9;
        const float CaptureX = 15f, CaptureZ = -9f;

        [MenuItem("FireDemo/Graphics/Setup Post-processing")]
        public static void SetupPostProcessing()
        {
            ConfigurePipeline();
            var look = LoadOrCreateProfile(LookProfilePath);
            ConfigureLook(look);
            var effects = LoadOrCreateProfile(EffectsProfilePath);
            ConfigureEffects(effects);
            EnsureVolume(LookVolumeName, look, priority: 0f);
            EnsureVolume(EffectsVolumeName, effects, priority: 10f);
            ConfigureCameras();
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkAllScenesDirty();
            Debug.Log("[Gfx] Post-processing configured");
        }

        [MenuItem("FireDemo/Graphics/Bake Reflection Probes")]
        public static void BakeReflectionProbes()
        {
            var probes = CreateProbes();
            if (!AssetDatabase.IsValidFolder(ProbesFolder)) AssetDatabase.CreateFolder(Root + "/Art", "Probes");
            foreach (var probe in probes)
            {
                string path = $"{ProbesFolder}/{probe.name}.exr";
                if (!Lightmapping.BakeReflectionProbe(probe, path))
                {
                    Debug.LogError($"[Gfx] Probe bake failed: {probe.name}");
                    continue;
                }
                AssetDatabase.ImportAsset(path);
                probe.customBakedTexture = AssetDatabase.LoadAssetAtPath<Texture>(path);
            }
            EditorSceneManager.MarkAllScenesDirty();
            Debug.Log($"[Gfx] Baked {probes.Count} reflection probes");
        }

        /// <summary>
        /// Запекти occlusion culling сцени: поверхи вежі за перекриттями й стінами не рендеряться (атріум і сходи
        /// Umbra враховує сама). Прозоре скло — не оклюдер. Перезапікати після <c>Rebuild Level</c>.
        /// </summary>
        [MenuItem("FireDemo/Graphics/Bake Occlusion Culling")]
        public static void BakeOcclusion()
        {
            int glass = 0;
            foreach (var renderer in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var go = renderer.gameObject;
                var flags = GameObjectUtility.GetStaticEditorFlags(go);
                if ((flags & StaticEditorFlags.OccluderStatic) == 0 || !IsTransparent(renderer)) continue;
                GameObjectUtility.SetStaticEditorFlags(go, flags & ~StaticEditorFlags.OccluderStatic);
                glass++;
            }
            StaticOcclusionCulling.smallestOccluder = 1f;
            StaticOcclusionCulling.smallestHole = 0.25f;
            StaticOcclusionCulling.backfaceThreshold = 100f;
            bool ok = StaticOcclusionCulling.Compute();
            EditorSceneManager.MarkAllScenesDirty();
            Debug.Log($"[Gfx] Occlusion culling baked: {ok}, glass occluders off: {glass}");
        }

        static bool IsTransparent(Renderer renderer)
        {
            foreach (var m in renderer.sharedMaterials)
                if (m != null && m.renderQueue >= (int)RenderQueue.Transparent) return true;
            return false;
        }

        /// <summary>
        /// Крок сцени (<see cref="GameSetupStepAttribute"/> 950): дим і пил з будь-якого білдера не більші за
        /// <see cref="MaterialShaders.MaxSmokeScreenSize"/> екрана — великі клуби впритул дорого перемальовувати.
        /// </summary>
        [GameSetupStep(950)]
        static void ClampSmokeSize(GameSetupContext ctx)
        {
            foreach (var r in Object.FindObjectsByType<ParticleSystemRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var m = r.sharedMaterial;
                if (m == null || !m.name.Contains("Smoke") || r.maxParticleSize <= MaterialShaders.MaxSmokeScreenSize) continue;
                r.maxParticleSize = MaterialShaders.MaxSmokeScreenSize;
                EditorUtility.SetDirty(r);
            }
        }

        // ---------- Pipeline ----------

        static void ConfigurePipeline()
        {
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
            var so = new SerializedObject(pipeline);
            so.FindProperty("m_ReflectionProbeBlending").boolValue = true;
            so.FindProperty("m_ReflectionProbeBoxProjection").boolValue = true;
            // HDR вимкнено заради 60 FPS на Intel HD 5500 (вмикається з bloom у налаштуваннях графіки).
            so.FindProperty("m_SupportsHDR").boolValue = false;
            so.FindProperty("m_ShadowDistance").floatValue = 25f;
            so.FindProperty("m_MainLightShadowmapResolution").intValue = 1024;
            // Заломлення у воді (калюжі, краплі) читає _CameraOpaqueTexture.
            so.FindProperty("m_RequireOpaqueTexture").boolValue = true;
            so.FindProperty("m_OpaqueDownsampling").intValue = (int)Downsampling.None;
            so.ApplyModifiedPropertiesWithoutUndo();

            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
            var rso = new SerializedObject(renderer);
            var data = rso.FindProperty("postProcessData");
            if (data.objectReferenceValue == null)
                data.objectReferenceValue = AssetDatabase.LoadAssetAtPath<PostProcessData>(PostProcessDataPath);
            rso.ApplyModifiedPropertiesWithoutUndo();
            KeepSsaoInBuild(renderer);
            EditorUtility.SetDirty(pipeline);
            EditorUtility.SetDirty(renderer);
        }

        /// <summary>
        /// Фіча SSAO в асеті — увімкнена: інакше білд викидає її шейдер і в «Красиво» SSAO сипле помилки
        /// «Couldn't find the required resources». У грі її вмикає/вимикає <c>GraphicsApplier</c> за налаштуванням
        /// (за замовчуванням вимкнено: SSAO подвоює draw calls проходом DepthNormals).
        /// </summary>
        static void KeepSsaoInBuild(UniversalRendererData renderer)
        {
            foreach (var feature in renderer.rendererFeatures)
                if (feature is ScreenSpaceAmbientOcclusion ssao) ssao.SetActive(true);
        }

        // ---------- Профілі ----------

        static VolumeProfile LoadOrCreateProfile(string path)
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile != null) return profile;
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);
            return profile;
        }

        static T Override<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (!profile.TryGet(out T component))
            {
                component = profile.Add<T>(true);
                component.name = typeof(T).Name;
                AssetDatabase.AddObjectToAsset(component, profile);
            }
            EditorUtility.SetDirty(component);
            return component;
        }

        /// <summary>Базовий «мальований» вигляд: м'який tonemapping, соковиті кольори.</summary>
        static void ConfigureLook(VolumeProfile profile)
        {
            var tonemapping = Override<Tonemapping>(profile);
            tonemapping.mode.Override(TonemappingMode.Neutral);

            // Bloom вимкнено: без HDR колір не перевищує поріг 1, тож він лише коштував кілька проходів GPU.
            var bloom = Override<Bloom>(profile);
            bloom.active = false;

            var color = Override<ColorAdjustments>(profile);
            color.postExposure.Override(0.15f);
            color.contrast.Override(10f);
            color.saturation.Override(14f);

            var vignette = Override<Vignette>(profile);
            vignette.intensity.Override(0.2f);
            vignette.smoothness.Override(0.45f);
            vignette.color.Override(Color.black);
            EditorUtility.SetDirty(profile);
        }

        /// <summary>
        /// Профіль ефектів стану гравця (жар, мало здоров'я, удар струмом). Значення тут — нейтральні;
        /// їх щокадру міняє ScreenEffectsDriver на копії профілю.
        /// </summary>
        static void ConfigureEffects(VolumeProfile profile)
        {
            var vignette = Override<Vignette>(profile);
            vignette.intensity.Override(0f);
            vignette.smoothness.Override(0.5f);
            vignette.color.Override(Color.black);

            var color = Override<ColorAdjustments>(profile);
            color.colorFilter.Override(Color.white);
            color.postExposure.Override(0f);
            EditorUtility.SetDirty(profile);
        }

        static Volume EnsureVolume(string name, VolumeProfile profile, float priority)
        {
            var go = GameObject.Find(name) ?? new GameObject(name);
            var volume = go.GetComponent<Volume>();
            if (volume == null) volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = priority;
            volume.sharedProfile = profile;
            return volume;
        }

        static void ConfigureCameras()
        {
            foreach (var camera in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var data = camera.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = true;
                data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
                camera.allowHDR = false;
                EditorUtility.SetDirty(data);
            }
        }

        // ---------- Reflection probes ----------

        static List<ReflectionProbe> CreateProbes()
        {
            var old = GameObject.Find(ProbesRootName);
            if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject(ProbesRootName).transform;
            var probes = new List<ReflectionProbe>();

            var towerCenter = new Vector3((TowerMinX + TowerMaxX) * 0.5f, 0f, (TowerMinZ + TowerMaxZ) * 0.5f);
            var towerSize = new Vector3(TowerMaxX - TowerMinX - 0.4f, FloorPitch - 0.3f, TowerMaxZ - TowerMinZ - 0.4f);
            for (int i = 0; i < FloorCount; i++)
            {
                // Точка зйомки — у кімнаті біля фасаду (у центрі поверху — ліфтова шахта); box — увесь поверх.
                float floorY = FloorTop(CaptureX, i * FloorPitch, CaptureZ);
                var capture = new Vector3(CaptureX, floorY + 1.6f, CaptureZ);
                var box = new Vector3(towerCenter.x, floorY + towerSize.y * 0.5f, towerCenter.z);
                probes.Add(Probe(root, $"Probe_Floor{i + 1}", capture, box, towerSize, importance: 2));
            }
            // Вулиця й провулок — великі, низький пріоритет; кімнати їх перекривають.
            probes.Add(Probe(root, "Probe_Street", new Vector3(0f, 2f, 0f), new Vector3(0f, 6f, 0f), new Vector3(22f, 14f, 120f), importance: 1));
            probes.Add(Probe(root, "Probe_Alley", new Vector3(34.5f, 2f, -2f), new Vector3(34.5f, 6f, -2f), new Vector3(8f, 14f, 40f), importance: 1));
            return probes;
        }

        /// <summary>Верх підлоги поверху: промінь униз від очікуваної висоти (+2 м).</summary>
        static float FloorTop(float x, float expectedY, float z)
        {
            var origin = new Vector3(x, expectedY + 2f, z);
            return Physics.Raycast(origin, Vector3.down, out var hit, 3.5f, ~0, QueryTriggerInteraction.Ignore)
                ? hit.point.y
                : expectedY;
        }

        static ReflectionProbe Probe(Transform parent, string name, Vector3 capture, Vector3 boxCenter, Vector3 size, int importance)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = capture;
            var probe = go.AddComponent<ReflectionProbe>();
            probe.center = boxCenter - capture;
            probe.mode = ReflectionProbeMode.Custom;
            probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            probe.size = size;
            probe.boxProjection = true;
            probe.importance = importance;
            probe.resolution = 128;
            probe.hdr = true;
            probe.blendDistance = 0.5f;
            probe.nearClipPlane = 0.1f;
            probe.farClipPlane = 200f;
            return probe;
        }
    }
}
