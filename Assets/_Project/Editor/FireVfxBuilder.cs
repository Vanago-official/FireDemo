using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Створює асети візуалу вогню без сторонніх пакетів: м'яку круглу текстуру, матеріали
    /// частинок URP (полум'я — адитивне, дим і кіптява — прозорі), префаби полум'я і кіптяви.
    /// Ідемпотентний: перезаписує свої асети.
    /// </summary>
    public static class FireVfxBuilder
    {
        const string VfxRoot = "Assets/_Project/VFX";
        const string TexturePath = VfxRoot + "/SoftCircle.png";
        const string FlamePrefabPath = VfxRoot + "/FireFlame.prefab";
        const string ScorchPrefabPath = VfxRoot + "/FireScorch.prefab";
        const string ParticleShader = "Universal Render Pipeline/Particles/Unlit";

        public static (ParticleSystem flame, GameObject scorch) BuildAll()
        {
            var texture = LoadOrCreateSoftCircle();
            var flameMat = ParticleMaterial("FireFlame", texture, Color.white, additive: true);
            var smokeMat = ParticleMaterial("FireSmoke", texture, Color.white, additive: false);
            var scorchMat = ParticleMaterial("FireScorch", texture, new Color(0.05f, 0.04f, 0.03f, 0.85f), additive: false);
            return (BuildFlamePrefab(flameMat, smokeMat), BuildScorchPrefab(scorchMat));
        }

        internal static Texture2D LoadOrCreateSoftCircle()
        {
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
            if (existing != null) return existing;

            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                a = a * a * (3f - 2f * a); // smoothstep — м'який край
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            File.WriteAllBytes(TexturePath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(TexturePath);

            var importer = (TextureImporter)AssetImporter.GetAtPath(TexturePath);
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.mipmapEnabled = false;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
        }

        internal static Material ParticleMaterial(string name, Texture texture, Color color, bool additive)
        {
            string path = $"{VfxRoot}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find(ParticleShader));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetTexture("_BaseMap", texture);
            mat.SetColor("_BaseColor", color);
            // Прозорість URP: Surface = Transparent, Blend = Alpha (0) або Additive (2).
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", additive ? 2f : 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            mat.SetFloat("_DstBlendAlpha", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;
            mat.SetOverrideTag("RenderType", "Transparent");
            EditorUtility.SetDirty(mat);
            return mat;
        }

        const string AshPrefabPath = VfxRoot + "/FireAsh.prefab";

        /// <summary>Хмарка попелу й вуглинок: згорілий каркас розсипався (програється одним спалахом).</summary>
        public static ParticleSystem BuildAsh()
        {
            var texture = LoadOrCreateSoftCircle();
            var material = ParticleMaterial("FireSmoke", texture, Color.white, additive: false);
            var root = new GameObject("FireAsh");
            try
            {
                var ash = root.AddComponent<ParticleSystem>();
                var main = ash.main;
                main.loop = false;
                main.playOnAwake = false;
                main.duration = 0.2f;
                main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.6f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 1.6f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.35f);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.08f, 0.07f, 0.06f, 0.9f), new Color(0.35f, 0.33f, 0.3f, 0.7f));
                main.gravityModifier = new ParticleSystem.MinMaxCurve(-0.05f, 0.6f);
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = 80;

                var emission = ash.emission;
                emission.rateOverTime = 0f;
                emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 70) });

                var shape = ash.shape;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = Vector3.one;

                var colorOverLifetime = ash.colorOverLifetime;
                colorOverLifetime.enabled = true;
                colorOverLifetime.color = Fade(Color.white, Color.white, 1f);

                var sizeOverLifetime = ash.sizeOverLifetime;
                sizeOverLifetime.enabled = true;
                sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 2f));

                var renderer = root.GetComponent<ParticleSystemRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                return PrefabUtility.SaveAsPrefabAsset(root, AshPrefabPath).GetComponent<ParticleSystem>();
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        static ParticleSystem BuildFlamePrefab(Material flameMat, Material smokeMat)
        {
            var root = new GameObject("FireFlame");
            try
            {
                var flame = root.AddComponent<ParticleSystem>();
                var main = flame.main;
                main.loop = true;
                main.playOnAwake = false;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.75f, 0.25f), new Color(1f, 0.35f, 0.08f));
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                main.maxParticles = 40;

                var emission = flame.emission;
                emission.rateOverTime = 30f;

                var shape = flame.shape;
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.angle = 8f;
                shape.radius = 0.3f;
                shape.rotation = new Vector3(-90f, 0f, 0f); // конус вгору

                var colorOverLifetime = flame.colorOverLifetime;
                colorOverLifetime.enabled = true;
                colorOverLifetime.color = Fade(new Color(1f, 0.9f, 0.6f), new Color(0.8f, 0.15f, 0.05f), 0.9f);

                var sizeOverLifetime = flame.sizeOverLifetime;
                sizeOverLifetime.enabled = true;
                sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));

                var renderer = root.GetComponent<ParticleSystemRenderer>();
                renderer.sharedMaterial = flameMat;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;

                // Дим — дочірня система, керується разом з полум'ям (Play/Stop withChildren).
                var smokeGo = new GameObject("Smoke");
                smokeGo.transform.SetParent(root.transform, false);
                smokeGo.transform.localPosition = new Vector3(0f, 0.6f, 0f);
                var smoke = smokeGo.AddComponent<ParticleSystem>();
                var smain = smoke.main;
                smain.loop = true;
                smain.playOnAwake = false;
                smain.startLifetime = new ParticleSystem.MinMaxCurve(2f, 3f);
                smain.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.1f);
                smain.startSize = new ParticleSystem.MinMaxCurve(0.6f, 1f);
                smain.startColor = new Color(0.25f, 0.25f, 0.25f, 0.45f);
                smain.simulationSpace = ParticleSystemSimulationSpace.World;
                smain.scalingMode = ParticleSystemScalingMode.Hierarchy;
                smain.maxParticles = 20;
                var semission = smoke.emission;
                semission.rateOverTime = 6f;
                var sshape = smoke.shape;
                sshape.shapeType = ParticleSystemShapeType.Sphere;
                sshape.radius = 0.25f;
                var scol = smoke.colorOverLifetime;
                scol.enabled = true;
                scol.color = Fade(Color.white, Color.white, 1f);
                var ssize = smoke.sizeOverLifetime;
                ssize.enabled = true;
                ssize.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 2.5f));
                var srenderer = smokeGo.GetComponent<ParticleSystemRenderer>();
                srenderer.sharedMaterial = smokeMat;
                srenderer.shadowCastingMode = ShadowCastingMode.Off;
                srenderer.receiveShadows = false;

                return PrefabUtility.SaveAsPrefabAsset(root, FlamePrefabPath).GetComponent<ParticleSystem>();
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        static GameObject BuildScorchPrefab(Material material)
        {
            var root = GameObject.CreatePrimitive(PrimitiveType.Quad);
            try
            {
                root.name = "FireScorch";
                Object.DestroyImmediate(root.GetComponent<Collider>());
                root.transform.localScale = new Vector3(1.6f, 1.6f, 1f);
                var renderer = root.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                return PrefabUtility.SaveAsPrefabAsset(root, ScorchPrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        // Плавна поява (перші 10%) і зникнення в кінці.
        static Gradient Fade(Color from, Color to, float alpha)
        {
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(from, 0f), new GradientColorKey(to, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(alpha, 0.1f), new GradientAlphaKey(0f, 1f) });
            return g;
        }
    }
}
