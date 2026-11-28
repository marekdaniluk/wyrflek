using System.Collections.Generic;
using UnityEngine;
using static Wyrflek.VoxelizerScript;

namespace Wyrflek
{
    public class ScanlineVoxelizer : MonoBehaviour
    {
        public MeshFilter[] meshFilters;
        public float voxelSize = 0.1f;
        public bool drawWireframe = true;

        private VoxelGrid voxelGrid = new VoxelGrid(0, Vector3.zero, new HashSet<Vector3Int>());

        public void Start()
        {
            VoxelizeMesh();
        }

        [ContextMenu("Generate Voxel Grid (Scanline)")]
        public void VoxelizeMesh()
        {
            var meshes = new List<(Vector3[] vertices, int[] triangles)>();
            var worldToGrid = transform.worldToLocalMatrix;
            Bounds bounds = default;
            bool hasBounds = false;

            foreach (var mf in meshFilters)
            {
                if (mf == null || mf.sharedMesh == null) continue;
                var mesh = mf.sharedMesh;
                var toGrid = worldToGrid * mf.transform.localToWorldMatrix;

                var src = mesh.vertices;
                var vertices = new Vector3[src.Length];
                for (int i = 0; i < src.Length; i++)
                {
                    vertices[i] = toGrid.MultiplyPoint3x4(src[i]);
                    if (!hasBounds) { bounds = new Bounds(vertices[i], Vector3.zero); hasBounds = true; }
                    else bounds.Encapsulate(vertices[i]);
                }
                meshes.Add((vertices, mesh.triangles));
            }

            if (!hasBounds)
            {
                ClearVoxelizeData();
                Debug.LogWarning("No meshes to voxelize.");
                return;
            }

            var anchor = bounds.min;
            var counts = new Vector3Int(
                Mathf.CeilToInt(bounds.size.x / voxelSize),
                Mathf.CeilToInt(bounds.size.y / voxelSize),
                Mathf.CeilToInt(bounds.size.z / voxelSize));

            var occupied = new HashSet<Vector3Int>();
            foreach (var (vertices, triangles) in meshes)
                Voxelize(vertices, triangles, anchor, counts, voxelSize, occupied);

            voxelGrid = new VoxelGrid(voxelSize, anchor, occupied);
            Debug.Log($"{occupied.Count} voxels generated (scanline, {meshes.Count} meshes).");
        }

        [ContextMenu("Clear Voxel Grid")]
        public void ClearVoxelizeData()
        {
            voxelGrid = new VoxelGrid(0, Vector3.zero, new HashSet<Vector3Int>());
        }

        public static void Voxelize(Vector3[] vertices, int[] triangles, Vector3 anchor, Vector3Int counts, float voxelSize, HashSet<Vector3Int> occupied)
        {
            const float jitter = 1e-5f;
            var hits = new List<float>();
            for (var y = 0; y < counts.y; y++)
            {
                for (var z = 0; z < counts.z; z++)
                {
                    var py = anchor.y + (y + 0.5f) * voxelSize + jitter;
                    var pz = anchor.z + (z + 0.5f) * voxelSize + jitter * 0.7f;
                    hits.Clear();
                    for (var t = 0; t < triangles.Length; t += 3)
                    {
                        if (IntersectX(vertices[triangles[t]], vertices[triangles[t + 1]], vertices[triangles[t + 2]], py, pz, out float hitX))
                        {
                            hits.Add(hitX);
                        }
                    }
                    if (hits.Count < 2)
                    {
                        continue;
                    }
                    hits.Sort();
                    for (var i = 0; i + 1 < hits.Count; i += 2)
                    {
                        var xStart = Mathf.Max(0, Mathf.CeilToInt((hits[i] - anchor.x) / voxelSize - 0.5f));
                        var xEnd = Mathf.Min(counts.x - 1, Mathf.FloorToInt((hits[i + 1] - anchor.x) / voxelSize - 0.5f));
                        for (int x = xStart; x <= xEnd; x++)
                        {
                            occupied.Add(new Vector3Int(x, y, z));
                        }
                    }
                }
            }
        }

        private static bool IntersectX(Vector3 a, Vector3 b, Vector3 c, float py, float pz, out float hitX)
        {
            hitX = 0f;
            var det = (b.y - a.y) * (c.z - a.z) - (c.y - a.y) * (b.z - a.z);
            if (Mathf.Abs(det) < 1e-12f)
            {
                return false;
            }
            var u = ((py - a.y) * (c.z - a.z) - (c.y - a.y) * (pz - a.z)) / det;
            var v = ((b.y - a.y) * (pz - a.z) - (py - a.y) * (b.z - a.z)) / det;
            if (u < 0f || v < 0f || u + v > 1f)
            {
                return false;
            }
            hitX = a.x + u * (b.x - a.x) + v * (c.x - a.x);
            return true;
        }

        private void OnDrawGizmos()
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            foreach (var voxel in voxelGrid.Voxels)
            {
                var position = voxelGrid.Anchor + (Vector3)voxel * voxelGrid.VoxelSize;
                if (drawWireframe)
                    Gizmos.DrawWireCube(position + Vector3.one * voxelGrid.VoxelSize / 2, Vector3.one * voxelGrid.VoxelSize);
                else
                    Gizmos.DrawCube(position + Vector3.one * voxelGrid.VoxelSize / 2, Vector3.one * voxelGrid.VoxelSize);
            }
        }
    }
}
