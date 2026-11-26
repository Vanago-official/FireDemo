using System.Collections.Generic;
using FireDemo.Fire;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Візуал вогню території й предметів: префаб спільних систем частинок (<c>VFX/FireParticles.prefab</c>:
    /// Markers — мальована піктограма вогню, Smoke, Embers) для <see cref="FireEmitters"/>, матеріал сліду на підлозі
    /// для <see cref="FireFloorChar"/>, конфіг <c>Settings/FireVfxConfig.asset</c>.
    /// </summary>
    public static class FireEmitterBuilder
    {
        const string Root = "Assets/_Project";
        const string VfxRoot = Root + "/VFX";
        const string ParticlesPath = VfxRoot + "/FireParticles.prefab";
        const string ConfigPath = Root + "/Settings/FireVfxConfig.asset";
        const string IconPath = VfxRoot + "/FireIcon.png";
        const string ElectricIconPath = VfxRoot + "/FireIconElectric.png";

        static readonly List<ParticleSystemVertexStream> Streams = new()
        {
            ParticleSystemVertexStream.Position,
            ParticleSystemVertexStream.Color,
            ParticleSystemVertexStream.UV,
            ParticleSystemVertexStream.AgePercent,
            ParticleSystemVertexStream.StableRandomX,
        };

        public struct Assets
        {
            public GameObject Particles;
            public Material FloorChar;
            public FireVfxConfig Config;
        }

        public static Assets BuildAll()
        {
            var config = AssetDatabase.LoadAssetAtPath<FireVfxConfig>(ConfigPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<FireVfxConfig>();
                AssetDatabase.CreateAsset(config, ConfigPath);
            }

            var smoke = ShaderMaterial("FireSmokePuff", "FireDemo/FireSmoke", 3000);
            if (smoke != null) smoke.SetTexture("_Noise", SmokeNoiseBaker.LoadOrBake());
            var floor = ShaderMaterial("FireFloorChar", "FireDemo/FireFloorChar", 2950);
            var ember = FireVfxBuilder.ParticleMaterial("FireEmber", FireVfxBuilder.LoadOrCreateSoftCircle(), Color.white, additive: true);
            var marker = MarkerMaterial("FireIcon", IconPath);
            var electricMarker = MarkerMaterial("FireIconElectric", ElectricIconPath);

            var root = new GameObject("FireParticles");
            try
            {
                Smoke(root.transform, smoke);
                Embers(root.transform, ember);
                Markers(root.transform, "Markers", marker);
                Markers(root.transform, "MarkersElectric", electricMarker);
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, ParticlesPath);
                AssetDatabase.SaveAssets();
                return new Assets { Particles = prefab, FloorChar = floor, Config = config };
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        static Material ShaderMaterial(string name, string shaderName, int queue)
        {
            string path = $"{VfxRoot}/{name}.mat";
            var shader = Shader.Find(shaderName);
            if (shader == null)
            {
                Debug.LogError($"[Setup] Shader {shaderName} not found");
                return null;
            }
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            mat.renderQueue = queue;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ---------- Системи ----------

        static ParticleSystem System(Transform parent, string name, Material material, int maxParticles,
            ParticleSystemRenderMode mode, bool streams = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.duration = 1f;
            main.startSpeed = 0f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = maxParticles;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderMode = mode;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.alignment = ParticleSystemRenderSpace.View;
            if (streams) renderer.SetActiveVertexStreams(Streams);
            return ps;
        }

        static void Smoke(Transform parent, Material material)
        {
            var ps = System(parent, "Smoke", material, 1100, ParticleSystemRenderMode.Billboard);
            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = Gradient(new[] { (0f, 0f), (0.12f, 1f), (0.6f, 0.75f), (1f, 0f) }, new Color(1f, 0.9f, 0.8f), new Color(0.75f, 0.75f, 0.78f));
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(1f, 3f)));
            var rotation = ps.rotationOverLifetime;
            rotation.enabled = true;
            rotation.z = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);
            // Під стелею дим гальмує й розходиться.
            var limit = ps.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.drag = 0.35f;
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.2f;
            noise.frequency = 0.35f;
            noise.quality = ParticleSystemNoiseQuality.Low;
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.sortMode = ParticleSystemSortMode.Distance;
            // Частка екрана: більші клуби впритул — це суцільне перемальовування на слабкій відеокарті.
            renderer.maxParticleSize = MaterialShaders.MaxSmokeScreenSize;
        }

        static void Embers(Transform parent, Material material)
        {
            var ps = System(parent, "Embers", material, 400, ParticleSystemRenderMode.Stretch, streams: false);
            var main = ps.main;
            main.gravityModifier = -0.05f;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = Gradient(new[] { (0f, 1f), (0.7f, 1f), (1f, 0f) }, new Color(1f, 0.95f, 0.8f), new Color(1f, 0.3f, 0.05f));
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 1.1f;
            noise.frequency = 0.6f;
            noise.scrollSpeed = 0.5f;
            noise.quality = ParticleSystemNoiseQuality.Low;
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.velocityScale = 0.04f;
            renderer.lengthScale = 1.5f;
        }

        /// <summary>Мальована піктограма вогню (<c>VFX/FireIcon.png</c>): звичайна альфа-прозорість.</summary>
        static Material MarkerMaterial(string name, string texturePath)
        {
            if (AssetImporter.GetAtPath(texturePath) is TextureImporter importer)
            {
                bool dirty = importer.textureType != TextureImporterType.Default || !importer.alphaIsTransparency
                    || importer.wrapMode != TextureWrapMode.Clamp;
                if (dirty)
                {
                    importer.textureType = TextureImporterType.Default;
                    importer.alphaIsTransparency = true;
                    importer.wrapMode = TextureWrapMode.Clamp;
                    importer.mipmapEnabled = true;
                    importer.SaveAndReimport();
                }
            }
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            // Порядок «поверх диму» — через sortingOrder рендерера (див. Markers): renderQueue матеріалу
            // шейдер частинок URP скидає на 3000.
            return FireVfxBuilder.ParticleMaterial(name, texture, Color.white, additive: false);
        }

        static void Markers(Transform parent, string name, Material material)
        {
            var ps = System(parent, name, material, 1024, ParticleSystemRenderMode.VerticalBillboard, streams: false);
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.sortMode = ParticleSystemSortMode.Distance;
            renderer.maxParticleSize = 1f;
            // Після диму й полум'я: піктограму закривають лише стіни (ZTest), а не дим.
            renderer.sortingOrder = 10;
        }

        static ParticleSystem.MinMaxGradient Gradient((float time, float alpha)[] alphas, Color from, Color to)
        {
            var g = new Gradient();
            var a = new GradientAlphaKey[alphas.Length];
            for (int i = 0; i < alphas.Length; i++) a[i] = new GradientAlphaKey(alphas[i].alpha, alphas[i].time);
            g.SetKeys(new[] { new GradientColorKey(from, 0f), new GradientColorKey(to, 1f) }, a);
            return new ParticleSystem.MinMaxGradient(g);
        }
    }
}
