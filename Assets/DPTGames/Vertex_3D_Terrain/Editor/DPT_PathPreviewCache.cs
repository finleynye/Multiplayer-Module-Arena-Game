using System.Collections.Generic;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    internal sealed class DPT_PathPreviewCache
    {
        private ulong signature;
        private long revision = -1;
        internal List<TunnelPathSample> samples;
        internal DPT_SurfaceTunnelUtility.SelectedPathProfile profile;
        internal int builds;
        private List<SplineNode> savedNodes;

        private bool SameNodes(List<SplineNode> nodes)
        {
            if (savedNodes == null || savedNodes.Count != nodes.Count) return false;
            for (int i = 0; i < nodes.Count; i++)
            {
                var a = savedNodes[i]; var b = nodes[i];
                if (!a.position.Equals(b.position) || !a.normal.Equals(b.normal) || !a.rotation.Equals(b.rotation) ||
                    a.widthMultiplier != b.widthMultiplier || a.hasCustomRotation != b.hasCustomRotation || a.useWorldSpacePath != b.useWorldSpacePath || a.hasPinnedFace != b.hasPinnedFace ||
                    a.pinnedFaceTile != b.pinnedFaceTile || a.pinnedFaceTriangle != b.pinnedFaceTriangle) return false;
                if (a.pinnedFaceIndexCount != b.pinnedFaceIndexCount) return false;
                int identityCount = b.pinnedFaceVertexIndices != null ? b.pinnedFaceVertexIndices.Count : 0;
                if (a.pinnedFaceVertexIndices.Count != identityCount) return false;
                for (int j = 0; j < identityCount; j++) if (a.pinnedFaceVertexIndices[j] != b.pinnedFaceVertexIndices[j]) return false;
                int count = b.pinnedFaceTriangles != null ? b.pinnedFaceTriangles.Count : 0;
                if (a.pinnedFaceTriangles.Count != count) return false;
                for (int j = 0; j < count; j++) if (a.pinnedFaceTriangles[j] != b.pinnedFaceTriangles[j]) return false;
                count = b.pinnedFaceCorners != null ? b.pinnedFaceCorners.Count : 0;
                if (a.pinnedFaceCorners.Count != count) return false;
                for (int j = 0; j < count; j++) if (!a.pinnedFaceCorners[j].Equals(b.pinnedFaceCorners[j])) return false;
            }
            return true;
        }

        internal void Update(List<SplineNode> nodes, bool closed, bool bridge, float radius, float cover,
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles)
        {
            ulong key = Signature(nodes, closed, tiles);
            Add(ref key, bridge.GetHashCode()); Add(ref key, radius.GetHashCode()); Add(ref key, cover.GetHashCode());
            if (samples != null && signature == key && revision == DPT_MeshQueryCache.Revision && SameNodes(nodes)) return;
            using var endpointQuery = DPT_SurfaceTunnelUtility.BeginSelectedEndpointPreviewQuery();
            DPT_SurfaceSplineUtility.ClearPlanetoidSphereCache();
            samples = bridge ? DPT_SurfaceTunnelUtility.ValidateBridgePath(nodes, closed, radius, tiles)
                : DPT_SurfaceTunnelUtility.ValidateTunnelPath(nodes, closed, cover, radius * 1.5f, tiles, 12);
            profile = DPT_SurfaceTunnelUtility.GetSelectedPathProfile(nodes, tiles);
            signature = Signature(nodes, closed, tiles);
            Add(ref signature, bridge.GetHashCode()); Add(ref signature, radius.GetHashCode()); Add(ref signature, cover.GetHashCode());
            revision = DPT_MeshQueryCache.Revision; builds++;
            savedNodes = new();
            foreach (SplineNode node in nodes)
            {
                var copy = node.CopyForPath();
                copy.pinnedFaceTriangles = node.pinnedFaceTriangles != null ? new List<int>(node.pinnedFaceTriangles) : new();
                savedNodes.Add(copy);
            }
        }
        internal static void Add(ref ulong key, int value) { unchecked { key = (key ^ (uint)value) * 1099511628211UL; } }
        internal static ulong Signature(List<SplineNode> nodes, bool closed, List<DPT_GroundBrushUtility.TerrainTileContext> tiles = null)
        {
            ulong key = 14695981039346656037UL; Add(ref key, closed.GetHashCode()); Add(ref key, nodes.Count);
            var ui = DPT_Vertex3DTerrainUI.Instance;
            Add(ref key, ui != null && ui.targetObject != null ? ui.targetObject.GetHashCode() : 0);
            if (ui != null && ui.targetTiles != null) foreach (var target in ui.targetTiles)
                Add(ref key, target.tile != null ? target.tile.GetHashCode() : 0);
            foreach (SplineNode node in nodes)
            {
                Add(ref key, node.position.GetHashCode()); Add(ref key, node.rotation.GetHashCode()); Add(ref key, node.normal.GetHashCode());
                Add(ref key, node.hasCustomRotation.GetHashCode());
                Add(ref key, node.widthMultiplier.GetHashCode()); Add(ref key, node.useWorldSpacePath.GetHashCode()); Add(ref key, node.hasPinnedFace.GetHashCode());
                Add(ref key, node.pinnedFaceTile != null ? node.pinnedFaceTile.GetHashCode() : 0); Add(ref key, node.pinnedFaceTriangle);
                Add(ref key, node.pinnedFaceIndexCount);
                if (node.pinnedFaceVertexIndices != null) foreach (int vertex in node.pinnedFaceVertexIndices) Add(ref key, vertex);
                if (node.pinnedFaceTriangles != null) { Add(ref key, node.pinnedFaceTriangles.Count); foreach (int face in node.pinnedFaceTriangles) Add(ref key, face); }
                if (node.pinnedFaceCorners != null) { Add(ref key, node.pinnedFaceCorners.Count); foreach (Vector3 corner in node.pinnedFaceCorners) Add(ref key, corner.GetHashCode()); }
            }
            if (tiles != null) foreach (var tile in tiles)
            {
                Add(ref key, tile.mesh != null ? tile.mesh.GetHashCode() : 0);
                if (tile.mesh != null) { Add(ref key, tile.mesh.vertexCount); Add(ref key, tile.mesh.bounds.GetHashCode()); Add(ref key, tile.mesh.subMeshCount > 0 ? (int)tile.mesh.GetIndexCount(0) : 0); }
                Add(ref key, tile.transform != null ? tile.transform.localToWorldMatrix.GetHashCode() : 0);
                Add(ref key, tile.collider != null ? tile.collider.GetHashCode() : 0);
                if (tile.collider != null) { Add(ref key, tile.collider.enabled.GetHashCode()); Add(ref key, tile.collider.sharedMesh != null ? tile.collider.sharedMesh.GetHashCode() : 0); }
            }
            return key;
        }
    }
}
