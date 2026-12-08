using UnityEngine;

namespace DPT.Vertex3DTerrain
{
    [AddComponentMenu("DPT/Terrain Surface Target")]
    [DisallowMultipleComponent]
    [ExecuteAlways]
    public class DPT_TerrainSurfaceTarget : MonoBehaviour
    {
        [Tooltip("The baked ScriptableObject containing triangle-to-biome mapping.")]
        public DPT_TerrainSurfaceData surfaceData;

        [Tooltip("Optional renderer supplying the terrain material when collision is on a parent of the LOD renderers.")]
        public Renderer materialSource;

        private Material terrainMat;
        private Renderer rend;
        private Mesh legacyDustingMesh;
        private byte[] legacyDustingZones;
        private int legacyDustingVertexCount;

        private float GetDustingWeight(int triangleIndex, Vector3 barycentric)
        {
            if (surfaceData.TryGetDustingWeight(triangleIndex, barycentric, out float weight)) return weight;
            Mesh mesh = surfaceData.scatterSourceMesh;
            if (mesh == null && TryGetComponent(out MeshCollider collider)) mesh = collider.sharedMesh;
            if (mesh == null && TryGetComponent(out MeshFilter filter)) mesh = filter.sharedMesh;
            if (mesh == null || !mesh.isReadable) return 0f;
            if (legacyDustingMesh != mesh || legacyDustingVertexCount != mesh.vertexCount || legacyDustingZones == null)
            {
                int[] triangles = mesh.triangles;
                Color32[] colors = mesh.colors32;
                legacyDustingZones = new byte[triangles.Length];
                for (int corner = 0; corner < triangles.Length; corner++)
                {
                    int vertex = triangles[corner];
                    if ((uint)vertex < (uint)colors.Length)
                        legacyDustingZones[corner] = DPT_TerrainSurfaceData.DecodeDustingZone(colors[vertex].a);
                }
                legacyDustingMesh = mesh;
                legacyDustingVertexCount = mesh.vertexCount;
            }
            int first = triangleIndex * 3;
            if (first < 0 || first + 2 >= legacyDustingZones.Length) return 0f;
            if (barycentric == default) barycentric = Vector3.one / 3f;
            return Mathf.Clamp01((legacyDustingZones[first] * barycentric.x + legacyDustingZones[first + 1] * barycentric.y +
                legacyDustingZones[first + 2] * barycentric.z) / 6f);
        }

        private void OnValidate()
        {
            legacyDustingMesh = null;
            legacyDustingZones = null;
        }

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly int EnableDynamicBiomesID = Shader.PropertyToID("_Enable_Dynamic_Biomes");
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly int Slot1ID = Shader.PropertyToID("_Dynamic_Biome_Slot1");
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly int Slot2ID = Shader.PropertyToID("_Dynamic_Biome_Slot2");
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly int Slot3ID = Shader.PropertyToID("_Dynamic_Biome_Slot3");
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly int Slot4ID = Shader.PropertyToID("_Dynamic_Biome_Slot4");

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly int Slot1DustingID = Shader.PropertyToID("_Dynamic_Biome_Slot1_Dusting");
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly int Slot2DustingID = Shader.PropertyToID("_Dynamic_Biome_Slot2_Dusting");
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly int Slot3DustingID = Shader.PropertyToID("_Dynamic_Biome_Slot3_Dusting");
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly int Slot4DustingID = Shader.PropertyToID("_Dynamic_Biome_Slot4_Dusting");

        private void Awake()
        {
            ResolveMaterial();
        }

        private void ResolveMaterial()
        {
            if (rend == null) _ = TryGetComponent(out rend);
            Renderer source = materialSource != null ? materialSource : rend;
            terrainMat = source != null ? source.sharedMaterial : null;
        }

        private static bool SlotContainsBiome(Vector4 slot, int targetBiomeID)
        {
            int count = Mathf.Clamp(Mathf.RoundToInt(slot.x), 0, 3);
            if (count <= 0)
            {
                return false;
            }

            uint packed = (uint)Mathf.Clamp(Mathf.RoundToInt(slot.y), 0, 16777215);
            for (int i = 0; i < count; i++)
            {
                int biomeID = (int)((packed >> (i * 8)) & 0xFFu);
                if (biomeID == targetBiomeID)
                {
                    return true;
                }
            }
            return false;
        }

