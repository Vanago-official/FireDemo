using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Процедурні тайлові текстури поверхонь (дерево, плитка, бетон, штукатурка, цегла, асфальт, метал…):
    /// альбедо (світле, колір дає тінт матеріалу) + normal map із карти висот. Запікаються в PNG
    /// у <c>Art/Surfaces</c>, призначаються матеріалам рівня за списком <see cref="Surfaces"/>.
    /// Меші рівня після злиття отримують UV у метрах (<see cref="ApplyWorldUv"/>), тож текстура
    /// не розтягується на довгих стінах.
    /// </summary>
    public static class SurfaceTextureBaker
    {
        const string Root = "Assets/_Project";
        const string Folder = Root + "/Art/Surfaces";
        const int Size = 512;

        public enum Kind { Wood, FineWood, Tiles, Stone, Carpet, Concrete, Plaster, Brick, Asphalt, BrushedMetal, PaintedMetal, Plastic, Fabric, Leather, Bark, Leaves, Rock, Soil }

        /// <summary>Як матеріал рівня покривається текстурою.</summary>
        readonly struct Surface
        {
            public readonly Kind Kind;
            /// <summary>Скільки метрів покриває одна текстура.</summary>
            public readonly float Meters;
            public readonly float Smoothness;
            public readonly float Metallic;
            public readonly float Bump;

            public Surface(Kind kind, float meters, float smoothness, float metallic = 0f, float bump = 1f)
            {
                Kind = kind; Meters = meters; Smoothness = smoothness; Metallic = metallic; Bump = bump;
            }
        }

        /// <summary>Матеріали → поверхня. Інші (фасади з вікнами, знаки, colormap міських паків Kenney) не чіпаємо.</summary>
        static readonly Dictionary<string, Surface> Surfaces = new()
        {
            { "Tower_FloorWood", new Surface(Kind.Wood, 2f, 0.55f) },
            { "Greybox_Door", new Surface(Kind.Wood, 1.2f, 0.4f, bump: 0.6f) },
            { "Tower_TankWood", new Surface(Kind.Wood, 1.5f, 0.2f) },
            { "Tower_FloorTile", new Surface(Kind.Tiles, 1.2f, 0.7f) },
            { "Tower_FloorStone", new Surface(Kind.Stone, 2.4f, 0.75f, bump: 0.6f) },
            { "Tower_FloorCarpet", new Surface(Kind.Carpet, 1f, 0.05f, bump: 0.8f) },
            { "Tower_FloorConcrete", new Surface(Kind.Concrete, 3f, 0.25f) },
            { "Greybox_Floor", new Surface(Kind.Concrete, 3f, 0.25f) },
            { "Street_TowerSlab", new Surface(Kind.Concrete, 3f, 0.15f) },
            { "Tower_Stairs", new Surface(Kind.Concrete, 2f, 0.2f) },
            { "Street_Sidewalk", new Surface(Kind.Concrete, 3f, 0.15f) },
            { "Street_Curb", new Surface(Kind.Concrete, 2f, 0.1f) },
            { "Greybox_Wall", new Surface(Kind.Plaster, 2.5f, 0.15f, bump: 0.15f) },
            { "Tower_WallHostel", new Surface(Kind.Plaster, 2.5f, 0.15f, bump: 0.15f) },
            { "Tower_WallOffice", new Surface(Kind.Plaster, 2.5f, 0.2f, bump: 0.15f) },
            { "Tower_WallFlat", new Surface(Kind.Plaster, 2.5f, 0.15f, bump: 0.15f) },
            { "Tower_WallClinic", new Surface(Kind.Plaster, 2.5f, 0.3f, bump: 0.15f) },
            { "Tower_WallStudio", new Surface(Kind.Plaster, 2.5f, 0.15f, bump: 0.15f) },
            // Зовнішні стіни вежі — цим же матеріалом і внутрішній бік, тож рельєф ледь помітний.
            { "Street_TowerWall", new Surface(Kind.Plaster, 3f, 0.1f, bump: 0.25f) },
            { "Street_Brick", new Surface(Kind.Brick, 1f, 0.1f) },
            { "Street_Asphalt", new Surface(Kind.Asphalt, 4f, 0.3f) },
            { "Street_Metal", new Surface(Kind.BrushedMetal, 1f, 0.55f, 0.6f, 0.2f) },
            { "Tower_ElevatorSteel", new Surface(Kind.BrushedMetal, 1.5f, 0.7f, 0.8f, 0.1f) },
            { "Tower_EscapeMetal", new Surface(Kind.PaintedMetal, 1f, 0.35f, 0.3f, 0.3f) },
            { "Tower_WindowTrim", new Surface(Kind.Plastic, 1f, 0.35f) },
            { "Greybox_Dark", new Surface(Kind.PaintedMetal, 1f, 0.3f, 0.2f, 0.3f) },

            // Моделі Kenney (Furniture/Nature Kit): UV у метрах від KenneyImport.
            { "Kenney_wood", new Surface(Kind.FineWood, 1f, 0.45f) },
            { "Kenney_woodDark", new Surface(Kind.FineWood, 1f, 0.45f) },
            { "Kenney_woodInner", new Surface(Kind.FineWood, 1f, 0.2f) },
            { "Kenney_woodBark", new Surface(Kind.Bark, 0.8f, 0.1f) },
            { "Kenney_woodBarkDark", new Surface(Kind.Bark, 0.8f, 0.1f) },
            { "Kenney_metal", new Surface(Kind.BrushedMetal, 0.6f, 0.6f, 0.7f, 0.2f) },
            { "Kenney_metalLight", new Surface(Kind.BrushedMetal, 0.6f, 0.65f, 0.7f, 0.2f) },
            { "Kenney_metalMedium", new Surface(Kind.BrushedMetal, 0.6f, 0.6f, 0.7f, 0.2f) },
            { "Kenney_metalDark", new Surface(Kind.PaintedMetal, 0.6f, 0.45f, 0.4f, 0.3f) },
            { "Kenney_carpet", new Surface(Kind.Fabric, 0.25f, 0.05f, bump: 0.6f) },
            { "Kenney_carpetWhite", new Surface(Kind.Fabric, 0.25f, 0.05f, bump: 0.6f) },
            { "Kenney_carpetDarker", new Surface(Kind.Fabric, 0.25f, 0.05f, bump: 0.6f) },
            { "Kenney_carpetBlue", new Surface(Kind.Fabric, 0.25f, 0.05f, bump: 0.6f) },
            { "Kenney_fur", new Surface(Kind.Carpet, 0.4f, 0.02f) },
            { "Kenney_defaultMat", new Surface(Kind.Plastic, 0.5f, 0.5f) },
            { "Kenney__defaultMat", new Surface(Kind.Plastic, 0.5f, 0.5f) },
            { "Kenney_colorRed", new Surface(Kind.Plastic, 0.5f, 0.55f) },
            { "Kenney_colorYellow", new Surface(Kind.Plastic, 0.5f, 0.55f) },
            { "Kenney_colorPurple", new Surface(Kind.Plastic, 0.5f, 0.55f) },
            { "Kenney_stone", new Surface(Kind.Rock, 1.5f, 0.15f) },
            { "Kenney_stoneDark", new Surface(Kind.Rock, 1.5f, 0.15f) },
            { "Kenney_dirt", new Surface(Kind.Soil, 1.5f, 0.05f) },
            { "Kenney_grass", new Surface(Kind.Leaves, 0.8f, 0.15f, bump: 0.5f) },
            { "Kenney_plant", new Surface(Kind.Leaves, 0.6f, 0.25f, bump: 0.5f) },
            { "Kenney_leafsGreen", new Surface(Kind.Leaves, 1.2f, 0.2f, bump: 0.6f) },
            { "Kenney_leafsDark", new Surface(Kind.Leaves, 1.2f, 0.2f, bump: 0.6f) },

            // Пропи (примітиви Unity: UV 0..1 на грань — «метри» тут = скільки разів на грань).
            { "Prop_AxeHandle", new Surface(Kind.FineWood, 1f, 0.4f) },
            { "Prop_AxeHead", new Surface(Kind.PaintedMetal, 1f, 0.5f, 0.5f, 0.4f) },
            { "Prop_AxeEdge", new Surface(Kind.BrushedMetal, 1f, 0.75f, 0.9f, 0.2f) },
            { "Prop_Crate", new Surface(Kind.Wood, 1f, 0.2f) },
            { "Prop_Bucket", new Surface(Kind.PaintedMetal, 1f, 0.5f, 0.4f, 0.4f) },
            { "Prop_Extinguisher", new Surface(Kind.PaintedMetal, 1f, 0.6f, 0.3f, 0.4f) },
            { "Prop_ExtinguisherHead", new Surface(Kind.BrushedMetal, 1f, 0.6f, 0.8f, 0.2f) },
            { "Prop_Sprayer", new Surface(Kind.Plastic, 1f, 0.6f) },
            { "Prop_SprayerHead", new Surface(Kind.Plastic, 1f, 0.5f) },
            { "Prop_HairDryer", new Surface(Kind.Plastic, 1f, 0.6f) },
            { "Prop_Hose", new Surface(Kind.Fabric, 0.25f, 0.1f, bump: 0.8f) },
            { "Prop_HoseNozzle", new Surface(Kind.BrushedMetal, 1f, 0.6f, 0.8f, 0.2f) },

            // Гравець (процедурні меші: UV з PlayerModelBuilder, одиничні сфера й циліндр).
            { "Player", new Surface(Kind.Fabric, 0.15f, 0.1f, bump: 0.7f) },
            { "Player_MenuJacket", new Surface(Kind.Fabric, 0.15f, 0.1f, bump: 0.7f) },
            { "Player_Pants", new Surface(Kind.Fabric, 0.15f, 0.1f, bump: 0.7f) },
            { "Player_Stripe", new Surface(Kind.Fabric, 0.1f, 0.4f, bump: 0.3f) },
            { "Player_Glove", new Surface(Kind.Leather, 0.4f, 0.3f, bump: 0.8f) },
            { "Player_Dark", new Surface(Kind.Leather, 0.4f, 0.35f, bump: 0.6f) },
            { "Player_Tank", new Surface(Kind.PaintedMetal, 0.6f, 0.6f, 0.5f, 0.4f) },
        };

        /// <summary>Шлях матеріалу: Kenney — у своїй підпапці.</summary>
        static string MaterialPath(string name) =>
            name.StartsWith("Kenney_") ? $"{Root}/Materials/Kenney/{name}.mat" : $"{Root}/Materials/{name}.mat";

        [MenuItem("FireDemo/Graphics/Apply Surface Textures")]
        public static void ApplyAll()
        {
            ApplyToMaterials(force: false);
            // Скло меблів Kenney (журнальний столик) — тим самим шейдером, що й вікна.
            StreetLevelBuilder.GlassMat("Kenney/Kenney_glass", new Color(0.7f, 0.86f, 0.9f, 0.25f));
            int meshes = ApplyToOpenScene();
            AssetDatabase.SaveAssets();
            Debug.Log($"[Gfx] Surface textures applied, {meshes} level meshes remapped");
        }

        [MenuItem("FireDemo/Graphics/Rebake Surface Textures")]
        public static void RebakeAll()
        {
            ApplyToMaterials(force: true);
            AssetDatabase.SaveAssets();
        }

        /// <summary>Чи має матеріал текстуру поверхні (тоді йому потрібні UV у метрах).</summary>
        public static bool IsSurfaceMaterial(Material material) =>
            material != null && Surfaces.ContainsKey(material.name);

        /// <summary>
        /// Box-проєкція UV у метрах (за світовими координатами й нормаллю вершини). Меш має мати
        /// окремі вершини на кожну грань (як куби й стіни рівня). Після — перерахунок тангентів.
        /// </summary>
        public static void ApplyWorldUv(Mesh mesh, Matrix4x4 localToWorld)
        {
            var vertices = mesh.vertices;
            var normals = mesh.normals;
            if (normals.Length != vertices.Length) return;
            var uvs = new Vector2[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                var p = localToWorld.MultiplyPoint3x4(vertices[i]);
                var n = localToWorld.MultiplyVector(normals[i]);
                float ax = Mathf.Abs(n.x), ay = Mathf.Abs(n.y), az = Mathf.Abs(n.z);
                // Знак по нормалі — щоб текстура не дзеркалилась на протилежних гранях.
                if (ay >= ax && ay >= az) uvs[i] = new Vector2(p.x, p.z);
                else if (ax >= az) uvs[i] = new Vector2(n.x > 0f ? -p.z : p.z, p.y);
                else uvs[i] = new Vector2(n.z > 0f ? p.x : -p.x, p.y);
            }
            mesh.uv = uvs;
            mesh.RecalculateTangents();
        }

        static void ApplyToMaterials(bool force)
        {
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder(Root + "/Art", "Surfaces");
            var baked = new Dictionary<Kind, (Texture2D albedo, Texture2D normal)>();
            foreach (var (name, surface) in Surfaces)
            {
                var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath(name));
                if (material == null) continue;
                if (!baked.TryGetValue(surface.Kind, out var maps))
                    baked[surface.Kind] = maps = LoadOrBake(surface.Kind, force);

                material.SetTexture("_BaseMap", maps.albedo);
                material.SetTextureScale("_BaseMap", Vector2.one / surface.Meters);
                material.SetTexture("_BumpMap", maps.normal);
                material.SetFloat("_BumpScale", surface.Bump);
                material.EnableKeyword("_NORMALMAP");
                material.SetFloat("_Smoothness", surface.Smoothness);
                material.SetFloat("_Metallic", surface.Metallic);
                material.SetFloat("_EnvironmentReflections", 1f);
                material.SetFloat("_SpecularHighlights", 1f);
                EditorUtility.SetDirty(material);
            }
        }

        /// <summary>UV у метрах для вже злитих мешів рівня у відкритій сцені (без перебудови рівня).</summary>
        static int ApplyToOpenScene()
        {
            int count = 0;
            foreach (var renderer in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!renderer.name.StartsWith("Combined_") || !IsSurfaceMaterial(renderer.sharedMaterial)) continue;
                var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                if (mesh == null || !AssetDatabase.Contains(mesh)) continue;
                ApplyWorldUv(mesh, renderer.transform.localToWorldMatrix);
                EditorUtility.SetDirty(mesh);
                count++;
            }
            EditorSceneManager.MarkAllScenesDirty();
            return count;
        }

        static (Texture2D, Texture2D) LoadOrBake(Kind kind, bool force)
        {
            string albedoPath = $"{Folder}/{kind}_Albedo.png";
            string normalPath = $"{Folder}/{kind}_Normal.png";
            if (force || !File.Exists(albedoPath) || !File.Exists(normalPath))
            {
                var height = new float[Size * Size];
                var albedo = new Color[Size * Size];
                Generate(kind, height, albedo);
                WritePng(albedoPath, albedo);
                WritePng(normalPath, NormalsFromHeight(height, kind == Kind.Plaster ? 3f : 6f));
                AssetDatabase.ImportAsset(albedoPath);
                AssetDatabase.ImportAsset(normalPath);
                ConfigureImporter(albedoPath, normalMap: false);
                ConfigureImporter(normalPath, normalMap: true);
            }
            return (AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath), AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath));
        }

        static void ConfigureImporter(string path, bool normalMap)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = normalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.mipmapEnabled = true;
            importer.anisoLevel = 4;
            importer.maxTextureSize = Size;
            importer.textureCompression = TextureImporterCompression.Compressed;
            importer.SaveAndReimport();
        }

        static void WritePng(string path, Color[] pixels)
        {
            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false, linear: true);
            texture.SetPixels(pixels);
            texture.Apply(false);
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
        }

        /// <summary>Normal map (tangent space, тайлиться) із карти висот 0..1.</summary>
        static Color[] NormalsFromHeight(float[] height, float strength)
        {
            var result = new Color[Size * Size];
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float dx = H(height, x + 1, y) - H(height, x - 1, y);
                float dy = H(height, x, y + 1) - H(height, x, y - 1);
                var n = new Vector3(-dx * strength, -dy * strength, 1f).normalized;
                result[y * Size + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
            }
            return result;
        }

        static float H(float[] h, int x, int y) => h[((y + Size) % Size) * Size + (x + Size) % Size];

        // ---------- Генератори ----------
        // Стиль — «мальований»: великі чіткі форми (дошки, плитки, цеглини, нитки) з рівним тоном,
        // світлою фаскою зверху-зліва й тінню знизу-справа; дрібного шуму мало — лише м'які плями.

        static void Generate(Kind kind, float[] height, Color[] albedo)
        {
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float u = x / (float)Size, v = y / (float)Size;
                var (h, c) = kind switch
                {
                    Kind.Wood => Wood(u, v),
                    Kind.FineWood => FineWood(u, v),
                    Kind.Tiles => Tiles(u, v, 2, 0.01f, 3),
                    Kind.Stone => Stone(u, v),
                    Kind.Carpet => Carpet(u, v),
                    Kind.Concrete => Concrete(u, v),
                    Kind.Plaster => Plaster(u, v),
                    Kind.Brick => Brick(u, v),
                    Kind.Asphalt => Asphalt(u, v),
                    Kind.BrushedMetal => BrushedMetal(u, v),
                    Kind.PaintedMetal => PaintedMetal(u, v),
                    Kind.Plastic => Plastic(u, v),
                    Kind.Fabric => Fabric(u, v),
                    Kind.Leather => Leather(u, v),
                    Kind.Bark => Bark(u, v),
                    Kind.Leaves => Leaves(u, v),
                    Kind.Rock => Rock(u, v),
                    _ => Soil(u, v),
                };
                height[y * Size + x] = h;
                albedo[y * Size + x] = c;
            }
        }

        static float Gray(float g) => Mathf.Clamp01(g);
        static Color G(float g) => new(Gray(g), Gray(g), Gray(g));

        /// <summary>Тон з кількох фіксованих рівнів — «мальований» розкид замість плавного шуму.</summary>
        static float Step3(float r, float lo, float hi) => Mathf.Lerp(lo, hi, Mathf.Floor(r * 3f) / 2f);

        /// <summary>
        /// Фаска прямокутної комірки: lu, lv — 0..1 усередині, edgeU/edgeV — ширина фаски в частках комірки.
        /// Повертає (висота 0..1, світло −1..1: + зверху-зліва, − знизу-справа).
        /// </summary>
        static (float h, float light) Bevel(float lu, float lv, float edgeU, float edgeV)
        {
            float l = Mathf.Clamp01(lu / edgeU), r = Mathf.Clamp01((1f - lu) / edgeU);
            float b = Mathf.Clamp01(lv / edgeV), t = Mathf.Clamp01((1f - lv) / edgeV);
            float h = Mathf.Min(Mathf.Min(l, r), Mathf.Min(b, t));
            float light = (1f - t) * 0.9f + (1f - l) * 0.6f - (1f - b) * 0.9f - (1f - r) * 0.6f;
            return (Smooth(h), Mathf.Clamp(light, -1f, 1f));
        }

        static float Smooth(float x) => x * x * (3f - 2f * x);

        // Дошки: 4 ряди, у ряду 2 дошки зі зсувом стиків; рівний тон дошки, кілька довгих волокон.
        static (float, Color) Wood(float u, float v)
        {
            const int rows = 4;
            int row = Mathf.FloorToInt(v * rows);
            float lv = v * rows - row;
            float shift = Noise.Hash(row, 7, 11);
            float along = Frac(u + shift);
            int plank = along < 0.6f ? 0 : 1;
            float lu = plank == 0 ? along / 0.6f : (along - 0.6f) / 0.4f;
            float tone = Step3(Noise.Hash(row, plank, 3), 0.84f, 1f);

            // Волокна: тонкі темні лінії вздовж дошки, злегка хвилясті.
            float wave = Noise.Fbm(u, v, 2, 8, 2, row * 5 + plank) * 2.5f;
            float grain = Mathf.Abs(Mathf.Sin((lv * 7f + wave) * Mathf.PI));
            float lines = Mathf.Pow(1f - grain, 10f) * 0.1f;

            // Шов — м'яка світла фаска й неглибока тінь (без рваного чорного краю після стиснення текстури).
            var (h, light) = Bevel(lu, lv, 0.025f / (plank == 0 ? 0.6f : 0.4f), 0.06f);
            float g = tone - lines + light * 0.06f;
            g *= Mathf.Lerp(0.8f, 1f, h);
            return (h * 0.5f + (1f - grain) * 0.03f, new Color(g, g * 0.94f, g * 0.88f));
        }

        // Дерево меблів: суцільний масив без швів — тонкі волокна вздовж U і широкі м'які смуги тону.
        static (float, Color) FineWood(float u, float v)
        {
            float warp = Noise.Fbm(u, v, 2, 3, 3, 151) * 1.2f;
            float bands = Noise.Fbm(0f, v + warp * 0.05f, 1, 5, 2, 153);
            float grain = Mathf.Abs(Mathf.Sin((v * 18f + warp) * Mathf.PI));
            float lines = Mathf.Pow(1f - grain, 14f) * 0.07f;
            float g = Step3(bands, 0.88f, 1f) - lines;
            return ((1f - grain) * 0.15f, new Color(g, g * 0.94f, g * 0.88f));
        }

        // Плитка count×count: рівний тон із трьох, фаска, світла фуга.
        static (float, Color) Tiles(float u, float v, int count, float grout, int seed)
        {
            float tu = u * count, tv = v * count;
            int ix = Mathf.FloorToInt(tu), iy = Mathf.FloorToInt(tv);
            float lu = tu - ix, lv = tv - iy;
            float g0 = grout * count;
            bool isGrout = lu < g0 || lv < g0;
            if (isGrout) return (0f, G(0.72f));
            float iu = (lu - g0) / (1f - g0), iv = (lv - g0) / (1f - g0);
            var (h, light) = Bevel(iu, iv, 0.03f, 0.03f);
            float tone = Step3(Noise.Hash(ix, iy, seed), 0.9f, 1f);
            float soft = Noise.Fbm(u, v, 3, 3, 2, seed) * 0.04f;
            return (0.3f + h * 0.7f, G(tone - soft + light * 0.06f));
        }

        // Камінь: дві великі плити з м'якими прожилками.
        static (float, Color) Stone(float u, float v)
        {
            var (h, c) = Tiles(u, v, 2, 0.004f, 5);
            float vein = Mathf.Abs(Mathf.Sin((u * 2f + v + Noise.Fbm(u, v, 3, 3, 3, 9) * 2.5f) * Mathf.PI));
            float veins = Mathf.Pow(1f - vein, 18f) * 0.14f;
            return (h, G(c.r - veins));
        }

        // Килим: дрібне плетіння клітинками й ледь помітні плями.
        static (float, Color) Carpet(float u, float v)
        {
            int cx = Mathf.FloorToInt(u * 96f), cy = Mathf.FloorToInt(v * 96f);
            float weave = ((cx + cy) & 1) == 0 ? 0.95f : 0.88f;
            float blotch = Noise.Fbm(u, v, 3, 3, 2, 17) * 0.05f;
            return (weave, G(weave - blotch));
        }

        // Тканина (куртка, оббивка): нитки основи й утоку, м'який розкид.
        static (float, Color) Fabric(float u, float v)
        {
            float wu = Mathf.Sin(u * Size * 0.5f) * 0.5f + 0.5f;
            float wv = Mathf.Sin(v * Size * 0.5f) * 0.5f + 0.5f;
            bool over = ((Mathf.FloorToInt(u * Size / 6.28f) + Mathf.FloorToInt(v * Size / 6.28f)) & 1) == 0;
            float thread = over ? wu : wv;
            float soft = Noise.Fbm(u, v, 4, 4, 2, 71) * 0.05f;
            return (thread, G(0.88f + thread * 0.1f - soft));
        }

        // Шкіра (рукавиці, чоботи): м'які «горбики» й рідкі складки.
        static (float, Color) Leather(float u, float v)
        {
            var (f1, f2, _) = Worley(u, v, 24, 81);
            float pebble = Mathf.Clamp01((f2 - f1) * 4f);
            float crease = Mathf.Pow(1f - Mathf.Abs(Mathf.Sin((u * 3f + Noise.Fbm(u, v, 2, 2, 3, 83) * 3f) * Mathf.PI)), 30f);
            return (pebble * 0.6f - crease * 0.4f, G(0.88f + pebble * 0.07f - crease * 0.12f));
        }

        static (float, Color) Concrete(float u, float v)
        {
            float blotch = Noise.Fbm(u, v, 4, 4, 3, 21);
            float pores = Noise.Fbm(u, v, 48, 48, 1, 23);
            float pore = pores > 0.86f ? 1f : 0f;
            // Шов опалубки посередині — з фаскою.
            float joint = Mathf.Clamp01(Mathf.Abs(v - 0.5f) * Size / 2f);
            float g = 0.86f + Step3(blotch, -0.03f, 0.06f) - pore * 0.12f;
            g *= Mathf.Lerp(0.78f, 1f, joint);
            return (joint * 0.6f - pore * 0.4f + blotch * 0.1f, G(g));
        }

        // Штукатурка: майже рівна, м'які плями й дуги від шпателя.
        static (float, Color) Plaster(float u, float v)
        {
            float broad = Noise.Fbm(u, v, 3, 3, 3, 31);
            float arcs = Mathf.Abs(Mathf.Sin((u * 4f + Noise.Fbm(u, v, 2, 2, 2, 35) * 2f) * Mathf.PI * 2f));
            float g = 0.94f + broad * 0.05f - Mathf.Pow(1f - arcs, 20f) * 0.03f;
            return (broad * 0.5f + arcs * 0.1f, G(g));
        }

        // Цегла: 4 ряди по 2, перев'язка зі зсувом, тон із трьох, фаска, світлий розчин.
        static (float, Color) Brick(float u, float v)
        {
            const int rows = 4, perRow = 2;
            int row = Mathf.FloorToInt(v * rows);
            float lv = v * rows - row;
            float su = Frac(u + (row % 2) * 0.25f) * perRow;
            int col = Mathf.FloorToInt(su);
            float lu = su - col;
            const float mortar = 0.025f;
            if (lu < mortar * 0.5f || lu > 1f - mortar * 0.5f || lv < mortar || lv > 1f - mortar) return (0f, new Color(0.95f, 0.94f, 0.9f));
            var (h, light) = Bevel(lu, lv, 0.05f, 0.1f);
            float tone = Step3(Noise.Hash(col + row * 7, row, 41), 0.8f, 1f);
            float g = tone + light * 0.07f;
            return (0.3f + h * 0.7f, new Color(g, g * 0.96f, g * 0.93f));
        }

        static (float, Color) Asphalt(float u, float v)
        {
            float blotch = Noise.Fbm(u, v, 4, 4, 3, 53);
            float speck = Noise.Hash(Mathf.FloorToInt(u * 128f), Mathf.FloorToInt(v * 128f), 51);
            float s = speck > 0.94f ? 0.12f : speck < 0.05f ? -0.08f : 0f;
            return (blotch * 0.3f + s, G(0.84f + blotch * 0.1f + s));
        }

        // Метал: рівний, широкі м'які смуги відблиску по вертикалі й ледь помітні риски.
        static (float, Color) BrushedMetal(float u, float v)
        {
            float bands = Noise.Fbm(u, 0f, 6, 1, 2, 61);
            float lines = Noise.Hash(Mathf.FloorToInt(u * 256f), 0, 63) > 0.9f ? 0.03f : 0f;
            return (bands * 0.2f, G(0.88f + bands * 0.08f + lines));
        }

        // Фарбований метал (вогнегасники, балони, ящики інструментів): рівна фарба, кілька світлих подряпин.
        static (float, Color) PaintedMetal(float u, float v)
        {
            float soft = Noise.Fbm(u, v, 3, 3, 2, 91) * 0.04f;
            float scratch = 0f;
            for (int i = 0; i < 6; i++)
            {
                float a = Noise.Hash(i, 1, 93) * Mathf.PI, cu = Noise.Hash(i, 2, 93), cv = Noise.Hash(i, 3, 93);
                float du = WrapDelta(u - cu), dv = WrapDelta(v - cv);
                float along = du * Mathf.Cos(a) + dv * Mathf.Sin(a);
                float across = -du * Mathf.Sin(a) + dv * Mathf.Cos(a);
                if (Mathf.Abs(along) < 0.08f && Mathf.Abs(across) < 0.0025f) scratch = 1f;
            }
            return (-scratch * 0.5f, G(0.94f - soft + scratch * 0.12f));
        }

        static (float, Color) Plastic(float u, float v)
        {
            float soft = Noise.Fbm(u, v, 2, 2, 2, 101) * 0.03f;
            return (0f, G(0.95f - soft));
        }

        // Кора: вертикальні борозни, що розходяться й сходяться.
        static (float, Color) Bark(float u, float v)
        {
            float warp = Noise.Fbm(u, v, 2, 4, 3, 111) * 1.5f;
            float ridge = Mathf.Abs(Mathf.Sin((u * 8f + warp) * Mathf.PI));
            float groove = Mathf.Pow(1f - ridge, 3f);
            return (ridge, G(0.92f - groove * 0.35f));
        }

        // Листя: накладені округлі листки двох тонів з темними щілинами.
        static (float, Color) Leaves(float u, float v)
        {
            var (f1, f2, id) = Worley(u, v, 10, 121);
            float leaf = Mathf.Clamp01((f2 - f1) * 6f);
            float tone = Step3(Noise.Hash(id, 0, 123), 0.8f, 1f);
            float vein = Mathf.Clamp01(f1 * 3f);
            return (leaf * vein, G(tone * Mathf.Lerp(0.55f, 1f, leaf) * Mathf.Lerp(0.85f, 1f, vein)));
        }

        // Камінь природний (скелі, каміння): пласкі грані з тріщинами між ними.
        static (float, Color) Rock(float u, float v)
        {
            var (f1, f2, id) = Worley(u, v, 6, 131);
            float crack = Mathf.Clamp01((f2 - f1) * 8f);
            float tone = Step3(Noise.Hash(id, 1, 133), 0.82f, 1f);
            return (crack * 0.8f + (1f - f1) * 0.2f, G(tone * Mathf.Lerp(0.6f, 1f, crack)));
        }

        static (float, Color) Soil(float u, float v)
        {
            float blotch = Noise.Fbm(u, v, 4, 4, 3, 141);
            var (f1, _, _) = Worley(u, v, 20, 143);
            float pebble = f1 < 0.18f ? 1f - f1 / 0.18f : 0f;
            return (pebble * 0.7f + blotch * 0.2f, G(0.82f + blotch * 0.08f + pebble * 0.1f));
        }

        static float WrapDelta(float d) => d - Mathf.Round(d);

        /// <summary>Тайловий шум Ворлі: відстань до найближчої й другої точки (у клітинках) і номер клітинки.</summary>
        static (float f1, float f2, int id) Worley(float u, float v, int cells, int seed)
        {
            float x = u * cells, y = v * cells;
            int cx = Mathf.FloorToInt(x), cy = Mathf.FloorToInt(y);
            float f1 = 9f, f2 = 9f;
            int id = 0;
            for (int oy = -1; oy <= 1; oy++)
            for (int ox = -1; ox <= 1; ox++)
            {
                int gx = cx + ox, gy = cy + oy;
                int wx = ((gx % cells) + cells) % cells, wy = ((gy % cells) + cells) % cells;
                float px = gx + Noise.Hash(wx, wy, seed), py = gy + Noise.Hash(wx, wy, seed + 1);
                float d = Mathf.Sqrt((px - x) * (px - x) + (py - y) * (py - y));
                if (d < f1) { f2 = f1; f1 = d; id = wy * cells + wx; }
                else if (d < f2) f2 = d;
            }
            return (f1, f2, id);
        }

        static float Frac(float x) => x - Mathf.Floor(x);

        /// <summary>Тайловий (періодичний) value-noise і fbm у координатах 0..1.</summary>
        static class Noise
        {
            public static float Hash(int x, int y, int seed)
            {
                unchecked
                {
                    uint h = (uint)(x * 374761393 + y * 668265263 + seed * 2147483647);
                    h = (h ^ (h >> 13)) * 1274126177u;
                    return ((h ^ (h >> 16)) & 0xFFFFFF) / (float)0xFFFFFF;
                }
            }

            static int Wrap(int i, int period) => ((i % period) + period) % period;

            /// <summary>Value-noise з періодом (px, py) клітинок на текстуру.</summary>
            static float Value(float u, float v, int px, int py, int seed)
            {
                float x = u * px, y = v * py;
                int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
                float fx = x - x0, fy = y - y0;
                fx = fx * fx * (3f - 2f * fx);
                fy = fy * fy * (3f - 2f * fy);
                float a = Hash(Wrap(x0, px), Wrap(y0, py), seed);
                float b = Hash(Wrap(x0 + 1, px), Wrap(y0, py), seed);
                float c = Hash(Wrap(x0, px), Wrap(y0 + 1, py), seed);
                float d = Hash(Wrap(x0 + 1, px), Wrap(y0 + 1, py), seed);
                return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
            }

            public static float Fbm(float u, float v, int px, int py, int octaves, int seed)
            {
                float sum = 0f, amp = 0.5f, norm = 0f;
                for (int o = 0; o < octaves; o++)
                {
                    sum += Value(u, v, px, py, seed + o * 17) * amp;
                    norm += amp;
                    amp *= 0.5f;
                    px *= 2; py *= 2;
                }
                return sum / norm;
            }
        }
    }
}
