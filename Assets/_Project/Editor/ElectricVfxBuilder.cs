using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Асети візуалу електрики й води: префаб іскор, диск калюжі, матеріали води й кабелю.
    /// Ідемпотентний; м'яку текстуру бере у <see cref="FireVfxBuilder"/>.
    /// </summary>
    public static class ElectricVfxBuilder
    {
        const string VfxRoot = "Assets/_Project/VFX";
        const string SparksPrefabPath = VfxRoot + "/Sparks.prefab";
        const string PuddleDiscPath = VfxRoot + "/PuddleDisc.prefab";
        const string CableMaterialPath = "Assets/_Project/Materials/Cable.mat";

        public static ParticleSystem Sparks { get; private set; }
        public static GameObject PuddleDisc { get; private set; }
        public static Material Cable { get; private set; }

        public static void BuildAll()
        {
            var texture = FireVfxBuilder.LoadOrCreateSoftCircle();
            var sparksMat = FireVfxBuilder.ParticleMaterial("Sparks", texture, Color.white, additive: true);
            var waterMat = FireVfxBuilder.ParticleMaterial("Water", texture, Color.white, additive: false);
            // Калюжа — суцільна, без м'якої текстури.
            waterMat.SetTexture("_BaseMap", null);
            EditorUtility.SetDirty(waterMat);

            Cable = AssetDatabase.LoadAssetAtPath<Material>(CableMaterialPath);
            if (Cable == null)
            {
                Cable = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                Cable.SetColor("_BaseColor", new Color(0.07f, 0.07f, 0.08f));
                AssetDatabase.CreateAsset(Cable, CableMaterialPath);
            }

            Sparks = BuildSparks(sparksMat);
            PuddleDisc = BuildPuddleDisc(waterMat);
        }

        /// <summary>Додає LineRenderer кабелю (світові координати, вимкнений до першого кадру).</summary>
        public static LineRenderer AddCable(GameObject go, float width)
        {
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.widthMultiplier = width;
            line.positionCount = 2;
            line.sharedMaterial = Cable;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.numCapVertices = 2;
            line.enabled = false;
            return line;
        }

        static ParticleSystem BuildSparks(Material material)
        {
            var root = new GameObject("Sparks");
            try
            {
                var ps = root.AddComponent<ParticleSystem>();
                var main = ps.main;
                main.loop = true;
                main.playOnAwake = false;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.15f, 0.45f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 4f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.07f);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.95f, 0.6f), new Color(0.6f, 0.85f, 1f));
                main.gravityModifier = 1.5f;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = 60;

                var emission = ps.emission;
                emission.rateOverTime = 25f;

                var shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Circle;
                shape.radius = 0.3f;
                shape.rotation = new Vector3(-90f, 0f, 0f); // коло лежить на підлозі
                shape.randomDirectionAmount = 0.6f;

                var renderer = root.GetComponent<ParticleSystemRenderer>();
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.velocityScale = 0.04f;
                renderer.lengthScale = 1f;
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;

                return PrefabUtility.SaveAsPrefabAsset(root, SparksPrefabPath).GetComponent<ParticleSystem>();
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        static GameObject BuildPuddleDisc(Material material)
        {
            var root = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            try
            {
                root.name = "PuddleDisc";
                Object.DestroyImmediate(root.GetComponent<Collider>());
                var renderer = root.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                return PrefabUtility.SaveAsPrefabAsset(root, PuddleDiscPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }
    }
}