        private void ApplySlotMultiplier(Vector4 slot, byte id0, byte id1, byte id2, ref float w0, ref float w1, ref float w2)
        {
            if (slot.x > 0.5f)
            {
                float mult = slot.z;
                if (SlotContainsBiome(slot, id0))
                {
                    w0 *= mult;
                }

                if (SlotContainsBiome(slot, id1))
                {
                    w1 *= mult;
                }

                if (SlotContainsBiome(slot, id2))
                {
                    w2 *= mult;
                }
            }
        }

        private bool CheckDustingSlot(int slotID, int dustingPropID, int baseBiomeID, Vector3 normal, float rawDustWeight, out int dustingBiomeID)
        {
            dustingBiomeID = -1;
            if (!terrainMat.HasProperty(slotID) || !terrainMat.HasProperty(dustingPropID))
            {
                return false;
            }

            Vector4 slot = terrainMat.GetVector(slotID);
            Vector4 dusting = terrainMat.GetVector(dustingPropID);

            if (dusting.w <= 0.5f || !SlotContainsBiome(slot, baseBiomeID))
            {
                return false;
            }

            float slopeThreshold = dusting.z;
            float upDot = Mathf.Clamp01(normal.y);
            float slopeMask = (slopeThreshold <= 0.01f)
                ? 1.0f
                : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Mathf.Max(0f, slopeThreshold - 0.15f), Mathf.Min(1f, slopeThreshold + 0.15f), upDot));

            float effectiveDust = Mathf.Clamp01(rawDustWeight * slopeMask * dusting.y);

            if (effectiveDust > 0.4f)
            {
                dustingBiomeID = Mathf.RoundToInt(dusting.x);
                return true;
            }

