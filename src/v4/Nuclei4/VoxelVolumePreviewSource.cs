using System;

namespace Nuclei4
{
    internal sealed class VoxelVolumePreviewSource : IDisposable
    {
        readonly GpuVoxelFieldPreviewSource source = new GpuVoxelFieldPreviewSource();

        internal GpuDensityFieldPreviewFrame Get(VoxelField field, int index, float minimum, float maximum)
        {
            if (field == null || field.ResX < 2 || field.ResY < 2 || field.ResZ < 2) return null;
            if (VoxelPreviewField.IsDynamicDensity(index)) field.EnsureDynamicStateCurrent();
            return source.Get(field, field.Data, VoxelPreviewField.IsDynamicDensity(index) ? field.DynamicVersion : 0,
                field.ResX, field.ResY, field.ResZ, (float)field.VoxelSize, index, minimum, maximum,
                (x, y, z, channel) =>
                {
                    int flat = field.Data.FlatIndex(x, y, z);
                    return field.Data.IsActive(flat) ? field.GetScalarValue(channel, flat) : -1;
                });
        }

        public void Dispose() { source.Dispose(); }
    }
}
