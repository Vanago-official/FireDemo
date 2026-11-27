using System.Text;
using FireDemo.Cheats;
using FireDemo.Visuals;
using UnityEditor;
using UnityEngine;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Маленький листочок з чит-кодами на боці пожежної машини, зверненому до будинку (+x): папірець, коди чорним
    /// (<see cref="TextMesh"/> з шейдером FireDemo/WorldText — з перевіркою глибини, не видно крізь кузов) і дві
    /// смужки скотчу. Дитина машини — їде разом з нею у вступі. Без колайдерів, нічого не синхронізує.
    /// </summary>
    public static class CheatNotesBuilder
    {
        const string TruckPath = "Vehicles/FireTruck";
        const string GroupName = "CheatNotes";
        const string PaperMaterialPath = "Assets/_Project/Materials/CheatNotePaper.mat";
        const string TapeMaterialPath = "Assets/_Project/Materials/CheatNoteTape.mat";
        const string TextMaterialPath = "Assets/_Project/Materials/CheatNoteText.mat";

        /// <summary>Наскільки листочок відступає від боку кузова, м.</summary>
        const float SideOffset = 0.02f;
        /// <summary>Де висить листочок відносно кореня машини (z, y) — на шторці відсіку, осторонь від патрубка.</summary>
        static readonly Vector2 Spot = new(-1.4f, 1.5f);
        const float Tilt = -3f;
        static readonly Vector2 PaperSize = new(0.3f, 0.24f);

        [LevelBuildStep(650)]
        static void BuildLevel(LevelBuildContext ctx) => Build(ctx.Root);

        [MenuItem("FireDemo/Cheats/Place Cheat Notes")]
        public static void PlaceInOpenScene()
        {
            var level = GameObject.Find("Level");
            if (level == null)
            {
                Debug.LogError("[Setup] Cheat notes: no Level");
                return;
            }
            Build(level.transform);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(level.scene);
        }

        static void Build(Transform root)
        {
            var truck = root.Find(TruckPath);
            if (truck == null)
            {
                Debug.LogWarning("[Setup] Cheat notes: no fire truck");
                return;
            }
            var old = truck.Find(GroupName);
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var group = new GameObject(GroupName).transform;
            group.SetParent(truck, false);

            // Бік кузова до будинку — правий край колайдера машини.
            var body = truck.GetComponent<Collider>();
            float sideX = (body != null ? body.bounds.max.x : truck.position.x + 1.5f) + SideOffset;
            // Quad і TextMesh видно з −Z: дивимось з боку будинку (+x), тож «вперед» — −x.
            var rotation = Quaternion.LookRotation(Vector3.left) * Quaternion.Euler(0f, 0f, Tilt);
            var note = new GameObject("Note").transform;
            note.SetParent(group, false);
            note.SetPositionAndRotation(new Vector3(sideX, truck.position.y + Spot.y, truck.position.z + Spot.x), rotation);

            Quad(note, "Paper", Vector3.zero, new Vector3(PaperSize.x, PaperSize.y, 1f), 0f,
                Material(PaperMaterialPath, MaterialShaders.Lit, new Color(1f, 0.96f, 0.7f)));
            // Скотч — смужки навскіс через верхні кути, трохи ближче за папір.
            var tape = Material(TapeMaterialPath, MaterialShaders.Lit, new Color(0.86f, 0.85f, 0.78f));
            Quad(note, "TapeLeft", new Vector3(-PaperSize.x * 0.45f, PaperSize.y * 0.45f, -0.003f), new Vector3(0.1f, 0.032f, 1f), 38f, tape);
            Quad(note, "TapeRight", new Vector3(PaperSize.x * 0.45f, PaperSize.y * 0.45f, -0.003f), new Vector3(0.1f, 0.032f, 1f), -38f, tape);

            var codes = new StringBuilder();
            foreach (var (code, _) in CheatCodes.All)
            {
                if (codes.Length > 0) codes.Append('\n');
                codes.Append(code);
            }
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var text = new GameObject("Codes", typeof(MeshRenderer), typeof(TextMesh));
            text.transform.SetParent(note, false);
            text.transform.localPosition = new Vector3(0f, -0.01f, -0.004f);
            var mesh = text.GetComponent<TextMesh>();
            mesh.text = codes.ToString();
            mesh.font = font;
            mesh.fontSize = 64;
            mesh.characterSize = 0.0065f;
            mesh.lineSpacing = 1.05f;
            mesh.anchor = TextAnchor.MiddleCenter;
            mesh.alignment = TextAlignment.Center;
            mesh.fontStyle = FontStyle.Bold;
            mesh.color = new Color(0.05f, 0.05f, 0.05f);
            var textRenderer = text.GetComponent<MeshRenderer>();
            textRenderer.sharedMaterial = Material(TextMaterialPath, "FireDemo/WorldText", Color.white);
            textRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            text.AddComponent<WorldTextFont>();
            Debug.Log("[Setup] Cheat note placed on the fire truck");
        }

        static void Quad(Transform parent, string name, Vector3 position, Vector3 scale, float angle, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localRotation = Quaternion.Euler(0f, 0f, angle);
            go.transform.localScale = scale;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static Material Material(string path, string shader, Color color)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            material = new Material(Shader.Find(shader)) { color = color };
            AssetDatabase.CreateAsset(material, path);
            return material;
        }
    }
}
