using UnityEngine;

namespace FireDemo.Core
{
    public enum GraphicsPreset { Performance, Balanced, Beautiful, Custom }
    public enum UpscalerMode { Linear, Fsr }
    public enum AntialiasingSetting { Off, Fxaa, Smaa }
    public enum ShadowSetting { Off, Low, Medium, High }
    public enum FpsLimit { Fps30, Fps60, Fps120, Unlimited }

    /// <summary>Окремий параметр графіки (рядок у меню).</summary>
    public enum GraphicsOption
    {
        RenderScale, Upscaler, Antialiasing, Shadows, PostProcessing, Bloom, Ssao,
        ParticleDensity, ViewDistance, HalfTextures, Anisotropic, FpsLimit, VSync,
    }

    /// <summary>
    /// Налаштування графіки (чиста логіка): значення з межами, пресети «Продуктивність / Баланс / Красиво»,
    /// визначення пресету за значеннями («Свій» — коли жоден не збігається), читання й запис.
    /// Застосовує їх <c>GraphicsApplier</c>; пресет окремо не зберігається — він виводиться зі значень.
    /// </summary>
    public sealed class GraphicsOptions
    {
        public const float MinRenderScale = 0.5f, MaxRenderScale = 1f;
        public const float MinParticleDensity = 0.25f, MaxParticleDensity = 1f;
        public const float MinViewDistance = 80f, MaxViewDistance = 300f;
        public const GraphicsPreset DefaultPreset = GraphicsPreset.Balanced;

        const string Prefix = "settings.gfx.";
        const string RenderScaleKey = Prefix + "renderScale";
        const string UpscalerKey = Prefix + "upscaler";
        const string AntialiasingKey = Prefix + "aa";
        const string ShadowsKey = Prefix + "shadows";
        const string PostKey = Prefix + "post";
        const string BloomKey = Prefix + "bloom";
        const string SsaoKey = Prefix + "ssao";
        const string ParticlesKey = Prefix + "particles";
        const string ViewDistanceKey = Prefix + "viewDistance";
        const string HalfTexturesKey = Prefix + "halfTextures";
        const string AnisotropicKey = Prefix + "aniso";
        const string FpsLimitKey = Prefix + "fpsLimit";
        // Ключі до розширених налаштувань: VSync лишився тим самим, вимкнені тіні переносимо в ShadowSetting.Off.
        const string VSyncKey = "settings.vsync";
        const string LegacyShadowsKey = "settings.shadows";

        float _renderScale = 1f;
        float _particleDensity = 1f;
        float _viewDistance = 260f;

        /// <summary>Частка роздільності, у якій рендериться 3D (UI — завжди повна).</summary>
        public float RenderScale
        {
            get => _renderScale;
            set => _renderScale = Mathf.Clamp(Round(value, 0.05f), MinRenderScale, MaxRenderScale);
        }

        public UpscalerMode Upscaler { get; set; } = UpscalerMode.Linear;
        public AntialiasingSetting Antialiasing { get; set; } = AntialiasingSetting.Fxaa;
        public ShadowSetting Shadows { get; set; } = ShadowSetting.Medium;
        /// <summary>Кольорокорекція й віньєтка (і ефекти стану гравця на екрані).</summary>
        public bool PostProcessing { get; set; } = true;
        /// <summary>Світіння яскравого (вогонь); вмикає HDR.</summary>
        public bool Bloom { get; set; }
        /// <summary>Затінення в кутах і під меблями (додатковий прохід усієї геометрії).</summary>
        public bool Ssao { get; set; }

        /// <summary>Множник кількості частинок диму й іскор.</summary>
        public float ParticleDensity
        {
            get => _particleDensity;
            set => _particleDensity = Mathf.Clamp(Round(value, 0.05f), MinParticleDensity, MaxParticleDensity);
        }

        /// <summary>Дальність огляду, м: далі — туман і відсікання камери.</summary>
        public float ViewDistance
        {
            get => _viewDistance;
            set => _viewDistance = Mathf.Clamp(Round(value, 10f), MinViewDistance, MaxViewDistance);
        }

        public bool HalfTextures { get; set; }
        public bool Anisotropic { get; set; }
        public FpsLimit FpsLimit { get; set; } = FpsLimit.Fps60;
        public bool VSync { get; set; } = true;

