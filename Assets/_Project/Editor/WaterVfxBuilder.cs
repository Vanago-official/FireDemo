using System.IO;
using FireDemo.Water;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Вигляд води й піни: матеріали на шейдерах FireDemo/WaterDroplet, FluidWet, FluidWater, FluidFoam, WetSurface, StaticWater;
    /// краплі рідини в польоті, квад мокрої плями, бризки / мряка / кола від влучань;
    /// конфіги <see cref="WaterVfxConfig"/> і <see cref="FluidConfig"/> (води й піни); статична вода (ставок, колодязь, фонтан, відро);
    /// піна в сцені — дочірній об'єкт <c>[Game]/Foam</c> зі своєю <see cref="PuddleSystem"/>.
    /// Вмикає Opaque Texture у пайплайні (заломлення). Ідемпотентно: наявні асети змінюються на місці,
    /// тож посилання на них у префабах і сцені не губляться.
    /// </summary>
    public static class WaterVfxBuilder
    {
        const string Root = "Assets/_Project";
        const string VfxRoot = Root + "/VFX";
        const string PipelinePath = Root + "/Settings/URP_Pipeline.asset";
        const string ConfigPath = Root + "/Settings/WaterVfxConfig.asset";
        const string RingTexturePath = VfxRoot + "/WaterRing.png";
        const string FluidConfigPath = Root + "/Settings/FluidConfig.asset";
        const string WetSpotPath = VfxRoot + "/WetSpot.prefab";
        const string FoamFluidConfigPath = Root + "/Settings/FoamFluidConfig.asset";
        const string FoamPuddleConfigPath = Root + "/Settings/FoamPuddleConfig.asset";
        const string FoamVfxConfigPath = Root + "/Settings/FoamVfxConfig.asset";
        const string FoamObjectName = "Foam";

        /// <summary>Шари, об'єкти яких частинки води не бачать.</summary>
        static readonly string[] IgnoredLayers = { "Ignore Raycast", "UI", "TransparentFX", "Water" };

        static Material _droplet;
        static Material _foamDroplet;

        /// <summary>Матеріал крапель (струмінь, бризки).</summary>
        public static Material Droplet => _droplet != null ? _droplet : _droplet = BuildDropletMaterial();

        /// <summary>Матеріал крапель піни (той самий шейдер, білі кольори).</summary>
        public static Material FoamDroplet => _foamDroplet != null ? _foamDroplet : _foamDroplet = BuildFoamDropletMaterial();

        public static WaterVfxConfig Config { get; private set; }
        public static FluidConfig Fluid { get; private set; }
        public static Material FluidWet { get; private set; }
        public static Material FluidWater { get; private set; }
        public static ParticleSystem FluidDroplets { get; private set; }
        public static FluidConfig FoamFluid { get; private set; }
        public static PuddleConfig FoamPuddle { get; private set; }
        public static WaterVfxConfig FoamVfx { get; private set; }
        public static Material FluidFoam { get; private set; }
        public static ParticleSystem FoamDroplets { get; private set; }
        public static GameObject WetSpot { get; private set; }
        public static ParticleSystem Splash { get; private set; }
        public static ParticleSystem ImpactMist { get; private set; }
        public static ParticleSystem Ripple { get; private set; }

        [MenuItem("FireDemo/Setup/Rebuild Water Visuals")]
        public static void RebuildInScene()
        {
            BuildAll();
            SprayVfxBuilder.BuildAll();
            var game = GameObject.Find("[Game]");
            if (game == null)
            {
                Debug.LogError("[Setup] [Game] not found — run Build Main Scene once");
                return;
            }
            SetupScene(game);
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(game.scene);
            Debug.Log("[Setup] Water visuals rebuilt");
        }

        public static void BuildAll()
        {
            EnableOpaqueTexture();
            _droplet = BuildDropletMaterial();
            Config = LoadOrCreateConfig();
            Fluid = LoadOrCreate<FluidConfig>(FluidConfigPath);
            FluidWet = ShaderMaterial("FluidWet", "FireDemo/FluidWet");
            FluidWater = ShaderMaterial("FluidWater", "FireDemo/FluidWater");
            _foamDroplet = BuildFoamDropletMaterial();
            FluidFoam = ShaderMaterial("FluidFoam", "FireDemo/FluidFoam");
            FoamFluid = LoadOrCreate<FluidConfig>(FoamFluidConfigPath, FoamFluidDefaults);
            FoamPuddle = LoadOrCreate<PuddleConfig>(FoamPuddleConfigPath, FoamPuddleDefaults);
            FoamVfx = LoadOrCreate<WaterVfxConfig>(FoamVfxConfigPath, FoamVfxDefaults);
            WetSpot = BuildWetSpot();
            BuildImpactParticles();
            ApplyStaticWater();
            AssetDatabase.SaveAssets();
        }

        /// <summary>[Game]: рідина в калюжах (конфіг), її поверхня й локальні влучання води.</summary>
        public static void SetupScene(GameObject game)
        {
            // Старий PuddleVfx прибрано з коду — його компонент у сцені лишився «missing script».
            GameObjectUtility.RemoveMonoBehavioursWithMissingScript(game);
            var puddles = game.GetComponent<PuddleSystem>();
            if (puddles != null) SetRef(puddles, "_fluid", Fluid);

            var surface = game.GetComponent<FluidSurfaceVfx>();
            if (surface == null) surface = game.AddComponent<FluidSurfaceVfx>();
            SetRef(surface, "_puddles", puddles);
            SetRef(surface, "_config", Config);
            SetRef(surface, "_wetMaterial", FluidWet);
            SetRef(surface, "_waterMaterial", FluidWater);
            SetRef(surface, "_dropletsPrefab", FluidDroplets);
            SetRef(surface, "_sparksPrefab", AssetDatabase.LoadAssetAtPath<ParticleSystem>(VfxRoot + "/Sparks.prefab"));

            var impacts = game.GetComponent<WaterImpactVfx>();
            if (impacts == null) impacts = game.AddComponent<WaterImpactVfx>();
            SetRef(impacts, "_config", Config);
            SetRef(impacts, "_puddles", puddles);
            SetRef(impacts, "_spotPrefab", WetSpot);
            SetRef(impacts, "_splashPrefab", Splash);
            SetRef(impacts, "_mistPrefab", ImpactMist);
            SetRef(impacts, "_ripplePrefab", Ripple);

            SetupFoam(game, puddles);
        }

        // Піна — друга рідина: дочірній об'єкт [Game]/Foam (NetworkBehaviour-и дітей мережевого об'єкта
        // працюють як звичайні), своя симуляція, ковзання й поверхня. Струм піна не проводить —
        // ElectricSystem її не бачить.
        static void SetupFoam(GameObject game, PuddleSystem water)
        {
            var child = game.transform.Find(FoamObjectName);
            if (child == null)
            {
                child = new GameObject(FoamObjectName).transform;
                child.SetParent(game.transform, false);
            }
            var go = child.gameObject;

            var foam = go.GetComponent<PuddleSystem>();
            if (foam == null) foam = go.AddComponent<PuddleSystem>();
            var so = new SerializedObject(foam);
            so.FindProperty("_kind").enumValueIndex = (int)FluidKind.Foam;
            so.FindProperty("_config").objectReferenceValue = FoamPuddle;
            so.FindProperty("_fluid").objectReferenceValue = FoamFluid;
            so.FindProperty("_fire").objectReferenceValue = water != null ? new SerializedObject(water).FindProperty("_fire").objectReferenceValue : null;
            so.ApplyModifiedPropertiesWithoutUndo();

            var slip = go.GetComponent<PuddleSlip>();
            if (slip == null) slip = go.AddComponent<PuddleSlip>();
            SetRef(slip, "_puddles", foam);
            SetRef(slip, "_config", FoamPuddle);

            var surface = go.GetComponent<FluidSurfaceVfx>();
            if (surface == null) surface = go.AddComponent<FluidSurfaceVfx>();
            SetRef(surface, "_puddles", foam);
            SetRef(surface, "_config", FoamVfx);
            SetRef(surface, "_wetMaterial", FluidWet);
            SetRef(surface, "_waterMaterial", FluidFoam);
            SetRef(surface, "_dropletsPrefab", FoamDroplets);
            SetRef(surface, "_sparksPrefab", null);
        }

        // Піна: густа й в'язка — лягає горбом, ледве тече, тримається на схилах, тане за ~40 с.
        static void FoamFluidDefaults(FluidConfig c)
        {
            c.ParticleVolume = 0.12f;
            c.MaxParticles = 1200;
            c.InteractionRadius = 0.42f;
            c.CollisionRadius = 0.05f;
            c.RestDensity = 3.5f;
            c.Stiffness = 6f;
            c.NearStiffness = 20f;
            c.ViscosityLinear = 2f;
            c.ViscosityQuadratic = 1f;
            c.Friction = 7f;
            c.SlopeStaticAccel = 3.5f;
            c.LandingKeep = 0.15f;
            c.WallBounce = 0.05f;
            c.BodyBounce = 0.15f;
            c.EvaporationPerSecond = 0.002f;
        }

        // На піні ковзається частіше й з повільнішого бігу — мультяшно.
        static void FoamPuddleDefaults(PuddleConfig c)
        {
            c.WaterReach = 0.35f;
            c.FireReach = 0.5f;
            c.PlayerPushRadius = 0.5f;
            c.SlipMinSpeed = 4f;
            c.SlipChancePerSecond = 0.6f;
            c.SlipSpeedMultiplier = 1.6f;
        }

        // Поверхня піни: товща (більша спокійна товщина), без мокрого сліду надовго.
        static void FoamVfxDefaults(WaterVfxConfig c)
        {
            c.SurfaceSpacing = 0.08f;
            c.SurfaceRadius = 0.5f;
            c.SurfaceRestThickness = 2f;
            c.SurfaceThreshold = 0.4f;
            c.WetTrailSeconds = 8f;
            c.SurfaceBulge = 1f;
            c.DropletSize = 0.2f;
            c.DropletMaxSize = 0.5f;
            c.MaxElectricSparks = 0;
        }

        /// <summary>Колізія частинок води зі світом: крапля гасне на поверхні й (за потреби) шле влучання.</summary>
        public static void ConfigureCollision(ParticleSystem ps, bool sendMessages, ParticleSystemCollisionQuality quality)
        {
            var collision = ps.collision;
            collision.enabled = true;
            collision.type = ParticleSystemCollisionType.World;
            collision.mode = ParticleSystemCollisionMode.Collision3D;
            collision.quality = quality;
            collision.dampen = 0f;
            collision.bounce = 0f;
            collision.lifetimeLoss = 1f;
            collision.minKillSpeed = 0f;
            collision.radiusScale = 0.3f;
            collision.enableDynamicColliders = true;
            collision.collidesWith = ~LayerMask.GetMask(IgnoredLayers);
            collision.sendCollisionMessages = sendMessages;
        }

        // ---------- Пайплайн ----------

        /// <summary>Заломлення у воді бере картинку з _CameraOpaqueTexture — без зменшення, щоб підлога під калюжею була чітка.</summary>
        public static void EnableOpaqueTexture()
        {
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
            if (pipeline == null) return;
            var so = new SerializedObject(pipeline);
            so.FindProperty("m_RequireOpaqueTexture").boolValue = true;
            so.FindProperty("m_OpaqueDownsampling").intValue = (int)Downsampling.None;
            if (so.ApplyModifiedPropertiesWithoutUndo()) EditorUtility.SetDirty(pipeline);
        }

        // ---------- Матеріали ----------

        static Material ShaderMaterial(string name, string shader)
        {
            string path = $"{VfxRoot}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            var s = Shader.Find(shader);
            if (mat == null)
            {
                mat = new Material(s);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != s)
            {
                mat.shader = s;
            }
            mat.renderQueue = -1; // черга з шейдера
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static Material BuildDropletMaterial() => ShaderMaterial("WaterDroplet", "FireDemo/WaterDroplet");

        static Material BuildFoamDropletMaterial()
        {
            var mat = ShaderMaterial("FoamDroplet", "FireDemo/WaterDroplet");
            mat.SetColor("_Tint", new Color(0.98f, 0.99f, 1f));
            mat.SetColor("_ShadeColor", new Color(0.74f, 0.82f, 0.93f));
            mat.SetColor("_OutlineColor", new Color(0.38f, 0.48f, 0.62f));
            mat.SetFloat("_Highlight", 0.22f);
            mat.SetFloat("_Alpha", 1f);
            return mat;
        }

        /// <summary>Ставок, колодязь, фонтан і вода у відрі — відкрита вода без краю.</summary>
        static void ApplyStaticWater()
        {
            foreach (var name in new[] { "Greybox_Water", "Prop_BucketWater" })
            {
                var path = $"{Root}/Materials/{name}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null) continue;
                mat.shader = Shader.Find("FireDemo/StaticWater");
                mat.renderQueue = -1;
                mat.SetFloat("_Depth", 0.75f);
                EditorUtility.SetDirty(mat);
            }
        }

        static WaterVfxConfig LoadOrCreateConfig() => LoadOrCreate<WaterVfxConfig>(ConfigPath);

        // Наявний асет не перезаписується (налаштування автора зберігаються); новий отримує стартові значення.
        static T LoadOrCreate<T>(string path, System.Action<T> defaults = null) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;
            asset = ScriptableObject.CreateInstance<T>();
            defaults?.Invoke(asset);
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        // ---------- Префаби ----------

        static GameObject BuildWetSpot()
        {
            var mat = ShaderMaterial("WetSurface", "FireDemo/WetSurface");
            return EditPrefab(WetSpotPath, root => SetupQuad(root, new[] { mat }));
        }

        static void SetupQuad(GameObject root, Material[] materials)
        {
            foreach (var collider in root.GetComponents<Collider>()) Object.DestroyImmediate(collider, true);
            var filter = root.GetComponent<MeshFilter>();
            if (filter == null) filter = root.AddComponent<MeshFilter>();
            filter.sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            var renderer = root.GetComponent<MeshRenderer>();
            if (renderer == null) renderer = root.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
        }

        static void BuildImpactParticles()
        {
            var soft = FireVfxBuilder.LoadOrCreateSoftCircle();
            var mistMat = FireVfxBuilder.ParticleMaterial("Spray", soft, Color.white, additive: false);
            var ringMat = FireVfxBuilder.ParticleMaterial("WaterRipple", LoadOrCreateRing(), Color.white, additive: false);

            // Бризки: дрібні краплі розлітаються й падають; на поверхні просто гаснуть.
            Splash = EditParticles("WaterSplash", ps =>
            {
                var main = BaseMain(ps, 300);
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.24f);
                main.startColor = new Color(0.9f, 0.96f, 1f, 1f);
                main.gravityModifier = 1f;
                FadeOut(ps, 0.8f);
                ConfigureCollision(ps, sendMessages: false, ParticleSystemCollisionQuality.Medium);
                var renderer = Renderer(ps, Droplet);
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.velocityScale = 0.04f;
                renderer.lengthScale = 1f;
            });

            // Краплі рідини в польоті (з краю, вихлюп): позиції ставить FluidSurfaceVfx щокадру.
            FluidDroplets = EditParticles("FluidDroplets", ps =>
            {
                var main = BaseMain(ps, 4096);
                main.startLifetime = 1f;
                main.startSize = 0.06f;
                main.gravityModifier = 0f;
                main.playOnAwake = true;
                var fade = ps.colorOverLifetime;
                fade.enabled = false;
                var collision = ps.collision;
                collision.enabled = false;
                Renderer(ps, Droplet);
            });

            // Краплі піни в польоті — те саме, білі.
            FoamDroplets = EditParticles("FoamDroplets", ps =>
            {
                var main = BaseMain(ps, 4096);
                main.startLifetime = 1f;
                main.startSize = 0.08f;
                main.gravityModifier = 0f;
                main.playOnAwake = true;
                var fade = ps.colorOverLifetime;
                fade.enabled = false;
                var collision = ps.collision;
                collision.enabled = false;
                Renderer(ps, FoamDroplet);
            });

            // Мряка від удару струменя: м'які клубки, що ростуть і тануть.
            ImpactMist = EditParticles("WaterImpactMist", ps =>
            {
                var main = BaseMain(ps, 60);
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.1f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.15f, 0.35f);
                main.startColor = new Color(0.9f, 0.95f, 1f, 0.22f);
                main.gravityModifier = -0.02f;
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                var size = ps.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 2.2f));
                FadeOut(ps, 0.5f);
                Renderer(ps, mistMat);
            });

            // Кола на воді: пласке кільце лежить на поверхні, розходиться й тане.
            Ripple = EditParticles("WaterRipple", ps =>
            {
                var main = BaseMain(ps, 60);
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.2f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.16f, 0.26f);
                main.startColor = new Color(0.92f, 0.97f, 1f, 0.8f);
                main.gravityModifier = 0f;
                main.startRotation3D = true;
                main.startRotationX = Mathf.PI * 0.5f;
                main.startRotationY = 0f;
                main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                var size = ps.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 7f));
                FadeOut(ps, 1f);
                var renderer = Renderer(ps, ringMat);
                renderer.alignment = ParticleSystemRenderSpace.World;
            });
        }

        static ParticleSystem.MainModule BaseMain(ParticleSystem ps, int max)
        {
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.startSpeed = 0f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = max;
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            var shape = ps.shape;
            shape.enabled = false;
            return main;
        }

        static void FadeOut(ParticleSystem ps, float alpha)
        {
            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(alpha, 0f), new GradientAlphaKey(alpha * 0.7f, 0.5f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
        }

        static ParticleSystemRenderer Renderer(ParticleSystem ps, Material material)
        {
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.alignment = ParticleSystemRenderSpace.View;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        // Кільце для кіл на воді: світлий обідок з м'якими краями, всередині прозоро.
        static Texture2D LoadOrCreateRing()
        {
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(RingTexturePath);
            if (existing != null) return existing;
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float outer = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.86f, 0.98f, r));
                float inner = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.62f, 0.86f, r));
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, outer * inner));
            }
            File.WriteAllBytes(RingTexturePath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(RingTexturePath);
            var importer = (TextureImporter)AssetImporter.GetAtPath(RingTexturePath);
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.mipmapEnabled = true;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(RingTexturePath);
        }

        // ---------- Утиліти ----------

        /// <summary>Змінити префаб на місці (fileID зберігаються) або створити новий.</summary>
        public static GameObject EditPrefab(string path, System.Action<GameObject> edit)
        {
            bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(path) != null;
            var root = exists ? PrefabUtility.LoadPrefabContents(path) : new GameObject(Path.GetFileNameWithoutExtension(path));
            try
            {
                edit(root);
                return PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                if (exists) PrefabUtility.UnloadPrefabContents(root);
                else Object.DestroyImmediate(root);
            }
        }

        static ParticleSystem EditParticles(string name, System.Action<ParticleSystem> edit)
        {
            var prefab = EditPrefab($"{VfxRoot}/{name}.prefab", root =>
            {
                var ps = root.GetComponent<ParticleSystem>();
                if (ps == null) ps = root.AddComponent<ParticleSystem>();
                edit(ps);
            });
            return prefab.GetComponent<ParticleSystem>();
        }

        static void SetRef(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
