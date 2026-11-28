using System.Collections.Generic;
using UnityEngine;
using static Wyrflek.VoxelizerScript;

namespace Wyrflek
{
    public class TriangleVoxelizer : MonoBehaviour
    {
        public MeshFilter meshFilter;
        public float voxelSize = 0.1f;
        public bool drawWireframe = true;

        private VoxelGrid voxelGrid = new VoxelGrid(0, Vector3.zero, new HashSet<Vector3Int>());

        public void Start()
        {
            VoxelizeMesh();
        }

        [ContextMenu("Generate Voxel Grid (Triangles)")]
        public void VoxelizeMesh()
        {
            var mesh = meshFilter.sharedMesh;
            voxelGrid = Voxelize(mesh.vertices, mesh.triangles, mesh.bounds.min, voxelSize);
            Debug.Log(voxelGrid.Voxels.Count + " voxels generated (triangles).");
        }

        [ContextMenu("Clear Voxel Grid")]
        public void ClearVoxelizeData()
        {
            voxelGrid = new VoxelGrid(0, Vector3.zero, new HashSet<Vector3Int>());
        }

        public static VoxelGrid Voxelize(Vector3[] vertices, int[] triangles, Vector3 anchor, float voxelSize)
        {
            var occupied = new HashSet<Vector3Int>();

            float eps = voxelSize * 1e-4f;
            var halfSize = Vector3.one * (voxelSize - eps) * 0.5f;

            for (int t = 0; t < triangles.Length; t += 3)
            {
                var a = vertices[triangles[t]];
                var b = vertices[triangles[t + 1]];
                var c = vertices[triangles[t + 2]];

                var min = Vector3.Min(a, Vector3.Min(b, c));
                var max = Vector3.Max(a, Vector3.Max(b, c));
                var lo = CellIndex(min, anchor, voxelSize);
                var hi = CellIndex(max, anchor, voxelSize);

                for (int x = lo.x; x <= hi.x; x++)
                for (int y = lo.y; y <= hi.y; y++)
                for (int z = lo.z; z <= hi.z; z++)
                {
                    var cell = new Vector3Int(x, y, z);
                    if (occupied.Contains(cell))
                        continue;

                    var cellMin = anchor + (Vector3)cell * voxelSize;
                    var center = cellMin + Vector3.one * (eps + (voxelSize - eps) * 0.5f);
                    if (TriangleIntersectsBox(a, b, c, center, halfSize))
                        occupied.Add(cell);
                }
            }

            return new VoxelGrid(voxelSize, anchor, occupied);
        }

        private static Vector3Int CellIndex(Vector3 p, Vector3 anchor, float s)
        {
            return new Vector3Int(
                Mathf.CeilToInt((p.x - anchor.x) / s) - 1,
                Mathf.CeilToInt((p.y - anchor.y) / s) - 1,
                Mathf.CeilToInt((p.z - anchor.z) / s) - 1);
        }

        private static bool TriangleIntersectsBox(Vector3 a, Vector3 b, Vector3 c, Vector3 center, Vector3 h)
        {
            var v0 = a - center;
            var v1 = b - center;
            var v2 = c - center;

            var e0 = v1 - v0;
            var e1 = v2 - v1;
            var e2 = v0 - v2;

            if (Separated(Vector3.Cross(Vector3.right, e0), v0, v1, v2, h)) return false;
            if (Separated(Vector3.Cross(Vector3.right, e1), v0, v1, v2, h)) return false;
            if (Separated(Vector3.Cross(Vector3.right, e2), v0, v1, v2, h)) return false;
            if (Separated(Vector3.Cross(Vector3.up, e0), v0, v1, v2, h)) return false;
            if (Separated(Vector3.Cross(Vector3.up, e1), v0, v1, v2, h)) return false;
            if (Separated(Vector3.Cross(Vector3.up, e2), v0, v1, v2, h)) return false;
            if (Separated(Vector3.Cross(Vector3.forward, e0), v0, v1, v2, h)) return false;
            if (Separated(Vector3.Cross(Vector3.forward, e1), v0, v1, v2, h)) return false;
            if (Separated(Vector3.Cross(Vector3.forward, e2), v0, v1, v2, h)) return false;

            if (Separated(Vector3.right, v0, v1, v2, h)) return false;
            if (Separated(Vector3.up, v0, v1, v2, h)) return false;
            if (Separated(Vector3.forward, v0, v1, v2, h)) return false;

            if (Separated(Vector3.Cross(e0, e1), v0, v1, v2, h)) return false;

            return true;
        }

        private static bool Separated(Vector3 axis, Vector3 v0, Vector3 v1, Vector3 v2, Vector3 h)
        {
            if (axis.sqrMagnitude < 1e-12f)
                return false;

            float p0 = Vector3.Dot(v0, axis);
            float p1 = Vector3.Dot(v1, axis);
            float p2 = Vector3.Dot(v2, axis);
            float r = h.x * Mathf.Abs(axis.x) + h.y * Mathf.Abs(axis.y) + h.z * Mathf.Abs(axis.z);

            float min = Mathf.Min(p0, Mathf.Min(p1, p2));
            float max = Mathf.Max(p0, Mathf.Max(p1, p2));
            return min > r || max < -r;
        }

        private void OnDrawGizmos()
        {
            if (meshFilter != null) Gizmos.matrix = meshFilter.transform.localToWorldMatrix;
            var size = Vector3.one * voxelGrid.VoxelSize;
            foreach (var voxel in voxelGrid.Voxels)
            {
                var center = voxelGrid.Anchor + (Vector3)voxel * voxelGrid.VoxelSize + size / 2;
                if (drawWireframe)
                    Gizmos.DrawWireCube(center, size);
                else
                    Gizmos.DrawCube(center, size);
            }
        }
    }
}
