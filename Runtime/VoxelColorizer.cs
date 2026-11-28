using System.Collections.Generic;
using UnityEngine;
using static Wyrflek.VoxelizerScript;

namespace Wyrflek
{
    public sealed class VoxelColors
    {
        public readonly List<Color32> Palette;
        public readonly Dictionary<Vector3Int, int> Indices;

        public VoxelColors(List<Color32> palette, Dictionary<Vector3Int, int> indices)
        {
            Palette = palette;
            Indices = indices;
        }
    }

    public static class VoxelColorizer
    {
        private static readonly Vector3Int[] Directions =
        {
            Vector3Int.left, Vector3Int.right, Vector3Int.down, Vector3Int.up, Vector3Int.back, Vector3Int.forward,
        };

        public static VoxelColors Colorize(VoxelGrid grid, Mesh mesh, Material[] materials, IList<Color32> palette)
        {
            var vertices = mesh.vertices;
            var uvs = mesh.uv;
            bool hasUv = uvs != null && uvs.Length == vertices.Length;

            var triangles = new List<int>();
            var triangleSubmesh = new List<int>();
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                var subTris = mesh.GetTriangles(sub);
                triangles.AddRange(subTris);
                for (int i = 0; i < subTris.Length / 3; i++)
                    triangleSubmesh.Add(sub);
            }

            var textures = new Texture2D[mesh.subMeshCount];
            var tints = new Color[mesh.subMeshCount];
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                var mat = materials != null && materials.Length > 0 ? materials[Mathf.Min(sub, materials.Length - 1)] : null;
                tints[sub] = GetTint(mat);
                textures[sub] = hasUv && mat != null && mat.mainTexture != null ? MakeReadableCopy(mat.mainTexture) : null;
            }

            var buckets = BuildTriangleBuckets(vertices, triangles, grid.Anchor, grid.VoxelSize);
            var occupied = grid.Voxels as HashSet<Vector3Int> ?? new HashSet<Vector3Int>(grid.Voxels);

            var sampled = new Dictionary<Vector3Int, Color32>();
            foreach (var cell in occupied)
            {
                var openDir = Vector3.zero;
                bool isSurface = false;
                foreach (var d in Directions)
                {
                    if (occupied.Contains(cell + d)) continue;
                    openDir += d;
                    isSurface = true;
                }
                if (!isSurface)
                    continue;

                var center = grid.Anchor + ((Vector3)cell + Vector3.one * 0.5f) * grid.VoxelSize;
                if (!buckets.TryGetValue(cell, out var candidates))
                    candidates = null;

                if (!FindClosest(center, openDir, vertices, triangles, candidates, out int tri, out Vector3 bary))
                    continue;

                int sub = triangleSubmesh[tri];
                Color color = tints[sub];
                if (textures[sub] != null)
                {
                    int i0 = triangles[tri * 3], i1 = triangles[tri * 3 + 1], i2 = triangles[tri * 3 + 2];
                    var uv = uvs[i0] * bary.x + uvs[i1] * bary.y + uvs[i2] * bary.z;
                    color *= textures[sub].GetPixelBilinear(uv.x, uv.y);
                }
                color.a = 1f;
                sampled[cell] = color;
            }

            foreach (var tex in textures)
                if (tex != null) Object.DestroyImmediate(tex);

            var indices = new Dictionary<Vector3Int, int>(sampled.Count);
            List<Color32> resultPalette;
            if (palette != null && palette.Count > 0)
            {
                resultPalette = new List<Color32>(palette);
                var paletteLab = new Vector3[resultPalette.Count];
                for (int i = 0; i < paletteLab.Length; i++)
                    paletteLab[i] = ToOkLab(resultPalette[i]);

                var cache = new Dictionary<Color32, int>(new Color32Comparer());
                foreach (var kv in sampled)
                {
                    if (!cache.TryGetValue(kv.Value, out int index))
                    {
                        index = Nearest(ToOkLab(kv.Value), paletteLab);
                        cache[kv.Value] = index;
                    }
                    indices[kv.Key] = index;
                }
            }
            else
            {
                resultPalette = new List<Color32>();
                var lookup = new Dictionary<Color32, int>(new Color32Comparer());
                foreach (var kv in sampled)
                {
                    if (!lookup.TryGetValue(kv.Value, out int index))
                    {
                        index = resultPalette.Count;
                        resultPalette.Add(kv.Value);
                        lookup[kv.Value] = index;
                    }
                    indices[kv.Key] = index;
                }
            }

