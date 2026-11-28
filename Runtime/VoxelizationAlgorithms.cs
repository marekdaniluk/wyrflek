using System.Collections.Generic;
using UnityEngine;
using static Wyrflek.VoxelizerScript;

namespace Wyrflek
{
    public interface IVoxelizationAlgorithm
    {
        string Name { get; }
        VoxelGrid Voxelize(Vector3[] vertices, int[] triangles, Bounds bounds, float voxelSize);
    }

    public sealed class ScanlineAlgorithm : IVoxelizationAlgorithm
    {
        public string Name => "Scanline (cell center inside)";

        public VoxelGrid Voxelize(Vector3[] vertices, int[] triangles, Bounds bounds, float voxelSize)
        {
            var counts = new Vector3Int(
                Mathf.CeilToInt(bounds.size.x / voxelSize),
                Mathf.CeilToInt(bounds.size.y / voxelSize),
                Mathf.CeilToInt(bounds.size.z / voxelSize));
            var occupied = new HashSet<Vector3Int>();
            ScanlineVoxelizer.Voxelize(vertices, triangles, bounds.min, counts, voxelSize, occupied);
            return new VoxelGrid(voxelSize, bounds.min, occupied);
        }
    }

    public sealed class TriangleAlgorithm : IVoxelizationAlgorithm
    {
        public string Name => "Triangle-AABB (surface)";

        public VoxelGrid Voxelize(Vector3[] vertices, int[] triangles, Bounds bounds, float voxelSize)
        {
            return TriangleVoxelizer.Voxelize(vertices, triangles, bounds.min, voxelSize);
        }
    }
}