        /// <summary>Пресет, якому відповідають поточні значення; <see cref="GraphicsPreset.Custom"/> — жодному.</summary>
        public GraphicsPreset Preset
        {
            get
            {
                var probe = new GraphicsOptions();
                for (var p = GraphicsPreset.Performance; p < GraphicsPreset.Custom; p++)
                {
                    probe.ApplyPreset(p);
                    if (SameAs(probe)) return p;
                }
                return GraphicsPreset.Custom;
            }
        }

        /// <summary>Виставити значення пресету (VSync і ліміт FPS не чіпає — це вибір гравця, а не якість).</summary>
        public void ApplyPreset(GraphicsPreset preset)
        {
            switch (preset)
            {
                case GraphicsPreset.Performance:
                    Set(0.75f, UpscalerMode.Fsr, AntialiasingSetting.Off, ShadowSetting.Low, post: false, bloom: false, ssao: false,
                        particles: 0.5f, distance: 120f, halfTextures: true, aniso: false);
                    break;
                case GraphicsPreset.Balanced:
                    Set(1f, UpscalerMode.Linear, AntialiasingSetting.Fxaa, ShadowSetting.Medium, post: true, bloom: false, ssao: false,
                        particles: 1f, distance: 260f, halfTextures: false, aniso: true);
                    break;
                case GraphicsPreset.Beautiful:
                    Set(1f, UpscalerMode.Linear, AntialiasingSetting.Smaa, ShadowSetting.High, post: true, bloom: true, ssao: true,
                        particles: 1f, distance: 300f, halfTextures: false, aniso: true);
                    break;
            }
        }

        void Set(float scale, UpscalerMode upscaler, AntialiasingSetting aa, ShadowSetting shadows, bool post, bool bloom, bool ssao,
            float particles, float distance, bool halfTextures, bool aniso)
        {
            RenderScale = scale;
            Upscaler = upscaler;
            Antialiasing = aa;
            Shadows = shadows;
            PostProcessing = post;
            Bloom = bloom;
            Ssao = ssao;
            ParticleDensity = particles;
            ViewDistance = distance;
            HalfTextures = halfTextures;
            Anisotropic = aniso;
        }

        /// <summary>Чи однакові значення якості (VSync і ліміт FPS не враховуються).</summary>
        public bool SameAs(GraphicsOptions o) =>
            Mathf.Approximately(RenderScale, o.RenderScale) && Upscaler == o.Upscaler && Antialiasing == o.Antialiasing &&
            Shadows == o.Shadows && PostProcessing == o.PostProcessing && Bloom == o.Bloom && Ssao == o.Ssao &&
            Mathf.Approximately(ParticleDensity, o.ParticleDensity) && Mathf.Approximately(ViewDistance, o.ViewDistance) &&
            HalfTextures == o.HalfTextures && Anisotropic == o.Anisotropic;

        /// <summary>Кадрів на секунду для <see cref="Application.targetFrameRate"/> (-1 — без ліміту).</summary>
        public int TargetFrameRate => FpsLimit switch
        {
            FpsLimit.Fps30 => 30,
            FpsLimit.Fps60 => 60,
            FpsLimit.Fps120 => 120,
            _ => -1,
        };

        public void Load(ISettingsStore store)
        {
            ApplyPreset(DefaultPreset);
            if (store.HasKey(LegacyShadowsKey) && !store.HasKey(ShadowsKey) && store.GetFloat(LegacyShadowsKey) < 0.5f)
                Shadows = ShadowSetting.Off;
            if (store.HasKey(RenderScaleKey)) RenderScale = Sanitize(store.GetFloat(RenderScaleKey), 1f);
            if (store.HasKey(UpscalerKey)) Upscaler = ReadEnum(store, UpscalerKey, Upscaler);
            if (store.HasKey(AntialiasingKey)) Antialiasing = ReadEnum(store, AntialiasingKey, Antialiasing);
            if (store.HasKey(ShadowsKey)) Shadows = ReadEnum(store, ShadowsKey, Shadows);
            if (store.HasKey(PostKey)) PostProcessing = store.GetFloat(PostKey) > 0.5f;
            if (store.HasKey(BloomKey)) Bloom = store.GetFloat(BloomKey) > 0.5f;
            if (store.HasKey(SsaoKey)) Ssao = store.GetFloat(SsaoKey) > 0.5f;
            if (store.HasKey(ParticlesKey)) ParticleDensity = Sanitize(store.GetFloat(ParticlesKey), 1f);
            if (store.HasKey(ViewDistanceKey)) ViewDistance = Sanitize(store.GetFloat(ViewDistanceKey), 260f);
            if (store.HasKey(HalfTexturesKey)) HalfTextures = store.GetFloat(HalfTexturesKey) > 0.5f;
            if (store.HasKey(AnisotropicKey)) Anisotropic = store.GetFloat(AnisotropicKey) > 0.5f;
            if (store.HasKey(FpsLimitKey)) FpsLimit = ReadEnum(store, FpsLimitKey, FpsLimit);
            if (store.HasKey(VSyncKey)) VSync = store.GetFloat(VSyncKey) > 0.5f;
        }

