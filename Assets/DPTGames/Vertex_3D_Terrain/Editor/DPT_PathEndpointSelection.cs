using System.Collections.Generic;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    internal static class DPT_PathEndpointSelection
    {
        internal static DPT_MeshQueryCache.Data LocalGeometry(Mesh mesh)
        {
            return mesh == null || mesh.vertexCount == 0 || mesh.subMeshCount == 0
                ? null
                : DPT_MeshQueryCache.Get(mesh) ?? new DPT_MeshQueryCache.Data(mesh.vertices, mesh.GetTriangles(0));
        }

        internal static DPT_MeshQueryCache.Data WorldGeometry(Mesh mesh, Matrix4x4 matrix)
        {
            if (mesh == null || mesh.vertexCount == 0 || mesh.subMeshCount == 0)
            {
                return null;
            }

            DPT_MeshQueryCache.Data cached = DPT_MeshQueryCache.GetWorld(mesh, matrix);
            if (cached != null)
            {
                return cached;
            }

            DPT_MeshQueryCache.Data local = LocalGeometry(mesh); var world = new Vector3[local.vertices.Length];
            for (int i = 0; i < world.Length; i++)
            {
                world[i] = matrix.MultiplyPoint3x4(local.vertices[i]);
            }

            return new DPT_MeshQueryCache.Data(world, local.triangles);
        }

        internal static List<int> FaceCornerIdentities(DPT_MeshQueryCache.Data data, List<int> faces)
        {
            if (data == null || faces == null || faces.Count == 0)
            {
                return null;
            }

            Bounds bounds = default;
            bool initialized = false;
            foreach (int face in faces)
            {
                if (face < 0 || face >= data.triangles.Length / 3)
                {
                    return null;
                }

                for (int c = 0; c < 3; c++)
                {
                    int vertex = data.triangles[(face * 3) + c];
                    if (vertex < 0 || vertex >= data.vertices.Length)
                    {
                        return null;
                    }

                    if (!initialized) { bounds = new Bounds(data.vertices[vertex], Vector3.zero); initialized = true; }
                    else
                    {
                        bounds.Encapsulate(data.vertices[vertex]);
                    }
                }
            }
            bounds.Expand(.0004f);
            List<int> candidates = data.Query(bounds);
            var firstCorner = new Dictionary<Vector3Int, int>();
            int count = candidates != null ? candidates.Count : data.triangles.Length / 3;
            for (int i = 0; i < count; i++)
            {
                int offset = candidates != null ? candidates[i] : i * 3;
                for (int c = 0; c < 3; c++)
                {
                    Vector3Int key = PositionKey(data.vertices[data.triangles[offset + c]]);
                    int corner = offset + c;
                    if (!firstCorner.TryGetValue(key, out int first) || corner < first)
                    {
                        firstCorner[key] = corner;
                    }
                }
            }
            var identities = new List<int>(faces.Count * 3);
            foreach (int face in faces)
            {
                for (int c = 0; c < 3; c++)
                {
                    identities.Add(firstCorner[PositionKey(data.vertices[data.triangles[(face * 3) + c]])]);
                }
            }

            return identities;
        }

        internal static List<int> BrushFaces(GameObject tile, Mesh mesh, Vector3 point, Vector3 normal,
            float radius, bool square, int hitFace)
        {
            var result = new List<int>();
            if (tile == null || mesh == null || radius <= 0f || float.IsNaN(radius) || float.IsInfinity(radius))
            {
                return result;
            }

            DPT_MeshQueryCache.Data data = WorldGeometry(mesh, tile.transform.localToWorldMatrix);
            if (data == null || hitFace < 0 || hitFace >= data.triangles.Length / 3)
            {
                return result;
            }

            normal = normal.sqrMagnitude > 1e-10f ? normal.normalized : Vector3.up;
            Vector3 tangent = Vector3.Cross(normal, Vector3.up);
            if (tangent.sqrMagnitude < .001f)
            {
                tangent = Vector3.Cross(normal, Vector3.forward);
            }

            tangent.Normalize();
            Vector3 bitangent = Vector3.Cross(normal, tangent);
            float reach = square ? radius * 1.5f : radius;
            List<int> candidates = data.Query(new Bounds(point, Vector3.one * (reach * 2f)));
            var inside = new HashSet<int>();
            int count = candidates != null ? candidates.Count : data.triangles.Length / 3;
            for (int i = 0; i < count; i++)
            {
                int t = candidates != null ? candidates[i] : i * 3;
                Vector3 a = data.vertices[data.triangles[t]], b = data.vertices[data.triangles[t + 1]], c = data.vertices[data.triangles[t + 2]];
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), normal) <= 0f)
                {
                    continue;
                }

                Vector3 offset = ((a + b + c) / 3f) - point;
                if (Mathf.Abs(Vector3.Dot(offset, normal)) > radius * .5f)
                {
                    continue;
                }

                float x = Vector3.Dot(offset, tangent), y = Vector3.Dot(offset, bitangent);
                if (square ? Mathf.Abs(x) <= radius && Mathf.Abs(y) <= radius : (x * x) + (y * y) <= radius * radius)
                {
                    _ = inside.Add(t / 3);
                }
            }
            _ = inside.Add(hitFace);
            var edges = new Dictionary<(Vector3Int, Vector3Int), List<int>>();
            var faceEdges = new Dictionary<int, (Vector3Int, Vector3Int)[]>();
            foreach (int face in inside)
            {
                var keys = new (Vector3Int, Vector3Int)[3];
                for (int c = 0; c < 3; c++)
                {
                    Vector3Int a = PositionKey(data.vertices[data.triangles[(face * 3) + c]]);
                    Vector3Int b = PositionKey(data.vertices[data.triangles[(face * 3) + ((c + 1) % 3)]]);
                    if (Compare(a, b) > 0)
                    {
                        (b, a) = (a, b);
                    }
                    keys[c] = (a, b);
                    if (!edges.TryGetValue(keys[c], out List<int> owners))
                    {
                        edges[keys[c]] = owners = new List<int>(2);
                    }

                    owners.Add(face);
                }
                faceEdges[face] = keys;
            }
            var queue = new Queue<int>(); var visited = new HashSet<int> { hitFace }; queue.Enqueue(hitFace);
            while (queue.Count > 0)
            {
                int face = queue.Dequeue(); result.Add(face);
                foreach ((Vector3Int, Vector3Int) edge in faceEdges[face])
                {
                    foreach (int neighbour in edges[edge])
                    {
                        if (visited.Add(neighbour))
                        {
                            queue.Enqueue(neighbour);
                        }
                    }
                }
            }
            result.Sort(); return result;
        }

        private static Vector3Int PositionKey(Vector3 p)
        {
            return new(Mathf.RoundToInt(p.x * 10000f), Mathf.RoundToInt(p.y * 10000f), Mathf.RoundToInt(p.z * 10000f));
        }

        private static int Compare(Vector3Int a, Vector3Int b)
        {
            return a.x != b.x ? a.x.CompareTo(b.x) : a.y != b.y ? a.y.CompareTo(b.y) : a.z.CompareTo(b.z);
        }

        internal sealed class Preview
        {
            private SplineNode saved;
            private Mesh mesh;
            private Matrix4x4 matrix;
            private long revision = -1;
            private Vector3[] points = System.Array.Empty<Vector3>();
            private bool validated, valid;
            private ulong validatedTiles;
            private string failure;
            internal int builds, validations;

            private bool Matches(SplineNode node, Mesh current, Matrix4x4 transform)
            {
                if (saved == null || mesh != current || revision != DPT_MeshQueryCache.Revision || matrix != transform ||
                    saved.hasPinnedFace != node.hasPinnedFace || saved.pinnedFaceTile != node.pinnedFaceTile || saved.pinnedFaceTriangle != node.pinnedFaceTriangle)
                {
                    return false;
                }

                if (saved.pinnedFaceIndexCount != node.pinnedFaceIndexCount)
                {
                    return false;
                }

                int identityCount = node.pinnedFaceVertexIndices != null ? node.pinnedFaceVertexIndices.Count : 0;
                if (saved.pinnedFaceVertexIndices.Count != identityCount)
                {
                    return false;
                }

                for (int i = 0; i < identityCount; i++)
                {
                    if (saved.pinnedFaceVertexIndices[i] != node.pinnedFaceVertexIndices[i])
                    {
                        return false;
                    }
                }

                int faces = node.pinnedFaceTriangles != null ? node.pinnedFaceTriangles.Count : 0;
                int corners = node.pinnedFaceCorners != null ? node.pinnedFaceCorners.Count : 0;
                if (saved.pinnedFaceTriangles.Count != faces || saved.pinnedFaceCorners.Count != corners)
                {
                    return false;
                }

                for (int i = 0; i < faces; i++)
                {
                    if (saved.pinnedFaceTriangles[i] != node.pinnedFaceTriangles[i])
                    {
                        return false;
                    }
                }

                for (int i = 0; i < corners; i++)
                {
                    if (!saved.pinnedFaceCorners[i].Equals(node.pinnedFaceCorners[i]))
                    {
                        return false;
                    }
                }

                return true;
            }

            private void Update(SplineNode node)
            {
                Mesh current = node.pinnedFaceTile != null && node.pinnedFaceTile.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;
                Matrix4x4 transform = node.pinnedFaceTile != null ? node.pinnedFaceTile.transform.localToWorldMatrix : Matrix4x4.identity;
                if (Matches(node, current, transform))
                {
                    return;
                }

                var vertices = new List<Vector3>();
                if (node.hasPinnedFace && current != null)
                {
                    DPT_MeshQueryCache.Data data = LocalGeometry(current);
                    if (data != null)
                    {
                        foreach (int face in node.GetPinnedFaceTriangles())
                        {
                            if (face < 0 || face >= data.triangles.Length / 3)
                            {
                                continue;
                            }

                            Vector3 a = transform.MultiplyPoint3x4(data.vertices[data.triangles[face * 3]]);
                            Vector3 b = transform.MultiplyPoint3x4(data.vertices[data.triangles[(face * 3) + 1]]);
                            Vector3 c = transform.MultiplyPoint3x4(data.vertices[data.triangles[(face * 3) + 2]]);
                            Vector3 offset = Vector3.Cross(b - a, c - a).normalized * .002f;
                            vertices.Add(a + offset); vertices.Add(b + offset); vertices.Add(c + offset);
                        }
                    }
                }
                points = vertices.ToArray(); saved = node.CopyForPath();
                saved.pinnedFaceTriangles = node.pinnedFaceTriangles != null ? new List<int>(node.pinnedFaceTriangles) : new();
                mesh = current; matrix = transform; revision = DPT_MeshQueryCache.Revision;
                validated = false; builds++;
            }

            internal bool Validate(SplineNode node, List<DPT_GroundBrushUtility.TerrainTileContext> tiles, out string problem)
            {
                Update(node);
                ulong tilesKey = 14695981039346656037UL;
                foreach (DPT_GroundBrushUtility.TerrainTileContext tile in tiles)
                {
                    DPT_PathPreviewCache.Add(ref tilesKey, tile.gameObject != null ? tile.gameObject.GetHashCode() : 0);
                    DPT_PathPreviewCache.Add(ref tilesKey, tile.mesh != null ? tile.mesh.GetHashCode() : 0);
                }
                if (!validated || validatedTiles != tilesKey)
                {
                    valid = DPT_SurfaceTunnelUtility.TryGetSelectedFacePatch(node, tiles, out _, out failure);
                    saved = node.CopyForPath();
                    saved.pinnedFaceTriangles = node.pinnedFaceTriangles != null ? new List<int>(node.pinnedFaceTriangles) : new();
                    validated = true; validatedTiles = tilesKey; validations++;
                }
                problem = failure; return valid;
            }

            internal void Draw(SplineNode node, Color color)
            {
                Update(node);
                if (points.Length == 0)
                {
                    return;
                }

                DPT_FaceMaskTool.ApplyMaskWireMaterial();
                GL.PushMatrix();
                try
                {
                    GL.Begin(GL.TRIANGLES); GL.Color(new Color(color.r, color.g, color.b, .22f));
                    foreach (Vector3 point in points)
                    {
                        GL.Vertex(point);
                    }

                    GL.End();
                    GL.Begin(GL.LINES); GL.Color(color);
                    for (int i = 0; i < points.Length; i += 3)
                    {
                        for (int c = 0; c < 3; c++)
                        { GL.Vertex(points[i + c]); GL.Vertex(points[i + ((c + 1) % 3)]); }
                    }

                    GL.End();
                }
                finally { GL.PopMatrix(); }
            }

            internal void Clear() { saved = null; mesh = null; points = System.Array.Empty<Vector3>(); validated = false; }
        }
    }
}
