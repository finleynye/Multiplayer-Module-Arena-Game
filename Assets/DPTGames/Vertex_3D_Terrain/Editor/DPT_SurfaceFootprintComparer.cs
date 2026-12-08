using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    public static class DPT_SurfaceFootprintComparer
    {
        public struct TerrainStats
        {
            public int vertexCount;
            public int triangleCount;
            public long meshVRAMBytes;
            public long textureVRAMBytes;
            public long totalVRAMBytes;
        }

        public static TerrainStats CalculateTerrainFootprint(Mesh mesh, Texture2D microAtlas, Texture2DArray detailArray, Texture2DArray normalArray)
        {
            TerrainStats stats = new();
            if (mesh == null)
            {
                return stats;
            }

            stats.vertexCount = mesh.vertexCount;
            stats.triangleCount = (int)mesh.GetIndexCount(0) / 3;
            long bytesPerVertex = 12 + 12 + 4 + 8 + 8 + 8;
            stats.meshVRAMBytes = (stats.vertexCount * bytesPerVertex) + (stats.triangleCount * 6);
            stats.textureVRAMBytes = 0;
            if (microAtlas != null)
            {
                stats.textureVRAMBytes += GetTextureVRAMBytes(microAtlas);
            }

            if (detailArray != null)
            {
                stats.textureVRAMBytes += GetTextureVRAMBytes(detailArray);
            }

            if (normalArray != null)
            {
                stats.textureVRAMBytes += GetTextureVRAMBytes(normalArray);
            }

            stats.totalVRAMBytes = stats.meshVRAMBytes + stats.textureVRAMBytes;
            return stats;
        }

        public static long GetTextureVRAMBytes(Texture tex)
        {
            return GetTextureVRAMBytes(tex, out _);
        }

        public static long GetTextureVRAMBytes(Texture tex, out string debugInfo)
        {
            debugInfo = "";
            if (tex == null)
            {
                return 0;
            }

            if (tex is Texture2DArray array)
            {
                int w = array.width;
                int h = array.height;
                int slices = array.depth;
                TextureFormat format = array.format;

                long totalBytes = CalculateGpuTextureArrayBytes(w, h, slices, format, array.mipmapCount > 1);
                debugInfo = $"{w}x{h} {slices} slices {format} ({FormatBytes(totalBytes)})";
                return totalBytes;
            }

            if (tex is Texture2D t2d)
            {
                long totalBytes = CalculateGpuTexture2DBytes(t2d.width, t2d.height, t2d.format, t2d.mipmapCount > 1);
                debugInfo = $"{t2d.width}x{t2d.height} {t2d.format} ({FormatBytes(totalBytes)})";
                return totalBytes;
            }

            return 0;
        }

        public static long CalculateGpuTextureArrayBytes(int width, int height, int slices, TextureFormat format, bool hasMipmaps)
        {
            long singleSliceBytes = CalculateGpuTexture2DBytes(width, height, format, hasMipmaps);
            return singleSliceBytes * slices;
        }

        public static long CalculateGpuTexture2DBytes(int width, int height, TextureFormat format, bool hasMipmaps)
        {
            int blockSize;
            int bytesPerBlock;
            bool isCompressed;
            switch (format)
            {
                case TextureFormat.DXT1:
                case TextureFormat.BC4:
                    blockSize = 4;
                    bytesPerBlock = 8;
                    isCompressed = true;
                    break;
                case TextureFormat.DXT5:
                case TextureFormat.BC7:
                case TextureFormat.BC5:
                    blockSize = 4;
                    bytesPerBlock = 16;
                    isCompressed = true;
                    break;
                case TextureFormat.RGBA32:
                case TextureFormat.ARGB32:
                case TextureFormat.BGRA32:
                    blockSize = 1;
                    bytesPerBlock = 4;
                    isCompressed = false;
                    break;
                case TextureFormat.RGB24:
                    blockSize = 1;
                    bytesPerBlock = 3;
                    isCompressed = false;
                    break;
                case TextureFormat.R8:
                case TextureFormat.Alpha8:
                    blockSize = 1;
                    bytesPerBlock = 1;
                    isCompressed = false;
                    break;
                case TextureFormat.R16:
                case TextureFormat.RG16:
                    blockSize = 1;
                    bytesPerBlock = 2;
                    isCompressed = false;
                    break;
                default:
                    blockSize = 1;
                    bytesPerBlock = 4;
                    isCompressed = false;
                    break;
            }

            long totalBytes = 0;
            int curW = width;
            int curH = height;

            while (true)
            {
                long levelBytes;
                if (isCompressed)
                {
                    int blocksX = Mathf.Max(1, (curW + blockSize - 1) / blockSize);
                    int blocksY = Mathf.Max(1, (curH + blockSize - 1) / blockSize);
                    levelBytes = (long)blocksX * blocksY * bytesPerBlock;
                }
                else
                {
                    levelBytes = (long)curW * curH * bytesPerBlock;
                }

                totalBytes += levelBytes;

                if (!hasMipmaps || (curW == 1 && curH == 1))
                {
                    break;
                }

                curW = Mathf.Max(1, curW / 2);
                curH = Mathf.Max(1, curH / 2);
            }

            return totalBytes;
        }

        public static string FormatBytes(long bytes)
        {
            return bytes < 1024 ? $"{bytes} B" : bytes < 1024 * 1024 ? $"{bytes / 1024.0:F2} KB" : $"{bytes / (1024.0 * 1024.0):F2} MB";
        }
    }
}