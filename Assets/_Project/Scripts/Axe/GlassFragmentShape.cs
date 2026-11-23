using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Axe
{
    /// <summary>
    /// Великий мережевий шматок скла (<c>GlassFragment</c>) — трикутна пластина замість куба. Форму (одну з кількох)
    /// кожна машина вибирає сама за <see cref="NetworkObject.NetworkObjectId"/> — однакова всюди, нічого не синхронізує.
    /// Розмір і товщина — як і були, масштабом об'єкта (DebrisSystem). Колайдер — опуклий по тій самій формі.
    /// </summary>
    public sealed class GlassFragmentShape : NetworkBehaviour
    {
        // Трикутники в квадраті −0.5..0.5 (масштаб об'єкта = розмір шматка): різні гострі кути.
        static readonly Vector2[][] Shapes =
        {
            new[] { new Vector2(-0.5f, -0.5f), new Vector2(0.5f, -0.4f), new Vector2(-0.1f, 0.5f) },
            new[] { new Vector2(-0.5f, -0.3f), new Vector2(0.5f, -0.5f), new Vector2(0.3f, 0.5f) },
            new[] { new Vector2(-0.5f, 0.5f), new Vector2(-0.3f, -0.5f), new Vector2(0.5f, 0.1f) },
            new[] { new Vector2(-0.4f, -0.5f), new Vector2(0.5f, 0.05f), new Vector2(-0.5f, 0.4f) },
            new[] { new Vector2(-0.5f, -0.5f), new Vector2(0.45f, -0.5f), new Vector2(0.05f, 0.5f) },
            new[] { new Vector2(-0.5f, -0.05f), new Vector2(0.5f, -0.5f), new Vector2(0.2f, 0.5f) },
        };

        static Mesh[] _meshes;

        public override void OnNetworkSpawn()
        {
            var mesh = MeshFor(NetworkObjectId);
            var filter = GetComponentInChildren<MeshFilter>();
            if (filter != null) filter.sharedMesh = mesh;

            // Коробка → опуклий колайдер по трикутнику (меш у тих самих локальних осях, що й колишній куб).
            if (TryGetComponent<BoxCollider>(out var box)) box.enabled = false;
            if (!TryGetComponent<MeshCollider>(out var collider)) collider = gameObject.AddComponent<MeshCollider>();
            collider.convex = true;
            collider.sharedMesh = mesh;
        }

        static Mesh MeshFor(ulong id)
        {
            _meshes ??= BuildMeshes();
            return _meshes[(int)(id % (ulong)_meshes.Length)];
        }

        static Mesh[] BuildMeshes()
        {
            var meshes = new Mesh[Shapes.Length];
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var triangles = new List<int>();
            for (int i = 0; i < Shapes.Length; i++)
            {
                var poly = (Vector2[])Shapes[i].Clone();
                // Extrude чекає обхід проти годинникової стрілки.
                if (FractureMath.Area(poly) < 0f) System.Array.Reverse(poly);
                var offset = FractureMath.Extrude(poly, 1f, vertices, normals, triangles);
                // Extrude центрує меш у центроїді — повертаємо в осі куба, щоб шматок лишався на місці.
                for (int v = 0; v < vertices.Count; v++) vertices[v] += (Vector3)offset;
                var mesh = new Mesh { name = $"GlassFragment_{i}", hideFlags = HideFlags.DontSave };
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateBounds();
                meshes[i] = mesh;
            }
            return meshes;
        }
    }
}
