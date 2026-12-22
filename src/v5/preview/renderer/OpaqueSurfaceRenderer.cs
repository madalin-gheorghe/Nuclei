using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Rhino.Display;
using Rhino.Geometry;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace Nuclei5
{
    // The first-hit surface path uses the same shared density, gradient and occupancy resources.
    // Its native-resolution normal/depth pass and half-resolution contact pass are only allocated in Opaque mode.
    internal sealed class OpaqueSurfaceRenderer : IDisposable
    {
        readonly ID3D11Device device;
        readonly Dictionary<Guid, Target> targets = new Dictionary<Guid, Target>();
        ID3D11PixelShader ray, contact, composite;
        ID3D11BlendState overwrite, premultiplied;
        ID3D11Buffer viewportConstants;
        long sequence;

        internal OpaqueSurfaceRenderer(ID3D11Device device, byte[] rayBytes, byte[] contactBytes, byte[] compositeBytes)
        {
            this.device = device;
            try
            {
                ray = device.CreatePixelShader(rayBytes, null);
                contact = device.CreatePixelShader(contactBytes, null);
                composite = device.CreatePixelShader(compositeBytes, null);
                overwrite = device.CreateBlendState(BlendDescription.Opaque);
                premultiplied = device.CreateBlendState(BlendDescription.AlphaBlend);
                viewportConstants = device.CreateBuffer(96, BindFlags.ConstantBuffer, ResourceUsage.Dynamic, CpuAccessFlags.Write, ResourceOptionFlags.None, 0);
            }
            catch { Dispose(); throw; }
        }

        internal bool TryDraw(ID3D11DeviceContext1 context, RhinoViewport viewport, Vector3d extent, OpaqueGroundReceiver ground)
        {
            Viewport[] viewports = context.RSGetViewports<Viewport>();
            if (viewports.Length != 1 || extent.SquareLength <= 0) return false;
            Viewport full = viewports[0];
            if (!(full.Width > 0) || !(full.Height > 0) || float.IsInfinity(full.Width) || float.IsInfinity(full.Height)) return false;
            int width = Math.Max(1, (int)Math.Ceiling(full.Width));
            int height = Math.Max(1, (int)Math.Ceiling(full.Height));
            Target target = GetTarget(viewport.Id, width, height);
            var axis = viewport.CameraDirection;
            if (!axis.Unitize()) return false;
            axis /= extent.Length;
            float center = (float)(.5 * (axis * extent));
            var projection = viewport.GetTransform(Rhino.DocObjects.CoordinateSystem.World, Rhino.DocObjects.CoordinateSystem.Screen);
            var mode = viewport.DisplayMode;
            float linear = mode != null && (mode.Id == DisplayModeDescription.RenderedId ||
                string.Equals(mode.EnglishName, "Arctic", StringComparison.OrdinalIgnoreCase)) ? 1f : 0f;
            float[] values = { full.X, full.Y, full.Width, full.Height, full.Width / width, full.Height / height,
                1f / full.Width, 1f / full.Height, (float)axis.X, (float)axis.Y, (float)axis.Z, center,
                (float)projection.M20, (float)projection.M21, (float)projection.M22, (float)projection.M23,
                (float)projection.M30, (float)projection.M31, (float)projection.M32, (float)projection.M33,
                linear, 0f, 0f, 0f };
            var mapped = context.Map(viewportConstants, MapMode.WriteDiscard, Vortice.Direct3D11.MapFlags.None);
            try { Marshal.Copy(values, 0, mapped.DataPointer, values.Length); }
            finally { context.Unmap(viewportConstants); }

            var oldTargets = new ID3D11RenderTargetView[8];
            context.OMGetRenderTargets(oldTargets.Length, oldTargets, out var oldDepth);
            var oldConstants = new ID3D11Buffer[1];
            var first = new int[1];
            var counts = new int[1];
            var oldGeometry = new ID3D11ShaderResourceView[1];
            var oldContact = new ID3D11ShaderResourceView[1];
            context.PSGetConstantBuffers1(1, 1, oldConstants, first, counts);
            context.PSGetShaderResources(5, oldGeometry);
            context.PSGetShaderResources(8, oldContact);
            var oldShader = context.PSGetShader();
            try
            {
                context.PSSetShaderResource(5, null);
                context.PSSetShaderResource(8, null);
                context.PSSetConstantBuffer(1, viewportConstants);
                context.OMSetRenderTargets(target.GeometryTarget, null);
                context.RSSetViewport(new Viewport(0, 0, width, height, full.MinDepth, full.MaxDepth));
                context.ClearRenderTargetView(target.GeometryTarget, new Color4(0, 0, 0, 0));
                context.OMSetBlendState(overwrite);
                context.PSSetShader(ray);
                context.Draw(3, 0);

                context.OMSetRenderTargets(target.ContactTarget, null);
                context.PSSetShaderResource(5, target.GeometryView);
                context.RSSetViewport(new Viewport(0, 0, target.ContactWidth, target.ContactHeight, full.MinDepth, full.MaxDepth));
                context.PSSetShader(contact);
                context.Draw(3, 0);

                context.OMSetRenderTargets(oldTargets, oldDepth);
                context.RSSetViewports(viewports);
                if (ground != null)
                {
                    var document = viewport.ParentView?.Document;
                    bool previewOnly = document != null &&
                        !document.Objects.GetObjectList(Rhino.DocObjects.ObjectType.AnyObject).Any();
                    ground.Draw(context, oldDepth, previewOnly);
                }
                context.OMSetBlendState(premultiplied);
                context.PSSetShaderResource(8, target.ContactView);
                context.PSSetShader(composite);
                context.Draw(3, 0);
                return true;
            }
            finally
            {
                context.PSSetShaderResource(5, null);
                context.PSSetShaderResource(8, null);
                context.OMSetRenderTargets(oldTargets, oldDepth);
                context.RSSetViewports(viewports);
                context.PSSetConstantBuffers1(1, oldConstants, first, counts);
                context.PSSetShaderResources(5, oldGeometry);
                context.PSSetShaderResources(8, oldContact);
                context.PSSetShader(oldShader);
                foreach (var targetView in oldTargets) targetView?.Dispose();
                oldDepth?.Dispose(); oldConstants[0]?.Dispose(); oldGeometry[0]?.Dispose(); oldContact[0]?.Dispose(); oldShader?.Dispose();
                // The owning draw restores the other D3D state, including blend and depth.
            }
        }

        Target GetTarget(Guid viewport, int width, int height)
        {
            if (targets.TryGetValue(viewport, out var old))
            {
                if (old.Width == width && old.Height == height) { old.LastUse = ++sequence; return old; }
                old.Dispose(); targets.Remove(viewport);
            }
            if (targets.Count >= 4)
            {
                var oldest = targets.OrderBy(pair => pair.Value.LastUse).First();
                oldest.Value.Dispose(); targets.Remove(oldest.Key);
            }
            var target = new Target(device, width, height) { LastUse = ++sequence };
            targets.Add(viewport, target);
            return target;
        }

        public void Dispose()
        {
            foreach (var target in targets.Values) target.Dispose();
            targets.Clear(); ray?.Dispose(); contact?.Dispose(); composite?.Dispose(); overwrite?.Dispose(); premultiplied?.Dispose(); viewportConstants?.Dispose();
        }

        sealed class Target : IDisposable
        {
            internal readonly int Width, Height, ContactWidth, ContactHeight;
            internal long LastUse;
            ID3D11Texture2D geometry, ao;
            internal ID3D11RenderTargetView GeometryTarget, ContactTarget;
            internal ID3D11ShaderResourceView GeometryView, ContactView;
            internal Target(ID3D11Device device, int width, int height)
            {
                Width = width; Height = height; ContactWidth = (width + 1) / 2; ContactHeight = (height + 1) / 2;
                try
                {
                    geometry = device.CreateTexture2D(new Texture2DDescription(Format.R16G16B16A16_Float, width, height, 1, 1, BindFlags.RenderTarget | BindFlags.ShaderResource));
                    GeometryTarget = device.CreateRenderTargetView(geometry); GeometryView = device.CreateShaderResourceView(geometry);
                    ao = device.CreateTexture2D(new Texture2DDescription(Format.R8_UNorm, ContactWidth, ContactHeight, 1, 1, BindFlags.RenderTarget | BindFlags.ShaderResource));
                    ContactTarget = device.CreateRenderTargetView(ao); ContactView = device.CreateShaderResourceView(ao);
                }
                catch { Dispose(); throw; }
            }
            public void Dispose()
            { GeometryView?.Dispose(); GeometryTarget?.Dispose(); geometry?.Dispose(); ContactView?.Dispose(); ContactTarget?.Dispose(); ao?.Dispose(); }
        }
    }
}


