using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Wyrflek
{
    public class VoxelizerWindow : EditorWindow
    {
        private Object source;
        private float voxelSize = 0.1f;
        private int algorithmIndex;
        private Texture2D paletteTexture;
        private bool showMesh = true;
        private bool showVoxels = true;

        private IVoxelizationAlgorithm[] algorithms;
        private string[] algorithmNames;

        private Mesh mesh;
        private Material[] materials;
        private VoxelizerScript.VoxelGrid grid;
        private bool hasGrid;
        private VoxelColors colors;
        private string status;
        private Vector2 paletteScroll;

        private PreviewRenderUtility preview;
        private Material meshMaterial;
        private Material voxelMaterial;
        private Mesh cubeMesh;
        private Vector2 orbit = new Vector2(30f, 20f);
        private float zoom = 1f;

        private static readonly Color DefaultVoxelColor = new Color(0.35f, 0.8f, 0.45f);
        private static readonly Vector3 LightDir = new Vector3(0.4f, 1f, 0.3f).normalized;

        [MenuItem("Tools/Wyrflek")]
        public static void Open()
        {
            GetWindow<VoxelizerWindow>("Wyrflek");
        }

        private void OnEnable()
        {
            algorithms = TypeCache.GetTypesDerivedFrom<IVoxelizationAlgorithm>()
                .Where(t => !t.IsAbstract && !t.IsInterface && t.GetConstructor(Type.EmptyTypes) != null)
                .OrderBy(t => t.Name)
                .Select(t => (IVoxelizationAlgorithm)Activator.CreateInstance(t))
                .ToArray();
            algorithmNames = algorithms.Select(a => a.Name).ToArray();
            algorithmIndex = Mathf.Clamp(algorithmIndex, 0, Mathf.Max(0, algorithms.Length - 1));

            preview = new PreviewRenderUtility();
            preview.camera.fieldOfView = 30f;
            preview.camera.clearFlags = CameraClearFlags.SolidColor;
            preview.camera.backgroundColor = new Color(0.18f, 0.18f, 0.18f);
            preview.lights[0].intensity = 1.2f;
            preview.lights[0].transform.rotation = Quaternion.Euler(40f, 40f, 0f);
            preview.lights[1].intensity = 0.6f;

            var litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            meshMaterial = new Material(litShader) { hideFlags = HideFlags.HideAndDontSave, color = new Color(0.75f, 0.75f, 0.75f) };

            voxelMaterial = new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.HideAndDontSave };
            voxelMaterial.SetInt("_ZWrite", 1);
            voxelMaterial.SetInt("_Cull", (int)CullMode.Back);
            voxelMaterial.SetInt("_ZTest", (int)CompareFunction.LessEqual);

            cubeMesh = new Mesh { hideFlags = HideFlags.HideAndDontSave, indexFormat = IndexFormat.UInt32 };
        }

        private void OnDisable()
        {
            preview?.Cleanup();
            DestroyImmediate(meshMaterial);
            DestroyImmediate(voxelMaterial);
            DestroyImmediate(cubeMesh);
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Voxelization", EditorStyles.boldLabel);
            source = EditorGUILayout.ObjectField("Model", source, typeof(Object), false);
            voxelSize = Mathf.Max(0.001f, EditorGUILayout.FloatField("Voxel Size", voxelSize));
            if (algorithms.Length > 0)
                algorithmIndex = EditorGUILayout.Popup("Algorithm", algorithmIndex, algorithmNames);
            else
                EditorGUILayout.HelpBox("Brak klas implementujących IVoxelizationAlgorithm.", MessageType.Error);

            (mesh, materials) = ResolveModel(source);

            using (new EditorGUI.DisabledScope(mesh == null || algorithms.Length == 0))
            {
                if (GUILayout.Button("Voxelize"))
                    Voxelize();
            }

            if (source != null && mesh == null)
                EditorGUILayout.HelpBox("Model nie zawiera mesha (MeshFilter / SkinnedMeshRenderer).", MessageType.Warning);

            DrawColoringSection();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Export", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(!hasGrid))
            {
                if (GUILayout.Button(colors != null ? "Export..." : "Export... (bez kolorów)"))
                    VoxelMeshExporter.Export(grid, colors, source != null ? source.name + "_voxels" : "voxels");
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Preview", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            showMesh = EditorGUILayout.Toggle("Show Mesh", showMesh);
            showVoxels = EditorGUILayout.Toggle("Show Voxels", showVoxels);
            EditorGUI.EndChangeCheck();

            if (!string.IsNullOrEmpty(status))
                EditorGUILayout.LabelField(status);

            var rect = GUILayoutUtility.GetRect(100f, 100f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            HandlePreviewInput(rect);
            if (Event.current.type == EventType.Repaint)
                DrawPreview(rect);
        }

        private void DrawColoringSection()
        {
            if (mesh == null || !VoxelColorizer.HasColorSource(materials))
                return;

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Coloring", EditorStyles.boldLabel);
            paletteTexture = (Texture2D)EditorGUILayout.ObjectField("Palette (optional)", paletteTexture, typeof(Texture2D), false);
            EditorGUILayout.LabelField(paletteTexture != null
                ? "Kolory modelu zostaną zmapowane do palety (OKLab)."
                : "Brak palety: zostanie utworzona z wykrytych kolorów.", EditorStyles.miniLabel);

            using (new EditorGUI.DisabledScope(!hasGrid))
            {
                if (GUILayout.Button("Colorize"))
                    Colorize();
            }

            if (colors != null)
                DrawPalette(colors.Palette);
        }

        private void DrawPalette(List<Color32> palette)
        {
            EditorGUILayout.LabelField($"Palette: {palette.Count} colors");
            const float swatch = 14f;
            int perRow = Mathf.Max(1, (int)((position.width - 30f) / swatch));
            int rows = (palette.Count + perRow - 1) / perRow;
            paletteScroll = EditorGUILayout.BeginScrollView(paletteScroll, GUILayout.Height(Mathf.Min(rows, 6) * swatch + 6f));
            var area = GUILayoutUtility.GetRect(perRow * swatch, rows * swatch);
            for (int i = 0; i < palette.Count; i++)
            {
                var r = new Rect(area.x + (i % perRow) * swatch, area.y + (i / perRow) * swatch, swatch - 1f, swatch - 1f);
                EditorGUI.DrawRect(r, palette[i]);
            }
            EditorGUILayout.EndScrollView();
        }

        private static (Mesh, Material[]) ResolveModel(Object obj)
        {
            switch (obj)
            {
                case Mesh m:
                    return (m, null);
                case GameObject go:
                    var mf = go.GetComponentInChildren<MeshFilter>(true);
                    if (mf != null && mf.sharedMesh != null)
                    {
                        var renderer = mf.GetComponent<Renderer>();
                        return (mf.sharedMesh, renderer != null ? renderer.sharedMaterials : null);
                    }
                    var smr = go.GetComponentInChildren<SkinnedMeshRenderer>(true);
                    return smr != null ? (smr.sharedMesh, smr.sharedMaterials) : (null, null);
                default:
                    return (null, null);
            }
        }

        private void Voxelize()
        {
            var algorithm = algorithms[algorithmIndex];
            var sw = Stopwatch.StartNew();
            grid = algorithm.Voxelize(mesh.vertices, mesh.triangles, mesh.bounds, voxelSize);
            status = $"{grid.Voxels.Count} voxels, {sw.ElapsedMilliseconds} ms ({algorithm.Name})";
            hasGrid = true;
            colors = null;

            RebuildCubeMesh();
            Repaint();
        }

        private void Colorize()
        {
            var sw = Stopwatch.StartNew();
            var palette = paletteTexture != null ? VoxelColorizer.PaletteFromTexture(paletteTexture) : null;
            colors = VoxelColorizer.Colorize(grid, mesh, materials, palette);
            status = $"{grid.Voxels.Count} voxels, {colors.Indices.Count} colored, {colors.Palette.Count} palette colors, {sw.ElapsedMilliseconds} ms";

            RebuildCubeMesh();
            Repaint();
        }

        private void RebuildCubeMesh()
        {
            cubeMesh.Clear();
            if (!hasGrid || grid.Voxels.Count == 0)
                return;

            var occupied = grid.Voxels as HashSet<Vector3Int> ?? new HashSet<Vector3Int>(grid.Voxels);
            float s = grid.VoxelSize;
            var vertices = new List<Vector3>();
            var vertexColors = new List<Color>();
            var indices = new List<int>();

            foreach (var v in occupied)
            {
                Color baseColor = DefaultVoxelColor;
                if (colors != null && colors.Indices.TryGetValue(v, out int index))
                    baseColor = colors.Palette[index];

                var min = grid.Anchor + (Vector3)v * s;
                for (int f = 0; f < 6; f++)
                {
                    if (occupied.Contains(v + FaceDirections[f]))
                        continue;

                    float light = 0.35f + 0.65f * Mathf.Max(0f, Vector3.Dot(FaceDirections[f], LightDir));
                    var shaded = baseColor * light;
                    shaded.a = 1f;

                    int baseIndex = vertices.Count;
                    for (int k = 0; k < 4; k++)
                    {
                        int corner = FaceCorners[f * 4 + k];
                        vertices.Add(min + new Vector3(corner & 1, (corner >> 1) & 1, (corner >> 2) & 1) * s);
                        vertexColors.Add(shaded);
                    }
                    indices.Add(baseIndex); indices.Add(baseIndex + 1); indices.Add(baseIndex + 2);
                    indices.Add(baseIndex); indices.Add(baseIndex + 2); indices.Add(baseIndex + 3);
                }
            }

            cubeMesh.SetVertices(vertices);
            cubeMesh.SetColors(vertexColors);
            cubeMesh.SetTriangles(indices, 0);
            cubeMesh.RecalculateBounds();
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

        private void HandlePreviewInput(Rect rect)
        {
            var e = Event.current;
            if (!rect.Contains(e.mousePosition))
                return;

            if (e.type == EventType.MouseDrag && e.button == 0)
            {
                orbit.x += e.delta.x * 0.5f;
                orbit.y = Mathf.Clamp(orbit.y + e.delta.y * 0.5f, -89f, 89f);
                e.Use();
                Repaint();
            }
            else if (e.type == EventType.ScrollWheel)
            {
                zoom = Mathf.Clamp(zoom * (1f + e.delta.y * 0.05f), 0.1f, 10f);
                e.Use();
                Repaint();
            }
        }

        private void DrawPreview(Rect rect)
        {
            if (mesh == null)
            {
                EditorGUI.DrawRect(rect, new Color(0.18f, 0.18f, 0.18f));
                GUI.Label(rect, "Podepnij model", EditorStyles.centeredGreyMiniLabel);
                return;
            }

            var bounds = mesh.bounds;
            float distance = Mathf.Max(bounds.extents.magnitude, 0.01f) * 4f * zoom;
            var rotation = Quaternion.Euler(orbit.y, orbit.x, 0f);
            var cam = preview.camera;
            cam.transform.SetPositionAndRotation(bounds.center - rotation * Vector3.forward * distance, rotation);
            cam.nearClipPlane = distance * 0.01f;
            cam.farClipPlane = distance * 10f;

            preview.BeginPreview(rect, GUIStyle.none);
            if (showMesh)
            {
                for (int i = 0; i < mesh.subMeshCount; i++)
                {
                    var mat = materials != null && materials.Length > 0 && materials[Mathf.Min(i, materials.Length - 1)] != null
                        ? materials[Mathf.Min(i, materials.Length - 1)]
                        : meshMaterial;
                    preview.DrawMesh(mesh, Matrix4x4.identity, mat, i);
                }
            }
            if (hasGrid && showVoxels && cubeMesh.vertexCount > 0)
                preview.DrawMesh(cubeMesh, Matrix4x4.identity, voxelMaterial, 0);
            cam.Render();
            GUI.DrawTexture(rect, preview.EndPreview(), ScaleMode.StretchToFill, false);
        }
    }
}
