using System.Collections.Generic;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    public static class DPT_ArchFootprintTopology
    {
        public const float Tolerance = 0.0001f;
        public sealed class Context
        {
            public List<int> triangleOwners = new();
            public Dictionary<Vector3Int, Vector3> movedVertices = new();
        }

        public static Vector3Int PositionKey(Vector3 p)
        {
            return new(
            Mathf.RoundToInt(p.x / Tolerance), Mathf.RoundToInt(p.y / Tolerance), Mathf.RoundToInt(p.z / Tolerance));
        }

        private sealed class Face
        {
            public int a, b, c, owner;
            public int va, vb, vc;
            public bool rebuilt;
            public bool Contains(int v)
            {
                return a == v || b == v || c == v;
            }
        }

        private static (int, int) Edge(int a, int b)
        {
            return a < b ? (a, b) : (b, a);
        }

        private static float Area(Vector3 a, Vector3 b, Vector3 c)
        {
            return ((b.z - a.z) * (c.x - a.x)) - ((b.x - a.x) * (c.z - a.z));
        }

        public static bool Attach(
            List<Vector3> vertices, List<Color32> colors, List<Vector2> uv0,
            List<Vector4> uv2, List<Vector4> uv3, Matrix4x4 localToWorld, Matrix4x4 worldToLocal,
            List<int> triangles, Vector3[][] feet, Context context,
            out List<int> groundTriangles, out List<int>[][] baseSides, out string reason, bool allowBorderVertexMoves = true)
        {
            groundTriangles = null;
            baseSides = null;
            reason = "The arch feet could not be fitted to this surface.";
            List<Vector3> points = new();
            Dictionary<Vector3Int, int> groups = new();
            List<int> vertexGroups = new();
            Dictionary<(int, int), int> attributes = new();
            List<Face> faces = new();
            Dictionary<Vector3Int, Vector3> moves = new();
            for (int i = 0; i < vertices.Count; i++)
            {
                Vector3 p = localToWorld.MultiplyPoint3x4(vertices[i]);
                Vector3Int key = PositionKey(p);
                if (!groups.TryGetValue(key, out int group))
                {
                    group = points.Count; groups.Add(key, group); points.Add(p);
                }
                vertexGroups.Add(group);
            }
            for (int i = 0; i < triangles.Count; i += 3)
            {
                int va = triangles[i], vb = triangles[i + 1], vc = triangles[i + 2];
                int owner = context != null && i / 3 < context.triangleOwners.Count ? context.triangleOwners[i / 3] : 0;
                Face f = new() { a = vertexGroups[va], b = vertexGroups[vb], c = vertexGroups[vc], va = va, vb = vb, vc = vc, owner = owner };
                faces.Add(f);
                _ = attributes.TryAdd((f.a, owner), va); _ = attributes.TryAdd((f.b, owner), vb); _ = attributes.TryAdd((f.c, owner), vc);
            }

            Dictionary<(int, int), List<Face>> Edges()
            {
                Dictionary<(int, int), List<Face>> edges = new();
                void Add(int a, int b, Face f)
                {
                    (int, int) key = Edge(a, b);
                    if (!edges.TryGetValue(key, out List<Face> adjacent))
                    {
                        edges[key] = adjacent = new();
                    }

                    adjacent.Add(f);
                }
                foreach (Face f in faces) { Add(f.a, f.b, f); Add(f.b, f.c, f); Add(f.c, f.a, f); }
                return edges;
            }
            Dictionary<(int, int), List<Face>> originalEdges = Edges();
            HashSet<Face> surfaceFaces = new();
            foreach (Vector3[] foot in feet)
            {
                if (foot == null || foot.Length == 0) { continue; }
                float minX = foot[0].x, maxX = minX, minZ = foot[0].z, maxZ = minZ;
                foreach (Vector3 p in foot)
                { minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x); minZ = Mathf.Min(minZ, p.z); maxZ = Mathf.Max(maxZ, p.z); }
                bool TouchesFoot(Face f) =>
                    Mathf.Max(points[f.a].x, Mathf.Max(points[f.b].x, points[f.c].x)) >= minX - Tolerance &&
                    Mathf.Min(points[f.a].x, Mathf.Min(points[f.b].x, points[f.c].x)) <= maxX + Tolerance &&
                    Mathf.Max(points[f.a].z, Mathf.Max(points[f.b].z, points[f.c].z)) >= minZ - Tolerance &&
                    Mathf.Min(points[f.a].z, Mathf.Min(points[f.b].z, points[f.c].z)) <= maxZ + Tolerance;
                var localSurface = new HashSet<Face>();
                var surfaceQueue = new Queue<Face>();
                foreach (Vector3 p in foot)
                {
                    Face nearest = null;
                    float distance = float.MaxValue;
                    foreach (Face f in faces)
                    {
                        float area = Area(points[f.a], points[f.b], points[f.c]);
                        if (area <= 1e-8f) { continue; }
                        Vector3 w = new Vector3(Area(p, points[f.b], points[f.c]),
                            Area(points[f.a], p, points[f.c]), Area(points[f.a], points[f.b], p)) / area;
                        if (w.x < -0.00001f || w.y < -0.00001f || w.z < -0.00001f) { continue; }
                        float error = Mathf.Abs(w.x * points[f.a].y + w.y * points[f.b].y + w.z * points[f.c].y - p.y);
                        if (error < distance) { nearest = f; distance = error; }
                    }
                    if (nearest != null && localSurface.Add(nearest)) { surfaceQueue.Enqueue(nearest); }
                }
                while (surfaceQueue.Count > 0)
                {
                    Face f = surfaceQueue.Dequeue();
                    foreach ((int, int) edge in new[] { Edge(f.a, f.b), Edge(f.b, f.c), Edge(f.c, f.a) })
                    {
                        foreach (Face next in originalEdges[edge])
                            if (TouchesFoot(next) && Area(points[next.a], points[next.b], points[next.c]) > 1e-8f && localSurface.Add(next))
                                surfaceQueue.Enqueue(next);
                    }
                }
                surfaceFaces.UnionWith(localSurface);
                foreach (Face f in localSurface)
                    foreach ((int, int) edge in new[] { Edge(f.a, f.b), Edge(f.b, f.c), Edge(f.c, f.a) })
                        foreach (Face next in originalEdges[edge])
                            if (Area(points[next.a], points[next.b], points[next.c]) > 1e-8f) surfaceFaces.Add(next);
            }
            List<Face> untouchedFaces = faces.FindAll(f => !surfaceFaces.Contains(f));
            faces.RemoveAll(f => !surfaceFaces.Contains(f));
            if (faces.Count == 0)
            {
                reason = "The footprint does not lie on a surface facing the extrusion direction. Try Align to Surface.";
                return false;
            }
            HashSet<(int, int)> borders = new();
            HashSet<int> borderVertices = new();
            foreach (KeyValuePair<(int, int), List<Face>> pair in Edges())
            {
                if (pair.Value.Count != 2 || pair.Value[0].owner != pair.Value[1].owner)
                {
                    _ = borders.Add(pair.Key); _ = borderVertices.Add(pair.Key.Item1); _ = borderVertices.Add(pair.Key.Item2);
                }
            }
            HashSet<int> assigned = new();
            HashSet<(int, int)> constraints = new(borders);

            Face NewFace(int a, int b, int c, int owner)
            {
                if (Area(points[a], points[b], points[c]) < 0f)
                {
                    (b, c) = (c, b);
                }

                return new Face
                {
                    a = a,
                    b = b,
                    c = c,
                    owner = owner,
                    rebuilt = true,
                    va = attributes[(a, owner)],
                    vb = attributes[(b, owner)],
                    vc = attributes[(c, owner)]
                };
            }
            int Interpolate(Face f, Vector3 weights, Vector3 position)
            {
                Dictionary<byte, float> weightsByID = new();
                void Accumulate(int v, float amount)
                {
                    void Add(byte id, float weight)
                    {
                        _ = weightsByID.TryGetValue(id, out float old);
                        weightsByID[id] = old + (amount * Mathf.Max(0f, weight));
                    }
                    Add(colors[v].r, uv2[v].x); Add(colors[v].g, uv2[v].w); Add(colors[v].b, 1f - uv2[v].x - uv2[v].w);
                }
                Accumulate(f.va, weights.x); Accumulate(f.vb, weights.y); Accumulate(f.vc, weights.z);
                List<byte> ids = new(weightsByID.Keys);
                ids.Sort((a, b) => { int result = weightsByID[b].CompareTo(weightsByID[a]); return result != 0 ? result : a.CompareTo(b); });
                byte r = ids[0], g = ids.Count > 1 ? ids[1] : r, bID = ids.Count > 2 ? ids[2] : r;
                float w0 = weightsByID[r], w1 = ids.Count > 1 ? weightsByID[g] : 0f, w2 = ids.Count > 2 ? weightsByID[bID] : 0f;
                float sum = Mathf.Max(0.000001f, w0 + w1 + w2);
                int index = vertices.Count;
                vertices.Add(worldToLocal.MultiplyPoint3x4(position));
                colors.Add(new Color32(r, g, bID, (byte)Mathf.RoundToInt((colors[f.va].a * weights.x) + (colors[f.vb].a * weights.y) + (colors[f.vc].a * weights.z))));
                uv0.Add((uv0[f.va] * weights.x) + (uv0[f.vb] * weights.y) + (uv0[f.vc] * weights.z));
                Vector4 uv = (uv2[f.va] * weights.x) + (uv2[f.vb] * weights.y) + (uv2[f.vc] * weights.z);
                uv.x = w0 / sum; uv.w = w1 / sum; uv2.Add(uv);
                uv3.Add((uv3[f.va] * weights.x) + (uv3[f.vb] * weights.y) + (uv3[f.vc] * weights.z));
                return index;
            }

            Vector3 Barycentric(Face f, Vector3 p)
            {
                float area = Area(points[f.a], points[f.b], points[f.c]);
                return new Vector3(Area(p, points[f.b], points[f.c]), Area(points[f.a], p, points[f.c]), Area(points[f.a], points[f.b], p)) / area;
            }

            bool CanSnap(int v, Vector3 destination)
            {
                foreach (Face f in AllFaces())
                {
                    if (!f.Contains(v))
                    {
                        continue;
                    }

                    Vector3 a = points[f.a], b = points[f.b], c = points[f.c];
                    Vector3 oldNormal = Vector3.Cross(b - a, c - a);
                    if (f.a == v)
                    {
                        a = destination;
                    }

                    if (f.b == v)
                    {
                        b = destination;
                    }

                    if (f.c == v)
                    {
                        c = destination;
                    }

                    Vector3 normal = Vector3.Cross(b - a, c - a);
                    if (Vector3.Dot(oldNormal, normal) <= 1e-10f ||
                        (oldNormal.y > Tolerance && normal.y <= Tolerance * Tolerance))
                    {
                        return false;
                    }
                }
                return true;
            }

            IEnumerable<Face> AllFaces()
            {
                foreach (Face f in faces) { yield return f; }
                foreach (Face f in untouchedFaces) { yield return f; }
            }

            int Corner(Vector3 destination)
            {
                HashSet<int> surface = new();

                foreach (Face f in faces)
                {
                    if (Area(
                            points[f.a],
                            points[f.b],
                            points[f.c]) >
                        Tolerance * Tolerance)
                    {
                        _ = surface.Add(f.a);
                        _ = surface.Add(f.b);
                        _ = surface.Add(f.c);
                    }
                }
                float reuseTolerance =
                    Tolerance * 4f;

                float reuseToleranceSqr =
                    reuseTolerance *
                    reuseTolerance;

                int coincident = -1;
                float coincidentDistance =
                    float.MaxValue;

                foreach (int v in surface)
                {
                    if (assigned.Contains(v))
                    {
                        continue;
                    }

                    float d =
                        (points[v] - destination)
                        .sqrMagnitude;

                    if (d <= reuseToleranceSqr &&
                        (d < coincidentDistance ||
                         (Mathf.Approximately(
                              d,
                              coincidentDistance) &&
                          v < coincident)))
                    {
                        coincident = v;
                        coincidentDistance = d;
                    }
                }

                if (coincident >= 0)
                {
                    _ = assigned.Add(coincident);
                    return coincident;
                }
                bool onBorder = false;

                foreach ((int, int) edge in borders)
                {
                    if (OnSegment(
                        destination,
                        points[edge.Item1],
                        points[edge.Item2],
                        out _))
                    {
                        onBorder = true;
                        break;
                    }
                }

                if (onBorder)
                {
                    if (!allowBorderVertexMoves) return -1;
                    HashSet<int> localBorder = new();
                    foreach (var edge in borders)
                        if (OnSegment(destination, points[edge.Item1], points[edge.Item2], out _))
                        { localBorder.Add(edge.Item1); localBorder.Add(edge.Item2); }
                    int nearestBorder = -1;
                    float nearestBorderDistance =
                        float.MaxValue;

                    foreach (int v in localBorder)
                    {
                        if (assigned.Contains(v))
                        {
                            continue;
                        }

                        float d =
                            (points[v] - destination)
                            .sqrMagnitude;

                        if (d < nearestBorderDistance ||
                            (Mathf.Approximately(
                                 d,
                                 nearestBorderDistance) &&
                             v < nearestBorder))
                        {
                            nearestBorder = v;
                            nearestBorderDistance = d;
                        }
                    }

                    if (nearestBorder < 0 ||
                        !CanSnap(
                            nearestBorder,
                            destination))
                    {
                        return -1;
                    }

                    Vector3 original =
                        points[nearestBorder];

                    if ((original - destination)
                        .sqrMagnitude >
                        1e-12f)
                    {
                        moves[
                            PositionKey(original)] =
                            destination;
                    }

                    points[nearestBorder] =
                        destination;

                    _ = assigned.Add(
                        nearestBorder);

                    return nearestBorder;
                }
                Face containing = null;
                Vector3 bary = default;

                foreach (Face f in faces)
                {
                    if (Area(
                            points[f.a],
                            points[f.b],
                            points[f.c]) <=
                        Tolerance * Tolerance)
                    {
                        continue;
                    }

                    Vector3 w =
                        Barycentric(
                            f,
                            destination);

                    if (w.x >= -0.00001f &&
                        w.y >= -0.00001f &&
                        w.z >= -0.00001f)
                    {
                        float y =
                            (points[f.a].y * w.x) +
                            (points[f.b].y * w.y) +
                            (points[f.c].y * w.z);

                        float currentError =
                            containing == null
                                ? float.MaxValue
                                : Mathf.Abs(
                                    (bary.x *
                                     points[containing.a].y) +
                                    (bary.y *
                                     points[containing.b].y) +
                                    (bary.z *
                                     points[containing.c].y) -
                                    destination.y);

                        float candidateError =
                            Mathf.Abs(
                                y -
                                destination.y);

                        if (containing == null ||
                            candidateError <
                            currentError)
                        {
                            containing = f;
                            bary = w;
                        }
                    }
                }

                if (containing == null)
                {
                    return -1;
                }

                bool onEdge =
                    Mathf.Min(
                        bary.x,
                        Mathf.Min(
                            bary.y,
                            bary.z)) <
                    0.00001f;

                (int, int) splitEdge =
                    bary.x < 0.00001f
                        ? Edge(
                            containing.b,
                            containing.c)
                        : bary.y < 0.00001f
                            ? Edge(
                                containing.a,
                                containing.c)
                            : Edge(
                                containing.a,
                                containing.b);
                if (onEdge &&
                    borders.Contains(splitEdge))
                {
                    return -1;
                }

                destination.y =
                    (points[containing.a].y *
                     bary.x) +
                    (points[containing.b].y *
                     bary.y) +
                    (points[containing.c].y *
                     bary.z);

                int vNew =
                    points.Count;

                points.Add(destination);
                _ = assigned.Add(vNew);

                List<Face> split =
                    onEdge
                        ? new List<Face>(
                            Edges()[splitEdge])
                        : new List<Face>
                        {
                            containing
                        };

                foreach (Face f in split)
                {
                    Vector3 weights =
                        Barycentric(
                            f,
                            destination);

                    int attribute =
                        Interpolate(
                            f,
                            weights,
                            destination);

                    attributes[
                        (vNew, f.owner)] =
                        attribute;

                    while (vertexGroups.Count <=
                           attribute)
                    {
                        vertexGroups.Add(vNew);
                    }

                    _ = faces.Remove(f);

                    if (onEdge)
                    {
                        int opposite =
                            f.a != splitEdge.Item1 &&
                            f.a != splitEdge.Item2
                                ? f.a
                                : f.b !=
                                      splitEdge.Item1 &&
                                  f.b !=
                                      splitEdge.Item2
                                    ? f.b
                                    : f.c;

                        faces.Add(
                            NewFace(
                                splitEdge.Item1,
                                vNew,
                                opposite,
                                f.owner));

                        faces.Add(
                            NewFace(
                                vNew,
                                splitEdge.Item2,
                                opposite,
                                f.owner));
                    }
                    else
                    {
                        faces.Add(
                            NewFace(
                                f.a,
                                f.b,
                                vNew,
                                f.owner));

                        faces.Add(
                            NewFace(
                                f.b,
                                f.c,
                                vNew,
                                f.owner));

                        faces.Add(
                            NewFace(
                                f.c,
                                f.a,
                                vNew,
                                f.owner));
                    }
                }

                return vNew;
            }

            bool Triangulate(List<int> polygon, int owner, List<Face> result)
            {
                if (polygon.Count < 3)
                {
                    return true;
                }

                polygon = new List<int>(polygon);
                float area = 0f;
                for (int i = 1; i + 1 < polygon.Count; i++)
                {
                    area += Area(points[polygon[0]], points[polygon[i]], points[polygon[i + 1]]);
                }

                if (area < 0f)
                {
                    polygon.Reverse();
                }

                while (polygon.Count > 3)
                {
                    bool found = false;
                    for (int i = 0; i < polygon.Count; i++)
                    {
                        int a = polygon[(i + polygon.Count - 1) % polygon.Count], b = polygon[i], c = polygon[(i + 1) % polygon.Count];
                        if (Area(points[a], points[b], points[c]) <= 1e-8f)
                        {
                            continue;
                        }

                        bool contains = false;
                        foreach (int v in polygon)
                        {
                            if (v == a || v == b || v == c)
                            {
                                continue;
                            }

                            if (Area(points[a], points[b], points[v]) >= -1e-8f && Area(points[b], points[c], points[v]) >= -1e-8f && Area(points[c], points[a], points[v]) >= -1e-8f)
                            { contains = true; break; }
                        }
                        if (contains)
                        {
                            continue;
                        }

                        result.Add(NewFace(a, b, c, owner)); polygon.RemoveAt(i); found = true; break;
                    }
                    if (!found)
                    {
                        return false;
                    }
                }
                if (polygon.Count == 3 && Area(points[polygon[0]], points[polygon[1]], points[polygon[2]]) > 1e-8f)
                {
                    result.Add(NewFace(polygon[0], polygon[1], polygon[2], owner));
                }

                return true;
            }

            List<int> Boundary(List<Face> region)
            {
                Dictionary<(int, int), int> counts = new();
                foreach (Face f in region)
                {
                    foreach ((int, int) e in new[] { Edge(f.a, f.b), Edge(f.b, f.c), Edge(f.c, f.a) })
                    { _ = counts.TryGetValue(e, out int n); counts[e] = n + 1; }
                }

                Dictionary<int, List<int>> adjacent = new();
                foreach (KeyValuePair<(int, int), int> pair in counts)
                {
                    if (pair.Value != 1)
                    {
                        continue;
                    }

                    int a = pair.Key.Item1, b = pair.Key.Item2;
                    if (!adjacent.ContainsKey(a))
                    {
                        adjacent[a] = new();
                    }

                    if (!adjacent.ContainsKey(b))
                    {
                        adjacent[b] = new();
                    }

                    adjacent[a].Add(b); adjacent[b].Add(a);
                }
                if (adjacent.Count == 0)
                {
                    return null;
                }

                int start = -1;
                foreach (KeyValuePair<int, List<int>> pair in adjacent)
                {
                    if (pair.Value.Count != 2)
                    {
                        return null;
                    }

                    if (start < 0)
                    {
                        start = pair.Key;
                    }
                }
                List<int> loop = new(); int previous = -1, current = start;
                do
                {
                    loop.Add(current); List<int> next = adjacent[current]; int following = next[0] != previous ? next[0] : next[1];
                    previous = current; current = following;
                    if (loop.Count > adjacent.Count)
                    {
                        return null;
                    }
                } while (current != start);
                return loop.Count == adjacent.Count ? loop : null;
            }

            void DissolveOnSide(int a, int b)
            {
                for (int v = 0; v < points.Count; v++)
                {
                    if (assigned.Contains(v) || borderVertices.Contains(v) || !OnSegment(points[v], points[a], points[b], out float t) || t <= 0f || t >= 1f)
                    {
                        continue;
                    }

                    List<Face> incident = faces.FindAll(f => f.Contains(v));
                    if (incident.Count == 0)
                    {
                        continue;
                    }

                    int owner = incident[0].owner;
                    if (incident.Exists(f => f.owner != owner || Area(points[f.a], points[f.b], points[f.c]) <= 1e-8f))
                    {
                        continue;
                    }

                    bool locked = false; foreach ((int, int) e in constraints)
                    {
                        if (e.Item1 == v || e.Item2 == v) { locked = true; break; }
                    }

                    if (locked)
                    {
                        continue;
                    }

                    List<int> loop = Boundary(incident);
                    if (loop == null || loop.Contains(v))
                    {
                        continue;
                    }

                    List<Face> replacement = new();
                    if (!Triangulate(loop, owner, replacement))
                    {
                        continue;
                    }

                    foreach (Face f in incident)
                    {
                        _ = faces.Remove(f);
                    }

                    faces.AddRange(replacement);
                }
            }

            bool Constrain(int a, int b)
            {
                Dictionary<(int, int), List<Face>> edges = Edges();
                if (edges.ContainsKey(Edge(a, b))) { _ = constraints.Add(Edge(a, b)); return true; }
                HashSet<Face> strip = new();
                foreach (KeyValuePair<(int, int), List<Face>> pair in edges)
                {
                    int c = pair.Key.Item1, d = pair.Key.Item2;
                    if (c == a || c == b || d == a || d == b)
                    {
                        continue;
                    }

                    if (!Crosses(points[a], points[b], points[c], points[d]))
                    {
                        continue;
                    }

                    if (constraints.Contains(pair.Key))
                    {
                        return false;
                    }

                    foreach (Face f in pair.Value)
                    {
                        _ = strip.Add(f);
                    }
                }
                if (strip.Count == 0)
                {
                    return false;
                }

                List<Face> region = new(strip); int owner = region[0].owner;
                if (region.Exists(f => f.owner != owner || Area(points[f.a], points[f.b], points[f.c]) <= 1e-8f))
                {
                    return false;
                }

                List<int> loop = Boundary(region);
                if (loop == null || !loop.Contains(a) || !loop.Contains(b))
                {
                    return false;
                }

                int start = loop.IndexOf(a), end = loop.IndexOf(b);
                List<int> side1 = new(), side2 = new();
                for (int i = start; ; i = (i + 1) % loop.Count)
                {
                    side1.Add(loop[i]); if (i == end)
                    {
                        break;
                    }
                }
                for (int i = end; ; i = (i + 1) % loop.Count)
                {
                    side2.Add(loop[i]); if (i == start)
                    {
                        break;
                    }
                }
                List<Face> replacement = new();
                if (!Triangulate(side1, owner, replacement) || !Triangulate(side2, owner, replacement))
                {
                    return false;
                }

                foreach (Face f in region)
                {
                    _ = faces.Remove(f);
                }

                faces.AddRange(replacement); _ = constraints.Add(Edge(a, b)); return true;
            }

            int[][] corners = new int[feet.Length][];
            for (int foot = 0; foot < feet.Length; foot++)
            {
                if (feet[foot] == null || feet[foot].Length < 3)
                {
                    reason = "An arch foot needs at least three footprint points.";
                    return false;
                }

                corners[foot] = new int[feet[foot].Length];
                for (int side = 0; side < feet[foot].Length; side++)
                {
                    int v = Corner(feet[foot][side]);
                    if (v < 0) { reason = "A foot corner needs subdivision on a tile border, or lies outside the terrain. Adjust the mask so its border corners can use distinct existing vertices."; return false; }
                    corners[foot][side] = v;
                }
            }
            List<int>[][] geometricSides = new List<int>[feet.Length][];
            for (int foot = 0; foot < feet.Length; foot++)
            {
                geometricSides[foot] = new List<int>[corners[foot].Length];
                for (int side = 0; side < corners[foot].Length; side++)
                {
                    int a = corners[foot][side], b = corners[foot][(side + 1) % corners[foot].Length];
                    DissolveOnSide(a, b);
                    HashSet<int> used = new(); foreach (Face f in faces) { _ = used.Add(f.a); _ = used.Add(f.b); _ = used.Add(f.c); }
                    List<(float t, int v)> samples = new();
                    foreach (int v in used)
                    {
                        if (OnSegment(points[v], points[a], points[b], out float t))
                        {
                            samples.Add((t, v));
                        }
                    }

                    samples.Sort((left, right) => left.t.CompareTo(right.t));
                    List<int> chain = new(); foreach ((float t, int v) in samples)
                    {
                        chain.Add(v);
                    }

                    if (chain.Count < 2 || chain[0] != a || chain[^1] != b)
                    {
                        return false;
                    }

                    for (int i = 0; i + 1 < chain.Count; i++)
                    {
                        if (!Constrain(chain[i], chain[i + 1]))
                        { reason = "The foot edge would require subdivision on a tile border. Align its corners with existing border vertices, or move the foot inside the tile."; return false; }
                    }

                    geometricSides[foot][side] = chain;
                }
            }
            HashSet<(int, int)> footprintBoundaryEdges = new();

            for (int foot = 0; foot < geometricSides.Length; foot++)
            {
                for (int side = 0; side < geometricSides[foot].Length; side++)
                {
                    List<int> chain = geometricSides[foot][side];

                    if (chain == null || chain.Count < 2)
                    {
                        reason = "An arch footprint side was not connected to the terrain.";
                        return false;
                    }

                    for (int i = 0; i + 1 < chain.Count; i++)
                    {
                        _ = footprintBoundaryEdges.Add(
                            Edge(chain[i], chain[i + 1]));
                    }
                }
            }
            Dictionary<(int, int), List<Face>> finalEdges = Edges();

            foreach ((int, int) boundaryEdge in footprintBoundaryEdges)
            {
                if (!finalEdges.TryGetValue(
                        boundaryEdge,
                        out List<Face> adjacent) ||
                    adjacent == null ||
                    adjacent.Count == 0)
                {
                    reason = "The arch footprint could not form a complete terrain boundary.";
                    return false;
                }
            }

            bool PointOnSegmentXZ(
                Vector3 p,
                Vector3 a,
                Vector3 b)
            {
                Vector2 ab = new(
                    b.x - a.x,
                    b.z - a.z);

                Vector2 ap = new(
                    p.x - a.x,
                    p.z - a.z);

                float lenSqr = ab.sqrMagnitude;

                if (lenSqr <= 1e-12f)
                {
                    return
                        ap.sqrMagnitude <=
                        Tolerance * Tolerance;
                }

                float t =
                    Vector2.Dot(ap, ab) /
                    lenSqr;

                if (t is < -0.000001f or
                    > 1.000001f)
                {
                    return false;
                }

                Vector2 nearest =
                    ab * Mathf.Clamp01(t);

                return
                    (ap - nearest).sqrMagnitude <=
                    Tolerance * Tolerance;
            }

            bool PointInsideFootprintXZ(
                Vector3 p,
                int[] polygon)
            {
                bool inside = false;

                for (int i = 0, j = polygon.Length - 1;
                     i < polygon.Length;
                     j = i++)
                {
                    Vector3 a = points[polygon[j]];
                    Vector3 b = points[polygon[i]];
                    if (PointOnSegmentXZ(p, a, b))
                    {
                        return true;
                    }

                    bool crossesZ =
                        (a.z > p.z) !=
                        (b.z > p.z);

                    if (!crossesZ)
                    {
                        continue;
                    }

                    float dz = b.z - a.z;

                    if (Mathf.Abs(dz) <= 1e-12f)
                    {
                        continue;
                    }

                    float crossX =
                        a.x +
                        ((p.z - a.z) *
                         (b.x - a.x) /
                         dz);

                    if (p.x < crossX)
                    {
                        inside = !inside;
                    }
                }

                return inside;
            }
            Dictionary<Face, List<Face>> faceAdjacency = new();

            foreach (Face f in faces)
            {
                faceAdjacency[f] = new List<Face>();
            }

            foreach (KeyValuePair<(int, int), List<Face>> pair in finalEdges)
            {
                if (footprintBoundaryEdges.Contains(pair.Key))
                {
                    continue;
                }

                List<Face> adjacent = pair.Value;

                if (adjacent == null ||
                    adjacent.Count < 2)
                {
                    continue;
                }

                for (int i = 0; i < adjacent.Count; i++)
                {
                    for (int j = i + 1; j < adjacent.Count; j++)
                    {
                        Face a = adjacent[i];
                        Face b = adjacent[j];

                        if (!faceAdjacency[a].Contains(b))
                        {
                            faceAdjacency[a].Add(b);
                        }

                        if (!faceAdjacency[b].Contains(a))
                        {
                            faceAdjacency[b].Add(a);
                        }
                    }
                }
            }

            HashSet<Face> insideFaces = new();
            Queue<Face> flood = new();
            foreach (Face f in faces)
            {
                if (Mathf.Abs(
                        Area(
                            points[f.a],
                            points[f.b],
                            points[f.c])) <= 1e-8f)
                {
                    continue;
                }

                Vector3 centroid =
                    (points[f.a] +
                     points[f.b] +
                     points[f.c]) / 3f;

                bool isInside = false;

                for (int foot = 0;
                     foot < corners.Length;
                     foot++)
                {
                    if (corners[foot] != null &&
                        corners[foot].Length >= 3 &&
                        PointInsideFootprintXZ(
                            centroid,
                            corners[foot]))
                    {
                        isInside = true;
                        break;
                    }
                }

                if (isInside &&
                    insideFaces.Add(f))
                {
                    flood.Enqueue(f);
                }
            }

            while (flood.Count > 0)
            {
                Face current = flood.Dequeue();

                if (!faceAdjacency.TryGetValue(
                        current,
                        out List<Face> neighbours))
                {
                    continue;
                }

                for (int i = 0;
                     i < neighbours.Count;
                     i++)
                {
                    Face next = neighbours[i];

                    if (insideFaces.Add(next))
                    {
                        flood.Enqueue(next);
                    }
                }
            }

            _ = faces.RemoveAll(
                f => insideFaces.Contains(f));
            HashSet<int> survivingTerrainVertices = new();

            foreach (Face f in faces)
            {
                _ = survivingTerrainVertices.Add(f.a);
                _ = survivingTerrainVertices.Add(f.b);
                _ = survivingTerrainVertices.Add(f.c);
            }

            for (int foot = 0;
                 foot < corners.Length;
                 foot++)
            {
                for (int i = 0;
                     i < corners[foot].Length;
                     i++)
                {
                    if (!survivingTerrainVertices.Contains(
                            corners[foot][i]))
                    {
                        reason =
                            "A generated arch footprint vertex lost its surrounding terrain connection.";
                        return false;
                    }
                }
            }

            for (int i = 0; i < vertexGroups.Count; i++)
            {
                vertices[i] = worldToLocal.MultiplyPoint3x4(points[vertexGroups[i]]);
            }

            faces.AddRange(untouchedFaces);
            groundTriangles = new(); List<int> owners = new();
            foreach (Face f in faces)
            {
                int a = f.va, b = f.vb, c = f.vc;
                if (f.rebuilt)
                {
                    int Copy(int v)
                    {
                        int index = vertices.Count;
                        vertices.Add(vertices[v]); colors.Add(colors[v]); uv0.Add(uv0[v]); uv2.Add(uv2[v]); uv3.Add(uv3[v]);
                        return index;
                    }
                    a = Copy(a); b = Copy(b); c = Copy(c);
                    DPT_GroundBrushUtility.HarmonizeTriangleBiomeSlots(a, b, c, colors, uv2, null);
                }
                groundTriangles.Add(a); groundTriangles.Add(b); groundTriangles.Add(c); owners.Add(f.owner);
            }
            baseSides = new List<int>[feet.Length][];
            for (int foot = 0; foot < feet.Length; foot++)
            {
                baseSides[foot] = new List<int>[geometricSides[foot].Length];
                for (int side = 0; side < geometricSides[foot].Length; side++)
                {
                    baseSides[foot][side] = new();
                    foreach (int v in geometricSides[foot][side])
                    {
                        int attribute = -1;
                        foreach (KeyValuePair<(int, int), int> pair in attributes)
                        {
                            if (pair.Key.Item1 == v) { attribute = pair.Value; break; }
                        }

                        baseSides[foot][side].Add(attribute);
                    }
                }
            }
            if (context != null) { context.triangleOwners = owners; context.movedVertices = moves; }
            return true;
        }

        private static bool OnSegment(Vector3 p, Vector3 a, Vector3 b, out float t)
        {
            Vector2 d = new(b.x - a.x, b.z - a.z), offset = new(p.x - a.x, p.z - a.z);
            t = d.sqrMagnitude > 1e-12f ? Vector2.Dot(offset, d) / d.sqrMagnitude : 0f;
            return t >= -0.000001f && t <= 1.000001f && (offset - (t * d)).sqrMagnitude <= Tolerance * Tolerance;
        }
        private static bool Crosses(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            float ac = Area(a, b, c), ad = Area(a, b, d), ca = Area(c, d, a), cb = Area(c, d, b);
            return ((ac > 1e-8f && ad < -1e-8f) || (ac < -1e-8f && ad > 1e-8f)) &&
                   ((ca > 1e-8f && cb < -1e-8f) || (ca < -1e-8f && cb > 1e-8f));
        }
    }
}
