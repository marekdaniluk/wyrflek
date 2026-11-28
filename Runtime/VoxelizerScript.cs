using System.Collections.Generic;
using UnityEngine;

namespace Wyrflek
{
    public class VoxelizerScript : MonoBehaviour
    {
        public interface IVoxelOccupancyTest
        {
            bool IsOccupied(Vector3 voxelCenter);
        }

        public sealed class InsideMeshTest : IVoxelOccupancyTest
        {
            private readonly MeshCollider _collider;

            public InsideMeshTest(MeshCollider collider)
            {
                _collider = collider;
            }

            public bool IsOccupied(Vector3 point)
            {
                return IsInsideMesh(point);
            }

            private bool IsInsideMesh(Vector3 point)
            {
                Ray ray = new(point, Vector3.right);
                int hitCount = 0;
                while (_collider.Raycast(ray, out RaycastHit hit, 10000f))
                {
                    hitCount++;

                    ray.origin = hit.point + Vector3.right * 0.0001f;
                }
                return (hitCount & 1) == 1;
            }
        }

        public readonly struct VoxelGrid
        {
            public readonly float VoxelSize;
            public readonly Vector3 Anchor;
            public readonly IReadOnlyCollection<Vector3Int> Voxels;

            public VoxelGrid(float voxelSize, Vector3 anchor, HashSet<Vector3Int> voxels)
            {
                VoxelSize = voxelSize;
                Anchor = anchor;
                Voxels = voxels;
            }
        }

        public MeshFilter meshFilter;
        public float voxelSize = 0.1f;
        private VoxelGrid voxelGrid = new VoxelGrid(0, Vector3.zero, new HashSet<Vector3Int>());

        public void Start()
        {
            VoxelizeMesh();
        }

        private void OnDrawGizmos()
        {
            foreach (var voxel in voxelGrid.Voxels)
            {
                var position = voxelGrid.Anchor + new Vector3(voxel.x, voxel.y, voxel.z) * voxelGrid.VoxelSize;
                Gizmos.DrawWireCube(position + Vector3.one * voxelGrid.VoxelSize / 2, Vector3.one * voxelGrid.VoxelSize);
            }
        }

        [ContextMenu("Generate Voxel Grid")]
        public void VoxelizeMesh()
        {
            var bounds = meshFilter.sharedMesh.bounds;
            voxelGrid = Voxelize(bounds, voxelSize, bounds.min, new InsideMeshTest(meshFilter.GetComponent<MeshCollider>()));
            Debug.Log(voxelGrid.Voxels.Count + " voxels generated.");
            if (voxelGrid.Voxels?.Count > 0)
            {
                Debug.Log("First voxel: " + voxelGrid.Voxels.GetEnumerator().Current);
            }
        }

        [ContextMenu("Clear Voxel Grid")]
        public void ClearVoxelizeData()
        {
            voxelGrid = new VoxelGrid(0, Vector3.zero, new HashSet<Vector3Int>());
        }

        public static VoxelGrid Voxelize(Bounds bounds, float voxelSize, Vector3 anchor, IVoxelOccupancyTest occupancyTest)
        {
            var occupied = new HashSet<Vector3Int>();
            var xCount = Mathf.CeilToInt(bounds.size.x / voxelSize);
            var yCount = Mathf.CeilToInt(bounds.size.y / voxelSize);
            var zCount = Mathf.CeilToInt(bounds.size.z / voxelSize);
            for (int x = 0; x < xCount; x++)
            {
                for (int y = 0; y < yCount; y++)
                {
                    for (int z = 0; z < zCount; z++)
                    {
                        Vector3 center = anchor + new Vector3((x + 0.5f) * voxelSize, (y + 0.5f) * voxelSize, (z + 0.5f) * voxelSize);
                        if (occupancyTest.IsOccupied(center))
                        {
                            occupied.Add(new Vector3Int(x, y, z));
                        }
                    }
                }
            }
            return new VoxelGrid(voxelSize, anchor, occupied);
        }
    }
}
