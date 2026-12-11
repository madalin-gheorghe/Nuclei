using System.Runtime.InteropServices;

public static partial class MixedResolutionRenderProbe
{
    static readonly string[] AdaptiveFixtureNames =
        { "detail-bridge", "detail-corners", "detail-seams", "detail-empty", "detail-dense", "detail-threshold", "detail-far",
            "detail-distance-full", "detail-distance-seed", "detail-distance-random" };

    sealed partial record VolumeFixture
    {
        public static VolumeFixture Adaptive(string name, int sequenceFrame)
        {
            const int nx = 89, ny = 53, nz = 67, columns = 9;
            const int rows = (nz + columns - 1) / columns;
            const int width = nx * columns, height = ny * rows;
            var metadata = new VolumeMetadata
            {
                TestName = name,
                Pattern = name,
                ResX = nx, ResY = ny, ResZ = nz,
                Width = width, Height = height, AtlasColumns = columns, AtlasRows = rows
            };
            var density = new float[width * height * 4];
            var gradient = new Half[density.Length];
            int Pixel(int x, int y, int z) => ((z / columns * ny + y) * width + z % columns * nx + x) * 4;
            float Read(int x, int y, int z) => density[Pixel(
                Math.Clamp(x, 0, nx - 1), Math.Clamp(y, 0, ny - 1), Math.Clamp(z, 0, nz - 1))];
            void Set(int x, int y, int z, float value) => density[Pixel(x, y, z)] = value;

            if (name == "detail-bridge")
            {
                // The diagonal visits brick faces, edges and corners. The faint
                // connected run has one density sample per crossed X index.
                metadata.SequenceFrame = sequenceFrame;
                var bridge = new List<int[]>();
                int offset = sequenceFrame == 2 ? 5 : 0;
                for (int x = 20; x <= 68; x++)
                {
                    int y = 13 + (x - 20) / 2 + offset;
                    int z = 12 + (x - 20) / 2 + offset;
                    bridge.Add(new[] { x, y, z });
                    bool endpoint = x <= 24 || x >= 64;
                    if (endpoint || sequenceFrame is 1 or 2) Set(x, y, z, endpoint ? 0.60f : 0.29f);
                }
                metadata.BridgeGridPoints = bridge.ToArray();
                // A separate receding trail crosses in projection near the bridge.
                for (int x = 13; x <= 73; x++)
                    Set(x, 44 - (x - 13) / 7, 45 - (x - 13) / 3, 0.42f);
            }
            else if (name == "detail-corners")
            {
                for (int x = 8; x <= 48; x++)
                    Set(x, x, x + 8, 0.48f);
            }
            else if (name == "detail-seams")
            {
                for (int z = 5; z < nz - 2; z++)
                {
                    Set(0, 7 + z / 2, z, 0.48f);
                    Set(nx - 1, 38 - z / 2, z, 0.56f);
                    Set(17 + z, ny - 1, z, 0.42f);
                }
            }
            else if (name == "detail-distance-full")
            {
                for (int z = 0; z < nz; z++)
                    for (int y = 0; y < ny; y++)
                        for (int x = 0; x < nx; x++)
                            Set(x, y, z, 0.16f);
            }
            else if (name == "detail-distance-seed")
            {
                Set(42, 26, 34, 1.0f);
            }
            else if (name == "detail-distance-random")
            {
                for (int z = 2; z < nz - 1; z += 4)
                    for (int y = 2; y < ny - 1; y += 4)
                        for (int x = 2; x < nx - 1; x += 4)
                            if (((x * 374761393u) ^ (y * 668265263u) ^ (z * 2246822519u)) % 23 < 3)
                                Set(x, y, z, 0.55f);
            }
            else if (name == "detail-threshold")
            {
                // Neither endpoint sample is within [0.48, 0.52], but their
                // interpolant crosses the entire interval.
                for (int z = 17; z < 44; z++)
                    for (int x = 22; x < 67; x++)
                    {
                        Set(x, 25, z, 0.2f);
                        Set(x, 26, z, 0.8f);
                    }
            }
            else if (name is "detail-dense" or "detail-far")
            {
                int startY = name == "detail-dense" ? 11 : ny - 4;
                int endY = name == "detail-dense" ? 43 : ny - 3;
                for (int z = 17; z < 51; z++)
                    for (int y = startY; y < endY; y++)
                        for (int x = 22; x < 67; x++)
                            Set(x, y, z, 0.65f);
            }

            for (int z = 0; z < nz; z++)
                for (int y = 0; y < ny; y++)
                    for (int x = 0; x < nx; x++)
                    {
                        // Match the near/far finite differences of the diagnostic ant fixture.
                        const float nearWeight = 0.16f, farWeight = 0.17f;
                        float gx = nearWeight * (Read(x + 1, y, z) - Read(x - 1, y, z))
                            + farWeight * (Read(x + 2, y, z) - Read(x - 2, y, z));
                        float gy = nearWeight * (Read(x, y + 1, z) - Read(x, y - 1, z))
                            + farWeight * (Read(x, y + 2, z) - Read(x, y - 2, z));
                        float gz = nearWeight * (Read(x, y, z + 1) - Read(x, y, z - 1))
                            + farWeight * (Read(x, y, z + 2) - Read(x, y, z - 2));
                        float magnitude = MathF.Sqrt(gx * gx + gy * gy + gz * gz);
                        int pixel = Pixel(x, y, z);
                        if (magnitude > 0.000001f)
                        {
                            gradient[pixel] = (Half)(gx / magnitude);
                            gradient[pixel + 1] = (Half)(gy / magnitude);
                            gradient[pixel + 2] = (Half)(gz / magnitude);
                        }
                        gradient[pixel + 3] = (Half)magnitude;
                    }
            return new(metadata, MemoryMarshal.AsBytes(density.AsSpan()).ToArray(),
                MemoryMarshal.AsBytes(gradient.AsSpan()).ToArray(), "Deterministic adaptive volume diagnostic fixture.");
        }
    }
}
