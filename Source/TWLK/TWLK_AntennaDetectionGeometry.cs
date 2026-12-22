namespace TWLK
{
    // Coarse map-anchored regions prevent a signal from following a hidden pawn exactly.
    public static class TWLK_AntennaDetectionGeometry
    {
        public static bool TryRegion(int x, int z, int sizeX, int sizeZ, int width,
            out int minX, out int minZ, out int maxX, out int maxZ)
        {
            minX = minZ = maxX = maxZ = 0;
            if (width <= 0 || sizeX <= 0 || sizeZ <= 0 || x < 0 || z < 0 || x >= sizeX || z >= sizeZ)
                return false;
            minX = x / width * width;
            minZ = z / width * width;
            // Avoid arithmetic overflow even for synthetic boundary-test sizes.
            maxX = minX + System.Math.Min(width - 1, sizeX - 1 - minX);
            maxZ = minZ + System.Math.Min(width - 1, sizeZ - 1 - minZ);
            return true;
        }
    }
}
