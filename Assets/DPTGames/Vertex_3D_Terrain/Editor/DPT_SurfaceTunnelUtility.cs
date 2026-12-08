using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    public readonly struct TunnelInterval
    {
        public readonly float startDist;
        public readonly float endDist;
        public readonly Vector3 startPos;
        public readonly Vector3 endPos;

        public float Length => endDist - startDist;

        public TunnelInterval(float startDist, float endDist, Vector3 startPos, Vector3 endPos)
        {
            this.startDist = startDist;
            this.endDist = endDist;
            this.startPos = startPos;
            this.endPos = endPos;
        }
    }

    public enum TunnelProfileShape
    {
        Circle,
        Square,
        FlatBottomArch
    }
    public enum BridgeProfileShape
    {
        FlatDeck,
        DeepGirder,
        ArchedUnderside
    }
    public readonly struct TunnelPathSample
    {
        public readonly Vector3 position;
        public readonly Vector3 tangent;
        public readonly bool isValid;
        public readonly float coverDepth;

        public TunnelPathSample(Vector3 position, Vector3 tangent, bool isValid, float coverDepth)
        {
            this.position = position;
            this.tangent = tangent;
            this.isValid = isValid;
            this.coverDepth = coverDepth;
        }
    }
    public static partial class DPT_SurfaceTunnelUtility
    {
        public sealed class BridgeTerrainSurface
        {
            public Vector3[] vertices;
            public int[] triangles;
            public Vector3 min;
            public Vector3 max;
            internal DPT_MeshQueryCache.Data query;

            public BridgeTerrainSurface(Vector3[] worldVertices, int[] indices, bool calculateBounds = true)
            {
                vertices = worldVertices; triangles = indices;
                min = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
                max = new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);
                if (calculateBounds)
                {
                    foreach (Vector3 p in vertices) { min = Vector3.Min(min, p); max = Vector3.Max(max, p); }
                }
            }
        }

        private static List<BridgeTerrainSurface> CaptureBridgeTerrain(
      List<DPT_GroundBrushUtility.TerrainTileContext> tiles)
        {
            List<BridgeTerrainSurface> surfaces = new();

            if (tiles == null)
            {
                return surfaces;
            }

            foreach (DPT_GroundBrushUtility.TerrainTileContext tile in tiles)
            {
                Mesh mesh = tile.mesh;
                Transform transform = tile.transform;

                if (mesh == null || transform == null)
                {
                    continue;
                }
                DPT_MeshQueryCache.Data query = DPT_MeshQueryCache.GetWorld(mesh, transform.localToWorldMatrix);
                if (query != null)
                {
                    surfaces.Add(new BridgeTerrainSurface(query.vertices, query.triangles, false) { query = query, min = query.bounds.min, max = query.bounds.max });
                }
                else
                {
                    // UNT0042: On a query-cache miss, read this mesh once before transforming its vertices.
#pragma warning disable UNT0042
                    Vector3[] vertices = mesh.vertices;
#pragma warning restore UNT0042
                    for (int i = 0; i < vertices.Length; i++)
                    {
                        vertices[i] = transform.TransformPoint(vertices[i]);
                    }

                    surfaces.Add(new BridgeTerrainSurface(vertices, mesh.triangles));
                }
            }

            return surfaces;
        }
        public static bool IsInsideBridgeTerrain(Vector3 point, List<BridgeTerrainSurface> surfaces, out float depth)
        {
            depth = 0f;
            List<(float distance, int direction)> hits = new();
            foreach (BridgeTerrainSurface surface in surfaces)
            {
                if (point.x < surface.min.x - 0.0001f || point.x > surface.max.x + 0.0001f ||
                    point.z < surface.min.z - 0.0001f || point.z > surface.max.z + 0.0001f || point.y > surface.max.y)
                {
                    continue;
                }

                List<int> candidates = surface.query?.Query(new Ray(point, Vector3.up));
                for (int candidate = 0; candidate < (candidates != null ? candidates.Count : surface.triangles.Length / 3); candidate++)
                {
                    int i = candidates != null ? candidates[candidate] : candidate * 3;
                    Vector3 a = surface.vertices[surface.triangles[i]];
                    Vector3 b = surface.vertices[surface.triangles[i + 1]];
                    Vector3 c = surface.vertices[surface.triangles[i + 2]];
                    Vector3 e1 = b - a, e2 = c - a;
                    Vector3 p = Vector3.Cross(Vector3.up, e2);
                    float det = Vector3.Dot(e1, p);
                    if (Mathf.Abs(det) < 1e-10f)
                    {
                        continue;
                    }

                    float inv = 1f / det;
                    Vector3 offset = point - a;
                    float u = Vector3.Dot(offset, p) * inv;
                    if (u is < -1e-6f or > (1f + 1e-6f))
                    {
                        continue;
                    }

                    Vector3 q = Vector3.Cross(offset, e1);
                    float v = Vector3.Dot(Vector3.up, q) * inv;
                    if (v < -1e-6f || u + v > 1f + 1e-6f)
                    {
                        continue;
                    }

                    float distance = Vector3.Dot(e2, q) * inv;
                    if (distance <= 0.01f)
                    {
                        continue;
                    }

                    hits.Add((distance, Vector3.Cross(e1, e2).y > 0f ? 1 : -1));
                }
            }
            hits.Sort((a, b) => a.distance.CompareTo(b.distance));
            int winding = 0;
            for (int i = 0; i < hits.Count;)
            {
                float distance = hits[i].distance;
                bool entering = false, leaving = false;
                do
                {
                    leaving |= hits[i].direction > 0;
                    entering |= hits[i].direction < 0;
                    i++;
                } while (i < hits.Count && Mathf.Abs(hits[i].distance - distance) < 0.0001f);
                winding += (leaving ? 1 : 0) - (entering ? 1 : 0);
                if (leaving && depth == 0f)
                {
                    depth = distance;
                }
            }
            if (winding > 0)
            {
                return true;
            }

            depth = 0f;
            return false;
        }

        private static List<SplineNode> CopyVolumePath(List<SplineNode> nodes)
        {
            List<SplineNode> result = new();
            foreach (SplineNode node in nodes)
            {
                SplineNode copy = node.CopyForPath();
                copy.useWorldSpacePath = true;
                result.Add(copy);
            }
            return result;
        }
        private static bool TryGetCoverDepth(Vector3 worldPos, List<DPT_GroundBrushUtility.TerrainTileContext> tiles, out float coverDepth)
        {
            coverDepth = float.NegativeInfinity;
            if (tiles == null || tiles.Count == 0)
            {
                return false;
            }

            bool isPlanetoid = DPT_SurfaceTileManager.IsPlanetoidTile(tiles[0].gameObject);

            if (isPlanetoid)
            {
                Vector3 planetCenter = tiles[0].transform.parent != null
                    ? tiles[0].transform.parent.position
                    : Vector3.zero;

                Vector3 fromCenter = worldPos - planetCenter;
                float distFromCenter = fromCenter.magnitude;
                Vector3 dirOut = distFromCenter > 0.001f ? fromCenter / distFromCenter : Vector3.up;

                float probeDist = Mathf.Max(10000f, distFromCenter * 2.5f);
                Ray ray = new(planetCenter + (dirOut * probeDist), -dirOut);
                float closestDist = float.MaxValue;
                bool found = false;

                for (int t = 0; t < tiles.Count; t++)
                {
                    if (tiles[t].collider == null)
                    {
                        continue;
                    }

                    if (tiles[t].collider.Raycast(ray, out RaycastHit hit, probeDist * 1.5f) && hit.distance < closestDist)
                    {
                        closestDist = hit.distance;
                        found = true;
                    }
                }

                if (found)
                {
                    Vector3 hitPoint = ray.origin + (ray.direction * closestDist);
                    float surfaceDist = Vector3.Distance(hitPoint, planetCenter);
                    coverDepth = surfaceDist - distFromCenter;
                    return true;
                }

                return false;
            }
            else
            {
                float probeHeight = Mathf.Max(2000f, worldPos.y + 500f);
                Ray ray = new(new Vector3(worldPos.x, probeHeight, worldPos.z), Vector3.down);
                float closestDist = float.MaxValue;
                bool found = false;

                for (int t = 0; t < tiles.Count; t++)
                {
                    if (tiles[t].collider == null)
                    {
                        continue;
                    }

                    if (tiles[t].collider.Raycast(ray, out RaycastHit hit, probeHeight * 2f) && hit.distance < closestDist)
                    {
                        closestDist = hit.distance;
                        found = true;
                    }
                }

                if (found)
                {
                    float surfaceY = probeHeight - closestDist;
                    coverDepth = surfaceY - worldPos.y;
                    return true;
                }

                return false;
            }
        }

        public static List<TunnelInterval> FindTunnelIntervals(
                    List<SplineNode> nodes,
                    bool isClosed,
                    float tunnelRadius,
                    List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
                    int samplesPerSegment = 16)
        {
            List<TunnelInterval> intervals = new();
            if (nodes == null || nodes.Count < 2 || tiles == null || tiles.Count == 0)
            {
                return intervals;
            }

            List<(float distance, float t, Vector3 pos)> lut = DPT_SurfaceSplineUtility.BuildArcLengthLUT(nodes, isClosed, samplesPerSegment);
            if (lut.Count < 2)
            {
                return intervals;
            }

            float totalLength = lut[^1].distance;
            int count = lut.Count;

            bool[] isUnderground = new bool[count];
            for (int i = 0; i < count; i++)
            {
                Vector3 pos = lut[i].pos;
                bool hasGround = TryGetCoverDepth(pos, tiles, out float coverDepth);
                isUnderground[i] = hasGround && coverDepth >= 0f;
            }

            int curStart = -1;
            for (int i = 0; i < count; i++)
            {
                if (isUnderground[i])
                {
                    if (curStart < 0)
                    {
                        curStart = i;
                    }
                }
                else
                {
                    if (curStart >= 0)
                    {
                        AddInterval(curStart, i - 1);
                        curStart = -1;
                    }
                }
            }
            if (curStart >= 0)
            {
                AddInterval(curStart, count - 1);
            }

            void AddInterval(int sIdx, int eIdx)
            {
                float sDist = lut[sIdx].distance;
                float eDist = lut[eIdx].distance;
                float span = eDist - sDist;
                if (span < Mathf.Max(tunnelRadius * 1.5f, 1.0f))
                {
                    return;
                }

                Vector3 sPos = DPT_SurfaceSplineUtility.GetPointAtDistance(sDist, nodes, isClosed, totalLength, lut);
                Vector3 ePos = DPT_SurfaceSplineUtility.GetPointAtDistance(eDist, nodes, isClosed, totalLength, lut);
                intervals.Add(new TunnelInterval(sDist, eDist, sPos, ePos));
            }

            return intervals;
        }

        public static List<TunnelPathSample> ValidateTunnelPath(
            List<SplineNode> nodes,
            bool isClosed,
            float minCoverDepth,
            float mouthClearance,
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            int samplesPerSegment = 10)
        {
            List<TunnelPathSample> result = new();
            if (nodes == null || nodes.Count < 2 || tiles == null || tiles.Count == 0)
            {
                return result;
            }

            List<(float distance, float t, Vector3 pos)> lut = DPT_SurfaceSplineUtility.BuildArcLengthLUT(nodes, isClosed, Mathf.Max(2, samplesPerSegment));
            if (lut.Count < 2)
            {
                return result;
            }

            float totalLength = lut[^1].distance;
            List<List<SplineNode>> groups = ExtractTunnelNodeGroups(nodes, tiles);
            List<(float startDist, float endDist, bool isDeadEnd)> tunnelSpans = new();

            for (int g = 0; g < groups.Count; g++)
            {
                List<SplineNode> grp = groups[g];
                DPT_SurfaceSplineUtility.GetClosestPointOnSpline3D(grp[0].position, nodes, isClosed, lut, out float sT, out _, out _, out _, out _, out _);
                DPT_SurfaceSplineUtility.GetClosestPointOnSpline3D(grp[^1].position, nodes, isClosed, lut, out float eT, out _, out _, out _, out _, out _);
                float sDist = sT * totalLength;
                float eDist = eT * totalLength;
                if (sDist > eDist)
                {
                    (sDist, eDist) = (eDist, sDist);
                }
                float inferredTunnelRadius = mouthClearance > 0.0001f
                    ? mouthClearance / 1.5f
                    : 1f;
                bool endIsAutomaticSurfaceMouth =
                    TryResolveAutomaticTunnelMouth(
                        grp[^1],
                        inferredTunnelRadius,
                        tiles,
                        out _,
                        out _,
                        out _);

                bool hasEndCover = TryGetCoverDepth(grp[^1].position, tiles, out float endCover);
                bool isDeadEnd =
                    !grp[^1].hasPinnedFace &&
                    !endIsAutomaticSurfaceMouth &&
                    hasEndCover &&
                    (endCover >= minCoverDepth);

                tunnelSpans.Add((sDist, eDist, isDeadEnd));
            }

            Vector3 prevPos = lut[0].pos;

            for (int i = 0; i < lut.Count; i++)
            {
                Vector3 pos = lut[i].pos;
                float dist = lut[i].distance;

                Vector3 tangent = i == 0 ? (lut.Count > 1 ? lut[1].pos - pos : Vector3.forward) : pos - prevPos;
                tangent = tangent.sqrMagnitude > 0.0001f ? tangent.normalized : Vector3.forward;

                bool hasGround = TryGetCoverDepth(pos, tiles, out float coverDepth);

                bool inTunnel = false;
                bool isValid = false;

                for (int g = 0; g < tunnelSpans.Count; g++)
                {
                    (float sDist, float eDist, bool isDeadEnd) = tunnelSpans[g];
                    if (dist >= sDist - 0.05f && dist <= eDist + 0.05f)
                    {
                        inTunnel = true;
                        float spanLen = eDist - sDist;
                        float clearance = Mathf.Clamp(mouthClearance, 0f, spanLen * 0.45f);
                        float distFromStart = dist - sDist;
                        float distFromEnd = eDist - dist;

                        bool isMouthZone;
                        float requiredDepth = minCoverDepth;

                        if (!isDeadEnd)
                        {
                            float distFromPortal = Mathf.Min(distFromStart, distFromEnd);
                            isMouthZone = distFromPortal <= clearance;
                            if (distFromPortal < clearance * 2f)
                            {
                                float tRamp = Mathf.Clamp01((distFromPortal - clearance) / Mathf.Max(0.001f, clearance));
                                requiredDepth = Mathf.Lerp(0f, minCoverDepth, tRamp);
                            }
                        }
                        else
                        {
                            isMouthZone = distFromStart <= clearance;
                            if (distFromStart < clearance * 2f)
                            {
                                float tRamp = Mathf.Clamp01((distFromStart - clearance) / Mathf.Max(0.001f, clearance));
                                requiredDepth = Mathf.Lerp(0f, minCoverDepth, tRamp);
                            }
                        }

                        isValid = isMouthZone || !hasGround || coverDepth >= requiredDepth;
                        break;
                    }
                }

                result.Add(new TunnelPathSample(pos, tangent, inTunnel && isValid, coverDepth));
                prevPos = pos;
            }

            return result;
        }

        public static bool IsTunnelPathFullyValid(List<TunnelPathSample> samples)
        {
            if (samples == null || samples.Count == 0)
            {
                return false;
            }

            for (int i = 0; i < samples.Count; i++)
            {
                if (!samples[i].isValid)
                {
                    return false;
                }
            }

            return true;
        }
        private static DPT_GroundBrushUtility.TerrainTileContext FindClosestTile(Vector3 worldPos, List<DPT_GroundBrushUtility.TerrainTileContext> tiles)
        {
            DPT_GroundBrushUtility.TerrainTileContext best = default;
            float bestDist = float.MaxValue;
            for (int t = 0; t < tiles.Count; t++)
            {
                if (tiles[t].mesh == null || tiles[t].transform == null)
                {
                    continue;
                }

                Vector3 scale = tiles[t].transform.lossyScale;
                float minScale = Mathf.Min(Mathf.Abs(scale.x), Mathf.Min(Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
                float boundsDistance = tiles[t].mesh.bounds.SqrDistance(
                    tiles[t].transform.InverseTransformPoint(worldPos)) * minScale * minScale;
                if (boundsDistance > bestDist)
                {
                    continue;
                }

                // UNT0042: Read each candidate tile once before scanning its triangles.
#pragma warning disable UNT0042
                Vector3[] vertices = tiles[t].mesh.vertices;
#pragma warning restore UNT0042
                int[] triangles = tiles[t].mesh.triangles;
                Matrix4x4 toWorld = tiles[t].transform.localToWorldMatrix;
                float d = float.MaxValue;
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    d = Mathf.Min(d, SurfaceDistanceSquared(worldPos,
                        toWorld.MultiplyPoint3x4(vertices[triangles[i]]),
                        toWorld.MultiplyPoint3x4(vertices[triangles[i + 1]]),
                        toWorld.MultiplyPoint3x4(vertices[triangles[i + 2]])));
                }

                if (d < bestDist)
                {
                    bestDist = d;
                    best = tiles[t];
                }
            }

            return best;
        }
        private static float SurfaceDistanceSquared(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            float Edge(Vector3 x, Vector3 y)
            {
                Vector3 edge = y - x;
                float t = edge.sqrMagnitude > 1e-12f
                    ? Mathf.Clamp01(Vector3.Dot(p - x, edge) / edge.sqrMagnitude) : 0f;
                return (p - x - (t * edge)).sqrMagnitude;
            }
            Vector3 normal = Vector3.Cross(b - a, c - a);
            float area = normal.sqrMagnitude;
            if (area > 1e-12f)
            {
                Vector3 q = p - (normal * (Vector3.Dot(p - a, normal) / area));
                if (Vector3.Dot(Vector3.Cross(b - a, q - a), normal) >= 0f &&
                    Vector3.Dot(Vector3.Cross(c - b, q - b), normal) >= 0f &&
                    Vector3.Dot(Vector3.Cross(a - c, q - c), normal) >= 0f)
                {
                    return (p - q).sqrMagnitude;
                }
            }
            return Mathf.Min(Edge(a, b), Mathf.Min(Edge(b, c), Edge(c, a)));
        }

        private static List<int> AppendRingVertices(
             Mesh mesh,
             Transform trans,
             List<Vector3> worldPositions,
             GroundBrushSettings brushSettings,
             DPT_BiomeLibrary library,
             Mesh sourceMesh = null,
             List<int> sourceIndices = null)
        {
            List<Vector3> allVerts = new(mesh.vertices);

            int activeBiomeID = brushSettings != null ? brushSettings.activeGroundID : 0;
            Color32 defaultColor;
            Vector4 defaultUV2;
            Vector4 defaultUV3 = Vector4.zero;
            bool isDirectMode = brushSettings != null && brushSettings.pipelineMode == SurfacePipelineMode.DirectVertexColor;

            if (isDirectMode)
            {
                BiomePreset preset = library != null ? library.GetBiomeByID(activeBiomeID, SurfacePipelineMode.DirectVertexColor) : null;
                if (preset != null)
                {
                    Color baseCol = preset.directBaseColor;
                    int packedBit = 1;
                    int zoneVal = preset.zoneID > 0 ? Mathf.Clamp(preset.zoneID, 1, 7) : 1;
                    int emissive4bit = 15 - Mathf.Clamp(Mathf.RoundToInt(Mathf.Pow(Mathf.Clamp01(preset.emissiveIntensity), 1.0f / 1.2f) * 15f), 0, 15);
                    byte activeAlpha = (byte)(packedBit | ((zoneVal & 7) << 1) | ((emissive4bit & 15) << 4));
                    defaultColor = new Color32(
                        (byte)Mathf.Clamp(Mathf.RoundToInt(baseCol.r * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(baseCol.g * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(baseCol.b * 255f), 0, 255),
                        activeAlpha);
                    defaultUV2 = new Vector4(Mathf.Clamp01(preset.ambientOcclusion), preset.featureID, 0f, 0f);
                    float activeScaleInt = Mathf.Floor(preset.tilingScale * 10f);
                    float activeRoughness = Mathf.Clamp(preset.roughness, 0f, 0.999f);
                    defaultUV3 = new Vector4(Mathf.Clamp01(preset.metallic), activeScaleInt + activeRoughness, 0f, 0f);
                }
                else
                {
                    defaultColor = new Color32(255, 255, 255, 255);
                    defaultUV2 = new Vector4(1f, 0f, 0f, 0f);
                }
            }
            else
            {
                BiomePreset preset = library != null ? library.GetBiomeByID(activeBiomeID) : null;
                float em = preset != null ? preset.emissiveIntensity : 0f;
                byte alpha = DPT_SurfaceMeshProcessor.GetPackedVertexAlpha(true, em, 1);
                defaultColor = new Color32((byte)activeBiomeID, (byte)activeBiomeID, (byte)activeBiomeID, alpha);
                float sharpness = brushSettings != null ? brushSettings.blendSharpness : 0f;
                defaultUV2 = new Vector4(1f, -99f, sharpness, 0f);
            }

            Color32[] rawColors = mesh.colors32;
            List<Color32> allColors = (rawColors != null && rawColors.Length == allVerts.Count)
                ? new List<Color32>(rawColors)
                : new List<Color32>();
            while (allColors.Count < allVerts.Count)
            {
                allColors.Add(defaultColor);
            }

            Vector2[] rawUV0 = mesh.uv;
            List<Vector2> allUV0 = (rawUV0 != null && rawUV0.Length == allVerts.Count)
                ? new List<Vector2>(rawUV0)
                : new List<Vector2>();
            while (allUV0.Count < allVerts.Count)
            {
                allUV0.Add(Vector2.zero);
            }

            List<Vector4> allUV2 = new();
            mesh.GetUVs(2, allUV2);
            while (allUV2.Count < allVerts.Count)
            {
                allUV2.Add(defaultUV2);
            }

            List<Vector4> allUV3 = new();
            if (isDirectMode)
            {
                mesh.GetUVs(3, allUV3);
                while (allUV3.Count < allVerts.Count)
                {
                    allUV3.Add(defaultUV3);
                }
            }

            Color32[] sourceColors = sourceMesh != null ? sourceMesh.colors32 : null;
            List<Vector4> sourceUV2 = null;
            List<Vector4> sourceUV3 = null;
            if (sourceMesh != null && sourceIndices != null)
            {
                sourceUV2 = new List<Vector4>();
                sourceMesh.GetUVs(2, sourceUV2);
                if (isDirectMode)
                {
                    sourceUV3 = new List<Vector4>();
                    sourceMesh.GetUVs(3, sourceUV3);
                }
            }

            Matrix4x4 w2l = trans != null ? trans.worldToLocalMatrix : Matrix4x4.identity;
            List<int> newIndices = new(worldPositions.Count);

            for (int i = 0; i < worldPositions.Count; i++)
            {
                int sourceIndex = sourceIndices != null && i < sourceIndices.Count ? sourceIndices[i] : -1;
                bool hasSource = sourceMesh != null && sourceIndex >= 0;

                Color32 vertexColor = hasSource && sourceColors != null && sourceIndex < sourceColors.Length
                    ? sourceColors[sourceIndex]
                    : defaultColor;
                Vector4 vertexUV2 = hasSource && sourceUV2 != null && sourceIndex < sourceUV2.Count
                    ? sourceUV2[sourceIndex]
                    : defaultUV2;
                Vector4 vertexUV3 = hasSource && sourceUV3 != null && sourceIndex < sourceUV3.Count
                    ? sourceUV3[sourceIndex]
                    : defaultUV3;

                int newIdx = allVerts.Count;
                allVerts.Add(w2l.MultiplyPoint3x4(worldPositions[i]));
                allColors.Add(vertexColor);
                allUV0.Add(Vector2.zero);
                allUV2.Add(vertexUV2);
                if (isDirectMode)
                {
                    allUV3.Add(vertexUV3);
                }
                newIndices.Add(newIdx);
            }

            mesh.vertices = allVerts.ToArray();
            mesh.colors32 = allColors.ToArray();
            mesh.SetUVs(0, allUV0);
            mesh.SetUVs(2, allUV2);
            if (isDirectMode)
            {
                mesh.SetUVs(3, allUV3);
            }
            else
            {
                mesh.SetUVs(3, (List<Vector4>)null);
            }

            return newIndices;
        }
        private static void BuildRingFrame(Vector3 tangent, Vector3 refUp,
            out Vector3 right, out Vector3 up)
        {
            right = Vector3.Cross(refUp, tangent);
            if (right.sqrMagnitude < 0.0001f)
            {
                right = Mathf.Abs(Vector3.Dot(tangent, Vector3.up)) < 0.99f
                    ? Vector3.Cross(Vector3.up, tangent)
                    : Vector3.Cross(Vector3.right, tangent);
            }
            right.Normalize();
            up = Vector3.Cross(tangent, right).normalized;
        }
        public static List<Vector3> BuildBridgeRing(
            Vector3 center, Vector3 tangent, Vector3 refUp, float halfWidth,
            int count, BridgeProfileShape shape, out Vector3 nextUp)
        {
            BuildRingFrame(tangent, refUp, out Vector3 right, out Vector3 up);
            nextUp = up;
            if (shape == BridgeProfileShape.DeepGirder)
            {
                Vector2[] corners = {
                    new(1f, 0.2f), new(-1f, 0.2f), new(-1f, 0.05f), new(-0.2f, 0.05f),
                    new(-0.2f, -0.5f), new(-1f, -0.5f), new(-1f, -0.65f), new(1f, -0.65f),
                    new(1f, -0.5f), new(0.2f, -0.5f), new(0.2f, 0.05f), new(1f, 0.05f)
                };
                count = Mathf.Max(corners.Length, count);
                int[] subdivisions = new int[corners.Length];
                for (int i = 0; i < subdivisions.Length; i++)
                {
                    subdivisions[i] = 1;
                }

                for (int extra = corners.Length; extra < count; extra++)
                {
                    int longest = 0;
                    float longestLength = -1f;
                    for (int i = 0; i < corners.Length; i++)
                    {
                        float length = Vector2.Distance(corners[i], corners[(i + 1) % corners.Length]) / subdivisions[i];
                        if (length > longestLength) { longestLength = length; longest = i; }
                    }
                    subdivisions[longest]++;
                }
                List<Vector3> girder = new(count);
                for (int i = 0; i < corners.Length; i++)
                {
                    for (int j = 0; j < subdivisions[i]; j++)
                    {
                        Vector2 p = Vector2.Lerp(corners[i], corners[(i + 1) % corners.Length], j / (float)subdivisions[i]);
                        girder.Add(center + (halfWidth * ((p.x * right) + (p.y * up))));
                    }
                }

                return girder;
            }
            count = Mathf.Max(8, count);
            float top = shape == BridgeProfileShape.ArchedUnderside ? 0.3f : 0.2f;
            float bottom = shape == BridgeProfileShape.FlatDeck ? -0.15f :
                shape == BridgeProfileShape.DeepGirder ? -0.65f : -0.75f;
            List<Vector3> ring = new(count);
            for (int i = 0; i < count; i++)
            {
                float perimeter = 4f * i / count;
                float x, y;
                if (perimeter < 1f)
                {
                    x = 1f - (2f * perimeter); y = top;
                }
                else if (perimeter < 2f)
                {
                    x = -1f; y = Mathf.Lerp(top, bottom, perimeter - 1f);
                }
                else if (perimeter < 3f)
                {
                    x = -1f + (2f * (perimeter - 2f));
                    y = bottom;
                    if (shape == BridgeProfileShape.ArchedUnderside)
                    {
                        y += 0.7f * (1f - (x * x));
                    }
                }
                else
                {
                    x = 1f; y = Mathf.Lerp(bottom, top, perimeter - 3f);
                }
                ring.Add(center + (halfWidth * ((x * right) + (y * up))));
            }
            return ring;
        }

        private static void ConnectPathRings(Mesh mesh, List<int> previous, List<int> next, bool outwardFacing)
        {
            List<int> triangles = new(mesh.triangles);
            for (int i = 0; i < previous.Count; i++)
            {
                int j = (i + 1) % previous.Count;
                triangles.Add(previous[i]); triangles.Add(outwardFacing ? previous[j] : next[i]); triangles.Add(outwardFacing ? next[i] : previous[j]);
                triangles.Add(previous[j]); triangles.Add(outwardFacing ? next[j] : next[i]); triangles.Add(outwardFacing ? next[i] : next[j]);
            }
            mesh.SetTriangles(triangles, 0);
        }

        private static List<Vector3> BuildRing(
                    Vector3 center,
                    Vector3 tangent,
                    Vector3 refUp,
                    float radius,
                    int count,
                    TunnelProfileShape shape,
                    out Vector3 nextUp)
        {
            BuildRingFrame(tangent, refUp, out Vector3 right, out Vector3 up);
            nextUp = up;

            List<Vector3> ring = new(count);
            for (int i = 0; i < count; i++)
            {
                float angle = i / (float)count * Mathf.PI * 2f;
                float cos = Mathf.Cos(angle);
                float sin = Mathf.Sin(angle);
                float x = cos;
                float y = sin;

                switch (shape)
                {
                    case TunnelProfileShape.Square:
                        float maxCoord = Mathf.Max(Mathf.Abs(cos), Mathf.Abs(sin));
                        float scale = maxCoord > 0.0001f ? 1f / maxCoord : 1f;
                        x = cos * scale;
                        y = sin * scale;
                        break;

                    case TunnelProfileShape.FlatBottomArch:
                        const float floorLevel = -0.55f;
                        if (sin < floorLevel)
                        {
                            y = floorLevel;
                            x = cos;
                        }
                        break;

                    case TunnelProfileShape.Circle:
                    default:
                        break;
                }

                Vector3 offset = (x * right) + (y * up);
                ring.Add(center + (offset * radius));
            }

            return ring;
        }
        private static bool IsSegmentUnderground(SplineNode nodeA, SplineNode nodeB, List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            List<SplineNode> path, int segment)
        {
            float[] sampleFractions = { 0.25f, 0.5f, 0.75f };
            int undergroundCount = 0;
            int samplesWithGround = 0;

            for (int s = 0; s < sampleFractions.Length; s++)
            {
                Vector3 pos = nodeA.hasCustomRotation || nodeB.hasCustomRotation
                    ? DPT_SurfaceSplineUtility.EvaluatePath((segment + sampleFractions[s]) / (path.Count - 1), path, false)
                    : Vector3.Lerp(nodeA.position, nodeB.position, sampleFractions[s]);
                bool hasGround = TryGetCoverDepth(pos, tiles, out float coverDepth);
                if (!hasGround)
                {
                    continue;
                }
                samplesWithGround++;
                if (coverDepth >= -0.5f)
                {
                    undergroundCount++;
                }
            }
            return samplesWithGround == 0 || undergroundCount >= Mathf.CeilToInt(samplesWithGround * 0.5f);
        }

        public static List<List<SplineNode>> ExtractTunnelNodeGroups(
            List<SplineNode> nodes,
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles)
        {
            List<List<SplineNode>> groups = new();
            if (nodes == null || nodes.Count < 2)
            {
                return groups;
            }

            List<SplineNode> current = null;

            for (int i = 0; i < nodes.Count - 1; i++)
            {
                if (IsSegmentUnderground(nodes[i], nodes[i + 1], tiles, nodes, i))
                {
                    current ??= new List<SplineNode> { nodes[i] };
                    current.Add(nodes[i + 1]);
                }
                else
                {
                    if (current != null)
                    {
                        if (current.Count >= 2)
                        {
                            groups.Add(current);
                        }
                        current = null;
                    }
                }
            }

            if (current != null && current.Count >= 2)
            {
                groups.Add(current);
            }

            return groups;
        }
        private static bool FindBridgeEndpoint(
     Vector3 requested,
     List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
     float tolerance,
     out DPT_GroundBrushUtility.TerrainTileContext owner,
     out Vector3 point,
     out Vector3 normal)
        {
            owner = default;
            point = requested;
            normal = Vector3.up;

            float best = tolerance * tolerance;

            List<Vector3> vertices = new();
            List<int> triangles = new();

            foreach (DPT_GroundBrushUtility.TerrainTileContext tile in tiles)
            {
                if (tile.mesh == null || tile.transform == null)
                {
                    continue;
                }

                DPT_MeshQueryCache.Data query = DPT_MeshQueryCache.Get(tile.mesh);
                if (query == null)
                {
                    vertices.Clear(); triangles.Clear();
                    tile.mesh.GetVertices(vertices); tile.mesh.GetTriangles(triangles, 0);
                }
                IList<Vector3> positions = query != null ? query.vertices : vertices;
                IList<int> indices = query != null ? query.triangles : triangles;
                List<int> candidates = query?.Query(DPT_MeshQueryCache.TransformBounds(new Bounds(requested, Vector3.one * (tolerance * 2f)), tile.transform.worldToLocalMatrix));
                Transform tileTransform = tile.transform;
                for (int candidate = 0; candidate < (candidates != null ? candidates.Count : indices.Count / 3); candidate++)
                {
                    int i = candidates != null ? candidates[candidate] : candidate * 3;
                    int i0 = indices[i];
                    int i1 = indices[i + 1];
                    int i2 = indices[i + 2];

                    Vector3 a =
                        tileTransform.TransformPoint(positions[i0]);

                    Vector3 b =
                        tileTransform.TransformPoint(positions[i1]);

                    Vector3 c =
                        tileTransform.TransformPoint(positions[i2]);

                    Vector3 n =
                        Vector3.Cross(
                            b - a,
                            c - a);

                    if (n.sqrMagnitude < 1e-12f)
                    {
                        continue;
                    }

                    n.Normalize();

                    Vector3 p =
                        requested -
                        (n * Vector3.Dot(
                            requested - a,
                            n));

                    bool inside =
                        Vector3.Dot(
                            Vector3.Cross(b - a, p - a),
                            n) >= 0f &&
                        Vector3.Dot(
                            Vector3.Cross(c - b, p - b),
                            n) >= 0f &&
                        Vector3.Dot(
                            Vector3.Cross(a - c, p - c),
                            n) >= 0f;

                    DPT_GroundBrushUtility.TerrainTileContext bestOwner =
                        owner;

                    Vector3 bestPoint = point;
                    Vector3 bestNormal = normal;

                    void Consider(Vector3 candidate)
                    {
                        float distance =
                            (candidate - requested).sqrMagnitude;

                        if (distance > best)
                        {
                            return;
                        }

                        best = distance;
                        bestOwner = tile;
                        bestPoint = candidate;
                        bestNormal = n;
                    }

                    if (inside)
                    {
                        Consider(p);
                    }
                    else
                    {
                        Vector3 EdgePoint(
                            Vector3 x,
                            Vector3 y)
                        {
                            Vector3 edge = y - x;

                            return x +
                                (edge *
                                 Mathf.Clamp01(
                                     Vector3.Dot(
                                         requested - x,
                                         edge) /
                                     Mathf.Max(
                                         1e-12f,
                                         edge.sqrMagnitude)));
                        }

                        Consider(EdgePoint(a, b));
                        Consider(EdgePoint(b, c));
                        Consider(EdgePoint(c, a));
                    }

                    owner = bestOwner;
                    point = bestPoint;
                    normal = bestNormal;
                }
            }

            return owner.mesh != null;
        }

        private static float GetAutomaticTunnelMouthSnapTolerance(float tunnelRadius)
        {
            return Mathf.Clamp(tunnelRadius * 0.20f, 0.25f, 0.75f);
        }

        private static bool TryResolveAutomaticTunnelMouth(
            SplineNode node,
            float tunnelRadius,
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            out DPT_GroundBrushUtility.TerrainTileContext owner,
            out Vector3 point,
            out Vector3 normal)
        {
            owner = default;
            point = node != null ? node.position : Vector3.zero;
            normal = node != null && node.normal.sqrMagnitude > 0.0001f ? node.normal.normalized : Vector3.up;

            return node != null && !node.hasPinnedFace && tiles != null && tiles.Count != 0 && FindBridgeEndpoint(
                node.position,
                tiles,
                GetAutomaticTunnelMouthSnapTolerance(tunnelRadius),
                out owner,
                out point,
                out normal);
        }

        public sealed class SelectedFacePatch
        {
            public DPT_GroundBrushUtility.TerrainTileContext tile;
            public HashSet<int> triangles;
            public List<int> loop;
            public List<Vector3> outline;
            public Vector3 center;
            public Vector3 normal;
            public float radius;
        }
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Dictionary<(GameObject, Mesh), HashSet<int>> selectedPreviewProtection;
        internal static void ResetTransientState() => selectedPreviewProtection = null;
        internal static System.IDisposable BeginSelectedEndpointPreviewQuery()
        {
            return new SelectedEndpointPreviewQuery();
        }

        private sealed class SelectedEndpointPreviewQuery : System.IDisposable
        {
            private readonly Dictionary<(GameObject, Mesh), HashSet<int>> previous = selectedPreviewProtection;
            internal SelectedEndpointPreviewQuery() { selectedPreviewProtection = new(); }
            public void Dispose() { selectedPreviewProtection = previous; }
        }

        private static HashSet<int> SelectedEndpointProtection(GameObject tile, Mesh mesh)
        {
            if (selectedPreviewProtection == null)
            {
                return DPT_TileSeamLedger.GetPermanentBoundaryVertexIndices(tile, mesh);
            }

            if (!selectedPreviewProtection.TryGetValue((tile, mesh), out HashSet<int> protection))
            {
                selectedPreviewProtection[(tile, mesh)] = protection = DPT_TileSeamLedger.GetPermanentBoundaryVertexIndices(tile, mesh);
            }

            return protection;
        }
        public static bool TryBuildFaceBoundary(
            IReadOnlyList<Vector3> vertices,
            IReadOnlyList<int> triangles,
            ICollection<int> selection,
            out List<int> loop,
            out Vector3 center,
            out Vector3 normal,
            out string failure)
        {
            return TryBuildFaceBoundaryCore(vertices, triangles, selection, null, out loop, out center, out normal, out failure);
        }

        private static bool TryBuildFaceBoundaryCore(
            IReadOnlyList<Vector3> vertices, IReadOnlyList<int> triangles, ICollection<int> selection,
            IReadOnlyList<int> representativeCandidates,
            out List<int> loop, out Vector3 center, out Vector3 normal, out string failure)
        {
            loop = new List<int>(); center = Vector3.zero; normal = Vector3.zero; failure = null;
            if (selection == null || selection.Count == 0)
            {
                failure = "Select at least one face.";
                return false;
            }
            HashSet<int> selected = new(selection);
            Dictionary<Vector3Int, int> positionIds = new();
            Dictionary<int, int> representatives = new();
            Dictionary<(int, int), List<(int face, int from, int to)>> edges = new();
            Dictionary<int, List<int>> neighbours = new();
            float totalArea = 0f;
            int firstFace = -1;
            int PositionId(int vertex)
            {
                Vector3 p = vertices[vertex];
                Vector3Int key = new(Mathf.RoundToInt(p.x * 10000f), Mathf.RoundToInt(p.y * 10000f), Mathf.RoundToInt(p.z * 10000f));
                if (!positionIds.TryGetValue(key, out int id))
                {
                    id = positionIds.Count;
                    positionIds.Add(key, id);
                    representatives[id] = vertex;
                }
                return id;
            }
            foreach (int face in selected)
            {
                if (face < 0 || face >= triangles.Count / 3)
                {
                    failure = "The selected faces changed. Clear the selection and pick them again.";
                    return false;
                }
                int a = triangles[face * 3], b = triangles[(face * 3) + 1], c = triangles[(face * 3) + 2];
                Vector3 cross = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
                float area = cross.magnitude;
                if (area < 1e-8f)
                {
                    failure = "The selection contains a collapsed face.";
                    return false;
                }
                center += (vertices[a] + vertices[b] + vertices[c]) * (area / 3f);
                normal += cross;
                totalArea += area;
                neighbours[face] = new List<int>();
                if (firstFace < 0)
                {
                    firstFace = face;
                }

                int[] ids = { PositionId(a), PositionId(b), PositionId(c) };
                for (int e = 0; e < 3; e++)
                {
                    int from = ids[e], to = ids[(e + 1) % 3];
                    (int, int) key = from < to ? (from, to) : (to, from);
                    if (!edges.TryGetValue(key, out List<(int face, int from, int to)> entries))
                    {
                        edges[key] = entries = new();
                    }

                    entries.Add((face, from, to));
                }
            }
            center /= totalArea;
            if (normal.sqrMagnitude < 1e-10f)
            {
                failure = "Select faces on one side of the surface.";
                return false;
            }
            normal.Normalize();
            Dictionary<int, int> next = new();
            HashSet<int> incoming = new();
            foreach (List<(int face, int from, int to)> edge in edges.Values)
            {
                if (edge.Count == 2 && edge[0].from == edge[1].to)
                {
                    neighbours[edge[0].face].Add(edge[1].face);
                    neighbours[edge[1].face].Add(edge[0].face);
                }
                else if (edge.Count == 1 && !next.ContainsKey(edge[0].from) && incoming.Add(edge[0].to))
                {
                    next.Add(edge[0].from, edge[0].to);
                }
                else
                {
                    failure = "Select one connected patch with a simple outer edge.";
                    return false;
                }
            }
            HashSet<int> visitedFaces = new() { firstFace };
            Queue<int> queue = new(); queue.Enqueue(firstFace);
            while (queue.Count > 0)
            {
                foreach (int neighbour in neighbours[queue.Dequeue()])
                {
                    if (visitedFaces.Add(neighbour))
                    {
                        queue.Enqueue(neighbour);
                    }
                }
            }

            if (visitedFaces.Count != selected.Count || next.Count < 3)
            {
                failure = "Select one connected patch of faces for each endpoint.";
                return false;
            }
            int representativeCount = representativeCandidates != null ? representativeCandidates.Count : triangles.Count / 3;
            for (int candidate = 0; candidate < representativeCount; candidate++)
            {
                int f = representativeCandidates != null ? representativeCandidates[candidate] / 3 : candidate;
                if (selected.Contains(f))
                {
                    continue;
                }

                for (int c = 0; c < 3; c++)
                {
                    int v = triangles[(f * 3) + c];
                    Vector3 p = vertices[v];
                    Vector3Int key = new(Mathf.RoundToInt(p.x * 10000f), Mathf.RoundToInt(p.y * 10000f), Mathf.RoundToInt(p.z * 10000f));
                    if (positionIds.TryGetValue(key, out int id))
                    {
                        representatives[id] = v;
                    }
                }
            }
            int first = int.MaxValue;
            foreach (int id in next.Keys)
            {
                first = Mathf.Min(first, id);
            }

            int current = first;
            HashSet<int> visited = new();
            while (visited.Add(current) && next.TryGetValue(current, out int following))
            {
                loop.Add(representatives[current]);
                current = following;
            }
            if (current != first || visited.Count != next.Count || loop.Count != next.Count)
            {
                failure = "The selected patch has a hole or more than one boundary. Fill the selection to make one solid patch.";
                return false;
            }
            return true;
        }

        public static bool TryGetSelectedFacePatch(
      SplineNode node,
      List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
      out SelectedFacePatch patch,
      out string failure)
        {
            patch = null;
            failure =
                "The selected terrain is no longer available. Clear the selection and pick again.";

            if (!node.hasPinnedFace ||
                node.pinnedFaceTile == null)
            {
                return false;
            }

            foreach (DPT_GroundBrushUtility.TerrainTileContext tile in tiles)
            {
                if (tile.gameObject != node.pinnedFaceTile ||
                    tile.mesh == null ||
                    tile.transform == null)
                {
                    continue;
                }

                DPT_MeshQueryCache.Data geometry = DPT_PathEndpointSelection.WorldGeometry(tile.mesh, tile.transform.localToWorldMatrix);
                if (geometry == null)
                {
                    return false;
                }

                int[] patchTriangles = geometry.triangles;
                DPT_MeshQueryCache.Data localGeometry = DPT_PathEndpointSelection.LocalGeometry(tile.mesh);
                Vector3[] patchVertices = localGeometry.vertices;

                List<int> selected =
                    node.pinnedFaceTriangles != null &&
                    node.pinnedFaceTriangles.Count > 0
                        ? node.pinnedFaceTriangles
                        : null;

                bool useSinglePinnedFace =
                    selected == null ||
                    selected.Count == 0;

                int selectedCount =
                    useSinglePinnedFace
                        ? (node.pinnedFaceTriangle >= 0 ? 1 : 0)
                        : selected.Count;

                if (selectedCount == 0)
                {
                    failure =
                        "The selected faces changed. Clear the selection and pick again.";

                    return false;
                }

                if (node.pinnedFaceIndexCount > 0 && node.pinnedFaceIndexCount != patchTriangles.Length)
                {
                    failure = "The mesh topology changed. Clear the selection and pick again.";
                    return false;
                }
                bool hasIdentity = node.pinnedFaceVertexIndices != null && node.pinnedFaceVertexIndices.Count == selectedCount * 3;
                List<int> selectedFaces = useSinglePinnedFace ? new List<int> { node.pinnedFaceTriangle } : selected;
                List<int> cornerIdentities = DPT_PathEndpointSelection.FaceCornerIdentities(localGeometry, selectedFaces);
                if (cornerIdentities == null)
                {
                    failure = "The selected faces changed. Clear the selection and pick again.";
                    return false;
                }

                HashSet<int> protectedVertices =
                    SelectedEndpointProtection(
                        tile.gameObject,
                        tile.mesh);

                for (int i = 0; i < selectedCount; i++)
                {
                    int index =
                        useSinglePinnedFace
                            ? node.pinnedFaceTriangle
                            : selected[i];

                    if (index < 0 ||
                        index >= patchTriangles.Length / 3)
                    {
                        failure =
                            "The selected faces changed. Clear the selection and pick again.";

                        return false;
                    }

                    int triStart = index * 3;

                    for (int c = 0; c < 3; c++)
                    {
                        int vertexIndex =
                            patchTriangles[triStart + c];

                        if (protectedVertices.Contains(vertexIndex))
                        {
                            failure =
                                "The selection touches a protected tile seam. " +
                                "Select faces inside the tile boundary.";

                            return false;
                        }
                    }

                    if (hasIdentity || (node.pinnedFaceCorners != null && node.pinnedFaceCorners.Count == selectedCount * 3))
                    {
                        for (int c = 0; c < 3; c++)
                        {
                            int vertexIndex =
                                patchTriangles[triStart + c];

                            if (vertexIndex < 0 ||
                                vertexIndex >= patchVertices.Length)
                            {
                                failure =
                                    "The selected faces changed. Clear the selection and pick again.";

                                return false;
                            }

                            bool sameVertex = hasIdentity && node.pinnedFaceVertexIndices[(i * 3) + c] == cornerIdentities[(i * 3) + c];
                            if (!sameVertex && (node.pinnedFaceCorners == null || node.pinnedFaceCorners.Count != selectedCount * 3 ||
                                (patchVertices[vertexIndex] -
                                 node.pinnedFaceCorners[(i * 3) + c]).sqrMagnitude >
                                1e-8f))
                            {
                                failure =
                                    "The selected faces changed. Clear the selection and pick again.";

                                return false;
                            }
                        }
                    }
                }

                Vector3[] world = geometry.vertices;
                Bounds selectedBounds = new(world[patchTriangles[selectedFaces[0] * 3]], Vector3.zero);
                foreach (int face in selectedFaces)
                {
                    for (int c = 0; c < 3; c++)
                    {
                        selectedBounds.Encapsulate(world[patchTriangles[(face * 3) + c]]);
                    }
                }

                selectedBounds.Expand(.0004f);
                List<int> representatives = geometry.Query(selectedBounds);
                if (!TryBuildFaceBoundaryCore(
                        world,
                        patchTriangles,
                        selectedFaces,
                        representatives,
                        out List<int> loop,
                        out Vector3 center,
                        out Vector3 normal,
                        out failure))
                {
                    return false;
                }

                List<Vector3> outline =
                    new(loop.Count);

                float radius = 0f;

                foreach (int v in loop)
                {
                    outline.Add(world[v]);

                    radius = Mathf.Max(
                        radius,
                        Vector3.Distance(
                            center,
                            world[v]));
                }

                patch = new SelectedFacePatch
                {
                    tile = tile,
                    triangles = new HashSet<int>(selectedFaces),
                    loop = loop,
                    outline = outline,
                    center = center,
                    normal = normal,
                    radius = radius
                };
                node.pinnedFaceCorners ??= new List<Vector3>(selectedCount * 3);
                node.pinnedFaceVertexIndices ??= new List<int>(selectedCount * 3);
                node.pinnedFaceCorners.Clear(); node.pinnedFaceVertexIndices.Clear();
                foreach (int face in selectedFaces)
                {
                    for (int c = 0; c < 3; c++)
                    {
                        int vertex = patchTriangles[(face * 3) + c];
                        node.pinnedFaceCorners.Add(patchVertices[vertex]);
                    }
                }

                node.pinnedFaceVertexIndices.AddRange(cornerIdentities);
                node.pinnedFaceIndexCount = patchTriangles.Length;
                node.position = center; node.normal = normal;
                if (!node.hasCustomRotation)
                {
                    node.rotation = Quaternion.FromToRotation(Vector3.up, normal);
                }

                return true;
            }

            return false;
        }

        private static bool TryGetPinnedEndpoint(SplineNode node,
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            out DPT_GroundBrushUtility.TerrainTileContext owner, out Vector3 point, out Vector3 normal)
        {
            owner = default; point = node.position; normal = node.normal;
            if (!TryGetSelectedFacePatch(node, tiles, out SelectedFacePatch patch, out _))
            {
                return false;
            }

            owner = patch.tile; point = patch.center; normal = patch.normal;
            return true;
        }

        public sealed class SelectedPathProfile
        {
            public List<Vector2> start;
            public List<Vector2> end;
            public float startWidth;
            public float endWidth;
            internal SelectedFacePatch startPatch, endPatch;
            internal Vector3 startTangent, endTangent, startUp, endUp;
        }

        private static Vector2 ProjectFacePoint(SelectedFacePatch patch, Vector3 tangent, Vector3 refUp, Vector3 point)
        {
            BuildRingFrame(tangent, refUp, out Vector3 right, out Vector3 up);
            Vector3 facing = Vector3.Dot(patch.normal, tangent) < 0f ? -patch.normal : patch.normal;
            Quaternion turn = Quaternion.FromToRotation(facing, tangent);
            Vector3 offset = turn * (point - patch.center);
            return new Vector2(Vector3.Dot(offset, right), Vector3.Dot(offset, up));
        }

        private static List<Vector2> ProjectFaceOutline(SelectedFacePatch patch, Vector3 tangent, Vector3 refUp)
        {
            List<Vector2> result = new();
            foreach (Vector3 point in patch.outline)
            {
                result.Add(ProjectFacePoint(patch, tangent, refUp, point));
            }
            float area = 0f;
            for (int i = 0; i < result.Count; i++)
            {
                Vector2 a = result[i], b = result[(i + 1) % result.Count];
                area += (a.x * b.y) - (b.x * a.y);
            }
            if (area < 0f)
            {
                result.Reverse();
            }

            int anchor = 0;
            for (int i = 1; i < result.Count; i++)
            {
                if (result[i].x > result[anchor].x + 0.0001f ||
                    (Mathf.Abs(result[i].x - result[anchor].x) <= 0.0001f && result[i].y > result[anchor].y))
                {
                    anchor = i;
                }
            }

            List<Vector2> ordered = new();
            for (int i = 0; i < result.Count; i++)
            {
                ordered.Add(result[(i + anchor) % result.Count]);
            }

            return ordered;
        }
        public static void MatchFaceProfileCorners(List<Vector2> a, List<Vector2> b,
            out List<Vector2> matchedA, out List<Vector2> matchedB)
        {
            List<Vector2> Corners(List<Vector2> contour)
            {
                List<Vector2> corners = new(contour);
                bool changed = true;
                while (changed && corners.Count > 3)
                {
                    changed = false;
                    for (int i = 0; i < corners.Count; i++)
                    {
                        Vector2 before = corners[i] - corners[(i + corners.Count - 1) % corners.Count];
                        Vector2 after = corners[(i + 1) % corners.Count] - corners[i];
                        float cross = (before.x * after.y) - (before.y * after.x);
                        if (Mathf.Abs(cross) <= 1e-5f * Mathf.Max(1e-8f, before.magnitude * after.magnitude) && Vector2.Dot(before, after) >= 0f)
                        {
                            corners.RemoveAt(i); changed = true; break;
                        }
                    }
                }
                return corners;
            }
            void AlignContourStart(List<Vector2> reference, List<Vector2> candidate)
            {
                if (reference == null || candidate == null || reference.Count != candidate.Count || reference.Count < 2)
                {
                    return;
                }

                Vector2 Center(List<Vector2> contour)
                {
                    Vector2 c = Vector2.zero;
                    for (int i = 0; i < contour.Count; i++)
                    {
                        c += contour[i];
                    }

                    return c / contour.Count;
                }

                float Scale(List<Vector2> contour, Vector2 center)
                {
                    float sum = 0f;
                    for (int i = 0; i < contour.Count; i++)
                    {
                        sum += (contour[i] - center).sqrMagnitude;
                    }

                    return Mathf.Sqrt(sum / Mathf.Max(1, contour.Count));
                }

                Vector2 refCenter = Center(reference);
                Vector2 candidateCenter = Center(candidate);
                float refScale = Mathf.Max(1e-5f, Scale(reference, refCenter));
                float candidateScale = Mathf.Max(1e-5f, Scale(candidate, candidateCenter));

                int bestShift = 0;
                float bestScore = float.PositiveInfinity;

                for (int shift = 0; shift < candidate.Count; shift++)
                {
                    float score = 0f;
                    for (int i = 0; i < reference.Count; i++)
                    {
                        Vector2 aNorm = (reference[i] - refCenter) / refScale;
                        Vector2 bNorm = (candidate[(i + shift) % candidate.Count] - candidateCenter) / candidateScale;
                        score += (aNorm - bNorm).sqrMagnitude;
                    }

                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestShift = shift;
                    }
                }

                if (bestShift == 0)
                {
                    return;
                }

                List<Vector2> aligned = new(candidate.Count);
                for (int i = 0; i < candidate.Count; i++)
                {
                    aligned.Add(candidate[(i + bestShift) % candidate.Count]);
                }

                candidate.Clear();
                candidate.AddRange(aligned);
            }

            a = Corners(a); b = Corners(b);
            if (a.Count == b.Count)
            {
                AlignContourStart(a, b);
                matchedA = a; matchedB = b;
                return;
            }
            List<float> Parameters(List<Vector2> contour)
            {
                List<float> p = new() { 0f };
                float length = 0f;
                for (int i = 0; i < contour.Count; i++)
                {
                    length += Vector2.Distance(contour[i], contour[(i + 1) % contour.Count]);
                    p.Add(length);
                }
                for (int i = 1; i < p.Count; i++)
                {
                    p[i] /= Mathf.Max(length, 1e-8f);
                }

                return p;
            }
            Vector2 Sample(List<Vector2> contour, List<float> p, float t)
            {
                for (int i = 0; i < contour.Count; i++)
                {
                    if (t <= p[i + 1])
                    {
                        return Vector2.Lerp(contour[i], contour[(i + 1) % contour.Count],
                        (t - p[i]) / Mathf.Max(1e-8f, p[i + 1] - p[i]));
                    }
                }

                return contour[0];
            }
            List<float> pa = Parameters(a), pb = Parameters(b);
            List<float> all = new(pa); all.AddRange(pb); all.Sort();
            matchedA = new List<Vector2>(); matchedB = new List<Vector2>();
            float previous = -1f;
            foreach (float t in all)
            {
                if (t >= 1f - 1e-6f || t - previous < 1e-6f)
                {
                    continue;
                }

                matchedA.Add(Sample(a, pa, t)); matchedB.Add(Sample(b, pb, t));
                previous = t;
            }

            AlignContourStart(matchedA, matchedB);
        }

        private static SelectedPathProfile CreateSelectedPathProfile(List<SplineNode> nodes,
            SelectedFacePatch startPatch, SelectedFacePatch endPatch)
        {
            if (startPatch == null && endPatch == null)
            {
                return null;
            }

            List<(float distance, float t, Vector3 pos)> lut = DPT_SurfaceSplineUtility.BuildArcLengthLUT(nodes, false, 12);
            if (lut.Count < 2)
            {
                return null;
            }

            Vector3 startTangent = (lut[1].pos - lut[0].pos).normalized;
            Vector3 endTangent = (lut[^1].pos - lut[^2].pos).normalized;
            Vector3 startUp = DPT_SurfaceSplineUtility.EvaluateRotation(0f, nodes, false) * Vector3.up;
            Vector3 endUp = DPT_SurfaceSplineUtility.EvaluateRotation(1f, nodes, false) * Vector3.up;
            List<Vector2> a = startPatch != null ? ProjectFaceOutline(startPatch, startTangent, startUp) : null;
            List<Vector2> b = endPatch != null ? ProjectFaceOutline(endPatch, endTangent, endUp) : null;
            a ??= new List<Vector2>(b);
            b ??= new List<Vector2>(a);
            MatchFaceProfileCorners(a, b, out List<Vector2> matchedA, out List<Vector2> matchedB);
            return new SelectedPathProfile
            {
                start = matchedA,
                end = matchedB,
                startWidth = startPatch != null ? nodes[0].widthMultiplier : nodes[^1].widthMultiplier,
                endWidth = endPatch != null ? nodes[^1].widthMultiplier : nodes[0].widthMultiplier,
                startPatch = startPatch,
                endPatch = endPatch,
                startTangent = startTangent,
                endTangent = endTangent,
                startUp = startUp,
                endUp = endUp
            };
        }

        public static SelectedPathProfile GetSelectedPathProfile(List<SplineNode> nodes,
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles)
        {
            if (nodes == null || nodes.Count < 2)
            {
                return null;
            }

            SelectedFacePatch start = null, end = null;
            return nodes[0].hasPinnedFace && !TryGetSelectedFacePatch(nodes[0], tiles, out start, out _)
                ? null
                : nodes[^1].hasPinnedFace && !TryGetSelectedFacePatch(nodes[^1], tiles, out end, out _)
                ? null
                : CreateSelectedPathProfile(nodes, start, end);
        }

        public static List<Vector3> BuildSelectedFaceRing(SelectedPathProfile profile, Vector3 center,
            Vector3 tangent, Vector3 refUp, float t, float widthMultiplier, out Vector3 nextUp)
        {
            BuildRingFrame(tangent, refUp, out Vector3 right, out Vector3 up);
            nextUp = up;
            float scale = widthMultiplier / Mathf.Max(0.1f, Mathf.Lerp(profile.startWidth, profile.endWidth, t));
            List<Vector3> ring = new(profile.start.Count);
            for (int i = 0; i < profile.start.Count; i++)
            {
                Vector2 p = Vector2.Lerp(profile.start[i], profile.end[i], t) * scale;
                ring.Add(center + (right * p.x) + (up * p.y));
            }
            return ring;
        }

        private static void ConnectSelectedEndpoint(Mesh mesh, Transform transform, List<int> mouth, List<int> ring,
            SelectedPathProfile profile, bool atEnd, bool outwardFacing)
        {
            SelectedFacePatch patch = atEnd ? profile.endPatch : profile.startPatch;
            List<Vector2> contour = atEnd ? profile.end : profile.start;
            Vector3 tangent = atEnd ? profile.endTangent : profile.startTangent;
            Vector3 up = atEnd ? profile.endUp : profile.startUp;
            Vector3[] vertices = mesh.vertices;
            var ordered = new List<(int vertex, float parameter)>(mouth.Count);
            foreach (int vertex in mouth)
            {
                Vector2 p = ProjectFacePoint(patch, tangent, up, transform.TransformPoint(vertices[vertex]));
                float bestDistance = float.PositiveInfinity, parameter = 0f;
                for (int edge = 0; edge < contour.Count; edge++)
                {
                    Vector2 a = contour[edge], delta = contour[(edge + 1) % contour.Count] - a;
                    float f = delta.sqrMagnitude > 1e-12f ? Mathf.Clamp01(Vector2.Dot(p - a, delta) / delta.sqrMagnitude) : 0f;
                    float distance = (p - a - (f * delta)).sqrMagnitude;
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        parameter = (edge + f) / contour.Count;
                    }
                }
                if (parameter >= 1f - 1e-6f)
                {
                    parameter = 0f;
                }

                ordered.Add((vertex, parameter));
            }
            ordered.Sort((a, b) => a.parameter.CompareTo(b.parameter));
            var aLoop = new List<int>(); var aParameters = new List<float>();
            var bLoop = new List<int>(); var bParameters = new List<float>();
            foreach ((int vertex, float parameter) in ordered) { (atEnd ? bLoop : aLoop).Add(vertex); (atEnd ? bParameters : aParameters).Add(parameter); }
            for (int i = 0; i < ring.Count; i++) { (atEnd ? aLoop : bLoop).Add(ring[i]); (atEnd ? aParameters : bParameters).Add(i / (float)ring.Count); }
            List<int> triangles = new(mesh.triangles);
            void Add(int a, int b, int c)
            {
                if (Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]).sqrMagnitude < 1e-14f)
                {
                    return;
                }

                triangles.Add(a); triangles.Add(outwardFacing ? b : c); triangles.Add(outwardFacing ? c : b);
            }
            int ia = 0, ib = 0;
            while (ia < aLoop.Count || ib < bLoop.Count)
            {
                float nextA = ia + 1 < aLoop.Count ? aParameters[ia + 1] : ia < aLoop.Count ? 1f : float.PositiveInfinity;
                float nextB = ib + 1 < bLoop.Count ? bParameters[ib + 1] : ib < bLoop.Count ? 1f : float.PositiveInfinity;
                int a = aLoop[ia % aLoop.Count], b = bLoop[ib % bLoop.Count];
                if (Mathf.Abs(nextA - nextB) < 1e-6f)
                {
                    int an = aLoop[(ia + 1) % aLoop.Count], bn = bLoop[(ib + 1) % bLoop.Count];
                    Add(a, an, b); Add(an, bn, b); ia++; ib++;
                }
                else if (nextA < nextB) { Add(a, aLoop[(ia + 1) % aLoop.Count], b); ia++; }
                else { Add(a, bLoop[(ib + 1) % bLoop.Count], b); ib++; }
            }
            mesh.SetTriangles(triangles, 0);
        }

        private static bool ResolveBridgeEndpoint(SplineNode node,
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            out DPT_GroundBrushUtility.TerrainTileContext owner, out Vector3 point, out Vector3 normal)
        {
            return node.hasPinnedFace
                ? TryGetPinnedEndpoint(node, tiles, out owner, out point, out normal)
                : FindBridgeEndpoint(node.position, tiles, 0.25f, out owner, out point, out normal);
        }
        private static bool RebindSelectedFaces(SplineNode node)
        {
            if (!node.hasPinnedFace)
            {
                return true;
            }

            if (node.pinnedFaceTile == null || !node.pinnedFaceTile.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null)
            {
                return false;
            }

            List<Vector3> saved = node.pinnedFaceCorners;
            if (saved == null || saved.Count == 0)
            {
                return true;
            }

            Vector3[] vertices = filter.sharedMesh.vertices;
            int[] triangles = filter.sharedMesh.triangles;
            List<int> rebound = new();
            List<Vector3> corners = new();
            for (int i = 0; i < saved.Count; i += 3)
            {
                int found = -1;
                for (int f = 0; f < triangles.Length / 3 && found < 0; f++)
                {
                    if (rebound.Contains(f))
                    {
                        continue;
                    }

                    for (int offset = 0; offset < 3; offset++)
                    {
                        bool match = true;
                        for (int c = 0; c < 3; c++)
                        {
                            if ((vertices[triangles[(f * 3) + ((c + offset) % 3)]] - saved[i + c]).sqrMagnitude > 1e-8f) { match = false; break; }
                        }

                        if (match) { found = f; break; }
                    }
                }
                if (found < 0)
                {
                    return false;
                }

                rebound.Add(found);
                for (int c = 0; c < 3; c++)
                {
                    corners.Add(vertices[triangles[(found * 3) + c]]);
                }
            }
            node.pinnedFaceTriangles = rebound;
            node.pinnedFaceTriangle = rebound[0];
            node.pinnedFaceCorners = corners;
            node.pinnedFaceVertexIndices = DPT_PathEndpointSelection.FaceCornerIdentities(DPT_PathEndpointSelection.LocalGeometry(filter.sharedMesh), rebound);
            node.pinnedFaceIndexCount = triangles.Length;
            return true;
        }

        public static List<TunnelPathSample> ValidateBridgePath(
            List<SplineNode> nodes, bool isClosed, float radius,
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles)
        {
            List<TunnelPathSample> samples = new();
            if (nodes == null || nodes.Count < 2)
            {
                return samples;
            }

            nodes = CopyVolumePath(nodes);
            List<BridgeTerrainSurface> terrain = CaptureBridgeTerrain(tiles);
            float startRadius = radius * Mathf.Max(0.1f, nodes[0].widthMultiplier);
            float endRadius = radius * Mathf.Max(0.1f, nodes[^1].widthMultiplier);
            bool validAttachments = true;
            if (nodes[0].hasPinnedFace)
            {
                if (TryGetSelectedFacePatch(nodes[0], tiles, out SelectedFacePatch patch, out _)) { nodes[0].position = patch.center; startRadius = patch.radius; }
                else
                {
                    validAttachments = false;
                }
            }
            if (nodes[^1].hasPinnedFace)
            {
                if (TryGetSelectedFacePatch(nodes[^1], tiles, out SelectedFacePatch patch, out _)) { nodes[^1].position = patch.center; endRadius = patch.radius; }
                else
                {
                    validAttachments = false;
                }
            }
            List<(float distance, float t, Vector3 pos)> lut = DPT_SurfaceSplineUtility.BuildArcLengthLUT(nodes, isClosed, 16);
            if (lut.Count < 2)
            {
                return samples;
            }

            float length = lut[^1].distance;
            for (int i = 0; i < lut.Count; i++)
            {
                Vector3 tangent = (lut[Mathf.Min(i + 1, lut.Count - 1)].pos - lut[Mathf.Max(0, i - 1)].pos).normalized;
                bool attachment = lut[i].distance < startRadius * 1.5f || length - lut[i].distance < endRadius * 1.5f;
                bool covered = IsInsideBridgeTerrain(lut[i].pos, terrain, out float cover);
                samples.Add(new TunnelPathSample(lut[i].pos, tangent, !isClosed && validAttachments && (attachment || !covered), cover));
            }
            return samples;
        }


        public static bool CreateBridgeAlongPath(
            List<SplineNode> nodes, bool isClosed, float radius,
            GroundBrushSettings settings, DPT_BiomeLibrary library,
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            out string failureReason, BridgeProfileShape profileShape = BridgeProfileShape.FlatDeck)
        {
            failureReason = null;
            if (nodes == null || nodes.Count < 2 || isClosed || radius <= 0f || tiles == null || tiles.Count == 0)
            {
                failureReason = "Use an open path with at least two nodes, starting and ending on terrain surfaces.";
                return false;
            }
            SelectedFacePatch selectedStart = null, selectedEnd = null;
            if (nodes[0].hasPinnedFace && !TryGetSelectedFacePatch(nodes[0], tiles, out selectedStart, out failureReason))
            {
                return false;
            }

            if (nodes[^1].hasPinnedFace && !TryGetSelectedFacePatch(nodes[^1], tiles, out selectedEnd, out failureReason))
            {
                return false;
            }

            if (!ResolveBridgeEndpoint(nodes[0], tiles, out DPT_GroundBrushUtility.TerrainTileContext startTile, out Vector3 start, out Vector3 startNormal) ||
                !ResolveBridgeEndpoint(nodes[^1], tiles, out DPT_GroundBrushUtility.TerrainTileContext endTile, out Vector3 end, out Vector3 endNormal))
            {
                failureReason = "Place both end nodes on exterior terrain surfaces. If faces are selected, repick them after changing the mesh topology.";
                return false;
            }
            float startRadius = selectedStart != null ? selectedStart.radius : radius * Mathf.Max(0.1f, nodes[0].widthMultiplier);
            float endRadius = selectedEnd != null ? selectedEnd.radius : radius * Mathf.Max(0.1f, nodes[^1].widthMultiplier);
            if (!nodes[0].hasPinnedFace && !nodes[^1].hasPinnedFace && Vector3.Distance(start, end) <= startRadius + endRadius)
            {
                failureReason = "The bridge attachment footprints overlap. Separate the ends or reduce the radius.";
                return false;
            }
            List<SplineNode> path = CopyVolumePath(nodes);
            path[0].position = start; path[^1].position = end;
            List<(float distance, float t, Vector3 pos)> lut = DPT_SurfaceSplineUtility.BuildArcLengthLUT(path, false, 16);
            if (lut.Count < 2 || lut[^1].distance < 0.01f)
            {
                failureReason = "The bridge path is too short.";
                return false;
            }
            Vector3 departure = (lut[1].pos - start).normalized;
            Vector3 arrival = (end - lut[^2].pos).normalized;
            if (Vector3.Dot(departure, startNormal) <= 0.01f || Vector3.Dot(arrival, endNormal) >= -0.01f)
            {
                failureReason = "The path must leave the first surface and approach the last from outside. Lift the intermediate nodes or adjust the end handles.";
                return false;
            }
            List<BridgeTerrainSurface> terrain = CaptureBridgeTerrain(tiles);
            for (int i = 1; i < lut.Count - 1; i++)
            {
                float distance = lut[i].distance;
                if (distance < startRadius * 1.5f || lut[^1].distance - distance < endRadius * 1.5f)
                {
                    continue;
                }

                if (IsInsideBridgeTerrain(lut[i].pos, terrain, out _))
                {
                    failureReason = "The bridge route passes through terrain. Move it into open air or use Tunnel Mode.";
                    return false;
                }
            }

            return CarveSingleTunnel(path, radius, false, settings, library, tiles,
                out failureReason, TunnelProfileShape.Circle, false, exterior: true,
                bridgeStartTile: startTile, bridgeEndTile: endTile, bridgeShape: profileShape);
        }
        public static bool CarveTunnelAlongPath(
              List<SplineNode> nodes,
              bool isClosed,
              float tunnelRadius,
              float minCoverDepth,
              bool paintWhileCarving,
              GroundBrushSettings brushSettings,
              DPT_BiomeLibrary library,
              List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
              out string failureReason,
              TunnelProfileShape profileShape = TunnelProfileShape.Circle)
        {
            failureReason = null;

            if (nodes == null || nodes.Count < 2)
            {
                failureReason = "Place at least 2 path nodes first.";
                return false;
            }

            if (isClosed)
            {
                failureReason = "Closed-loop tunnel paths aren't supported - a tunnel needs a distinct entrance and exit.";
                return false;
            }

            if (tiles == null || tiles.Count == 0)
            {
                failureReason = "No sculptable terrain tiles found.";
                return false;
            }

            List<SplineNode> resolvedNodes = CopyVolumePath(nodes);
            foreach (SplineNode endpoint in new[] { resolvedNodes[0], resolvedNodes[^1] })
            {
                if (endpoint.hasPinnedFace)
                {
                    if (!TryGetSelectedFacePatch(endpoint, tiles, out SelectedFacePatch patch, out failureReason))
                    {
                        return false;
                    }

                    endpoint.position = patch.center;
                    endpoint.normal = patch.normal;
                }
                else if (TryResolveAutomaticTunnelMouth(
                    endpoint,
                    tunnelRadius,
                    tiles,
                    out _,
                    out Vector3 surfacePoint,
                    out Vector3 surfaceNormal))
                {
                    endpoint.position = surfacePoint;
                    endpoint.normal = surfaceNormal;
                }
            }
            nodes = resolvedNodes;

            List<List<SplineNode>> tunnelGroups = ExtractTunnelNodeGroups(nodes, tiles);
            if (tunnelGroups.Count == 0)
            {
                failureReason = "No underground tunnel sections found along this path. Ensure the path passes through terrain.";
                return false;
            }

            float mouthClearance = tunnelRadius * 1.5f;

            for (int g = 0; g < tunnelGroups.Count; g++)
            {
                List<SplineNode> grp = tunnelGroups[g];
                bool hasEndCover = TryGetCoverDepth(grp[^1].position, tiles, out float endCover);
                _ = hasEndCover && (endCover >= minCoverDepth);
                List<TunnelPathSample> grpSamples = ValidateTunnelPath(grp, false, minCoverDepth, mouthClearance, tiles, 10);
                int invalidCount = 0;
                for (int s = 0; s < grpSamples.Count; s++)
                {
                    if (!grpSamples[s].isValid)
                    {
                        invalidCount++;
                    }
                }

                if (invalidCount > 0)
                {
                    float invalidPct = invalidCount / (float)grpSamples.Count * 100f;
                    failureReason = $"Tunnel section #{g + 1} passes too close to the surface along {invalidPct:F0}% of its length. " +
                        "Lower the offending node(s) or reduce Min Cover Depth.";
                    return false;
                }
            }

            for (int g = 0; g < tunnelGroups.Count; g++)
            {
                List<SplineNode> grp = tunnelGroups[g];
                bool endIsAutomaticSurfaceMouth =
                    TryResolveAutomaticTunnelMouth(
                        grp[^1],
                        tunnelRadius,
                        tiles,
                        out _,
                        out Vector3 resolvedExitPoint,
                        out Vector3 resolvedExitNormal);

                if (endIsAutomaticSurfaceMouth)
                {
                    grp[^1].position = resolvedExitPoint;
                    grp[^1].normal = resolvedExitNormal;
                }

                bool hasEndCover = TryGetCoverDepth(grp[^1].position, tiles, out float endCover);
                bool isDeadEnd =
                    !grp[^1].hasPinnedFace &&
                    !endIsAutomaticSurfaceMouth &&
                    hasEndCover &&
                    (endCover >= minCoverDepth);

                if (g > 0 && (!RebindSelectedFaces(grp[0]) || !RebindSelectedFaces(grp[^1])))
                {
                    failureReason = "A previous tunnel section intersects the selected endpoint faces. Separate the sections.";
                    return false;
                }
                if (!CarveSingleTunnel(grp, tunnelRadius, paintWhileCarving, brushSettings, library, tiles, out string secFailure, profileShape, isDeadEnd))
                {
                    failureReason = $"Failed carving tunnel section #{g + 1}: {secFailure}";
                    return false;
                }
            }

            return true;
        }

        private static HashSet<int> PrepareTunnelMouthCorners(Mesh mesh, Transform transform, List<int>[] loops)
        {
            static Vector3Int Key(Vector3 p)
            {
                return new(Mathf.RoundToInt(p.x * 10000f),
                Mathf.RoundToInt(p.y * 10000f), Mathf.RoundToInt(p.z * 10000f));
            }

            Vector3[] vertices = mesh.vertices;
            var loopKeys = new List<Vector3Int>[loops.Length];
            var rimKeys = new HashSet<Vector3Int>();
            for (int l = 0; l < loops.Length; l++)
            {
                loopKeys[l] = new();
                foreach (int vertex in loops[l])
                {
                    Vector3Int key = Key(vertices[vertex]); loopKeys[l].Add(key); _ = rimKeys.Add(key);
                }
            }
            int[] triangles = mesh.triangles;
            var faces = new HashSet<int>();
            for (int t = 0; t < triangles.Length; t += 3)
            {
                if (rimKeys.Contains(Key(vertices[triangles[t]])) ||
                    rimKeys.Contains(Key(vertices[triangles[t + 1]])) ||
                    rimKeys.Contains(Key(vertices[triangles[t + 2]])))
                {
                    _ = faces.Add(t / 3);
                }
            }

            _ = DPT_SurfaceVertexSharing.PrepareFaces(mesh, transform, faces);
            vertices = mesh.vertices;
            var rendered = new Dictionary<Vector3Int, int>();
            foreach (int vertex in mesh.triangles)
            {
                Vector3Int key = Key(vertices[vertex]);
                if (rimKeys.Contains(key) && !rendered.ContainsKey(key))
                {
                    rendered.Add(key, vertex);
                }
            }
            for (int l = 0; l < loops.Length; l++)
            {
                for (int i = 0; i < loops[l].Count; i++)
                {
                    loops[l][i] = rendered[loopKeys[l][i]];
                }
            }

            return faces;
        }

        private static bool CarveSingleTunnel(
            List<SplineNode> nodes,
            float tunnelRadius,
            bool paintWhileCarving,
            GroundBrushSettings brushSettings,
            DPT_BiomeLibrary library,
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            out string failureReason,
            TunnelProfileShape profileShape,
            bool isDeadEnd, bool exterior = false,
            DPT_GroundBrushUtility.TerrainTileContext? bridgeStartTile = null,
            DPT_GroundBrushUtility.TerrainTileContext? bridgeEndTile = null,
            BridgeProfileShape bridgeShape = BridgeProfileShape.FlatDeck)
        {
            failureReason = null;

            List<(float distance, float t, Vector3 pos)> lut = DPT_SurfaceSplineUtility.BuildArcLengthLUT(nodes, false, 12);
            if (lut.Count < 2 || lut[^1].distance < 0.01f)
            {
                failureReason = "Path is too short to carve.";
                return false;
            }

            float totalLength = lut[^1].distance;

            float entranceRadius = tunnelRadius * Mathf.Max(0.1f, nodes[0].widthMultiplier);
            float exitRadius = tunnelRadius * Mathf.Max(0.1f, nodes[^1].widthMultiplier);
            float exitPunchRadius =
                !exterior && !nodes[^1].hasPinnedFace
                    ? exitRadius * 1.20f
                    : exitRadius;

            DPT_GroundBrushUtility.TerrainTileContext headTile = bridgeStartTile ?? FindClosestTile(nodes[0].position, tiles);
            DPT_GroundBrushUtility.TerrainTileContext exitTileContext = bridgeEndTile ?? FindClosestTile(nodes[^1].position, tiles);
            SelectedFacePatch startPatch = null, endPatch = null;
            if (nodes[0].hasPinnedFace && !TryGetSelectedFacePatch(nodes[0], tiles, out startPatch, out failureReason))
            {
                return false;
            }
            if (!isDeadEnd && nodes[^1].hasPinnedFace && !TryGetSelectedFacePatch(nodes[^1], tiles, out endPatch, out failureReason))
            {
                return false;
            }
            if (startPatch != null)
            {
                headTile = startPatch.tile;
            }

            if (endPatch != null)
            {
                exitTileContext = endPatch.tile;
            }

            if (startPatch != null && endPatch != null && headTile.mesh == exitTileContext.mesh &&
                startPatch.triangles.Overlaps(endPatch.triangles))
            {
                failureReason = "Start and end face selections must not overlap.";
                return false;
            }
            if (startPatch != null && endPatch != null)
            {
                foreach (Vector3 a in startPatch.outline)
                {
                    foreach (Vector3 b in endPatch.outline)
                    {
                        if ((a - b).sqrMagnitude < 1e-8f)
                        {
                            failureReason = "Start and end face selections must have separate boundaries.";
                            return false;
                        }
                    }
                }
            }

            if (headTile.mesh == exitTileContext.mesh && startPatch == null != (endPatch == null) &&
                Vector3.Distance(nodes[0].position, nodes[^1].position) <=
                (startPatch != null ? startPatch.radius : entranceRadius) + (endPatch != null ? endPatch.radius : exitPunchRadius))
            {
                failureReason = "The automatic opening overlaps the selected faces. Move it farther away or select its faces too.";
                return false;
            }

            if (headTile.mesh == null || headTile.transform == null)
            {
                failureReason = "Could not find a terrain tile at the entrance point.";
                return false;
            }

            if (exitTileContext.mesh == null || exitTileContext.transform == null)
            {
                failureReason = "Could not find a terrain tile at the exit point.";
                return false;
            }

            bool isCrossTile = exitTileContext.gameObject != headTile.gameObject;

            DPT_UndoUtility.RecordTileUndo(headTile, "Carve Tunnel Path");
            if (isCrossTile)
            {
                DPT_UndoUtility.RecordTileUndo(exitTileContext, "Carve Tunnel Path");
            }

            HashSet<string> featureFolders = new();
            foreach (GameObject tile in new[] { headTile.gameObject, exitTileContext.gameObject })
            {
                string folder = DPT_TileSeamLedger.GetTerrainFolderForTile(tile);
                if (!string.IsNullOrEmpty(folder) && featureFolders.Add(folder))
                {
                    DPT_TileSeamLedger.RecordLedgerUndo(folder, exterior ? "Create Bridge" : "Carve Tunnel Path");
                }
            }

            int[] savedHeadTris = (int[])headTile.mesh.triangles.Clone();
            Vector3[] savedHeadVerts = (Vector3[])headTile.mesh.vertices.Clone();
            int[] savedExitTris = isCrossTile ? (int[])exitTileContext.mesh.triangles.Clone() : null;
            Vector3[] savedExitVerts = isCrossTile ? (Vector3[])exitTileContext.mesh.vertices.Clone() : null;

            void RollbackHoles()
            {
                headTile.mesh.vertices = savedHeadVerts;
                headTile.mesh.triangles = savedHeadTris;
                if (isCrossTile && exitTileContext.mesh != null)
                {
                    exitTileContext.mesh.vertices = savedExitVerts;
                    exitTileContext.mesh.triangles = savedExitTris;
                }
            }
            void RemovePatchFaces(Mesh mesh, HashSet<int> removed)
            {
                int[] original = mesh.triangles;
                List<int> kept = new(original.Length);
                for (int face = 0; face < original.Length / 3; face++)
                {
                    if (!removed.Contains(face))
                    {
                        kept.Add(original[face * 3]); kept.Add(original[(face * 3) + 1]); kept.Add(original[(face * 3) + 2]);
                    }
                }

                mesh.triangles = kept.ToArray();
            }
            if (startPatch != null && endPatch != null && !isCrossTile)
            {
                HashSet<int> removed = new(startPatch.triangles);
                removed.UnionWith(endPatch.triangles);
                RemovePatchFaces(headTile.mesh, removed);
            }
            else
            {
                if (startPatch != null)
                {
                    RemovePatchFaces(headTile.mesh, startPatch.triangles);
                }

                if (endPatch != null)
                {
                    RemovePatchFaces(exitTileContext.mesh, endPatch.triangles);
                }
            }

            List<int> headLoop = startPatch != null ? startPatch.loop : DPT_SurfaceSculptUtility.PunchHoleInMesh(headTile.mesh, nodes[0].position, entranceRadius, headTile.transform, protectPermanentBorders: !exterior);
            if (startPatch == null && (headLoop == null || headLoop.Count < 3))
            {
                headLoop = DPT_SurfaceSculptUtility.ExtractBoundaryLoop(headTile.mesh, nodes[0].position, entranceRadius * 1.25f, headTile.transform);
            }
            if (headLoop == null || headLoop.Count < 3)
            {
                RollbackHoles();
                failureReason = "Couldn't cut a clean entrance hole here - try a different entrance point or a different radius.";
                return false;
            }

            List<int> exitMouthLoop = null;
            List<int> exitLoop = null;
            List<Vector3> exitWorldPositions = null;

            if (!isDeadEnd)
            {
                if (isCrossTile)
                {
                    exitMouthLoop = endPatch != null ? endPatch.loop : DPT_SurfaceSculptUtility.PunchHoleInMesh(exitTileContext.mesh, nodes[^1].position, exitPunchRadius, exitTileContext.transform, protectPermanentBorders: !exterior);
                    if (endPatch == null && (exitMouthLoop == null || exitMouthLoop.Count < 3))
                    {
                        exitMouthLoop = DPT_SurfaceSculptUtility.ExtractBoundaryLoop(exitTileContext.mesh, nodes[^1].position, exitPunchRadius * 1.25f, exitTileContext.transform);
                    }
                    if (exitMouthLoop == null || exitMouthLoop.Count < 3)
                    {
                        RollbackHoles();
                        failureReason = "Couldn't cut a clean exit hole here - try a different exit point or a different radius.";
                        return false;
                    }

                    Vector3[] exitVerts = exitTileContext.mesh.vertices;
                    Matrix4x4 exitL2W = exitTileContext.transform.localToWorldMatrix;
                    exitWorldPositions = new List<Vector3>(exitMouthLoop.Count);
                    for (int i = 0; i < exitMouthLoop.Count; i++)
                    {
                        exitWorldPositions.Add(exitL2W.MultiplyPoint3x4(exitVerts[exitMouthLoop[i]]));
                    }

                }
                else
                {
                    exitMouthLoop = endPatch != null ? endPatch.loop : DPT_SurfaceSculptUtility.PunchHoleInMesh(headTile.mesh, nodes[^1].position, exitPunchRadius, headTile.transform, protectPermanentBorders: !exterior);
                    if (endPatch == null && (exitMouthLoop == null || exitMouthLoop.Count < 3))
                    {
                        exitMouthLoop = DPT_SurfaceSculptUtility.ExtractBoundaryLoop(headTile.mesh, nodes[^1].position, exitPunchRadius * 1.25f, headTile.transform);
                    }
                    if (exitMouthLoop == null || exitMouthLoop.Count < 3)
                    {
                        RollbackHoles();
                        failureReason = "Couldn't cut a clean exit hole here - try a different exit point or a different radius.";
                        return false;
                    }

                    exitLoop = exitMouthLoop;
                }
            }

            HashSet<int> mouthSurfaceFaces = new();
            if (!exterior && brushSettings != null && brushSettings.pipelineMode != SurfacePipelineMode.DirectVertexColor)
            {
                mouthSurfaceFaces = PrepareTunnelMouthCorners(headTile.mesh, headTile.transform,
                    isCrossTile || isDeadEnd ? new[] { headLoop } : new[] { headLoop, exitMouthLoop });
            }

            int origHeadVertCount = headTile.mesh.vertexCount;
            Color32[] origHeadColors = (Color32[])headTile.mesh.colors32.Clone();
            List<Vector4> origHeadUV2 = new();
            headTile.mesh.GetUVs(2, origHeadUV2);

            if (isCrossTile && !isDeadEnd)
            {
                exitLoop = exterior
                    ? AppendRingVertices(
                        headTile.mesh,
                        headTile.transform,
                        exitWorldPositions,
                        brushSettings,
                        library,
                        exitTileContext.mesh,
                        exitMouthLoop)
                    : AppendRingVertices(
                        headTile.mesh,
                        headTile.transform,
                        exitWorldPositions,
                        brushSettings,
                        library);
            }

            int firstSpanTriangle = headTile.mesh.triangles.Length / 3;
            int minimumRings = startPatch != null || endPatch != null ? Mathf.Max(2, (nodes.Count - 1) * 2) : exterior ? 2 : 0;
            int numIntermediateRings = Mathf.Clamp(Mathf.RoundToInt(totalLength / Mathf.Max(0.5f, tunnelRadius)) - 1, minimumRings, 200);
            int ringVertexCount = Mathf.Clamp(Mathf.Max(headLoop.Count, isDeadEnd ? 12 : (exitLoop != null ? exitLoop.Count : 12)), 8, 20);
            SelectedPathProfile selectedProfile = CreateSelectedPathProfile(nodes, startPatch, endPatch);

            List<int> previousLoop = headLoop;
            Vector3 initialTangent = lut.Count > 1 ? (lut[1].pos - lut[0].pos).normalized : Vector3.forward;
            Quaternion startRot = DPT_SurfaceSplineUtility.EvaluateRotation(0f, nodes, false);
            Vector3 currentUp = startRot * Vector3.up;
            if (Mathf.Abs(Vector3.Dot(initialTangent, currentUp)) > 0.99f)
            {
                currentUp = Mathf.Abs(Vector3.Dot(initialTangent, Vector3.up)) < 0.99f
                    ? Vector3.Cross(initialTangent, Vector3.up).normalized
                    : Vector3.Cross(initialTangent, Vector3.right).normalized;
            }

            for (int r = 1; r <= numIntermediateRings; r++)
            {
                float tNorm = r / (float)(numIntermediateRings + 1);
                float dist = totalLength * tNorm;
                tNorm = DPT_SurfaceSplineUtility.GetParameterAtDistance(dist, false, totalLength, lut);
                Vector3 ringCenter = DPT_SurfaceSplineUtility.GetPointAtDistance(dist, nodes, false, totalLength, lut);

                float widthMul = DPT_SurfaceSplineUtility.EvaluateWidthMultiplier(tNorm, nodes, false);
                float localRadius = tunnelRadius * widthMul;

                float sampleDelta = Mathf.Min(0.1f, totalLength * 0.01f);
                Vector3 aheadPos = DPT_SurfaceSplineUtility.GetPointAtDistance(Mathf.Min(totalLength, dist + sampleDelta), nodes, false, totalLength, lut);
                Vector3 behindPos = DPT_SurfaceSplineUtility.GetPointAtDistance(Mathf.Max(0f, dist - sampleDelta), nodes, false, totalLength, lut);
                Vector3 ringTangent = (aheadPos - behindPos).sqrMagnitude > 0.0001f ? (aheadPos - behindPos).normalized : initialTangent;

                Quaternion ringRot = DPT_SurfaceSplineUtility.EvaluateRotation(tNorm, nodes, false);
                Vector3 rotUp = ringRot * Vector3.up;
                if (Mathf.Abs(Vector3.Dot(ringTangent, rotUp)) < 0.95f)
                {
                    currentUp = rotUp;
                }

                List<Vector3> ringPositions = selectedProfile != null
                    ? BuildSelectedFaceRing(selectedProfile, ringCenter, ringTangent, rotUp, tNorm, widthMul, out currentUp)
                    : exterior
                    ? BuildBridgeRing(ringCenter, ringTangent, currentUp, localRadius, ringVertexCount, bridgeShape, out currentUp)
                    : BuildRing(ringCenter, ringTangent, currentUp, localRadius, ringVertexCount, profileShape, out currentUp);
                List<int> ringIndices = AppendRingVertices(headTile.mesh, headTile.transform, ringPositions, brushSettings, library);

                if (r > 1)
                {
                    ConnectPathRings(headTile.mesh, previousLoop, ringIndices, exterior);
                }
                else if (selectedProfile?.startPatch != null)
                {
                    ConnectSelectedEndpoint(headTile.mesh, headTile.transform, previousLoop, ringIndices, selectedProfile, false, exterior);
                }
                else
                {
                    DPT_SurfaceSculptUtility.BridgeBoundaryLoops(
                        headTile.mesh, previousLoop, ringIndices, headTile.transform, 0, false, outwardFacing: exterior);
                }

                previousLoop = ringIndices;
            }

            if (isDeadEnd)
            {
                Vector3 finalRingCenter = nodes[^1].position;
                float finalWidthMul = nodes[^1].widthMultiplier;
                float finalRadius = tunnelRadius * Mathf.Max(0.1f, finalWidthMul);
                Vector3 finalTangent = lut.Count > 1 ? (lut[^1].pos - lut[^2].pos).normalized : initialTangent;

                Quaternion finalRot = DPT_SurfaceSplineUtility.EvaluateRotation(1f, nodes, false);
                Vector3 finalRotUp = finalRot * Vector3.up;
                if (Mathf.Abs(Vector3.Dot(finalTangent, finalRotUp)) < 0.95f)
                {
                    currentUp = finalRotUp;
                }

                List<Vector3> finalRingPositions = selectedProfile != null
                    ? BuildSelectedFaceRing(selectedProfile, finalRingCenter, finalTangent, finalRotUp, 1f, finalWidthMul, out _)
                    : BuildRing(finalRingCenter, finalTangent, currentUp, finalRadius, ringVertexCount, profileShape, out _);
                List<int> finalRingIndices = AppendRingVertices(headTile.mesh, headTile.transform, finalRingPositions, brushSettings, library);

                if (numIntermediateRings > 0)
                {
                    ConnectPathRings(headTile.mesh, previousLoop, finalRingIndices, exterior);
                }
                else
                {
                    DPT_SurfaceSculptUtility.BridgeBoundaryLoops(
                        headTile.mesh, previousLoop, finalRingIndices, headTile.transform, 0, false, outwardFacing: exterior);
                }

                List<Vector3> centerVertexList = new() { finalRingCenter };
                List<int> centerVertexIndices = AppendRingVertices(headTile.mesh, headTile.transform, centerVertexList, brushSettings, library);
                int centerIdx = centerVertexIndices[0];

                List<int> meshTris = new(headTile.mesh.triangles);
                int rCount = finalRingIndices.Count;
                for (int i = 0; i < rCount; i++)
                {
                    int idxA = finalRingIndices[i];
                    int idxB = finalRingIndices[(i + 1) % rCount];
                    meshTris.Add(centerIdx);
                    meshTris.Add(idxB);
                    meshTris.Add(idxA);
                }
                headTile.mesh.triangles = meshTris.ToArray();
            }
            else
            {
                if (selectedProfile?.endPatch != null)
                {
                    ConnectSelectedEndpoint(headTile.mesh, headTile.transform, exitLoop, previousLoop, selectedProfile, true, exterior);
                }
                else
                {
                    DPT_SurfaceSculptUtility.BridgeBoundaryLoops(
                        headTile.mesh, previousLoop, exitLoop, headTile.transform, 0, false, outwardFacing: exterior);
                }
            }

            if (isCrossTile && !isDeadEnd)
            {
                DPT_TileSeamLedger.RegisterFeatureConnection(
                    headTile.gameObject, exitTileContext.gameObject, exitWorldPositions);
            }
            bool isolateFaceSelectedTunnelBiomes =
                !exterior &&
                selectedProfile != null &&
                !isCrossTile &&
                brushSettings != null &&
                brushSettings.pipelineMode != SurfacePipelineMode.DirectVertexColor &&
                library != null;
            if (!isolateFaceSelectedTunnelBiomes &&
                !exterior &&
                brushSettings != null &&
                brushSettings.pipelineMode != SurfacePipelineMode.DirectVertexColor)
            {
                int caveBiomeID = brushSettings.activeGroundID;
                float sharpness = brushSettings.blendSharpness;

                Dictionary<int, float> entranceWeights = new();
                for (int i = 0; i < headLoop.Count; i++)
                {
                    int v = headLoop[i];
                    if (v < origHeadColors.Length && v < origHeadUV2.Count)
                    {
                        Color32 c = origHeadColors[v];
                        Vector4 u = origHeadUV2[v];
                        float w0 = Mathf.Clamp01(u.x);
                        float w1 = Mathf.Clamp01(u.w);
                        float w2 = Mathf.Clamp01(1f - w0 - w1);
                        entranceWeights[c.r] = entranceWeights.GetValueOrDefault(c.r, 0f) + w0;
                        entranceWeights[c.g] = entranceWeights.GetValueOrDefault(c.g, 0f) + w1;
                        entranceWeights[c.b] = entranceWeights.GetValueOrDefault(c.b, 0f) + w2;
                    }
                }

                int domSurf1 = caveBiomeID;
                int domSurf2 = caveBiomeID;
                float maxW1 = -1f, maxW2 = -1f;
                foreach (KeyValuePair<int, float> kvp in entranceWeights)
                {
                    if (kvp.Value > maxW1)
                    {
                        maxW2 = maxW1;
                        domSurf2 = domSurf1;
                        maxW1 = kvp.Value;
                        domSurf1 = kvp.Key;
                    }
                    else if (kvp.Value > maxW2 && kvp.Key != domSurf1)
                    {
                        maxW2 = kvp.Value;
                        domSurf2 = kvp.Key;
                    }
                }
                if (maxW2 <= 0.05f || domSurf2 == domSurf1)
                {
                    domSurf2 = domSurf1;
                }

                Color32[] currentColors = headTile.mesh.colors32;
                List<Vector4> currentUV2 = new();
                headTile.mesh.GetUVs(2, currentUV2);

                HashSet<int> headLoopSet = new(headLoop);
                for (int v = 0; v < origHeadVertCount; v++)
                {
                    if (!headLoopSet.Contains(v) && v < origHeadColors.Length && v < origHeadUV2.Count)
                    {
                        currentColors[v] = origHeadColors[v];
                        currentUV2[v] = origHeadUV2[v];
                    }
                }

                for (int i = 0; i < headLoop.Count; i++)
                {
                    int v = headLoop[i];
                    if (v < origHeadColors.Length && v < origHeadUV2.Count && v < currentColors.Length && v < currentUV2.Count)
                    {
                        Color32 c = origHeadColors[v];
                        Vector4 u = origHeadUV2[v];
                        float w0 = Mathf.Clamp01(u.x);
                        float w1 = Mathf.Clamp01(u.w);
                        float w2 = Mathf.Clamp01(1f - w0 - w1);

                        float raw1 = 0f, raw2 = 0f;
                        if (c.r == domSurf1)
                        {
                            raw1 += w0;
                        }
                        else if (c.r == domSurf2)
                        {
                            raw2 += w0;
                        }

                        if (c.g == domSurf1)
                        {
                            raw1 += w1;
                        }
                        else if (c.g == domSurf2)
                        {
                            raw2 += w1;
                        }

                        if (c.b == domSurf1)
                        {
                            raw1 += w2;
                        }
                        else if (c.b == domSurf2)
                        {
                            raw2 += w2;
                        }

                        float total = raw1 + raw2;
                        float surfWeight1 = total > 0.001f ? (raw1 / total) : 1f;

                        float caveWeight = 0.5f;
                        float surfaceRemainder = 1f - caveWeight;
                        float nw0 = caveWeight;
                        float nw1 = surfaceRemainder * surfWeight1;
                        float nw2 = surfaceRemainder * (1f - surfWeight1);

                        Dictionary<int, float> vertBiomes = new();
                        vertBiomes[caveBiomeID] = vertBiomes.GetValueOrDefault(caveBiomeID, 0f) + nw0;
                        vertBiomes[domSurf1] = vertBiomes.GetValueOrDefault(domSurf1, 0f) + nw1;
                        vertBiomes[domSurf2] = vertBiomes.GetValueOrDefault(domSurf2, 0f) + nw2;

                        List<int> sortedSlots = new(vertBiomes.Keys);
                        DPT_GroundBrushUtility.PadAndSortTriBiomeSlots(sortedSlots);

                        int id0 = sortedSlots[0];
                        int id1 = sortedSlots[1];
                        int id2 = sortedSlots[2];

                        float finalW0 = vertBiomes.GetValueOrDefault(id0, 0f);
                        float finalW1 = vertBiomes.GetValueOrDefault(id1, 0f);
                        float finalW2 = vertBiomes.GetValueOrDefault(id2, 0f);
                        float wSum = finalW0 + finalW1 + finalW2;
                        if (wSum > 0.0001f) { finalW0 /= wSum; finalW1 /= wSum; }
                        else { finalW0 = 1f; finalW1 = 0f; }

                        currentColors[v] = new Color32((byte)id0, (byte)id1, (byte)id2, c.a);
                        currentUV2[v] = new Vector4(finalW0, -99f, sharpness, finalW1);
                    }
                }

                int[] headTris = headTile.mesh.triangles;
                if (headTris != null && library != null)
                {
                    DPT_GroundBrushUtility.PropagateHarmonizeBoundary(headTris, currentColors, currentUV2, library, headLoopSet);
                }

                headTile.mesh.colors32 = currentColors;
                headTile.mesh.SetUVs(2, currentUV2);
            }
            if (!isolateFaceSelectedTunnelBiomes &&
                !exterior &&
                !isDeadEnd &&
                !isCrossTile &&
                endPatch == null &&
                exitMouthLoop != null &&
                brushSettings != null &&
                brushSettings.pipelineMode != SurfacePipelineMode.DirectVertexColor)
            {
                int caveBiomeID = brushSettings.activeGroundID;
                float sharpness = brushSettings.blendSharpness;

                Dictionary<int, float> exitWeights = new();
                for (int i = 0; i < exitMouthLoop.Count; i++)
                {
                    int v = exitMouthLoop[i];
                    if (v < origHeadColors.Length && v < origHeadUV2.Count)
                    {
                        Color32 c = origHeadColors[v];
                        Vector4 u = origHeadUV2[v];
                        float w0 = Mathf.Clamp01(u.x);
                        float w1 = Mathf.Clamp01(u.w);
                        float w2 = Mathf.Clamp01(1f - w0 - w1);

                        exitWeights[c.r] = exitWeights.GetValueOrDefault(c.r, 0f) + w0;
                        exitWeights[c.g] = exitWeights.GetValueOrDefault(c.g, 0f) + w1;
                        exitWeights[c.b] = exitWeights.GetValueOrDefault(c.b, 0f) + w2;
                    }
                }

                int domExit1 = caveBiomeID;
                int domExit2 = caveBiomeID;
                float maxExit1 = -1f;
                float maxExit2 = -1f;

                foreach (KeyValuePair<int, float> kvp in exitWeights)
                {
                    if (kvp.Value > maxExit1)
                    {
                        maxExit2 = maxExit1;
                        domExit2 = domExit1;
                        maxExit1 = kvp.Value;
                        domExit1 = kvp.Key;
                    }
                    else if (kvp.Value > maxExit2 && kvp.Key != domExit1)
                    {
                        maxExit2 = kvp.Value;
                        domExit2 = kvp.Key;
                    }
                }

                if (maxExit2 <= 0.05f || domExit2 == domExit1)
                {
                    domExit2 = domExit1;
                }

                Color32[] exitColors = headTile.mesh.colors32;
                List<Vector4> exitUV2 = new();
                headTile.mesh.GetUVs(2, exitUV2);

                HashSet<int> exitLoopSet = new(exitMouthLoop);
                for (int i = 0; i < exitMouthLoop.Count; i++)
                {
                    int v = exitMouthLoop[i];
                    if (v >= origHeadColors.Length ||
                        v >= origHeadUV2.Count ||
                        v >= exitColors.Length ||
                        v >= exitUV2.Count)
                    {
                        continue;
                    }

                    Color32 c = origHeadColors[v];
                    Vector4 u = origHeadUV2[v];

                    float w0 = Mathf.Clamp01(u.x);
                    float w1 = Mathf.Clamp01(u.w);
                    float w2 = Mathf.Clamp01(1f - w0 - w1);

                    float raw1 = 0f;
                    float raw2 = 0f;

                    if (c.r == domExit1)
                    {
                        raw1 += w0;
                    }
                    else if (c.r == domExit2)
                    {
                        raw2 += w0;
                    }

                    if (c.g == domExit1)
                    {
                        raw1 += w1;
                    }
                    else if (c.g == domExit2)
                    {
                        raw2 += w1;
                    }

                    if (c.b == domExit1)
                    {
                        raw1 += w2;
                    }
                    else if (c.b == domExit2)
                    {
                        raw2 += w2;
                    }

                    float total = raw1 + raw2;
                    float surfWeight1 = total > 0.001f ? raw1 / total : 1f;

                    const float caveWeight = 0.5f;
                    float surfaceRemainder = 1f - caveWeight;

                    Dictionary<int, float> vertBiomes = new();
                    vertBiomes[caveBiomeID] =
                        vertBiomes.GetValueOrDefault(caveBiomeID, 0f) + caveWeight;
                    vertBiomes[domExit1] =
                        vertBiomes.GetValueOrDefault(domExit1, 0f) +
                        (surfaceRemainder * surfWeight1);
                    vertBiomes[domExit2] =
                        vertBiomes.GetValueOrDefault(domExit2, 0f) +
                        (surfaceRemainder * (1f - surfWeight1));

                    List<int> sortedSlots = new(vertBiomes.Keys);
                    DPT_GroundBrushUtility.PadAndSortTriBiomeSlots(sortedSlots);

                    int id0 = sortedSlots[0];
                    int id1 = sortedSlots[1];
                    int id2 = sortedSlots[2];

                    float finalW0 = vertBiomes.GetValueOrDefault(id0, 0f);
                    float finalW1 = vertBiomes.GetValueOrDefault(id1, 0f);
                    float finalW2 = vertBiomes.GetValueOrDefault(id2, 0f);
                    float sum = finalW0 + finalW1 + finalW2;

                    if (sum > 0.0001f)
                    {
                        finalW0 /= sum;
                        finalW1 /= sum;
                    }
                    else
                    {
                        finalW0 = 1f;
                        finalW1 = 0f;
                    }

                    exitColors[v] = new Color32(
                        (byte)id0,
                        (byte)id1,
                        (byte)id2,
                        c.a);

                    exitUV2[v] = new Vector4(
                        finalW0,
                        -99f,
                        sharpness,
                        finalW1);
                }

                int[] exitTris = headTile.mesh.triangles;
                if (exitTris != null && library != null)
                {
                    DPT_GroundBrushUtility.PropagateHarmonizeBoundary(
                        exitTris,
                        exitColors,
                        exitUV2,
                        library,
                        exitLoopSet);
                }

                headTile.mesh.colors32 = exitColors;
                headTile.mesh.SetUVs(2, exitUV2);
            }

            if (isolateFaceSelectedTunnelBiomes)
            {
                Color32[] isolatedColors = headTile.mesh.colors32;
                List<Vector4> isolatedUV2 = new();
                headTile.mesh.GetUVs(2, isolatedUV2);

                int restoreCount = Mathf.Min(
                    origHeadVertCount,
                    Mathf.Min(
                        isolatedColors != null ? isolatedColors.Length : 0,
                        isolatedUV2.Count));

                restoreCount = Mathf.Min(
                    restoreCount,
                    Mathf.Min(origHeadColors.Length, origHeadUV2.Count));

                for (int v = 0; v < restoreCount; v++)
                {
                    isolatedColors[v] = origHeadColors[v];
                    isolatedUV2[v] = origHeadUV2[v];
                }

                headTile.mesh.colors32 = isolatedColors;
                headTile.mesh.SetUVs(2, isolatedUV2);
                var spanFaces = new HashSet<int>();
                for (int face = firstSpanTriangle; face < headTile.mesh.triangles.Length / 3; face++)
                {
                    _ = spanFaces.Add(face);
                }

                _ = DPT_SurfaceVertexSharing.PrepareFaces(headTile.mesh, headTile.transform, spanFaces);
                DPT_TileSeamLedger.RemapSeamIndicesAfterRebuild(
                    headTile.gameObject, headTile.mesh);

                Color32[] spanColors = headTile.mesh.colors32;
                List<Vector4> spanUV2 = new();
                headTile.mesh.GetUVs(2, spanUV2);
                int[] spanTriangles = headTile.mesh.triangles;

                if (spanColors != null &&
                    spanColors.Length == headTile.mesh.vertexCount &&
                    spanUV2.Count == headTile.mesh.vertexCount &&
                    spanTriangles != null)
                {
                    int firstIndex = Mathf.Clamp(
                        firstSpanTriangle * 3, 0, spanTriangles.Length);

                    for (int i = firstIndex; i + 2 < spanTriangles.Length; i += 3)
                    {
                        DPT_GroundBrushUtility.HarmonizeTriangleBiomeSlots(
                            spanTriangles[i],
                            spanTriangles[i + 1],
                            spanTriangles[i + 2],
                            spanColors,
                            spanUV2,
                            library);
                    }

                    headTile.mesh.colors32 = spanColors;
                    headTile.mesh.SetUVs(2, spanUV2);
                }
            }

            if (exterior || !isolateFaceSelectedTunnelBiomes)
            {
                var spanFaces = new HashSet<int>();
                for (int face = firstSpanTriangle; face < headTile.mesh.triangles.Length / 3; face++)
                {
                    _ = spanFaces.Add(face);
                }

                _ = DPT_SurfaceVertexSharing.PrepareFaces(headTile.mesh, headTile.transform, spanFaces);
                DPT_TileSeamLedger.RemapSeamIndicesAfterRebuild(headTile.gameObject, headTile.mesh);
                if (brushSettings == null || brushSettings.pipelineMode != SurfacePipelineMode.DirectVertexColor)
                {
                    Color32[] spanColors = headTile.mesh.colors32;
                    List<Vector4> spanUV2 = new();
                    headTile.mesh.GetUVs(2, spanUV2);
                    int[] spanTriangles = headTile.mesh.triangles;
                    for (int i = firstSpanTriangle * 3; i < spanTriangles.Length; i += 3)
                    {
                        DPT_GroundBrushUtility.HarmonizeTriangleBiomeSlots(
                            spanTriangles[i], spanTriangles[i + 1], spanTriangles[i + 2], spanColors, spanUV2, library);
                    }

                    headTile.mesh.colors32 = spanColors;
                    headTile.mesh.SetUVs(2, spanUV2);
                }
            }
            if (mouthSurfaceFaces.Count > 0 && library != null)
            {
                Color32[] colors = headTile.mesh.colors32;
                List<Vector4> weights = new();
                headTile.mesh.GetUVs(2, weights);
                int[] triangles = headTile.mesh.triangles;
                foreach (int face in mouthSurfaceFaces)
                {
                    DPT_GroundBrushUtility.HarmonizeTriangleBiomeSlots(
                        triangles[face * 3], triangles[(face * 3) + 1], triangles[(face * 3) + 2], colors, weights, library);
                }

                headTile.mesh.colors32 = colors;
                headTile.mesh.SetUVs(2, weights);
            }

            if (!exterior && !isDeadEnd && endPatch == null && brushSettings != null)
            {
                Vector3 exitSurfaceNormal = nodes[^1].normal.sqrMagnitude > 0.0001f
                    ? nodes[^1].normal.normalized
                    : (lut.Count > 1 ? (lut[^1].pos - lut[^2].pos).normalized : Vector3.up);

                List<DPT_GroundBrushUtility.TerrainTileContext> relaxTiles = new()
                {
                    headTile
                };

                if (isCrossTile)
                {
                    relaxTiles.Add(exitTileContext);
                }

                DPT_SurfaceSculptUtility.RelaxTunnelMouthAfterWeld(
                    nodes[^1].position,
                    exitSurfaceNormal,
                    exitPunchRadius,
                    relaxTiles,
                    brushSettings);
            }

            bool isSmooth = brushSettings == null || brushSettings.isSmoothShaded;
            DPT_SurfaceSculptUtility.FinalizeMeshTopology(headTile.mesh, headTile.transform, isSmooth);
            DPT_SurfaceMathUtility.ApplyTriplanarTangents(headTile.mesh);

            if (isCrossTile)
            {
                DPT_SurfaceSculptUtility.FinalizeMeshTopology(exitTileContext.mesh, exitTileContext.transform, isSmooth);
                DPT_SurfaceMathUtility.ApplyTriplanarTangents(exitTileContext.mesh);

                List<DPT_GroundBrushUtility.TerrainTileContext> syncTiles = new() { headTile, exitTileContext };
                DPT_TileSeamLedger.SynchronizeSeams(
                    syncTiles,
                    isSmooth,
                    nodes[^1].position,
                    tunnelRadius * 3.5f,
                    updateColliders: true,
                    uploadMeshData: true);

                string seamFolder = DPT_TileSeamLedger.GetTerrainFolderForTile(headTile.gameObject);
                if (!string.IsNullOrEmpty(seamFolder))
                {
                    DPT_TileSeamLedger.SyncLedgerAssetFromActiveSeams(seamFolder);
                }
            }

            foreach (string folder in featureFolders)
            {
                DPT_TileSeamLedger.SyncLedgerAssetFromActiveSeams(folder);
            }

            if (paintWhileCarving && library != null)
            {
                float savedRadius = brushSettings.radius;
                float savedSurfaceRadius = brushSettings.surfaceRadius;
                bool savedCaveMode = brushSettings.isCaveMode;
                brushSettings.radius = tunnelRadius * 1.6f;
                brushSettings.surfaceRadius = tunnelRadius * 1.6f;
                brushSettings.isCaveMode = true;

                try
                {
                    float paintStep = Mathf.Max(0.25f, tunnelRadius * 0.5f);
                    int paintStepCount = Mathf.Max(1, Mathf.CeilToInt(totalLength / paintStep));
                    for (int i = 0; i <= paintStepCount; i++)
                    {
                        float dist = Mathf.Min(totalLength, i * paintStep);
                        Vector3 pos = DPT_SurfaceSplineUtility.GetPointAtDistance(dist, nodes, false, totalLength, lut);
                        float nextDist = Mathf.Min(totalLength, dist + (paintStep * 0.25f));
                        Vector3 nextPos = DPT_SurfaceSplineUtility.GetPointAtDistance(nextDist, nodes, false, totalLength, lut);
                        Vector3 delta = nextPos - pos;
                        Vector3 tangent = delta.sqrMagnitude > 0.0001f ? delta.normalized : Vector3.forward;
                        DPT_GroundBrushUtility.ExecuteMultiTilePaintStatic(pos, -tangent, false, brushSettings, library, headTile.gameObject, headTile.mesh, skipDynTopo: true, tiles, false);
                    }

                    if (isCrossTile)
                    {
                        List<DPT_GroundBrushUtility.TerrainTileContext> syncTiles = new() { headTile, exitTileContext };
                        DPT_TileSeamLedger.SynchronizeSeamBiomes(syncTiles, nodes[^1].position, tunnelRadius * 3.5f);
                    }
                }
                finally
                {
                    brushSettings.radius = savedRadius;
                    brushSettings.surfaceRadius = savedSurfaceRadius;
                    brushSettings.isCaveMode = savedCaveMode;
                }
            }

            if (!exterior)
            {
                var completedTiles = new List<DPT_GroundBrushUtility.TerrainTileContext> { headTile };
                if (isCrossTile)
                {
                    completedTiles.Add(exitTileContext);
                }

                DPT_SurfaceMeshProcessor.RebakeWorldUVs(completedTiles, null, isSmooth, library);
            }

            return true;
        }
        public static bool PaintTunnelAlongPath(
            List<SplineNode> nodes,
            bool isClosed,
            float tunnelRadius,
            GroundBrushSettings brushSettings,
            DPT_BiomeLibrary library,
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles)
        {
            if (nodes == null || nodes.Count < 2 || tiles == null || tiles.Count == 0 || brushSettings == null)
            {
                return false;
            }

            List<(float distance, float t, Vector3 pos)> lut = DPT_SurfaceSplineUtility.BuildArcLengthLUT(nodes, isClosed, 20);
            if (lut == null || lut.Count < 2)
            {
                return false;
            }

            int targetBiomeID = brushSettings.activeGroundID;
            bool isDirectMode = brushSettings.pipelineMode == SurfacePipelineMode.DirectVertexColor;
            BiomePreset preset = library != null ? library.GetBiomeByID(targetBiomeID, brushSettings.pipelineMode) : null;

            Color32 targetColor;
            Vector4 targetUV2;
            Vector4 targetUV3 = Vector4.zero;

            if (isDirectMode && preset != null)
            {
                Color baseCol = preset.directBaseColor;
                int packedBit = 1;
                int zoneVal = preset.zoneID > 0 ? Mathf.Clamp(preset.zoneID, 1, 7) : 1;
                int emissive4bit = 15 - Mathf.Clamp(Mathf.RoundToInt(Mathf.Pow(Mathf.Clamp01(preset.emissiveIntensity), 1.0f / 1.2f) * 15f), 0, 15);
                byte activeAlpha = (byte)(packedBit | ((zoneVal & 7) << 1) | ((emissive4bit & 15) << 4));
                targetColor = new Color32(
                    (byte)Mathf.Clamp(Mathf.RoundToInt(baseCol.r * 255f), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt(baseCol.g * 255f), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt(baseCol.b * 255f), 0, 255),
                    activeAlpha);
                targetUV2 = new Vector4(Mathf.Clamp01(preset.ambientOcclusion), preset.featureID, 0f, 0f);
                float activeScaleInt = Mathf.Floor(preset.tilingScale * 10f);
                float activeRoughness = Mathf.Clamp(preset.roughness, 0f, 0.999f);
                targetUV3 = new Vector4(Mathf.Clamp01(preset.metallic), activeScaleInt + activeRoughness, 0f, 0f);
            }
            else
            {
                float em = preset != null ? preset.emissiveIntensity : 0f;
                byte alpha = DPT_SurfaceMeshProcessor.GetPackedVertexAlpha(true, em, 1);
                targetColor = new Color32((byte)targetBiomeID, (byte)targetBiomeID, (byte)targetBiomeID, alpha);
                targetUV2 = new Vector4(1f, -99f, brushSettings.blendSharpness, 0f);
            }

            List<DPT_GroundBrushUtility.TerrainTileContext> modifiedTiles = new();

            List<Vector3> verts = new();
            List<Vector3> norms = new();
            List<Color32> cols = new();
            List<Vector4> uv2 = new();
            List<Vector4> uv3 = new();
            List<int> tris = new();

            for (int t = 0; t < tiles.Count; t++)
            {
                DPT_GroundBrushUtility.TerrainTileContext tile = tiles[t];
                if (tile.mesh == null || tile.transform == null)
                {
                    continue;
                }

                verts.Clear();
                norms.Clear();
                cols.Clear();
                uv2.Clear();
                uv3.Clear();
                tris.Clear();

                tile.mesh.GetVertices(verts);
                tile.mesh.GetNormals(norms);
                tile.mesh.GetColors(cols);
                tile.mesh.GetUVs(2, uv2);
                if (isDirectMode)
                {
                    tile.mesh.GetUVs(3, uv3);
                }
                tile.mesh.GetTriangles(tris, 0);

                int count = verts.Count;
                if (cols.Count != count)
                {
                    cols = new List<Color32>(count);
                    for (int i = 0; i < count; i++)
                    {
                        cols.Add(new Color32(255, 255, 255, 255));
                    }
                }
                if (uv2.Count != count)
                {
                    uv2 = new List<Vector4>(count);
                    for (int i = 0; i < count; i++)
                    {
                        uv2.Add(new Vector4(1f, -99f, 0f, 0f));
                    }
                }
                if (isDirectMode && uv3.Count != count)
                {
                    uv3 = new List<Vector4>(count);
                    for (int i = 0; i < count; i++)
                    {
                        uv3.Add(Vector4.zero);
                    }
                }

                Matrix4x4 l2w = tile.transform.localToWorldMatrix;
                bool anyModified = false;
                HashSet<int> modifiedVerts = new();

                DPT_BrushMeshCache.Data geometry = DPT_BrushMeshCache.Get(tile.mesh);
                var corridorBounds = new Bounds(lut[0].pos, Vector3.zero);
                float maxWidth = 1f;
                foreach (SplineNode node in nodes)
                {
                    maxWidth = Mathf.Max(maxWidth, node.widthMultiplier);
                }

                foreach ((float distance, float t, Vector3 pos) sample in lut)
                {
                    corridorBounds.Encapsulate(sample.pos);
                }

                corridorBounds.Expand((tunnelRadius * maxWidth * 2.7f) + 0.0021f);
                List<int> candidates = geometry != null ? DPT_MeshQueryCache.VerticesInWorldBounds(geometry, tile.transform, corridorBounds) : null;
                for (int candidate = 0; candidate < (candidates != null ? candidates.Count : count); candidate++)
                {
                    int i = candidates != null ? candidates[candidate] : candidate;
                    Vector3 wPos = l2w.MultiplyPoint3x4(verts[i]);
                    Vector3 wNorm = (norms.Count == count) ? l2w.MultiplyVector(norms[i]).normalized : Vector3.up;

                    DPT_SurfaceSplineUtility.GetClosestPointOnSpline3D(
                        wPos, nodes, isClosed, lut,
                        out float cT, out Vector3 cPos, out _, out _, out _, out float dist3D);

                    float localRadius = tunnelRadius * DPT_SurfaceSplineUtility.EvaluateWidthMultiplier(cT, nodes, isClosed);
                    if (dist3D > localRadius * 1.35f)
                    {
                        continue;
                    }

                    Vector3 fromCenter = wPos - cPos;
                    if (fromCenter.sqrMagnitude > 0.0001f)
                    {
                        if (Vector3.Dot(wNorm, fromCenter.normalized) > 0.15f)
                        {
                            continue;
                        }
                    }

                    float tDist = Mathf.Clamp01(dist3D / (localRadius * 1.35f));
                    float blendFactor = (1.0f - Mathf.SmoothStep(0.6f, 1.35f, tDist)) * brushSettings.paintOpacity;
                    if (blendFactor <= 0.001f)
                    {
                        continue;
                    }

                    if (isDirectMode)
                    {
                        Color curCol = cols[i];
                        Color targetColVal = targetColor;
                        cols[i] = Color.Lerp(curCol, targetColVal, blendFactor);
                        uv2[i] = Vector4.Lerp(uv2[i], targetUV2, blendFactor);
                        uv3[i] = Vector4.Lerp(uv3[i], targetUV3, blendFactor);
                    }
                    else
                    {
                        Color32 curCol = cols[i];
                        Vector4 curUV2 = uv2[i];

                        int id0 = curCol.r;
                        int id1 = curCol.g;
                        int id2 = curCol.b;

                        float w0 = Mathf.Clamp01(curUV2.x);
                        float w1 = Mathf.Clamp01(curUV2.w);
                        float w2 = Mathf.Clamp01(1f - w0 - w1);

                        int targetSlot = id0 == targetBiomeID ? 0
                            : id1 == targetBiomeID ? 1
                            : id2 == targetBiomeID ? 2
                            : -1;
                        if (targetSlot < 0)
                        {
                            if (w0 <= w1 && w0 <= w2)
                            {
                                id0 = targetBiomeID;
                                w0 = 0f;
                                targetSlot = 0;
                            }
                            else if (w1 <= w0 && w1 <= w2)
                            {
                                id1 = targetBiomeID;
                                w1 = 0f;
                                targetSlot = 1;
                            }
                            else
                            {
                                id2 = targetBiomeID;
                                w2 = 0f;
                                targetSlot = 2;
                            }
                        }

                        float currentTargetWeight = targetSlot == 0 ? w0 : targetSlot == 1 ? w1 : w2;
                        float newTargetWeight = Mathf.Lerp(currentTargetWeight, 1f, Mathf.Clamp01(blendFactor));
                        float remaining = Mathf.Max(0f, 1f - newTargetWeight);
                        float otherSum = (targetSlot == 0 ? 0f : w0)
                                       + (targetSlot == 1 ? 0f : w1)
                                       + (targetSlot == 2 ? 0f : w2);

                        if (otherSum > 0.0001f)
                        {
                            float scale = remaining / otherSum;
                            if (targetSlot != 0)
                            {
                                w0 *= scale;
                            }

                            if (targetSlot != 1)
                            {
                                w1 *= scale;
                            }

                            if (targetSlot != 2)
                            {
                                w2 *= scale;
                            }
                        }
                        else
                        {
                            if (targetSlot != 0)
                            {
                                w0 = 0f;
                            }

                            if (targetSlot != 1)
                            {
                                w1 = 0f;
                            }

                            if (targetSlot != 2)
                            {
                                w2 = 0f;
                            }
                        }

                        if (targetSlot == 0)
                        {
                            w0 = newTargetWeight;
                        }
                        else if (targetSlot == 1)
                        {
                            w1 = newTargetWeight;
                        }
                        else
                        {
                            w2 = newTargetWeight;
                        }

                        float sum = w0 + w1 + w2;
                        if (sum > 0.0001f)
                        {
                            w0 /= sum;
                            w1 /= sum;
                            w2 /= sum;
                        }
                        else
                        {
                            id0 = id1 = id2 = targetBiomeID;
                            w0 = 1f;
                            w1 = 0f;
                            w2 = 0f;
                        }

                        DPT_GroundBrushUtility.CompactZeroWeightSlots(
                            ref id0, ref id1, ref id2, ref w0, ref w1, ref w2);

                        BiomePreset p0 = library != null ? library.GetBiomeByID(id0) : null;
                        BiomePreset p1 = library != null ? library.GetBiomeByID(id1) : null;
                        BiomePreset p2 = library != null ? library.GetBiomeByID(id2) : null;
                        float em0 = p0 != null ? p0.emissiveIntensity : 0f;
                        float em1 = p1 != null ? p1.emissiveIntensity : 0f;
                        float em2 = p2 != null ? p2.emissiveIntensity : 0f;
                        float totalEm = (em0 * w0) + (em1 * w1) + (em2 * w2);
                        int existingZone = (curCol.a & 1) != 0 ? ((curCol.a >> 1) & 7) : 1;
                        byte alpha = DPT_SurfaceMeshProcessor.GetPackedVertexAlpha(
                            true, totalEm, existingZone == 0 ? 1 : existingZone);

                        cols[i] = new Color32((byte)id0, (byte)id1, (byte)id2, alpha);
                        uv2[i] = new Vector4(
                            w0,
                            -99f,
                            Mathf.Max(curUV2.z, brushSettings.blendSharpness),
                            w1);
                    }

                    _ = modifiedVerts.Add(i);
                    anyModified = true;
                }

                if (anyModified)
                {
                    DPT_UndoUtility.RecordTileUndo(tile, "Paint Tunnel Biome");
                    if (!isDirectMode && tris.Count >= 3)
                    {
                        for (int tri = 0; tri < tris.Count; tri += 3)
                        {
                            int i0 = tris[tri], i1 = tris[tri + 1], i2 = tris[tri + 2];
                            if (modifiedVerts.Contains(i0) || modifiedVerts.Contains(i1) || modifiedVerts.Contains(i2))
                            {
                                Color32 c0 = cols[i0], c1 = cols[i1], c2 = cols[i2];
                                if (!(c0.r == c1.r && c0.g == c1.g && c0.b == c1.b && c0.r == c2.r && c0.g == c2.g && c0.b == c2.b))
                                {
                                    DPT_GroundBrushUtility.HarmonizeTriangleBiomeSlots(i0, i1, i2, cols, uv2, library);
                                }
                            }
                        }
                    }

                    tile.mesh.SetColors(cols);
                    tile.mesh.SetUVs(2, uv2);
                    if (isDirectMode)
                    {
                        tile.mesh.SetUVs(3, uv3);
                    }
                    else
                    {
                        tile.mesh.SetUVs(3, (List<Vector4>)null);
                    }

                    tile.mesh.UploadMeshData(false);
                    EditorUtility.SetDirty(tile.mesh);
                    modifiedTiles.Add(tile);
                }
            }

            if (modifiedTiles.Count > 1)
            {
                DPT_GroundBrushUtility.SynchronizeTileBoundaries(modifiedTiles);
            }

            if (modifiedTiles.Count > 0)
            {
                DPT_SurfaceMeshProcessor.RebakeWorldUVs(modifiedTiles, null, brushSettings.isSmoothShaded, library);
            }

            return modifiedTiles.Count > 0;
        }
    }
}
