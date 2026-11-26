using System.IO;
using UnityEditor;
using UnityEngine;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Запікає безшовний шум диму (value noise, 3 октави — як <c>FireFbm3</c> у FireNoise.hlsl) у текстуру.
    /// Шейдер диму робить одну вибірку замість 12 хешів на піксель: дим — найбільший перерозхід заповнення.
    /// </summary>
    public static class SmokeNoiseBaker
    {
        public const string Path = "Assets/_Project/VFX/SmokeNoise.png";
        /// <summary>Скільки клітинок базової октави вміщує текстура (шейдер ділить координату на це число).</summary>
        public const int Period = 8;
        const int Size = 128;

        public static Texture2D LoadOrBake(bool force = false)
        {
            if (!force)
            {
                var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(Path);
                if (existing != null) return existing;
            }
            var pixels = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    var q = new Vector2(x, y) * ((float)Period / Size);
                    float n = Noise(q, Period) * 0.55f
                              + Noise(q * 2f + new Vector2(3.3f, 3.3f), Period * 2) * 0.3f
                              + Noise(q * 4f + new Vector2(9.7f, 9.7f), Period * 4) * 0.15f;
                    byte v = (byte)Mathf.Clamp(Mathf.RoundToInt(n * 255f), 0, 255);
                    pixels[y * Size + x] = new Color32(v, v, v, 255);
                }
            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            texture.SetPixels32(pixels);
            File.WriteAllBytes(Path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(Path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(Path);
            importer.textureType = TextureImporterType.SingleChannel;
            importer.sRGBTexture = false;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.filterMode = FilterMode.Bilinear;
            importer.mipmapEnabled = true;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            var settings = importer.GetDefaultPlatformTextureSettings();
            settings.format = TextureImporterFormat.R8;
            importer.SetPlatformTextureSettings(settings);
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(Path);
        }

        [MenuItem("FireDemo/Graphics/Rebake Smoke Noise")]
        static void Rebake()
        {
            var texture = LoadOrBake(force: true);
            var material = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/VFX/FireSmokePuff.mat");
            if (material != null)
            {
                material.SetTexture("_Noise", texture);
                EditorUtility.SetDirty(material);
                AssetDatabase.SaveAssets();
            }
            Debug.Log("[Fire] Smoke noise baked");
        }

        // Value noise з періодом решітки: клітинка (i mod period) — тож текстура тайлиться без шва.
        static float Noise(Vector2 p, int period)
        {
            int ix = Mathf.FloorToInt(p.x), iy = Mathf.FloorToInt(p.y);
            float fx = p.x - ix, fy = p.y - iy;
            float ux = fx * fx * (3f - 2f * fx), uy = fy * fy * (3f - 2f * fy);
            float a = Hash(ix, iy, period), b = Hash(ix + 1, iy, period);
            float c = Hash(ix, iy + 1, period), d = Hash(ix + 1, iy + 1, period);
            return Mathf.Lerp(Mathf.Lerp(a, b, ux), Mathf.Lerp(c, d, ux), uy);
        }

        static float Hash(int x, int y, int period)
        {
            x = ((x % period) + period) % period;
            y = ((y % period) + period) % period;
            uint h = (uint)(x * 374761393 + y * 668265263);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
        }
    }
}
