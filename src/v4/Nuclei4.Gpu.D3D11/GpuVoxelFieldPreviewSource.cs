using System;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace Nuclei4
{
    // Uploads authored voxel maps without requiring a simulation or particle buffers.
    // Frames are consumed by the same renderer as solver-owned volume textures.
    internal sealed class GpuVoxelFieldPreviewSource : IDisposable
    {
        ID3D11Device device;
        ID3D11DeviceContext context;
        ID3D11Texture2D texture;
        object cachedField;
        object cachedData;
        int cachedIndex = -1, cachedVersion;
        long version;
        GpuDensityFieldPreviewFrame cachedFrame;
        float maximumValue;
        static readonly int[] DynamicChannels = { 7, 8, 9, 13 };

        internal GpuDensityFieldPreviewFrame Get(object field, object data, int dynamicVersion,
            int resX, int resY, int resZ, float voxelSize, int index, float minimum, float maximum,
            Func<int, int, int, int, double> sample)
        {
            if (field == null || resX < 2 || resY < 2 || resZ < 2
                || !VoxelPreviewField.IsGpuSupported(index)) return null;
            if (texture == null || !ReferenceEquals(field, cachedField)
                || !ReferenceEquals(data, cachedData) || index != cachedIndex || dynamicVersion != cachedVersion)
            {
                Upload(resX, resY, resZ, index, sample);
                cachedField = field; cachedData = data; cachedIndex = index; cachedVersion = dynamicVersion;
            }
            // Return a fresh frame: host styling must never accumulate on the cached frame.
            return new GpuDensityFieldPreviewFrame
            {
                SharedHandle = cachedFrame.SharedHandle, Width = cachedFrame.Width, Height = cachedFrame.Height,
                ResX = cachedFrame.ResX, ResY = cachedFrame.ResY, ResZ = cachedFrame.ResZ,
                SourceResX = resX, SourceResY = resY, SourceResZ = resZ,
                AxisMode = 3, AtlasColumns = cachedFrame.AtlasColumns, AtlasRows = cachedFrame.AtlasRows,
                VoxelSize = voxelSize, Version = version, ValueIndex = index,
                MinimumThreshold = minimum, MaximumThreshold = maximum,
                PreviewScale = VoxelPreviewField.IsStatic(index) && maximumValue > 0 ? 1f / maximumValue : 1f
            };
        }

        void Upload(int resX, int resY, int resZ, int index, Func<int, int, int, int, double> sample)
        {
            int x = resX, y = resY, z = resZ, columns, rows, width, height;
            while (true)
            {
                columns = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(z * (double)y / x)));
                rows = (z + columns - 1) / columns;
                width = checked(columns * x); height = checked(rows * y);
                if (width <= 16384 && height <= 16384 && (long)width * height <= 33554432) break;
                x = Math.Max(2, (int)(x * .9)); y = Math.Max(2, (int)(y * .9)); z = Math.Max(2, (int)(z * .9));
            }
            bool rgba = VoxelPreviewField.IsDynamicDensity(index);
            int channels = rgba ? 4 : 1;
            var values = new float[checked(width * height * channels)];
            // Negative values identify unset/static inactive cells, including unused tiles.
            if (!rgba) for (int i = 0; i < values.Length; i++) values[i] = -1;
            maximumValue = 0;
            for (int pz = 0; pz < z; pz++)
            for (int py = 0; py < y; py++)
            for (int px = 0; px < x; px++)
            {
                int sx = (int)Math.Round(px * (resX - 1.0) / (x - 1));
                int sy = (int)Math.Round(py * (resY - 1.0) / (y - 1));
                int sz = (int)Math.Round(pz * (resZ - 1.0) / (z - 1));
                int offset = (((pz / columns) * y + py) * width + (pz % columns) * x + px) * channels;
                if (rgba)
                {
                    for (int c = 0; c < 4; c++) values[offset + c] = Math.Max(0, Finite(sample(sx, sy, sz, DynamicChannels[c])));
                }
                else
                {
                    float value = Finite(sample(sx, sy, sz, index));
                    values[offset] = value;
                    maximumValue = Math.Max(maximumValue, value);
                }
            }
            if (device == null)
            {
                var result = D3D11.D3D11CreateDevice(IntPtr.Zero, DriverType.Hardware, DeviceCreationFlags.None,
                    new[] { FeatureLevel.Level_11_0 }, out device, out FeatureLevel level, out context);
                if (result.Failure) { Dispose(); throw new InvalidOperationException("Voxel preview D3D11 device: " + result); }
            }
            var description = new Texture2DDescription(rgba ? Format.R32G32B32A32_Float : Format.R32_Float,
                width, height, 1, 1, BindFlags.ShaderResource, ResourceUsage.Default, CpuAccessFlags.None,
                1, 0, ResourceOptionFlags.Shared);
            ID3D11Texture2D replacement = device.CreateTexture2D(description, null);
            try
            {
                context.UpdateSubresourceSafe(values, replacement, srcBytesPerElement: sizeof(float), subresource: 0,
                    rowPitch: checked(width * channels * sizeof(float)), depthPitch: 0, isCompressedResource: false);
                // Shared-resource use on the renderer device follows submission of the upload.
                context.Flush();
                using (IDXGIResource resource = replacement.QueryInterface<IDXGIResource>())
                    cachedFrame = new GpuDensityFieldPreviewFrame { SharedHandle = resource.SharedHandle,
                        Width = width, Height = height, ResX = x, ResY = y, ResZ = z, AtlasColumns = columns, AtlasRows = rows };
            }
            catch { replacement.Dispose(); throw; }
            texture?.Dispose(); texture = replacement;
            version++;
        }

        static float Finite(double value)
        {
            return double.IsNaN(value) || double.IsInfinity(value) ? -1 : (float)Math.Max(-float.MaxValue, Math.Min(float.MaxValue, value));
        }

        public void Dispose()
        {
            texture?.Dispose(); texture = null;
            context?.Dispose(); context = null;
            device?.Dispose(); device = null;
            cachedField = null; cachedData = null; cachedFrame = null;
        }
    }
}
