using System.Collections.Generic;
using FireDemo.Fire;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Візуал вогню території й предметів: матеріали з шейдерів <c>VFX/Shaders/Fire*</c>, префаб спільних систем
    /// частинок (<c>VFX/FireParticles.prefab</c>: Flames, Smoke, Embers, Haze) для <see cref="FireEmitters"/>,
    /// матеріал сліду на підлозі для <see cref="FireFloorChar"/>, конфіг <c>Settings/FireVfxConfig.asset</c>.
    /// Марево потребує Opaque Texture у URP-ассеті — вмикається тут же (з 2× зменшенням).
    /// </summary>
    public static class FireEmitterBuilder
    {
        const string Root = "Assets/_Project";
        const string VfxRoot = Root + "/VFX";
        const string ParticlesPath = VfxRoot + "/FireParticles.prefab";
        const string ConfigPath = Root + "/Settings/FireVfxConfig.asset";
        const string PipelinePath = Root + "/Settings/URP_Pipeline.asset";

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
            EnsureOpaqueTexture();
            var config = AssetDatabase.LoadAssetAtPath<FireVfxConfig>(ConfigPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<FireVfxConfig>();
                AssetDatabase.CreateAsset(config, ConfigPath);
            }

            var flame = ShaderMaterial("FireTongue", "FireDemo/FireFlame", 3000);
            var smoke = ShaderMaterial("FireSmokePuff", "FireDemo/FireSmoke", 3000);
            var haze = ShaderMaterial("FireHeatHaze", "FireDemo/FireHeatHaze", 2990);
            var floor = ShaderMaterial("FireFloorChar", "FireDemo/FireFloorChar", 2950);
            var ember = FireVfxBuilder.ParticleMaterial("FireEmber", FireVfxBuilder.LoadOrCreateSoftCircle(), Color.white, additive: true);

            var root = new GameObject("FireParticles");
            try
            {
                Flames(root.transform, flame);
                Smoke(root.transform, smoke);
                Embers(root.transform, ember);
                Haze(root.transform, haze);
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, ParticlesPath);
                AssetDatabase.SaveAssets();
                return new Assets { Particles = prefab, FloorChar = floor, Config = config };
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        /// <summary>Opaque Texture потрібна мареву; 2× зменшення — дешевше на слабкій відеокарті.</summary>
        static void EnsureOpaqueTexture()
        {
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
            if (pipeline == null)
            {
                Debug.LogWarning($"[Setup] URP asset not found at {PipelinePath} — heat haze will show nothing");
                return;
            }
            var so = new SerializedObject(pipeline);
            so.FindProperty("m_RequireOpaqueTexture").boolValue = true;
            so.FindProperty("m_OpaqueDownsampling").intValue = (int)Downsampling._2xBilinear;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(pipeline);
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

        static void Flames(Transform parent, Material material)
        {
            var ps = System(parent, "Flames", material, 1600, ParticleSystemRenderMode.VerticalBillboard);
            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = Gradient(new[] { (0f, 0f), (0.12f, 1f), (0.7f, 0.9f), (1f, 0f) }, Color.white, Color.white);
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.55f), new Keyframe(0.3f, 1f), new Keyframe(1f, 0.7f)));
            // Язики трохи гойдаються.
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.25f;
            noise.frequency = 0.8f;
            noise.scrollSpeed = 0.6f;
            noise.quality = ParticleSystemNoiseQuality.Low;
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.sortMode = ParticleSystemSortMode.YoungestInFront;
            renderer.maxParticleSize = 2f;
        }

        static void Smoke(Transform parent, Material material)
        {
            var ps = System(parent, "Smoke", material, 700, ParticleSystemRenderMode.Billboard);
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
            renderer.maxParticleSize = 3f;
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

        static void Haze(Transform parent, Material material)
        {
            var ps = System(parent, "Haze", material, 200, ParticleSystemRenderMode.Billboard);
            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = Gradient(new[] { (0f, 0f), (0.3f, 1f), (1f, 0f) }, Color.white, Color.white);
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.8f, 1f, 1.4f));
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
