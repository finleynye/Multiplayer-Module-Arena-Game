using UnityEngine;

namespace DPT.Vertex3DTerrain
{
    [CreateAssetMenu(fileName = "DPT_TerrainSurfaceData", menuName = "DPT/Terrain Surface Data", order = 101)]
    public class DPT_TerrainSurfaceData : ScriptableObject
    {
        [Header("Terrain Metadata")]
        public string terrainName;
        public int totalTriangles;
        public string[] biomeNames;

        [Header("Runtime Surface Data")]
        [HideInInspector]
        public byte[] triangleBiomes;
        [HideInInspector]
        public byte[] candidateBiomes;
        [HideInInspector]
        public byte[] candidateWeights;
        [HideInInspector] public byte[] triangleDustingZones;
        [HideInInspector] public Mesh scatterSourceMesh;
        [HideInInspector] public Vector3[] scatterVertices, scatterNormals;
        [HideInInspector] public int[] scatterTriangles;
        [HideInInspector] public Color32[] scatterColors;
        [HideInInspector] public Vector4[] scatterUV;
        public bool HasScatterDataFor(Mesh mesh)
        {
            if (!HasScatterDataLayoutFor(mesh)) return false;
            for (int i = 0; i < scatterTriangles.Length; i++)
            {
                if ((uint)scatterTriangles[i] >= (uint)scatterVertices.Length)
                {
                    return false;
                }
            }
            return true;
        }

        internal bool HasScatterDataLayoutFor(Mesh mesh)
        {
            if (mesh == null || (scatterSourceMesh != null && scatterSourceMesh != mesh) ||
                scatterVertices == null || scatterVertices.Length != mesh.vertexCount || scatterNormals == null ||
                (scatterNormals.Length != 0 && scatterNormals.Length != scatterVertices.Length) ||
                totalTriangles < 0 || scatterTriangles == null || scatterTriangles.LongLength != (long)totalTriangles * 3 ||
                scatterColors == null || scatterColors.Length != scatterVertices.Length ||
                scatterUV == null || scatterUV.Length != scatterVertices.Length)
            {
                return false;
            }
            return true;
        }

        public bool HasDynamicData => totalTriangles >= 0 && candidateBiomes != null && candidateWeights != null && candidateBiomes.LongLength == (long)totalTriangles * 3 && candidateWeights.LongLength == (long)totalTriangles * 2;
        public int GetBiome(int triangleIndex)
        {
            return triangleBiomes == null || triangleIndex < 0 || triangleIndex >= triangleBiomes.Length ? 0 : triangleBiomes[triangleIndex];
        }
        public void GetTriangleBiomes(int triangleIndex, out byte id0, out byte id1, out byte id2, out float w0, out float w1, out float w2)
        {
            if (HasDynamicData && triangleIndex >= 0 && triangleIndex < totalTriangles)
            {
                int idIdx = triangleIndex * 3;
                int wIdx = triangleIndex * 2;

                id0 = candidateBiomes[idIdx];
                id1 = candidateBiomes[idIdx + 1];
                id2 = candidateBiomes[idIdx + 2];

                float rawW0 = candidateWeights[wIdx] / 255.0f;
                float rawW1 = candidateWeights[wIdx + 1] / 255.0f;
                float rawW2 = Mathf.Max(0.0f, 1.0f - rawW0 - rawW1);

                w0 = rawW0;
                w1 = rawW1;
                w2 = rawW2;
            }
            else
            {
                id0 = (byte)GetBiome(triangleIndex);
                id1 = id0;
                id2 = id0;
                w0 = 1.0f;
                w1 = 0.0f;
                w2 = 0.0f;
            }
        }
        public static byte DecodeDustingZone(byte alpha)
        {
            int zone = (alpha & 1) != 0 ? (alpha >> 1) & 7 : 1;
            return (byte)Mathf.Max(0, zone - 1);
        }

        public bool TryGetDustingWeight(int triangleIndex, Vector3 barycentric, out float weight)
        {
            weight = 0f;
            if (triangleIndex < 0 || triangleIndex >= totalTriangles) return false;
            if (barycentric == default) barycentric = Vector3.one / 3f;
            int corner = triangleIndex * 3;
            if (triangleDustingZones != null && triangleDustingZones.LongLength == (long)totalTriangles * 3)
            {
                weight = Mathf.Clamp01((triangleDustingZones[corner] * barycentric.x +
                    triangleDustingZones[corner + 1] * barycentric.y +
                    triangleDustingZones[corner + 2] * barycentric.z) / 6f);
                return true;
            }
            if (scatterTriangles == null || corner + 2 >= scatterTriangles.Length || scatterColors == null) return false;
            int a = scatterTriangles[corner], b = scatterTriangles[corner + 1], c = scatterTriangles[corner + 2];
            if ((uint)a >= (uint)scatterColors.Length || (uint)b >= (uint)scatterColors.Length ||
                (uint)c >= (uint)scatterColors.Length) return false;
            weight = Mathf.Clamp01((DecodeDustingZone(scatterColors[a].a) * barycentric.x +
                DecodeDustingZone(scatterColors[b].a) * barycentric.y +
                DecodeDustingZone(scatterColors[c].a) * barycentric.z) / 6f);
            return true;
        }

        public string GetBiomeName(int triangleIndex)
        {
            int id = GetBiome(triangleIndex);
            return biomeNames != null && id >= 0 && id < biomeNames.Length && !string.IsNullOrEmpty(biomeNames[id])
                ? biomeNames[id]
                : $"Biome_{id}";
        }
        public string GetMemoryFootprintString()
        {
            long bytes = (triangleBiomes != null ? triangleBiomes.Length : 0) +
                         (candidateBiomes != null ? candidateBiomes.Length : 0) +
                         (candidateWeights != null ? candidateWeights.Length : 0) +
                         (triangleDustingZones?.LongLength ?? 0) +
                         (scatterVertices?.LongLength ?? 0) * 12 + (scatterNormals?.LongLength ?? 0) * 12 +
                         (scatterTriangles?.LongLength ?? 0) * 4 + (scatterColors?.LongLength ?? 0) * 4 +
                         (scatterUV?.LongLength ?? 0) * 16;

            return bytes < 1024 ? $"{bytes} B" : $"{bytes / 1024f:F1} KB";
        }
    }
}
