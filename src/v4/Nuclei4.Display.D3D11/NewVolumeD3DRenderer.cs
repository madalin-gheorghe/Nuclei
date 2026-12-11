using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Rhino.Geometry;

using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace Nuclei4
{
    // A separate spatial-only draw path. The source atlas, transfer function and
    // per-ray sample budget are supplied unchanged by the existing renderer.
    internal sealed class NewVolumeD3DRenderer : IDisposable
    {
        const int MaximumCachedViewports = 4;
        readonly ID3D11Device device;
        readonly Dictionary<Guid, ReducedTarget> targets = new Dictionary<Guid, ReducedTarget>();
        ID3D11PixelShader rayShader;
        ID3D11PixelShader compositeShader;
        ID3D11ComputeShader tileProjectionShader;
        ID3D11BlendState premultipliedBlend;
        ID3D11BlendState opaqueBlend;
        ID3D11Buffer viewportConstants;
        long useSequence;

        public sealed class TileProjection
        {
            public Transform WorldToScreen;
            public ID3D11Buffer FieldConstants;
            public ID3D11ShaderResourceView Density;
            public ID3D11ShaderResourceView Bricks;
            public int BricksX, BricksY, BricksZ;
            public int SubpixelGrid;
            public float Spacing, VariationTolerance;
            public float MinimumThreshold, MaximumThreshold;
            public int ValueIndex;
            public long BrickRevision;
            public IntPtr GradientHandle;
            public Vector3d VolumeSize;
            public bool AllBricks, CameraInside, ForceNative;
            public bool FailBeforeComposite, CompositeStarted;
            public bool NativeOnly => CameraInside || ForceNative;
        }

        struct TileMaskKey
        {
            public Viewport Raster;
            public Transform WorldToScreen;
            public Vector3d VolumeSize;
            public long BrickRevision;
            public IntPtr GradientHandle;
            public float MinimumThreshold, MaximumThreshold, VariationTolerance;
            public int ValueIndex;
            public bool AllBricks, CameraInside, ForceNative;

            public bool Matches(TileMaskKey other)
            {
                return Raster.X == other.Raster.X && Raster.Y == other.Raster.Y
                    && Raster.Width == other.Raster.Width && Raster.Height == other.Raster.Height
                    && WorldToScreen.Equals(other.WorldToScreen) && VolumeSize.Equals(other.VolumeSize)
                    && BrickRevision == other.BrickRevision && GradientHandle == other.GradientHandle
                    && MinimumThreshold == other.MinimumThreshold
                    && MaximumThreshold == other.MaximumThreshold && VariationTolerance == other.VariationTolerance
                    && ValueIndex == other.ValueIndex && AllBricks == other.AllBricks
                    && CameraInside == other.CameraInside && ForceNative == other.ForceNative;
            }
        }

        public NewVolumeD3DRenderer(ID3D11Device device, byte[] rayBytecode, byte[] compositeBytecode,
            byte[] tileProjectionBytecode = null)
        {
            this.device = device;
            try
            {
                rayShader = device.CreatePixelShader(rayBytecode, null);
                compositeShader = device.CreatePixelShader(compositeBytecode, null);
                if (tileProjectionBytecode != null)
                    tileProjectionShader = device.CreateComputeShader(tileProjectionBytecode, null);
                premultipliedBlend = device.CreateBlendState(BlendDescription.AlphaBlend);
                opaqueBlend = device.CreateBlendState(BlendDescription.Opaque);
                viewportConstants = device.CreateBuffer(tileProjectionShader == null ? 32 : 112, BindFlags.ConstantBuffer,
                    ResourceUsage.Dynamic, CpuAccessFlags.Write, ResourceOptionFlags.None, 0);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public bool TryDraw(ID3D11DeviceContext1 context, Guid viewportId, TileProjection projection = null,
            ID3D11PixelShader volumeRayShader = null)
        {
            Viewport[] originalViewports = context.RSGetViewports<Viewport>();
            // A single fullscreen triangle cannot address several raster viewports.
            // Preserve the original path for an unsupported host draw configuration.
            if (originalViewports.Length != 1) return false;
            Viewport full = originalViewports[0];
            if (!(full.Width > 0) || !(full.Height > 0)
                || float.IsInfinity(full.Width) || float.IsInfinity(full.Height)) return false;

            int width = Math.Max(1, (int)Math.Ceiling(full.Width * 0.5));
            int height = Math.Max(1, (int)Math.Ceiling(full.Height * 0.5));
            int tilesX = projection == null ? 0 : (int)Math.Ceiling(full.Width / 16.0);
            int tilesY = projection == null ? 0 : (int)Math.Ceiling(full.Height / 16.0);
            ReducedTarget target = GetTarget(viewportId, width, height, tilesX, tilesY);
            // The full raster viewport, not RhinoViewport.Size, determines the
            // low-resolution target. This also handles odd-size captures and origins.
            float[] values = projection == null ? new[]
            {
                full.X, full.Y, full.Width, full.Height,
                full.Width / width, full.Height / height, 1.0f / full.Width, 1.0f / full.Height
            } : AdaptiveConstants(full, width, height, projection);
            MappedSubresource mapped = context.Map(viewportConstants, MapMode.WriteDiscard, Vortice.Direct3D11.MapFlags.None);
            try { Marshal.Copy(values, 0, mapped.DataPointer, values.Length); }
            finally { context.Unmap(viewportConstants); }

            ID3D11RenderTargetView[] originalTargets = new ID3D11RenderTargetView[8];
            ID3D11DepthStencilView originalDepth = null;
            ID3D11Buffer[] originalConstants = new ID3D11Buffer[1];
            int[] originalFirstConstants = new int[1];
            int[] originalConstantCounts = new int[1];
            ID3D11ShaderResourceView[] originalResources = new ID3D11ShaderResourceView[projection == null ? 1 : 2];
            ID3D11PixelShader originalShader = null;
            try
            {
                context.OMGetRenderTargets(originalTargets.Length, originalTargets, out originalDepth);
                context.PSGetConstantBuffers1(1, 1, originalConstants, originalFirstConstants, originalConstantCounts);
                context.PSGetShaderResources(5, originalResources);
                originalShader = context.PSGetShader();
                try
                {
                    if (projection != null)
                    {
                        context.PSSetShaderResource(6, null);
                        var maskKey = new TileMaskKey
                        {
                            Raster = full,
                            WorldToScreen = projection.WorldToScreen,
                            VolumeSize = projection.VolumeSize,
                            BrickRevision = projection.BrickRevision,
                            GradientHandle = projection.GradientHandle,
                            MinimumThreshold = projection.MinimumThreshold,
                            MaximumThreshold = projection.MaximumThreshold,
                            VariationTolerance = projection.VariationTolerance,
                            ValueIndex = projection.ValueIndex,
                            AllBricks = projection.AllBricks,
                            CameraInside = projection.CameraInside,
                            ForceNative = projection.ForceNative
                        };
                        if (!target.HasTileMask || !target.MaskKey.Matches(maskKey))
                        {
                            target.HasTileMask = false;
                            ProjectTiles(context, target, projection);
                            target.MaskKey = maskKey;
                            target.HasTileMask = true;
                            target.TileBuilds++;
                        }
                    }
                    context.PSSetShaderResource(5, null);
                    context.PSSetConstantBuffer(1, viewportConstants);
                    bool nativeOnly = projection != null && projection.NativeOnly;
                    if (!nativeOnly)
                    {
                        context.OMSetRenderTargets(target.RenderTarget, null);
                        context.RSSetViewport(new Viewport(0, 0, width, height, full.MinDepth, full.MaxDepth));
                        context.ClearRenderTargetView(target.RenderTarget, new Color4(0, 0, 0, 0));
                        context.OMSetBlendState(opaqueBlend);
                        context.PSSetShader(volumeRayShader ?? rayShader);
                        context.Draw(3, 0);
                    }

                    // Unbind the off-screen target before sampling it. Filtering
                    // premultiplied color avoids a dark fringe at transparent edges.
                    context.OMSetRenderTargets(originalTargets, originalDepth);
                    context.RSSetViewports(originalViewports);
                    context.OMSetBlendState(premultipliedBlend);
                    context.PSSetShader(compositeShader);
                    if (!nativeOnly) context.PSSetShaderResource(5, target.ShaderResource);
                    if (projection != null) context.PSSetShaderResource(6, target.TileResource);
                    if (projection != null)
                    {
                        if (projection.FailBeforeComposite) return false;
                        projection.CompositeStarted = true;
                    }
                    context.Draw(3, 0);
                    return true;
                }
                finally
                {
                    context.PSSetShaderResource(5, null);
                    if (projection != null) context.PSSetShaderResource(6, null);
                    context.OMSetRenderTargets(originalTargets, originalDepth);
                    context.RSSetViewports(originalViewports);
                    context.PSSetConstantBuffers1(1, originalConstants, originalFirstConstants, originalConstantCounts);
                    context.PSSetShaderResources(5, originalResources);
                    context.PSSetShader(originalShader);
                    // The owning renderer restores the caller's blend/depth/raster
                    // state; its fallback draw explicitly restores its own blend.
                }
            }
            finally
            {
                foreach (ID3D11RenderTargetView view in originalTargets) if (view != null) view.Dispose();
                if (originalDepth != null) originalDepth.Dispose();
                if (originalConstants[0] != null) originalConstants[0].Dispose();
                foreach (ID3D11ShaderResourceView resource in originalResources) if (resource != null) resource.Dispose();
                if (originalShader != null) originalShader.Dispose();
            }
        }

        static float[] AdaptiveConstants(Viewport full, int width, int height, TileProjection projection)
        {
            Transform matrix = projection.WorldToScreen;
            return new[]
            {
                full.X, full.Y, full.Width, full.Height,
                full.Width / width, full.Height / height, 1.0f / full.Width, 1.0f / full.Height,
                (float)matrix.M00, (float)matrix.M01, (float)matrix.M02, (float)matrix.M03,
                (float)matrix.M10, (float)matrix.M11, (float)matrix.M12, (float)matrix.M13,
                (float)matrix.M20, (float)matrix.M21, (float)matrix.M22, (float)matrix.M23,
                (float)matrix.M30, (float)matrix.M31, (float)matrix.M32, (float)matrix.M33,
                projection.SubpixelGrid, projection.Spacing, projection.VariationTolerance, projection.AllBricks ? 1.0f : 0.0f
            };
        }

        void ProjectTiles(ID3D11DeviceContext1 context, ReducedTarget target, TileProjection projection)
        {
            context.ClearUnorderedAccessView(target.TileOutput, new Int4(projection.CameraInside ? 16 : projection.ForceNative ? 32 : 0));
            if (projection.NativeOnly) return;
            var old = new ID3D11Buffer[1];
            var first = new int[1];
            var counts = new int[1];
            context.CSGetConstantBuffers1(1, 1, old, first, counts);
            try
            {
                context.CSSetShader(tileProjectionShader);
                context.CSSetConstantBuffer(0, projection.FieldConstants);
                context.CSSetConstantBuffer(1, viewportConstants);
                context.CSSetShaderResource(0, projection.Density);
                context.CSSetShaderResource(3, projection.Bricks);
                context.CSSetUnorderedAccessView(0, target.TileOutput, -1);
                context.Dispatch((projection.BricksX + 3) / 4, (projection.BricksY + 3) / 4, (projection.BricksZ + 3) / 4);
            }
            finally
            {
                context.CSSetUnorderedAccessView(0, null, -1);
                context.CSSetShaderResource(0, null);
                context.CSSetShaderResource(3, null);
                context.CSSetConstantBuffers1(1, old, first, counts);
                if (old[0] != null) old[0].Dispose();
            }
        }

        internal ID3D11Texture2D GetTileTexture(Guid viewportId)
        {
            ReducedTarget target;
            return targets.TryGetValue(viewportId, out target) ? target.TileTexture : null;
        }

        internal long GetTileBuilds(Guid viewportId)
        {
            ReducedTarget target;
            return targets.TryGetValue(viewportId, out target) ? target.TileBuilds : 0;
        }

        ReducedTarget GetTarget(Guid viewportId, int width, int height, int tilesX, int tilesY)
        {
            ReducedTarget target;
            if (targets.TryGetValue(viewportId, out target))
            {
                if (target.Width == width && target.Height == height && target.TilesX == tilesX && target.TilesY == tilesY)
                {
                    target.LastUse = ++useSequence;
                    return target;
                }
                target.Dispose();
                targets.Remove(viewportId);
            }
            if (targets.Count >= MaximumCachedViewports)
            {
                Guid oldestId = Guid.Empty;
                long oldestUse = long.MaxValue;
                foreach (KeyValuePair<Guid, ReducedTarget> pair in targets)
                    if (pair.Value.LastUse < oldestUse) { oldestId = pair.Key; oldestUse = pair.Value.LastUse; }
                targets[oldestId].Dispose();
                targets.Remove(oldestId);
            }
            target = new ReducedTarget(device, width, height, tilesX, tilesY) { LastUse = ++useSequence };
            targets.Add(viewportId, target);
            return target;
        }

        public void Dispose()
        {
            foreach (ReducedTarget target in targets.Values) target.Dispose();
            targets.Clear();
            if (viewportConstants != null) viewportConstants.Dispose();
            if (opaqueBlend != null) opaqueBlend.Dispose();
            if (premultipliedBlend != null) premultipliedBlend.Dispose();
            if (compositeShader != null) compositeShader.Dispose();
            if (rayShader != null) rayShader.Dispose();
            if (tileProjectionShader != null) tileProjectionShader.Dispose();
            viewportConstants = null;
            opaqueBlend = null;
            premultipliedBlend = null;
            compositeShader = null;
            rayShader = null;
            tileProjectionShader = null;
        }

        sealed class ReducedTarget : IDisposable
        {
            public readonly int Width;
            public readonly int Height;
            public readonly int TilesX, TilesY;
            public bool HasTileMask;
            public long TileBuilds;
            public TileMaskKey MaskKey;
            public long LastUse;
            ID3D11Texture2D texture;
            public ID3D11RenderTargetView RenderTarget;
            public ID3D11ShaderResourceView ShaderResource;
            public ID3D11Texture2D TileTexture;
            public ID3D11UnorderedAccessView TileOutput;
            public ID3D11ShaderResourceView TileResource;

            public ReducedTarget(ID3D11Device device, int width, int height, int tilesX, int tilesY)
            {
                Width = width;
                Height = height;
                TilesX = tilesX;
                TilesY = tilesY;
                try
                {
                    texture = device.CreateTexture2D(new Texture2DDescription(
                        Format.R16G16B16A16_Float, width, height, 1, 1,
                        BindFlags.RenderTarget | BindFlags.ShaderResource, ResourceUsage.Default,
                        CpuAccessFlags.None, 1, 0, ResourceOptionFlags.None));
                    RenderTarget = device.CreateRenderTargetView(texture);
                    ShaderResource = device.CreateShaderResourceView(texture);
                    if (tilesX > 0 && tilesY > 0)
                    {
                        TileTexture = device.CreateTexture2D(new Texture2DDescription(
                            Format.R32_UInt, tilesX, tilesY, 1, 1,
                            BindFlags.UnorderedAccess | BindFlags.ShaderResource, ResourceUsage.Default,
                            CpuAccessFlags.None, 1, 0, ResourceOptionFlags.None));
                        TileOutput = device.CreateUnorderedAccessView(TileTexture);
                        TileResource = device.CreateShaderResourceView(TileTexture);
                    }
                }
                catch { Dispose(); throw; }
            }

            public void Dispose()
            {
                if (ShaderResource != null) ShaderResource.Dispose();
                if (RenderTarget != null) RenderTarget.Dispose();
                if (texture != null) texture.Dispose();
                if (TileResource != null) TileResource.Dispose();
                if (TileOutput != null) TileOutput.Dispose();
                if (TileTexture != null) TileTexture.Dispose();
                ShaderResource = null;
                RenderTarget = null;
                texture = null;
                TileResource = null;
                TileOutput = null;
                TileTexture = null;
            }
        }
    }
}
