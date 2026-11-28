using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wyrflek
{
    public static class VoxelMeshExporter
    {
        private static readonly Color32 DefaultColor = new Color32(200, 200, 200, 255);

        public static void Export(VoxelizerScript.VoxelGrid grid, VoxelColors colors, string defaultName)
        {
            string path = EditorUtility.SaveFilePanelInProject("Export voxel mesh", defaultName, "prefab",
                "Wybierz folder i nazwę dla wyeksportowanego modelu.");
            if (string.IsNullOrEmpty(path))
                return;

            string dir = Path.GetDirectoryName(path).Replace('\\', '/');
            string name = Path.GetFileNameWithoutExtension(path);

            var palette = colors != null ? new List<Color32>(colors.Palette) : new List<Color32>();
            int defaultIndex = palette.Count;
            palette.Add(DefaultColor);

            int texSize = Mathf.CeilToInt(Mathf.Sqrt(palette.Count));
            var texture = SavePaletteTexture(palette, texSize, $"{dir}/{name}_palette.png");
            var mesh = BuildMesh(grid, colors, defaultIndex, texSize);
            mesh.name = name;
            int vertexCount = mesh.vertexCount;
            SaveOrReplace(mesh, $"{dir}/{name}.asset");

            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var material = new Material(shader) { name = name };
            if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", texture);
            if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", texture);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0f);
            if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", 0f);
            SaveOrReplace(material, $"{dir}/{name}.mat");

            var go = new GameObject(name);
            go.AddComponent<MeshFilter>().sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>($"{dir}/{name}.asset");
            go.AddComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>($"{dir}/{name}.mat");
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);

            AssetDatabase.SaveAssets();
            EditorGUIUtility.PingObject(prefab);
            Debug.Log($"Voxel mesh exported to {path} ({vertexCount} vertices, {palette.Count} palette colors).");
        }

        private static Mesh BuildMesh(VoxelizerScript.VoxelGrid grid, VoxelColors colors, int defaultIndex, int texSize)
        {
            var occupied = grid.Voxels as HashSet<Vector3Int> ?? new HashSet<Vector3Int>(grid.Voxels);
            float s = grid.VoxelSize;
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var indices = new List<int>();

            foreach (var v in occupied)
            {
                int paletteIndex = defaultIndex;
                if (colors != null && colors.Indices.TryGetValue(v, out int ci))
                    paletteIndex = ci;
                var uv = new Vector2((paletteIndex % texSize + 0.5f) / texSize, (paletteIndex / texSize + 0.5f) / texSize);

                var min = grid.Anchor + (Vector3)v * s;
                for (int f = 0; f < 6; f++)
                {
                    if (occupied.Contains(v + FaceDirections[f]))
                        continue;

                    int baseIndex = vertices.Count;
                    for (int k = 0; k < 4; k++)
                    {
                        int corner = FaceCorners[f * 4 + k];
                        vertices.Add(min + new Vector3(corner & 1, (corner >> 1) & 1, (corner >> 2) & 1) * s);
                        normals.Add(FaceDirections[f]);
                        uvs.Add(uv);
                    }
                    indices.Add(baseIndex); indices.Add(baseIndex + 1); indices.Add(baseIndex + 2);
                    indices.Add(baseIndex); indices.Add(baseIndex + 2); indices.Add(baseIndex + 3);
                }
            }

            var mesh = new Mesh { indexFormat = vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return mesh;
        }

        private static Texture2D SavePaletteTexture(List<Color32> palette, int size, string assetPath)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color32[size * size];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = i < palette.Count ? palette[i] : new Color32(0, 0, 0, 255);
            tex.SetPixels32(pixels);
            tex.Apply();
            File.WriteAllBytes(assetPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(assetPath);
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = true;
            importer.filterMode = FilterMode.Point;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.mipmapEnabled = false;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static void SaveOrReplace(Object asset, string assetPath)
        {
            var existing = AssetDatabase.LoadAssetAtPath(assetPath, asset.GetType());
            if (existing != null)
            {
                EditorUtility.CopySerialized(asset, existing);
                EditorUtility.SetDirty(existing);
                Object.DestroyImmediate(asset);
            }
            else
            {
                AssetDatabase.CreateAsset(asset, assetPath);
            }
        }

        private static readonly Vector3Int[] FaceDirections =
        {
            Vector3Int.back, Vector3Int.forward,
            Vector3Int.left, Vector3Int.right,
            Vector3Int.down, Vector3Int.up,
        };

        private static readonly int[] FaceCorners =
        {
            0, 2, 3, 1,
            4, 5, 7, 6,
            0, 4, 6, 2,
            1, 3, 7, 5,
            0, 1, 5, 4,
            2, 6, 7, 3,
        };
    }
}
