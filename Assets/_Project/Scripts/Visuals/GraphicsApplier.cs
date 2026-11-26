using FireDemo.Core;
using FireDemo.Fire;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace FireDemo.Visuals
{
    /// <summary>
    /// Застосовує <see cref="GraphicsOptions"/> (локально, нічого не синхронізує): масштаб рендеру й апскейлінг,
    /// згладжування, тіні сонця, пост-обробку, bloom (з HDR), SSAO, дальність огляду з туманом, текстури,
    /// анізотропію, VSync, ліміт FPS і щільність частинок вогню. Слухає <see cref="SettingsService.Changed"/>.
    /// Пост-обробка вимкнена — камера все одно вмикає її, поки видно ефекти стану гравця (жар, мале здоров'я).
    /// Працює на копії URP-асету: гра не переписує асети проєкту (у редакторі зміни зникають після Play Mode);
    /// стан фічі SSAO у renderer-асеті й QualitySettings (текстури, анізотропія, VSync) відновлюються при знищенні.
    /// </summary>
    public sealed class GraphicsApplier : MonoBehaviour
    {
        [SerializeField] SettingsService _settings;
        [SerializeField] GameContext _context;
        [SerializeField] GraphicsConfig _config;
        [Tooltip("Сонце: тіні за якістю.")]
        [SerializeField] Light _sun;
        [Tooltip("Глобальний Volume основного вигляду (кольорокорекція, віньєтка, bloom).")]
        [SerializeField] Volume _look;
        [Tooltip("Renderer-асет з фічею SSAO.")]
        [SerializeField] UniversalRendererData _renderer;
        [SerializeField] FireEmitters _fireEmitters;

        RenderPipelineAsset _originalDefault, _originalQuality;
        UniversalRenderPipelineAsset _runtime;
        ScreenSpaceAmbientOcclusion _ssao;
        bool _ssaoWasActive;
        VolumeProfile _lookProfile;
        bool _postRequired;
        int _originalMipLimit, _originalVSync;
        AnisotropicFiltering _originalAniso;

        void Awake()
        {
            _originalMipLimit = QualitySettings.globalTextureMipmapLimit;
            _originalAniso = QualitySettings.anisotropicFiltering;
            _originalVSync = QualitySettings.vSyncCount;
            _originalDefault = UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline;
            _originalQuality = QualitySettings.renderPipeline;
            var source = (_originalQuality != null ? _originalQuality : _originalDefault) as UniversalRenderPipelineAsset;
            if (source != null)
            {
                _runtime = Instantiate(source);
                _runtime.name = source.name + " (runtime)";
                UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline = _runtime;
                QualitySettings.renderPipeline = _runtime;
            }
            if (_renderer != null)
                foreach (var feature in _renderer.rendererFeatures)
                    if (feature is ScreenSpaceAmbientOcclusion ssao)
                    {
                        _ssao = ssao;
                        _ssaoWasActive = ssao.isActive;
                    }
            // Копія профілю (Volume.profile): bloom і кольорокорекцію перемикаємо, не чіпаючи асет.
            if (_look != null) _lookProfile = _look.profile;
        }

        void Start()
        {
            if (_settings == null) return;
            _settings.Changed += Apply;
            Apply();
        }

        void OnDestroy()
        {
            if (_settings != null) _settings.Changed -= Apply;
            if (_ssao != null) _ssao.SetActive(_ssaoWasActive);
            QualitySettings.globalTextureMipmapLimit = _originalMipLimit;
            QualitySettings.anisotropicFiltering = _originalAniso;
            QualitySettings.vSyncCount = _originalVSync;
            if (_runtime == null) return;
            UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline = _originalDefault;
            QualitySettings.renderPipeline = _originalQuality;
            Destroy(_runtime);
        }

        void Apply()
        {
            var g = _settings.Settings.Graphics;

            if (_runtime != null)
            {
                _runtime.renderScale = g.RenderScale;
                _runtime.upscalingFilter = g.RenderScale >= 0.999f ? UpscalingFilterSelection.Auto
                    : g.Upscaler == UpscalerMode.Fsr ? UpscalingFilterSelection.FSR : UpscalingFilterSelection.Linear;
                _runtime.supportsHDR = g.Bloom;
                if (g.Shadows != ShadowSetting.Off && _config != null)
                {
                    var level = _config.Shadow(g.Shadows);
                    _runtime.shadowDistance = level.Distance;
                    _runtime.mainLightShadowmapResolution = level.Resolution;
                }
            }
            if (_sun != null)
                _sun.shadows = g.Shadows == ShadowSetting.Off ? LightShadows.None
                    : _config != null && _config.Shadow(g.Shadows).Soft ? LightShadows.Soft : LightShadows.Hard;
            if (_ssao != null) _ssao.SetActive(g.Ssao);

            ApplyLook(g);
            ApplyCamera(g);

            float fogStart = _config != null ? _config.FogStart : 45f;
            RenderSettings.fogEndDistance = g.ViewDistance;
            RenderSettings.fogStartDistance = Mathf.Min(fogStart, g.ViewDistance * 0.5f);

            QualitySettings.globalTextureMipmapLimit = g.HalfTextures ? 1 : 0;
            QualitySettings.anisotropicFiltering = g.Anisotropic ? AnisotropicFiltering.ForceEnable : AnisotropicFiltering.Enable;
            QualitySettings.vSyncCount = g.VSync ? 1 : 0;
            Application.targetFrameRate = g.TargetFrameRate;
            if (_fireEmitters != null) _fireEmitters.Density = g.ParticleDensity;
        }

        void LateUpdate()
        {
            var camera = _context != null ? _context.MainCamera : null;
            if (camera == null) return;
            var effects = _context.ScreenEffects;
            bool post = _postRequired || (effects != null && effects.NeedsPostProcessing);
            var data = camera.GetUniversalAdditionalCameraData();
            if (data.renderPostProcessing != post) data.renderPostProcessing = post;
        }

        void ApplyLook(GraphicsOptions g)
        {
            if (_lookProfile == null) return;
            foreach (var component in _lookProfile.components)
            {
                if (component is Bloom bloom)
                {
                    bloom.active = g.Bloom;
                    if (g.Bloom && _config != null)
                    {
                        bloom.threshold.Override(_config.BloomThreshold);
                        bloom.intensity.Override(_config.BloomIntensity);
                        bloom.scatter.Override(_config.BloomScatter);
                    }
                }
                else component.active = g.PostProcessing;
            }
        }

        void ApplyCamera(GraphicsOptions g)
        {
            var camera = _context != null ? _context.MainCamera : null;
            if (camera == null) return;
            var data = camera.GetUniversalAdditionalCameraData();
            data.antialiasing = g.Antialiasing switch
            {
                AntialiasingSetting.Fxaa => AntialiasingMode.FastApproximateAntialiasing,
                AntialiasingSetting.Smaa => AntialiasingMode.SubpixelMorphologicalAntiAliasing,
                _ => AntialiasingMode.None,
            };
            // Згладжування й bloom — це теж прохід пост-обробки; ефекти стану гравця додає LateUpdate.
            _postRequired = g.PostProcessing || g.Bloom || g.Antialiasing != AntialiasingSetting.Off;
            data.renderPostProcessing = _postRequired;
            camera.allowHDR = g.Bloom;
            camera.farClipPlane = g.ViewDistance + (_config != null ? _config.FarClipMargin : 20f);
        }
    }
}
