using UnityEngine;

namespace DPT.Vertex3DTerrain
{
    public static class DPT_ScatterSampling
    {
        public static float Weight(Color32 ids, Vector4 uv, int biome)
        {
            float a = Mathf.Clamp01(uv.x), b = Mathf.Clamp01(uv.w);
            float c = Mathf.Clamp01(1 - a - b);
            return (ids.r == biome ? a : 0) + (ids.g == biome ? b : 0) + (ids.b == biome ? c : 0);
        }

        public static bool IsTerrain(Vector4 uv)
        {
            return uv.y is >= -99.5f and <= -98.5f;
        }
        public static uint TriangleSeed(Vector3 a, Vector3 b, Vector3 c, int seed)
        {
            uint x = PositionHash(a), y = PositionHash(b), z = PositionHash(c);
            if (x > y)
            {
                (y, x) = (x, y);
            }
            if (y > z)
            {
                (z, y) = (y, z);
            }
            if (x > y)
            {
                (y, x) = (x, y);
            }
            return Hash(x ^ Hash(y) ^ Hash(Hash(z)) ^ (uint)seed);
        }

        private static uint PositionHash(Vector3 p)
        {
            return Hash((uint)Mathf.RoundToInt(p.x * 1000)) ^
            Hash(Hash((uint)Mathf.RoundToInt(p.y * 1000))) ^ Hash(Hash(Hash((uint)Mathf.RoundToInt(p.z * 1000))));
        }

        public static uint Hash(uint x)
        {
            unchecked { x ^= x >> 16; x *= 0x7feb352du; x ^= x >> 15; x *= 0x846ca68bu; return x ^ (x >> 16); }
        }
        public static float Random01(ref uint state)
        {
            state = Hash(state + 0x9e3779b9u);
            return (state >> 8) * (1f / 16777216f);
        }
        public static Vector3 Barycentric(ref uint state)
        {
            float a = Mathf.Sqrt(Random01(ref state)), b = Random01(ref state);
            return new Vector3(1 - a, a * (1 - b), a * b);
        }
    }

    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    [System.Obsolete("Use DPT_ScatterSampling instead.")]
    public static class DPT_VegetationSampling
    {
        public static float Weight(Color32 ids, Vector4 uv, int biome)
        {
            return DPT_ScatterSampling.Weight(ids, uv, biome);
        }

        public static bool IsTerrain(Vector4 uv)
        {
            return DPT_ScatterSampling.IsTerrain(uv);
        }

        public static uint TriangleSeed(Vector3 a, Vector3 b, Vector3 c, int seed)
        {
            return DPT_ScatterSampling.TriangleSeed(a, b, c, seed);
        }

        public static uint Hash(uint x)
        {
            return DPT_ScatterSampling.Hash(x);
        }

        public static float Random01(ref uint state)
        {
            return DPT_ScatterSampling.Random01(ref state);
        }

        public static Vector3 Barycentric(ref uint state)
        {
            return DPT_ScatterSampling.Barycentric(ref state);
        }
    }
}
