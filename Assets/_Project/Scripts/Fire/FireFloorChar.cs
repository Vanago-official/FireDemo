using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FireDemo.Fire
{
    /// <summary>
    /// Слід вогню на підлозі (локально): один меш на всю територію, квад з випадковим поворотом на клітинку.
    /// Колір вершини несе обвуглення, жар і вологість клітинки; рвані плями й тріщини малює шейдер
    /// <c>FireDemo/FireFloorChar</c>. У трикутниках — лише клітинки, де щось є, тож порожня підлога нічого не коштує.
    /// </summary>
    public sealed class FireFloorChar : MonoBehaviour
    {
        [SerializeField] FireSystem _fire;
        [SerializeField] FireVfxConfig _config;
        [SerializeField] Material _material;

        Mesh _mesh;
        Color32[] _colors;
        byte[] _shown;           // закодований вигляд клітинки, щоб оновлювати лише змінене
        readonly List<int> _triangles = new();
        float _timer;
        bool _built;

        void Start()
        {
            if (_fire == null || _material == null) return;
            var go = new GameObject("FloorChar");
            go.transform.SetParent(transform, false);
            go.transform.position = Vector3.zero;
            var filter = go.AddComponent<MeshFilter>();
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            _mesh = new Mesh { name = "FireFloorChar" };
            _mesh.MarkDynamic();
            filter.sharedMesh = _mesh;
        }

        void Build()
        {
            int n = _fire.CellCount;
            float half = _fire.Config.CellSize * _config.FloorDecalScale * 0.5f;
            var vertices = new Vector3[n * 4];
            var uvs = new Vector2[n * 4];
            _colors = new Color32[n * 4];
            _shown = new byte[n];
            var random = new System.Random(12345);
            for (int i = 0; i < n; i++)
            {
                // Трохи над підлогою, з випадковим поворотом і розміром.
                var center = _fire.NodePosition(i) + Vector3.up * (0.012f - FireCellLayout.CellLift + (i % 7) * 0.0006f);
                float angle = (float)random.NextDouble() * Mathf.PI * 2f;
                float scale = half * (0.85f + (float)random.NextDouble() * 0.3f);
                var ax = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * scale;
                var az = new Vector3(-ax.z, 0f, ax.x);
                vertices[i * 4 + 0] = center - ax - az;
                vertices[i * 4 + 1] = center - ax + az;
                vertices[i * 4 + 2] = center + ax + az;
                vertices[i * 4 + 3] = center + ax - az;
                uvs[i * 4 + 0] = new Vector2(0f, 0f);
                uvs[i * 4 + 1] = new Vector2(0f, 1f);
                uvs[i * 4 + 2] = new Vector2(1f, 1f);
                uvs[i * 4 + 3] = new Vector2(1f, 0f);
                byte seed = (byte)random.Next(256);
                for (int k = 0; k < 4; k++) _colors[i * 4 + k] = new Color32(0, 0, 0, seed);
            }
            _mesh.indexFormat = n * 4 > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            _mesh.vertices = vertices;
            _mesh.uv = uvs;
            _mesh.colors32 = _colors;
            _mesh.RecalculateBounds();
            _built = true;
        }

        void Update()
        {
            if (_mesh == null || _fire == null || !_fire.IsSpawned) return;
            if (!_built)
            {
                if (_fire.CellCount == 0) return;
                Build();
            }
            _timer -= Time.deltaTime;
            if (_timer > 0f) return;
            _timer = _config.FloorRefreshInterval;

            bool colorsChanged = false, setChanged = false;
            for (int i = 0; i < _fire.CellCount; i++)
            {
                var view = _fire.GetNodeView(i);
                byte charLevel = (byte)Mathf.RoundToInt(view.Char * 255f);
                byte glow = view.State == FireNodeState.Burning ? (byte)Mathf.RoundToInt(Mathf.Lerp(0.4f, 1f, view.Intensity) * 255f) : (byte)0;
                byte wet = view.Wet ? (byte)255 : (byte)0;
                // Вигоріле — повністю чорне, навіть якщо паливо вийшло не до кінця округлене.
                if (view.State == FireNodeState.BurntOut) charLevel = 255;
                // Код для порівняння: 4 біти обвуглення, 3 біти жару, 1 біт вологи.
                byte code = (byte)((charLevel >> 4) | ((glow >> 5) << 4) | (wet != 0 ? 0x80 : 0));
                if (code == _shown[i]) continue;
                setChanged |= (code == 0) != (_shown[i] == 0);
                _shown[i] = code;
                for (int k = 0; k < 4; k++)
                {
                    var c = _colors[i * 4 + k];
                    _colors[i * 4 + k] = new Color32(charLevel, glow, wet, c.a);
                }
                colorsChanged = true;
            }
            if (colorsChanged) _mesh.colors32 = _colors;
            if (setChanged)
            {
                _triangles.Clear();
                for (int i = 0; i < _shown.Length; i++)
                {
                    if (_shown[i] == 0) continue;
                    int v = i * 4;
                    _triangles.Add(v); _triangles.Add(v + 1); _triangles.Add(v + 2);
                    _triangles.Add(v); _triangles.Add(v + 2); _triangles.Add(v + 3);
                }
                _mesh.SetTriangles(_triangles, 0, calculateBounds: false);
            }
        }
    }
}