        public void Save(ISettingsStore store)
        {
            store.SetFloat(RenderScaleKey, RenderScale);
            store.SetFloat(UpscalerKey, (int)Upscaler);
            store.SetFloat(AntialiasingKey, (int)Antialiasing);
            store.SetFloat(ShadowsKey, (int)Shadows);
            store.SetFloat(PostKey, PostProcessing ? 1f : 0f);
            store.SetFloat(BloomKey, Bloom ? 1f : 0f);
            store.SetFloat(SsaoKey, Ssao ? 1f : 0f);
            store.SetFloat(ParticlesKey, ParticleDensity);
            store.SetFloat(ViewDistanceKey, ViewDistance);
            store.SetFloat(HalfTexturesKey, HalfTextures ? 1f : 0f);
            store.SetFloat(AnisotropicKey, Anisotropic ? 1f : 0f);
            store.SetFloat(FpsLimitKey, (int)FpsLimit);
            store.SetFloat(VSyncKey, VSync ? 1f : 0f);
        }

        /// <summary>Крок значення параметра (кнопки «◀ ▶»): числа — з межами, переліки — по колу, так/ні — перемикання.</summary>
        public void Change(GraphicsOption option, int delta)
        {
            switch (option)
            {
                case GraphicsOption.RenderScale: RenderScale += 0.05f * delta; break;
                case GraphicsOption.Upscaler: Upscaler = Step(Upscaler, delta); break;
                case GraphicsOption.Antialiasing: Antialiasing = Step(Antialiasing, delta); break;
                case GraphicsOption.Shadows: Shadows = Step(Shadows, delta); break;
                case GraphicsOption.PostProcessing: PostProcessing = !PostProcessing; break;
                case GraphicsOption.Bloom: Bloom = !Bloom; break;
                case GraphicsOption.Ssao: Ssao = !Ssao; break;
                case GraphicsOption.ParticleDensity: ParticleDensity += 0.25f * delta; break;
                case GraphicsOption.ViewDistance: ViewDistance += 20f * delta; break;
                case GraphicsOption.HalfTextures: HalfTextures = !HalfTextures; break;
                case GraphicsOption.Anisotropic: Anisotropic = !Anisotropic; break;
                case GraphicsOption.FpsLimit: FpsLimit = Step(FpsLimit, delta); break;
                case GraphicsOption.VSync: VSync = !VSync; break;
            }
        }

        /// <summary>Наступне/попереднє значення переліку по колу (для кнопок «◀ ▶»).</summary>
        public static T Step<T>(T value, int delta) where T : System.Enum
        {
            int count = System.Enum.GetValues(typeof(T)).Length;
            int i = ((System.Convert.ToInt32(value) + delta) % count + count) % count;
            return (T)System.Enum.ToObject(typeof(T), i);
        }

        static T ReadEnum<T>(ISettingsStore store, string key, T fallback) where T : System.Enum
        {
            float raw = store.GetFloat(key);
            int i = Mathf.RoundToInt(raw);
            return float.IsNaN(raw) || !System.Enum.IsDefined(typeof(T), i) ? fallback : (T)System.Enum.ToObject(typeof(T), i);
        }

        static float Round(float value, float step) => Mathf.Round(value / step) * step;
        static float Sanitize(float value, float fallback) => float.IsNaN(value) || float.IsInfinity(value) ? fallback : value;
    }
}