            return new VoxelColors(resultPalette, indices);
        }

        public static List<Color32> PaletteFromTexture(Texture texture)
        {
            var readable = MakeReadableCopy(texture);
            var result = new List<Color32>();
            var seen = new HashSet<Color32>(new Color32Comparer());
            foreach (var c in readable.GetPixels32())
            {
                if (c.a == 0) continue;
                var opaque = new Color32(c.r, c.g, c.b, 255);
                if (seen.Add(opaque)) result.Add(opaque);
            }
            Object.DestroyImmediate(readable);
            return result;
        }

        public static bool HasColorSource(Material[] materials)
        {
            return materials != null && materials.Length > 0 && System.Array.Exists(materials, m => m != null);
        }

        private static Color GetTint(Material mat)
        {
            if (mat == null) return Color.white;
            if (mat.HasProperty("_BaseColor")) return mat.GetColor("_BaseColor");
            if (mat.HasProperty("_Color")) return mat.color;
            return Color.white;
        }

        private static Texture2D MakeReadableCopy(Texture source)
        {
            var rt = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var previous = RenderTexture.active;
            Graphics.Blit(source, rt);
            RenderTexture.active = rt;
            var copy = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false, false)
            {
                wrapMode = source.wrapMode,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave,
            };
            copy.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
            copy.Apply();
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(rt);
            return copy;
        }

        private static Dictionary<Vector3Int, List<int>> BuildTriangleBuckets(Vector3[] vertices, List<int> triangles, Vector3 anchor, float s)
        {
            var buckets = new Dictionary<Vector3Int, List<int>>();
            for (int t = 0; t < triangles.Count / 3; t++)
            {
                var a = vertices[triangles[t * 3]];
                var b = vertices[triangles[t * 3 + 1]];
                var c = vertices[triangles[t * 3 + 2]];
                var lo = Vector3Int.FloorToInt((Vector3.Min(a, Vector3.Min(b, c)) - anchor) / s) - Vector3Int.one;
                var hi = Vector3Int.FloorToInt((Vector3.Max(a, Vector3.Max(b, c)) - anchor) / s) + Vector3Int.one;
                for (int x = lo.x; x <= hi.x; x++)
                for (int y = lo.y; y <= hi.y; y++)
                for (int z = lo.z; z <= hi.z; z++)
                {
                    var key = new Vector3Int(x, y, z);
                    if (!buckets.TryGetValue(key, out var list))
                        buckets[key] = list = new List<int>();
                    list.Add(t);
                }
            }
            return buckets;
        }

        private static bool FindClosest(Vector3 p, Vector3 openDir, Vector3[] vertices, List<int> triangles, List<int> candidates,
            out int bestTri, out Vector3 bestBary)
        {
            bestTri = -1;
            bestBary = default;
            float bestDist = float.MaxValue;
            bool bestFacing = false;

            int count = candidates?.Count ?? triangles.Count / 3;
            for (int i = 0; i < count; i++)
            {
                int t = candidates != null ? candidates[i] : i;
                var a = vertices[triangles[t * 3]];
                var b = vertices[triangles[t * 3 + 1]];
                var c = vertices[triangles[t * 3 + 2]];

                bool facing = Vector3.Dot(Vector3.Cross(b - a, c - a), openDir) > 0f;
                if (bestFacing && !facing)
                    continue;

                var q = ClosestPointOnTriangle(p, a, b, c, out var bary);
                float dist = (q - p).sqrMagnitude;
                if ((facing && !bestFacing) || dist < bestDist)
                {
                    bestDist = dist;
                    bestTri = t;
                    bestBary = bary;
                    bestFacing = facing;
                }
            }
            return bestTri >= 0;
        }

        private static Vector3 ClosestPointOnTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c, out Vector3 bary)
        {
            var ab = b - a;
            var ac = c - a;
            var ap = p - a;
            float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
            if (d1 <= 0f && d2 <= 0f) { bary = new Vector3(1, 0, 0); return a; }

            var bp = p - b;
            float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
            if (d3 >= 0f && d4 <= d3) { bary = new Vector3(0, 1, 0); return b; }

            float vc = d1 * d4 - d3 * d2;
            if (vc <= 0f && d1 >= 0f && d3 <= 0f)
            {
                float v = d1 / (d1 - d3);
                bary = new Vector3(1 - v, v, 0);
                return a + v * ab;
            }

            var cp = p - c;
            float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
            if (d6 >= 0f && d5 <= d6) { bary = new Vector3(0, 0, 1); return c; }

            float vb = d5 * d2 - d1 * d6;
            if (vb <= 0f && d2 >= 0f && d6 <= 0f)
            {
                float w = d2 / (d2 - d6);
                bary = new Vector3(1 - w, 0, w);
                return a + w * ac;
            }

            float va = d3 * d6 - d5 * d4;
            if (va <= 0f && (d4 - d3) >= 0f && (d5 - d6) >= 0f)
            {
                float w = (d4 - d3) / ((d4 - d3) + (d5 - d6));
                bary = new Vector3(0, 1 - w, w);
                return b + w * (c - b);
            }

            float denom = 1f / (va + vb + vc);
            float vv = vb * denom, ww = vc * denom;
            bary = new Vector3(1 - vv - ww, vv, ww);
            return a + ab * vv + ac * ww;
        }

        private static int Nearest(Vector3 lab, Vector3[] paletteLab)
        {
            int best = 0;
            float bestDist = float.MaxValue;
            for (int i = 0; i < paletteLab.Length; i++)
            {
                float d = (paletteLab[i] - lab).sqrMagnitude;
                if (d < bestDist) { bestDist = d; best = i; }
            }
            return best;
        }

        private static Vector3 ToOkLab(Color32 c32)
        {
            var c = ((Color)c32).linear;
            float l = 0.4122214708f * c.r + 0.5363325363f * c.g + 0.0514459929f * c.b;
            float m = 0.2119034982f * c.r + 0.6806995451f * c.g + 0.1073969566f * c.b;
            float s = 0.0883024619f * c.r + 0.2817188376f * c.g + 0.6299787005f * c.b;
            l = Mathf.Pow(l, 1f / 3f);
            m = Mathf.Pow(m, 1f / 3f);
            s = Mathf.Pow(s, 1f / 3f);
            return new Vector3(
                0.2104542553f * l + 0.7936177850f * m - 0.0040720468f * s,
                1.9779984951f * l - 2.4285922050f * m + 0.4505937099f * s,
                0.0259040371f * l + 0.7827717662f * m - 0.8086757660f * s);
        }

        private sealed class Color32Comparer : IEqualityComparer<Color32>
        {
            public bool Equals(Color32 x, Color32 y) => x.r == y.r && x.g == y.g && x.b == y.b && x.a == y.a;
            public int GetHashCode(Color32 c) => (c.r << 24) | (c.g << 16) | (c.b << 8) | c.a;
        }
    }
}