            return false;
        }

        private bool TryGetDustingOverride(int baseBiomeID, Vector3 normal, float rawDustWeight, out int dustingBiomeID)
        {
            dustingBiomeID = -1;
            if (terrainMat == null)
            {
                return false;
            }

            if (CheckDustingSlot(Slot1ID, Slot1DustingID, baseBiomeID, normal, rawDustWeight, out dustingBiomeID))
            {
                return true;
            }

            if (CheckDustingSlot(Slot2ID, Slot2DustingID, baseBiomeID, normal, rawDustWeight, out dustingBiomeID))
            {
                return true;
            }

            return CheckDustingSlot(Slot3ID, Slot3DustingID, baseBiomeID, normal, rawDustWeight, out dustingBiomeID) || CheckDustingSlot(Slot4ID, Slot4DustingID, baseBiomeID, normal, rawDustWeight, out dustingBiomeID);
        }

        public int GetBiome(int triangleIndex, Vector3 surfaceNormal = default, Vector3 barycentricCoordinate = default)
        {
            if (surfaceData == null)
            {
                return 0;
            }

            ResolveMaterial();

            if (surfaceNormal == default)
            {
                surfaceNormal = Vector3.up;
            }

            if (terrainMat == null || !terrainMat.HasProperty(EnableDynamicBiomesID) || terrainMat.GetFloat(EnableDynamicBiomesID) <= 0.5f)
            {
                return surfaceData.GetBiome(triangleIndex);
            }

            surfaceData.GetTriangleBiomes(triangleIndex, out byte id0, out byte id1, out byte id2, out float w0, out float w1, out float w2);

            Vector4 s1 = terrainMat.GetVector(Slot1ID);
            Vector4 s2 = terrainMat.GetVector(Slot2ID);
            Vector4 s3 = terrainMat.GetVector(Slot3ID);
            Vector4 s4 = terrainMat.GetVector(Slot4ID);

            ApplySlotMultiplier(s1, id0, id1, id2, ref w0, ref w1, ref w2);
            ApplySlotMultiplier(s2, id0, id1, id2, ref w0, ref w1, ref w2);
            ApplySlotMultiplier(s3, id0, id1, id2, ref w0, ref w1, ref w2);
            ApplySlotMultiplier(s4, id0, id1, id2, ref w0, ref w1, ref w2);

            float totalW = w0 + w1 + w2;
            int chosenBaseBiome;
            if (totalW <= 0.0001f)
            {
                chosenBaseBiome = surfaceData.GetBiome(triangleIndex);
            }
            else
            {
                chosenBaseBiome = w0 >= w1 && w0 >= w2 ? id0 : w1 >= w0 && w1 >= w2 ? id1 : id2;
            }

            return TryGetDustingOverride(chosenBaseBiome, surfaceNormal, GetDustingWeight(triangleIndex, barycentricCoordinate), out int activeDustID) ? activeDustID : chosenBaseBiome;
        }

        public string GetBiomeName(int triangleIndex, Vector3 surfaceNormal = default)
        {
            return GetBiomeDisplayName(GetBiome(triangleIndex, surfaceNormal));
        }

        private string GetBiomeDisplayName(int id)
        {
            return surfaceData != null && surfaceData.biomeNames != null && id >= 0 && id < surfaceData.biomeNames.Length && !string.IsNullOrEmpty(surfaceData.biomeNames[id])
                ? surfaceData.biomeNames[id]
                : $"Biome_{id}";
        }

        public static bool TryGetHitBiome(RaycastHit hit, out int biomeID, out string biomeName)
        {
            if (hit.collider != null)
            {
                if (!hit.collider.TryGetComponent(out DPT_TerrainSurfaceTarget target))
                {
                    target = hit.collider.GetComponentInParent<DPT_TerrainSurfaceTarget>();
                }

                if (target != null && HasHitData(hit, target.surfaceData))
                {
                    biomeID = target.GetBiome(hit.triangleIndex, hit.normal, hit.barycentricCoordinate);
                    biomeName = target.GetBiomeDisplayName(biomeID);
                    return true;
                }
            }

            biomeID = -1;
            biomeName = "(No SurfaceTarget or SurfaceData found)";
            return false;
        }

        public static bool TryGetHitBiome(RaycastHit hit, out int biomeID)
        {
            if (hit.collider != null)
            {
                if (!hit.collider.TryGetComponent(out DPT_TerrainSurfaceTarget target))
                {
                    target = hit.collider.GetComponentInParent<DPT_TerrainSurfaceTarget>();
                }

                if (target != null && HasHitData(hit, target.surfaceData))
                {
                    biomeID = target.GetBiome(hit.triangleIndex, hit.normal, hit.barycentricCoordinate);
                    return true;
                }
            }

            biomeID = -1;
            return false;
        }

        public static bool TryGetHitBiome(RaycastHit hit, DPT_TerrainSurfaceData[] sources, out int biomeID)
        {
            if (TryGetHitBiome(hit, out biomeID))
            {
                return true;
            }

            if (!TryGetHitData(hit, sources, out DPT_TerrainSurfaceData data))
            {
                return false;
            }

            biomeID = data.GetBiome(hit.triangleIndex);
            return true;
        }

        public static bool TryGetHitBiome(RaycastHit hit, DPT_TerrainSurfaceData[] sources, out int biomeID, out string biomeName)
        {
            if (TryGetHitBiome(hit, out biomeID, out biomeName))
            {
                return true;
            }

            if (!TryGetHitData(hit, sources, out DPT_TerrainSurfaceData data))
            {
                return false;
            }

            biomeID = data.GetBiome(hit.triangleIndex);
            biomeName = data.GetBiomeName(hit.triangleIndex);
            return true;
        }

        private static bool TryGetHitData(RaycastHit hit, DPT_TerrainSurfaceData[] sources, out DPT_TerrainSurfaceData data)
        {
            data = null;
            if (sources == null || hit.triangleIndex < 0 || hit.collider is not MeshCollider collider || collider.sharedMesh == null)
            {
                return false;
            }

            foreach (DPT_TerrainSurfaceData candidate in sources)
            {
                if (candidate == null || candidate.scatterSourceMesh != collider.sharedMesh || !HasHitData(hit, candidate))
                {
                    continue;
                }

                data = candidate;
                return true;
            }
            return false;
        }

        private static bool HasHitData(RaycastHit hit, DPT_TerrainSurfaceData data)
        {
            return data != null && hit.triangleIndex >= 0 && hit.triangleIndex < data.totalTriangles &&
                data.triangleBiomes != null && hit.triangleIndex < data.triangleBiomes.Length &&
                (data.scatterSourceMesh == null || (hit.collider is MeshCollider collider && collider.sharedMesh == data.scatterSourceMesh));
        }
    }
}
