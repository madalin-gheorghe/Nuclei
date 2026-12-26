using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

using Rhino.Display;
using Rhino.DocObjects;
using Rhino.Geometry;

using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace Nuclei5
{
    internal enum VolumePreviewStyle { Original, Translucent, Opaque }

    internal sealed class GpuDensityFieldD3DRenderer
    {
        const int ConstantBufferFloatCount = 64;
        const int ConstantBufferBytes = ConstantBufferFloatCount * sizeof(float);
        const int FullscreenVertexCount = 3;
        static readonly string StatusPath = RendererDiagnostics.FilePath("NucleiGpuDensityFieldRenderer.txt");

        static readonly GpuDensityFieldD3DRenderer instance = new GpuDensityFieldD3DRenderer();

        readonly Dictionary<Guid, SharedTextureView> sharedTextureViews = new Dictionary<Guid, SharedTextureView>();
        readonly Dictionary<Guid, SharedTextureView> foodOverlayTextureViews = new Dictionary<Guid, SharedTextureView>();

        IntPtr devicePtr = IntPtr.Zero;
        IntPtr contextPtr = IntPtr.Zero;
        ID3D11Device device;
        ID3D11DeviceContext1 context;
        ID3D11VertexShader vertexShader;
        ID3D11PixelShader pixelShader;
        ID3D11PixelShader highVolumeV2Shader;
        bool highVolumeV2ShaderUnavailable;
        ID3D11PixelShader fastVolumeV2Shader;
        bool fastVolumeV2ShaderUnavailable;
        ID3D11PixelShader luminousHoneyShader;
        bool luminousHoneyShaderUnavailable;
        internal static VolumePreviewStyle LastDrawnVolumeStyle { get; private set; }
        internal static Guid LastDrawnViewport { get; private set; }
        ID3D11PixelShader compositeShader;
        ID3D11PixelShader referenceShader;
        ID3D11PixelShader flatShader;
        ID3D11ComputeShader occupancyShader;
        ID3D11ComputeShader cellOccupancyShader;
        ID3D11ComputeShader hierarchyShader;
        ID3D11ComputeShader distanceInitShader;
        ID3D11ComputeShader distancePassShader;
        ID3D11ComputeShader shadowShader;
        ID3D11BlendState blendState;
        ID3D11BlendState opaqueBlendState;
        ID3D11BlendState referenceBlendState;
        ID3D11RasterizerState rasterizerState;
        ID3D11DepthStencilState depthDisabledState;
        ID3D11SamplerState atlasSamplerState;
        ID3D11Texture2D transferTexture;
        ID3D11ShaderResourceView transferTextureView;
        ID3D11Buffer constantBuffer;
        bool disabled;
        bool rhinoVersionUnsupported;
        bool loggedSuccess;
        readonly Dictionary<Guid, bool> loggedFancyStates = new Dictionary<Guid, bool>();
        readonly Dictionary<Guid, string> adaptiveProbeRoutes = new Dictionary<Guid, string>();
        readonly Dictionary<Guid, int> adaptiveProbeFoodDraws = new Dictionary<Guid, int>();
        int adaptiveProbeAcceleration = -1;
        bool adaptiveProbeFailure;

        GpuDensityFieldD3DRenderer()
        {
        }

        public static bool TryDraw(Guid solverId, DrawEventArgs e, GpuDensityFieldPreviewFrame frame)
        {
            return e != null && TryDraw(solverId, e.Display, e.Viewport, frame);
        }

        public static bool TryDraw(Guid solverId, DisplayPipeline display, RhinoViewport viewport, GpuDensityFieldPreviewFrame frame)
        {
            return instance.TryDrawForHost(solverId, display, viewport, frame);
        }

        internal static bool TryDraw(Guid solverId, DrawEventArgs e, GpuDensityFieldPreviewFrame frame, VolumePreviewStyle style)
        {
            return e != null && instance.TryDrawForHost(solverId, e.Display, e.Viewport, frame, style);
        }

        internal static void ConfigureAdaptiveProbe(int acceleration, bool failBeforeComposite)
        {
            if (acceleration < -1 || acceleration > 2) throw new ArgumentOutOfRangeException(nameof(acceleration));
            instance.adaptiveProbeAcceleration = acceleration;
            instance.adaptiveProbeFailure = failBeforeComposite;
            instance.adaptiveProbeRoutes.Clear();
            instance.adaptiveProbeFoodDraws.Clear();
        }

        internal static Dictionary<Guid, string> GetAdaptiveProbeRoutes()
        {
            return new Dictionary<Guid, string>(instance.adaptiveProbeRoutes);
        }

        internal static int GetAdaptiveProbeFoodDraws(Guid solverId)
        {
            int count;
            return instance.adaptiveProbeFoodDraws.TryGetValue(solverId, out count) ? count : 0;
        }

        bool TryDrawForHost(Guid solverId, DisplayPipeline display, RhinoViewport viewport, GpuDensityFieldPreviewFrame frame, VolumePreviewStyle style = VolumePreviewStyle.Original)
        {
            if (adaptiveProbeAcceleration < 0) return TryDrawInternal(solverId, display, viewport, frame, presentation: style);
            bool requestAdaptive = frame != null && frame.UseNewRenderer && frame.VolumeMode && !frame.FancyRender
                && !frame.FoodOverlay && frame.VolumeRendererVersion == 2 && frame.HasGradientTexture;
            if (requestAdaptive)
            {
                bool result = TryDrawAdaptiveCore(solverId, display, viewport, frame, 2, 0.125f, 0.0f,
                    true, false, adaptiveProbeAcceleration, adaptiveProbeFailure, out bool compositeStarted);
                if (result || compositeStarted)
                {
                    adaptiveProbeRoutes[solverId] = result ? "adaptive" : "adaptive-composite-started";
                    return true;
                }
            }
            bool existing = TryDrawInternal(solverId, display, viewport, frame, presentation: style);
            adaptiveProbeRoutes[solverId] = !existing ? "unavailable" : requestAdaptive ? "existing-fallback" : "existing";
            return existing;
        }

        internal static bool TryDrawReference(Guid solverId, DrawEventArgs e, GpuDensityFieldPreviewFrame frame,
            float spacingInVoxels, float offsetX, float offsetY, bool useFlat, bool sampleIds, int acceleration)
        {
            if (e == null || frame == null || !frame.VolumeMode || frame.FancyRender) return false;
            if (!(Math.Abs(offsetX) < 0.5f && Math.Abs(offsetY) < 0.5f)) return false;
            if ((useFlat || sampleIds) && spacingInVoxels != 0.0f) return false;
            if (acceleration < 0 || acceleration > 2 || (acceleration != 0 && !useFlat)) return false;
            if (sampleIds && (frame.VolumeSampleCount <= 0 || frame.VolumeSampleCount > 96)) return false;
            return (spacingInVoxels == 0.0f || (spacingInVoxels >= 0.0625f && spacingInVoxels <= 0.5f))
                && instance.TryDrawInternal(solverId, e.Display, e.Viewport, frame, spacingInVoxels, offsetX, offsetY,
                    useFlat, sampleIds, acceleration: acceleration);
        }

        internal static bool TryDrawAdaptive(Guid solverId, DrawEventArgs e, GpuDensityFieldPreviewFrame frame,
            int subpixelGrid, float spacing, float variationTolerance, bool allBricks, bool forceNative, int acceleration)
        {
            return e != null && TryDrawAdaptiveViewport(solverId, e.Display, e.Viewport, frame, subpixelGrid, spacing,
                variationTolerance, allBricks, forceNative, acceleration);
        }

        internal static bool TryDrawAdaptiveViewport(Guid solverId, DisplayPipeline display, RhinoViewport viewport,
            GpuDensityFieldPreviewFrame frame, int subpixelGrid, float spacing, float variationTolerance,
            bool allBricks, bool forceNative, int acceleration)
        {
            return instance.TryDrawAdaptiveCore(solverId, display, viewport, frame, subpixelGrid, spacing,
                variationTolerance, allBricks, forceNative, acceleration, false, out _);
        }

        bool TryDrawAdaptiveCore(Guid solverId, DisplayPipeline display, RhinoViewport viewport,
            GpuDensityFieldPreviewFrame frame, int subpixelGrid, float spacing, float variationTolerance,
            bool allBricks, bool forceNative, int acceleration, bool failBeforeComposite, out bool compositeStarted)
        {
            compositeStarted = false;
            if (display == null || viewport == null || frame == null || !frame.IsValid || !frame.VolumeMode || frame.FancyRender || frame.FoodOverlay
                || (subpixelGrid != 1 && subpixelGrid != 2) || !(spacing == 0.0f || spacing >= 0.0625f && spacing <= 0.5f)
                || !(variationTolerance >= 0.0f && variationTolerance <= 1.0f) || acceleration < 0 || acceleration > 2)
                return false;
            Point3d eye = viewport.CameraLocation;
            BoundingBox bounds = frame.ClippingBox;
            var projection = new NewVolumeD3DRenderer.TileProjection
            {
                WorldToScreen = viewport.GetTransform(CoordinateSystem.World, CoordinateSystem.Screen),
                SubpixelGrid = subpixelGrid,
                Spacing = spacing,
                VariationTolerance = variationTolerance,
                MinimumThreshold = frame.MinimumThreshold,
                MaximumThreshold = frame.MaximumThreshold,
                ValueIndex = frame.ValueIndex,
                GradientHandle = frame.GradientSharedHandle,
                VolumeSize = bounds.Diagonal,
                AllBricks = allBricks,
                ForceNative = forceNative,
                FailBeforeComposite = failBeforeComposite,
                CameraInside = viewport.IsPerspectiveProjection && bounds.Contains(eye)
            };
            bool result = TryDrawInternal(solverId, display, viewport, frame, 0.0f,
                useFlat: true, adaptive: projection, acceleration: acceleration);
            compositeStarted = projection.CompositeStarted;
            return result;
        }

        // The probe borrows this texture on the draw thread for diagnostics.
        internal static ID3D11Texture2D GetAdaptiveTileTexture(Guid solverId, Guid viewportId)
        {
            SharedTextureView view;
            return instance.sharedTextureViews.TryGetValue(solverId, out view) ? view.GetAdaptiveTileTexture(viewportId) : null;
        }

        internal static long[] GetAdaptiveCacheStamp(Guid solverId, Guid viewportId)
        {
            SharedTextureView view;
            return instance.sharedTextureViews.TryGetValue(solverId, out view) ? view.GetAdaptiveCacheStamp(viewportId) : null;
        }

        internal static ID3D11Texture2D[] GetHierarchyTextures(Guid solverId)
        {
            SharedTextureView view;
            return instance.sharedTextureViews.TryGetValue(solverId, out view) ? view.GetHierarchyTextures() : null;
        }

        internal static ID3D11Texture2D[] GetDistanceTextures(Guid solverId)
        {
            SharedTextureView view;
            return instance.sharedTextureViews.TryGetValue(solverId, out view) ? view.GetDistanceTextures() : null;
        }

        public static bool TryDrawFoodOverlay(Guid solverId, DrawEventArgs e, GpuDensityFieldPreviewFrame frame)
        {
            return e != null && TryDrawFoodOverlay(solverId, e.Display, e.Viewport, frame);
        }

        public static bool TryDrawFoodOverlay(Guid solverId, DisplayPipeline display, RhinoViewport viewport, GpuDensityFieldPreviewFrame frame)
        {
            if (frame == null || !frame.ColorTexture) return false;
            bool drawn = instance.TryDrawInternal(solverId, display, viewport, frame.CreateFoodOverlay());
            if (drawn && instance.adaptiveProbeAcceleration >= 0)
                instance.adaptiveProbeFoodDraws[solverId] = GetAdaptiveProbeFoodDraws(solverId) + 1;
            return drawn;
        }

        public static void Unregister(Guid solverId)
        {
            instance.UnregisterInternal(solverId);
        }

        public static void InvalidateHistory(Guid solverId)
        {
            instance.InvalidateHistoryInternal(solverId);
        }

        public static bool NeedsFancyRefinement(Guid solverId)
        {
            SharedTextureView view;
            return instance.sharedTextureViews.TryGetValue(solverId, out view) && view.NeedsFancyRefinement;
        }

        void InvalidateHistoryInternal(Guid solverId)
        {
            SharedTextureView view;
            if (sharedTextureViews.TryGetValue(solverId, out view)) view.InvalidateFancyHistory();
        }

        bool TryDrawInternal(Guid solverId, DisplayPipeline display, RhinoViewport viewport, GpuDensityFieldPreviewFrame frame,
            float referenceSpacing = -1.0f, float referenceOffsetX = 0.0f, float referenceOffsetY = 0.0f,
            bool useFlat = false, bool sampleIds = false, NewVolumeD3DRenderer.TileProjection adaptive = null,
            int acceleration = 0, VolumePreviewStyle presentation = VolumePreviewStyle.Original)
        {
            if (disabled || display == null || viewport == null || frame == null || !frame.IsValid) return false;
            bool composite = frame.PlanarArgb != null;
            if (!composite && (frame.TextureDescriptor.Backend != GpuBackendKind.Direct3D11
                || frame.TextureDescriptor.Interop != GpuInteropKind.Direct3D11SharedTexture)) return false;
            if (rhinoVersionUnsupported) return false;

            try
            {
                if (Rhino.RhinoApp.ExeVersion < 9)
                {
                    rhinoVersionUnsupported = true;
                    return false;
                }

                IntPtr currentDevicePtr;
                IntPtr currentContextPtr;
                if (!RhinoWipD3DPreviewProbe.TryGetRhinoD3D(display, viewport, out currentDevicePtr, out currentContextPtr))
                {
                    return false;
                }

                EnsureDevice(currentDevicePtr, currentContextPtr);
                if (device == null || context == null) return false;
                bool reference = referenceSpacing >= 0.0f;
                if (reference) EnsureReferenceResources();
                if (useFlat) EnsureFlatResources();
                if (acceleration == 1 && hierarchyShader == null)
                    hierarchyShader = device.CreateComputeShader(LoadShaderBytecode("DensityPreviewHierarchy",
                        "CSBuildCellHierarchy", "cs_5_0", "#define NUCLEI_VOLUME_HIERARCHY\n"), null);
                if (acceleration == 2) EnsureDistanceShaders();

                SharedTextureView textureView = GetSharedTextureView(solverId, frame.FoodOverlay);
                if (!reference) textureView.DisableAdaptiveRenderer();
                if (!textureView.TryUpdate(device, context, frame, useFlat))
                {
                    return false;
                }

                bool previousFancyState;
                if (!loggedFancyStates.TryGetValue(solverId, out previousFancyState) || previousFancyState != frame.FancyRender)
                {
                    loggedFancyStates[solverId] = frame.FancyRender;
                    WriteStatus("fancy_state enabled=" + frame.FancyRender.ToString(CultureInfo.InvariantCulture)
                        + " value=" + frame.ValueIndex.ToString(CultureInfo.InvariantCulture)
                        + " volume=" + frame.VolumeMode.ToString(CultureInfo.InvariantCulture)
                        + " gradient=" + frame.HasGradientTexture.ToString(CultureInfo.InvariantCulture));
                }

                int historyFrameCount = 0;
                ulong cameraHash = 0;
                if (frame.FancyRender)
                {
                    textureView.EnsureFancyResources(device, viewport.Size.Width, viewport.Size.Height);
                    cameraHash = ComputeFancyHistoryHash(viewport, frame);
                    textureView.PrepareFancyHistory(cameraHash, frame.Version);
                    historyFrameCount = textureView.HistoryFrameCount;
                }
                else
                {
                    textureView.DisableFancyResources();
                }

                if (!UpdateConstants(viewport, frame, !reference && textureView.HasOccupancyTexture, historyFrameCount,
                    reference ? referenceSpacing : 0.0f, referenceOffsetX, referenceOffsetY, sampleIds,
                    reference ? acceleration : -1))
                {
                    return false;
                }

                D3DStateSnapshot snapshot = D3DStateSnapshot.Capture(context);
                try
                {
                    if (!reference && !composite)
                    {
                        textureView.UpdateOccupancy(context, occupancyShader, constantBuffer, frame);
                        textureView.UpdateShadow(context, shadowShader, constantBuffer, frame);
                        if (!UpdateConstants(viewport, frame, textureView.HasUsableOccupancy(frame), historyFrameCount))
                            return false;
                    }
                    else if (useFlat)
                    {
                        textureView.UpdateOccupancy(context, cellOccupancyShader, constantBuffer, frame);
                        if (acceleration == 1) textureView.UpdateHierarchy(device, context, hierarchyShader, constantBuffer, frame);
                        if (acceleration == 2)
                            textureView.UpdateDistance(device, context, distanceInitShader, distancePassShader, constantBuffer);
                    }

                    context.IASetInputLayout(null);
                    context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);

                    context.VSSetShader(vertexShader);
                    context.GSSetShader(null);
                    context.PSSetShader(useFlat ? flatShader : reference ? referenceShader : SelectVolumeShader(frame, textureView));
                    context.VSSetConstantBuffer(0, constantBuffer);
                    context.PSSetConstantBuffer(0, constantBuffer);
                    context.PSSetShaderResource(0, textureView.ShaderResourceView);
                    context.PSSetShaderResource(1, textureView.GradientShaderResourceView);
                    context.PSSetShaderResource(2, transferTextureView);
                    context.PSSetShaderResource(3, reference && !useFlat ? null : textureView.OccupancyShaderResourceView);
                    context.PSSetShaderResource(4, frame.FancyRender ? textureView.ShadowShaderResourceView : null);
                    context.PSSetShaderResource(5, frame.FancyRender ? textureView.HistoryReadView : null);
                    if (acceleration == 1) context.PSSetShaderResource(7, textureView.HierarchyView);
                    if (acceleration == 2) context.PSSetShaderResource(7, textureView.DistanceView);
                    context.PSSetSampler(0, atlasSamplerState);

                    ID3D11BlendState drawBlend = sampleIds ? opaqueBlendState : reference ? referenceBlendState : blendState;
                    context.OMSetBlendState(drawBlend);
                    // A translucent ray contains many depths, so testing one representative
                    // depth against Rhino's transient viewport buffer can clip the whole ray.
                    context.OMSetDepthStencilState(depthDisabledState, 0);
                    context.RSSetState(rasterizerState);

                    ID3D11RenderTargetView[] originalTargets = null;
                    ID3D11DepthStencilView originalDepth = null;
                    bool drawVolume = !reference && frame.UseNewRenderer && frame.VolumeMode && !frame.FancyRender;
                    // Luminous Honey and D4 were validated on the gradient-backed, default slime material.
                    // Custom tint, food, planar and other maps retain their existing preview behavior.
                    bool acceptedMaterial = drawVolume && CanUseVolumeV2Shader(frame, textureView)
                        && frame.ValueIndex == VoxelPreviewField.SlimeChemoattractants && !frame.UseCustomColor;
                    VolumePreviewStyle drawnStyle = VolumePreviewStyle.Original;
                    bool drewNewRenderer = false;
                    if (acceptedMaterial && presentation == VolumePreviewStyle.Opaque)
                    {
                        drewNewRenderer = textureView.TryDrawOpaque(device, context, viewport, frame, constantBuffer);
                        if (drewNewRenderer) drawnStyle = VolumePreviewStyle.Opaque;
                    }
                    if (drawVolume && !drewNewRenderer)
                    {
                        ID3D11PixelShader acceptedRay = acceptedMaterial && presentation != VolumePreviewStyle.Original
                            ? GetVolumeV2Shader(ref luminousHoneyShader, ref luminousHoneyShaderUnavailable,
                                "DensityPreviewLuminousHoney128", "PSNewRenderer", FastVolumeV2ShaderPrefix, "luminous_honey_fallback ") : null;
                        drewNewRenderer = textureView.TryDrawNewRenderer(device, context, viewport.Id, acceptedRay ?? SelectFastRayShader(frame, textureView));
                        if (drewNewRenderer && acceptedRay != null) drawnStyle = VolumePreviewStyle.Translucent;
                    }
                    if (drawVolume && drewNewRenderer && acceptedMaterial && adaptive == null)
                    {
                        LastDrawnVolumeStyle = drawnStyle;
                        LastDrawnViewport = viewport.Id;
                    }
                    if (adaptive != null)
                    {
                        if (!textureView.TryDrawAdaptive(device, context, viewport.Id, constantBuffer, adaptive)) return false;
                        drewNewRenderer = true;
                    }
                    if (!reference && (!frame.UseNewRenderer || !frame.VolumeMode)) textureView.DisableNewRenderer();
                    if (drewNewRenderer)
                    {
                        // The new path has already ray-marched off-screen and composited.
                    }
                    else if (frame.FancyRender && textureView.HistoryWriteTarget != null)
                    {
                        originalTargets = new ID3D11RenderTargetView[1];
                        context.OMGetRenderTargets(1, originalTargets, out originalDepth);
                        context.OMSetRenderTargets(textureView.HistoryWriteTarget, null);
                        context.ClearRenderTargetView(
                            textureView.HistoryWriteTarget,
                            new Vortice.Mathematics.Color4(0.0f, 0.0f, 0.0f, 0.0f));
                        context.OMSetBlendState(opaqueBlendState);
                        context.Draw(FullscreenVertexCount, 0);
                        context.PSSetShaderResource(5, null);
                        context.OMSetRenderTargets(originalTargets, originalDepth);
                        context.OMSetBlendState(blendState);
                        textureView.AdvanceFancyHistory();
                        context.PSSetShader(compositeShader);
                        context.PSSetShaderResource(5, textureView.HistoryReadView);
                        context.Draw(FullscreenVertexCount, 0);
                        context.PSSetShaderResource(5, null);
                        DisposeCom(originalTargets[0]);
                        DisposeCom(originalDepth);
                    }
                    else
                    {
                        context.OMSetBlendState(drawBlend);
                        context.Draw(FullscreenVertexCount, 0);
                    }
                    context.PSSetShaderResource(0, null);
                    context.PSSetShaderResource(1, null);
                    context.PSSetShaderResource(2, null);
                    context.PSSetShaderResource(3, null);
                    context.PSSetShaderResource(4, null);
                    context.PSSetShaderResource(5, null);
                }
                finally
                {
                    snapshot.Restore(context);
                    snapshot.Dispose();
                }

                if (!loggedSuccess)
                {
                    loggedSuccess = true;
                    WriteStatus("draw_success width=" + frame.Width.ToString(CultureInfo.InvariantCulture)
                        + " height=" + frame.Height.ToString(CultureInfo.InvariantCulture));
                }

                return true;
            }
            catch (Exception ex)
            {
                if (referenceSpacing < 0.0f) disabled = true;
                WriteStatus((referenceSpacing < 0.0f ? "disabled" : "reference_failed")
                    + " exception=" + ex.GetType().FullName + " message=" + ex.Message);
                return false;
            }
        }

        void EnsureDevice(IntPtr currentDevicePtr, IntPtr currentContextPtr)
        {
            if (devicePtr == currentDevicePtr && contextPtr == currentContextPtr && device != null && context != null)
            {
                return;
            }

            ReleaseDeviceResources();

            devicePtr = currentDevicePtr;
            contextPtr = currentContextPtr;

            Marshal.AddRef(devicePtr);
            Marshal.AddRef(contextPtr);

            device = new ID3D11Device(devicePtr);
            context = new ID3D11DeviceContext1(contextPtr);

            CreateResources();
            WriteStatus("device_ready device=0x" + devicePtr.ToInt64().ToString("X", CultureInfo.InvariantCulture)
                + " context=0x" + contextPtr.ToInt64().ToString("X", CultureInfo.InvariantCulture));
        }

        void CreateResources()
        {
            byte[] vertexShaderBytes = LoadShaderBytecode("DensityPreviewVS", "VSMain", "vs_4_0");
            byte[] pixelShaderBytes = LoadShaderBytecode("DensityPreviewPS", "PSMain", "ps_5_0");
            byte[] compositeShaderBytes = LoadShaderBytecode("DensityPreviewComposite", "PSComposite", "ps_5_0");
            byte[] occupancyShaderBytes = LoadShaderBytecode("DensityPreviewOccupancy", "CSBuildOccupancy", "cs_5_0");
            byte[] shadowShaderBytes = LoadShaderBytecode("DensityPreviewShadow", "CSBuildShadow", "cs_5_0");

            vertexShader = device.CreateVertexShader(vertexShaderBytes, null);
            pixelShader = device.CreatePixelShader(pixelShaderBytes, null);
            compositeShader = device.CreatePixelShader(compositeShaderBytes, null);
            occupancyShader = device.CreateComputeShader(occupancyShaderBytes, null);
            shadowShader = device.CreateComputeShader(shadowShaderBytes, null);
            blendState = device.CreateBlendState(BlendDescription.NonPremultiplied);
            opaqueBlendState = device.CreateBlendState(BlendDescription.Opaque);
            rasterizerState = device.CreateRasterizerState(RasterizerDescription.CullNone);
            depthDisabledState = device.CreateDepthStencilState(DepthStencilDescription.None);
            atlasSamplerState = device.CreateSamplerState(SamplerDescription.LinearClamp);
            CreateStyleTextures();
            constantBuffer = device.CreateBuffer(
                ConstantBufferBytes,
                BindFlags.ConstantBuffer,
                ResourceUsage.Dynamic,
                CpuAccessFlags.Write,
                ResourceOptionFlags.None,
                0);
        }

        void CreateStyleTextures()
        {
            const int transferSize = 64;
            const int integrationSamples = 16;
            float[] transfer = new float[transferSize * transferSize * 4];
            for (int y = 0; y < transferSize; y++)
            {
                float currentDensity = y / (float)(transferSize - 1);
                for (int x = 0; x < transferSize; x++)
                {
                    float previousDensity = x / (float)(transferSize - 1);
                    float integratedVisible = 0.0f;
                    float integratedDensity = 0.0f;
                    float peakVisible = 0.0f;
                    for (int sampleIndex = 0; sampleIndex < integrationSamples; sampleIndex++)
                    {
                        float interval = (sampleIndex + 0.5f) / integrationSamples;
                        float density = Lerp(previousDensity, currentDensity, interval);
                        float visible = SmoothStep(0.015f, 0.14f, density) * (float)Math.Pow(density, 0.72);
                        integratedVisible += visible;
                        integratedDensity += density;
                        peakVisible = Math.Max(peakVisible, visible);
                    }

                    integratedVisible /= integrationSamples;
                    integratedDensity /= integrationSamples;
                    int offset = (y * transferSize + x) * 4;
                    transfer[offset] = integratedVisible;
                    transfer[offset + 1] = 0.30f + 0.12f * (float)Math.Pow(integratedDensity, 0.65);
                    transfer[offset + 2] = peakVisible;
                    transfer[offset + 3] = integratedDensity;
                }
            }

            transferTexture = CreateFloatTexture(transferSize, transferSize, Format.R32G32B32A32_Float, transfer);
            transferTextureView = device.CreateShaderResourceView(transferTexture);
        }

        const string VolumeV2ShaderPrefix = "#define NUCLEI_HIGH_VOLUME_V2\n";
        const string FastVolumeV2ShaderPrefix = "#define NUCLEI_STRICT_FAST_SAMPLES\n" + VolumeV2ShaderPrefix;

        ID3D11PixelShader SelectVolumeShader(GpuDensityFieldPreviewFrame frame, SharedTextureView textureView)
        {
            if (frame.UseNewRenderer || !CanUseVolumeV2Shader(frame, textureView))
                return pixelShader;

            return GetVolumeV2Shader(ref highVolumeV2Shader, ref highVolumeV2ShaderUnavailable,
                "DensityPreviewHighVolumeV2", "PSMain", VolumeV2ShaderPrefix, "high_volume_v2_shader_fallback ") ?? pixelShader;
        }

        ID3D11PixelShader SelectFastRayShader(GpuDensityFieldPreviewFrame frame, SharedTextureView textureView)
        {
            if (!frame.UseNewRenderer || !CanUseVolumeV2Shader(frame, textureView)) return null;

            return GetVolumeV2Shader(ref fastVolumeV2Shader, ref fastVolumeV2ShaderUnavailable,
                "DensityPreviewFastVolumeV2", "PSNewRenderer", FastVolumeV2ShaderPrefix, "fast_volume_v2_shader_fallback ");
        }

        static bool CanUseVolumeV2Shader(GpuDensityFieldPreviewFrame frame, SharedTextureView textureView)
        {
            return frame.VolumeMode && !frame.FancyRender && !frame.FoodOverlay && frame.VolumeRendererVersion == 2
                && frame.HasGradientTexture && textureView.GradientShaderResourceView != null;
        }

        ID3D11PixelShader GetVolumeV2Shader(ref ID3D11PixelShader shader, ref bool unavailable,
            string resourceName, string entryPoint, string sourcePrefix, string failureMessage)
        {
            if (unavailable) return null;
            if (shader == null)
            {
                try
                {
                    byte[] bytecode = LoadShaderBytecode(resourceName, entryPoint, "ps_5_0", sourcePrefix);
                    shader = device.CreatePixelShader(bytecode, null);
                }
                catch (Exception ex)
                {
                    unavailable = true;
                    WriteStatus(failureMessage + ex.Message);
                }
            }
            return shader;
        }

        void EnsureReferenceResources()
        {
            if (referenceShader != null) return;
            byte[] bytecode = LoadShaderBytecode("DensityPreviewReference", "PSReference", "ps_5_0",
                "#define NUCLEI_VOLUME_REFERENCE\n");
            ID3D11PixelShader shader = device.CreatePixelShader(bytecode, null);
            try
            {
                referenceBlendState = device.CreateBlendState(BlendDescription.AlphaBlend);
                referenceShader = shader;
            }
            catch
            {
                shader.Dispose();
                throw;
            }
        }

        void EnsureFlatResources()
        {
            if (flatShader != null) return;
            byte[] flatBytes = LoadShaderBytecode("DensityPreviewFlat", "PSReference", "ps_5_0",
                "#define NUCLEI_VOLUME_REFERENCE\n#define NUCLEI_VOLUME_FLAT\n");
            byte[] occupancyBytes = LoadShaderBytecode("DensityPreviewCellOccupancy", "CSBuildCellOccupancy", "cs_5_0",
                "#define NUCLEI_VOLUME_CELL_OCCUPANCY\n");
            ID3D11PixelShader shader = device.CreatePixelShader(flatBytes, null);
            try
            {
                cellOccupancyShader = device.CreateComputeShader(occupancyBytes, null);
                flatShader = shader;
            }
            catch
            {
                shader.Dispose();
                throw;
            }
        }

        void EnsureDistanceShaders()
        {
            if (distanceInitShader != null) return;
            const string defines = "#define NUCLEI_VOLUME_DISTANCE\n";
            byte[] initialize = LoadShaderBytecode("DensityPreviewDistanceInit", "CSInitializeCellDistance", "cs_5_0", defines);
            byte[] propagate = LoadShaderBytecode("DensityPreviewDistancePass", "CSPropagateCellDistance", "cs_5_0", defines);
            ID3D11ComputeShader first = device.CreateComputeShader(initialize, null);
            try
            {
                distancePassShader = device.CreateComputeShader(propagate, null);
                distanceInitShader = first;
            }
            catch { first.Dispose(); throw; }
        }

        ID3D11Texture2D CreateFloatTexture(int width, int height, Format format, float[] values)
        {
            Texture2DDescription description = new Texture2DDescription(
                format, width, height, 1, 1, BindFlags.ShaderResource, ResourceUsage.Default,
                CpuAccessFlags.None, 1, 0, ResourceOptionFlags.None);
            int channelCount = format == Format.R32G32B32A32_Float ? 4 : 1;
            int rowPitch = width * channelCount * sizeof(float);
            GCHandle pinnedValues = GCHandle.Alloc(values, GCHandleType.Pinned);
            try
            {
                SubresourceData[] initialData =
                {
                    new SubresourceData(pinnedValues.AddrOfPinnedObject(), rowPitch, rowPitch * height)
                };
                return device.CreateTexture2D(description, initialData);
            }
            finally
            {
                pinnedValues.Free();
            }
        }

        static float SmoothStep(float minimum, float maximum, float value)
        {
            float t = Math.Max(0.0f, Math.Min(1.0f, (value - minimum) / (maximum - minimum)));
            return t * t * (3.0f - 2.0f * t);
        }

        static float Lerp(float a, float b, float t)
        {
            return a + (b - a) * t;
        }

        static ulong ComputeFancyHistoryHash(RhinoViewport viewport, GpuDensityFieldPreviewFrame frame)
        {
            Transform transform = viewport.GetTransform(CoordinateSystem.World, CoordinateSystem.Screen);
            ulong hash = 1469598103934665603UL;
            AddHash(ref hash, transform.M00); AddHash(ref hash, transform.M01); AddHash(ref hash, transform.M02); AddHash(ref hash, transform.M03);
            AddHash(ref hash, transform.M10); AddHash(ref hash, transform.M11); AddHash(ref hash, transform.M12); AddHash(ref hash, transform.M13);
            AddHash(ref hash, transform.M20); AddHash(ref hash, transform.M21); AddHash(ref hash, transform.M22); AddHash(ref hash, transform.M23);
            AddHash(ref hash, transform.M30); AddHash(ref hash, transform.M31); AddHash(ref hash, transform.M32); AddHash(ref hash, transform.M33);
            AddHash(ref hash, frame.MinimumThreshold); AddHash(ref hash, frame.MaximumThreshold);
            AddHash(ref hash, frame.ColorR); AddHash(ref hash, frame.ColorG); AddHash(ref hash, frame.ColorB);
            AddHash(ref hash, viewport.Size.Width); AddHash(ref hash, viewport.Size.Height);
            return hash;
        }

        static void AddHash(ref ulong hash, double value)
        {
            long bits = BitConverter.DoubleToInt64Bits(value);
            hash ^= (ulong)bits;
            hash *= 1099511628211UL;
        }

        static void AddHash(ref ulong hash, int value)
        {
            hash ^= (uint)value;
            hash *= 1099511628211UL;
        }

        static byte[] CompileShader(string shaderSource, string entryPoint, string profile)
        {
            using (Vortice.Direct3D.Blob blob = Compiler.Compile(
                shaderSource,
                entryPoint,
                "NucleiGpuDensityFieldD3D",
                null,
                null,
                profile,
                ShaderFlags.OptimizationLevel3,
                EffectFlags.None))
            {
                return blob.AsBytes();
            }
        }

        static byte[] LoadShaderBytecode(string shaderName, string entryPoint, string profile, string sourcePrefix = "")
        {
            string resourceName = "Nuclei5.GpuShaders." + shaderName + ".cso";
            using (Stream stream = typeof(GpuDensityFieldD3DRenderer).Assembly.GetManifestResourceStream(resourceName))
            {
                if (stream != null)
                {
                    byte[] bytecode = new byte[stream.Length];
                    int offset = 0;
                    while (offset < bytecode.Length)
                    {
                        int read = stream.Read(bytecode, offset, bytecode.Length - offset);
                        if (read <= 0) break;
                        offset += read;
                    }

                    if (offset == bytecode.Length)
                    {
                        return bytecode;
                    }
                }
            }

            return CompileShader(sourcePrefix + ShaderSource, entryPoint, profile);
        }

        bool UpdateConstants(RhinoViewport viewport, GpuDensityFieldPreviewFrame frame, bool hasOccupancyTexture, int historyFrameCount,
            float referenceSpacing = 0.0f, float referenceOffsetX = 0.0f, float referenceOffsetY = 0.0f, bool sampleIds = false,
            int acceleration = -1)
        {
            bool volumeMode = frame.VolumeMode;
            double[] screenToUv = new double[8];
            if (!volumeMode)
            {
                Transform worldToScreen = viewport.GetTransform(CoordinateSystem.World, CoordinateSystem.Screen);
                // Rhino's screen transform is viewport-local; SV_POSITION is in the
                // bound D3D raster viewport, whose origin need not be (0, 0).
                Vortice.Mathematics.Viewport[] rasterViewports = context.RSGetViewports<Vortice.Mathematics.Viewport>();
                double rasterX = rasterViewports.Length > 0 ? rasterViewports[0].X : 0;
                double rasterY = rasterViewports.Length > 0 ? rasterViewports[0].Y : 0;
                Point3d origin = frame.Origin;
                Vector3d axisU = frame.AxisU;
                Vector3d axisV = frame.AxisV;
                if (!TryCreateScreenToUv(
                    worldToScreen,
                    origin,
                    origin + axisU,
                    origin + axisV,
                    origin + axisU + axisV,
                    rasterX,
                    rasterY,
                    out screenToUv))
                {
                    return false;
                }
            }

            Transform screenToWorld = viewport.GetTransform(CoordinateSystem.Screen, CoordinateSystem.World);
            int maxResolution = Math.Max(frame.ResX, Math.Max(frame.ResY, frame.ResZ));
            int automaticVolumeSteps = Math.Min(256, Math.Max(64, (int)Math.Ceiling(maxResolution * 1.5)));
            int volumeSteps = volumeMode
                ? (frame.VolumeSampleCount > 0 ? ClampInt(frame.VolumeSampleCount, 8, 256) : automaticVolumeSteps)
                : 0;
            float volumeOpacity = ClampFloat(frame.VolumeOpacity, 0.0f, 12.0f);
            float volumeContrast = frame.VolumeContrast > 0
                ? ClampFloat(frame.VolumeContrast, 0.01f, 12.0f)
                : (frame.PreviewScale > 0 ? ClampFloat(frame.PreviewScale, 0.01f, 12.0f) : 1.0f);
            float planarBackground = !frame.FoodOverlay && !frame.TransparentBackground && !volumeMode
                && (frame.ResX == 1 || frame.ResY == 1 || frame.ResZ == 1) ? 1.0f : 0.0f;

            float[] constants =
            {
                (float)screenToUv[0], (float)screenToUv[1], (float)screenToUv[2], referenceOffsetX,
                (float)screenToUv[3], (float)screenToUv[4], (float)screenToUv[5], referenceOffsetY,
                (float)screenToUv[6], (float)screenToUv[7], acceleration < 0 ? 1.0f : acceleration, sampleIds ? 1.0f : 0.0f,
                hasOccupancyTexture ? 1.0f : 0.0f,
                frame.FancyRender ? 1.0f : 0.0f,
                historyFrameCount,
                referenceSpacing,
                Math.Max(1.0f, viewport.Size.Width),
                Math.Max(1.0f, viewport.Size.Height),
                Math.Max(1.0f, frame.Width),
                Math.Max(1.0f, frame.Height),
                frame.MinimumThreshold,
                frame.MaximumThreshold,
                frame.PlanarArgb != null ? -1.0f : frame.UseCustomColor ? 1.0f : 0.0f,
                frame.ValueIndex,
                frame.ColorR,
                frame.ColorG,
                frame.ColorB,
                frame.ColorA,
                (float)viewport.CameraLocation.X,
                (float)viewport.CameraLocation.Y,
                (float)viewport.CameraLocation.Z,
                viewport.IsPerspectiveProjection ? 1.0f : 0.0f,
                0.92f,
                volumeContrast,
                planarBackground,
                frame.FoodOverlay ? 1.0f : 0.0f,
                (float)screenToWorld.M00, (float)screenToWorld.M01, (float)screenToWorld.M02, (float)screenToWorld.M03,
                (float)screenToWorld.M10, (float)screenToWorld.M11, (float)screenToWorld.M12, (float)screenToWorld.M13,
                (float)screenToWorld.M20, (float)screenToWorld.M21, (float)screenToWorld.M22, (float)screenToWorld.M23,
                (float)screenToWorld.M30, (float)screenToWorld.M31, (float)screenToWorld.M32, (float)screenToWorld.M33,
                frame.DomainResX * frame.VoxelSize,
                frame.DomainResY * frame.VoxelSize,
                frame.DomainResZ * frame.VoxelSize,
                volumeMode ? 1.0f : 0.0f,
                frame.ResX,
                frame.ResY,
                frame.ResZ,
                Math.Max(1, frame.AtlasColumns),
                Math.Max(1, frame.AtlasRows),
                volumeSteps,
                volumeOpacity,
                frame.VolumeRendererVersion
            };

            MappedSubresource mapped = context.Map(constantBuffer, MapMode.WriteDiscard, Vortice.Direct3D11.MapFlags.None);
            try
            {
                Marshal.Copy(constants, 0, mapped.DataPointer, constants.Length);
            }
            finally
            {
                context.Unmap(constantBuffer);
            }

            return true;
        }

        static bool TryCreateScreenToUv(
            Transform worldToScreen,
            Point3d uv00,
            Point3d uv10,
            Point3d uv01,
            Point3d uv11,
            double rasterX,
            double rasterY,
            out double[] homography)
        {
            homography = null;

            double x00, y00, x10, y10, x01, y01, x11, y11;
            if (!TryProject(worldToScreen, uv00, out x00, out y00)) return false;
            if (!TryProject(worldToScreen, uv10, out x10, out y10)) return false;
            if (!TryProject(worldToScreen, uv01, out x01, out y01)) return false;
            if (!TryProject(worldToScreen, uv11, out x11, out y11)) return false;

            x00 += rasterX; x10 += rasterX; x01 += rasterX; x11 += rasterX;
            y00 += rasterY; y10 += rasterY; y01 += rasterY; y11 += rasterY;

            double[,] matrix = new double[8, 9];
            AddHomographyRows(matrix, 0, x00, y00, 0.0, 0.0);
            AddHomographyRows(matrix, 2, x10, y10, 1.0, 0.0);
            AddHomographyRows(matrix, 4, x01, y01, 0.0, 1.0);
            AddHomographyRows(matrix, 6, x11, y11, 1.0, 1.0);

            double[] solved;
            if (!SolveLinearSystem(matrix, 8, out solved)) return false;

            homography = solved;
            return true;
        }

        static bool TryProject(Transform transform, Point3d point, out double x, out double y)
        {
            double sx = transform.M00 * point.X + transform.M01 * point.Y + transform.M02 * point.Z + transform.M03;
            double sy = transform.M10 * point.X + transform.M11 * point.Y + transform.M12 * point.Z + transform.M13;
            double sw = transform.M30 * point.X + transform.M31 * point.Y + transform.M32 * point.Z + transform.M33;

            x = 0;
            y = 0;
            if (Math.Abs(sw) < 1e-9) return false;

            x = sx / sw;
            y = sy / sw;
            return IsFinite(x) && IsFinite(y);
        }

        static void AddHomographyRows(double[,] matrix, int row, double x, double y, double u, double v)
        {
            matrix[row, 0] = x;
            matrix[row, 1] = y;
            matrix[row, 2] = 1.0;
            matrix[row, 6] = -u * x;
            matrix[row, 7] = -u * y;
            matrix[row, 8] = u;

            matrix[row + 1, 3] = x;
            matrix[row + 1, 4] = y;
            matrix[row + 1, 5] = 1.0;
            matrix[row + 1, 6] = -v * x;
            matrix[row + 1, 7] = -v * y;
            matrix[row + 1, 8] = v;
        }

        static bool SolveLinearSystem(double[,] matrix, int size, out double[] solution)
        {
            solution = new double[size];

            for (int pivot = 0; pivot < size; pivot++)
            {
                int bestRow = pivot;
                double best = Math.Abs(matrix[pivot, pivot]);
                for (int row = pivot + 1; row < size; row++)
                {
                    double candidate = Math.Abs(matrix[row, pivot]);
                    if (candidate > best)
                    {
                        best = candidate;
                        bestRow = row;
                    }
                }

                if (best < 1e-9) return false;

                if (bestRow != pivot)
                {
                    for (int column = pivot; column <= size; column++)
                    {
                        double tmp = matrix[pivot, column];
                        matrix[pivot, column] = matrix[bestRow, column];
                        matrix[bestRow, column] = tmp;
                    }
                }

                double divisor = matrix[pivot, pivot];
                for (int column = pivot; column <= size; column++)
                {
                    matrix[pivot, column] /= divisor;
                }

                for (int row = 0; row < size; row++)
                {
                    if (row == pivot) continue;

                    double factor = matrix[row, pivot];
                    if (Math.Abs(factor) < 1e-12) continue;

                    for (int column = pivot; column <= size; column++)
                    {
                        matrix[row, column] -= factor * matrix[pivot, column];
                    }
                }
            }

            for (int row = 0; row < size; row++)
            {
                solution[row] = matrix[row, size];
                if (!IsFinite(solution[row])) return false;
            }

            return true;
        }

        static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        static int ClampInt(int value, int minimum, int maximum)
        {
            if (value < minimum) return minimum;
            if (value > maximum) return maximum;
            return value;
        }

        static float ClampFloat(float value, float minimum, float maximum)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) return minimum;
            if (value < minimum) return minimum;
            if (value > maximum) return maximum;
            return value;
        }

        SharedTextureView GetSharedTextureView(Guid solverId, bool foodOverlay)
        {
            // Food and signal passes need independent occupancy and reduced
            // render targets, including when both draw the same paused atlas.
            Dictionary<Guid, SharedTextureView> views = foodOverlay ? foodOverlayTextureViews : sharedTextureViews;
            SharedTextureView textureView;
            if (!views.TryGetValue(solverId, out textureView))
            {
                textureView = new SharedTextureView();
                views[solverId] = textureView;
            }

            return textureView;
        }

        void UnregisterInternal(Guid solverId)
        {
            SharedTextureView textureView;
            if (sharedTextureViews.TryGetValue(solverId, out textureView))
            {
                textureView.Dispose();
                sharedTextureViews.Remove(solverId);
            }
            if (foodOverlayTextureViews.TryGetValue(solverId, out textureView))
            {
                textureView.Dispose();
                foodOverlayTextureViews.Remove(solverId);
            }
            loggedFancyStates.Remove(solverId);
            adaptiveProbeRoutes.Remove(solverId);
            adaptiveProbeFoodDraws.Remove(solverId);
        }

        void ReleaseDeviceResources()
        {
            foreach (SharedTextureView textureView in sharedTextureViews.Values)
            {
                textureView.Dispose();
            }
            sharedTextureViews.Clear();
            foreach (SharedTextureView textureView in foodOverlayTextureViews.Values)
            {
                textureView.Dispose();
            }
            foodOverlayTextureViews.Clear();
            loggedFancyStates.Clear();
            adaptiveProbeRoutes.Clear();
            adaptiveProbeFoodDraws.Clear();

            DisposeCom(constantBuffer);
            DisposeCom(transferTextureView);
            DisposeCom(transferTexture);
            DisposeCom(atlasSamplerState);
            DisposeCom(depthDisabledState);
            DisposeCom(rasterizerState);
            DisposeCom(blendState);
            DisposeCom(opaqueBlendState);
            DisposeCom(referenceBlendState);
            DisposeCom(occupancyShader);
            DisposeCom(cellOccupancyShader);
            DisposeCom(hierarchyShader);
            DisposeCom(distanceInitShader);
            DisposeCom(distancePassShader);
            DisposeCom(shadowShader);
            DisposeCom(compositeShader);
            DisposeCom(referenceShader);
            DisposeCom(flatShader);
            DisposeCom(pixelShader);
            DisposeCom(vertexShader);
            DisposeCom(highVolumeV2Shader);
            DisposeCom(fastVolumeV2Shader);
            DisposeCom(luminousHoneyShader);
            DisposeCom(context);
            DisposeCom(device);

            constantBuffer = null;
            transferTextureView = null;
            transferTexture = null;
            atlasSamplerState = null;
            depthDisabledState = null;
            rasterizerState = null;
            blendState = null;
            opaqueBlendState = null;
            referenceBlendState = null;
            occupancyShader = null;
            cellOccupancyShader = null;
            hierarchyShader = null;
            distanceInitShader = null;
            distancePassShader = null;
            shadowShader = null;
            compositeShader = null;
            referenceShader = null;
            flatShader = null;
            pixelShader = null;
            highVolumeV2Shader = null;
            highVolumeV2ShaderUnavailable = false;
            fastVolumeV2Shader = null;
            fastVolumeV2ShaderUnavailable = false;
            luminousHoneyShader = null;
            luminousHoneyShaderUnavailable = false;
            vertexShader = null;
            context = null;
            device = null;
            devicePtr = IntPtr.Zero;
            contextPtr = IntPtr.Zero;
            loggedSuccess = false;
        }

        static void DisposeCom(IDisposable disposable)
        {
            if (disposable != null) disposable.Dispose();
        }

        static void WriteStatus(string message)
        {
            try
            {
                if (StatusPath == null) return;
                Directory.CreateDirectory(Path.GetDirectoryName(StatusPath));
                File.AppendAllText(
                    StatusPath,
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture) + " " + message + System.Environment.NewLine);
            }
            catch
            {
            }
        }

        sealed class SharedTextureView : IDisposable
        {
            NewVolumeD3DRenderer newRenderer;
            NewVolumeD3DRenderer adaptiveRenderer;
            OpaqueSurfaceRenderer opaqueRenderer;
            bool opaqueRendererFailed;
            OpaqueGroundReceiver opaqueGround;
            bool groundReceiverFailed;

            internal bool TryDrawOpaque(ID3D11Device device, ID3D11DeviceContext1 context, RhinoViewport viewport, GpuDensityFieldPreviewFrame frame, ID3D11Buffer fieldConstants)
            {
                if (opaqueRendererFailed) return false;
                try
                {
                    if (opaqueRenderer == null)
                        opaqueRenderer = new OpaqueSurfaceRenderer(device, LoadRequiredShader("DensityPreviewOpaqueRay"),
                            LoadRequiredShader("DensityPreviewOpaqueContact"), LoadRequiredShader("DensityPreviewOpaqueComposite"));
                    return opaqueRenderer.TryDraw(context, viewport, frame.ClippingBox.Diagonal,
                        PrepareOpaqueGround(device, context, frame, fieldConstants));
                }
                catch (Exception ex)
                {
                    DisposeCom(opaqueRenderer);
                    opaqueRenderer = null;
                    opaqueRendererFailed = true;
                    WriteStatus("opaque_renderer_fallback " + ex.Message);
                    return false;
                }
            }

            OpaqueGroundReceiver PrepareOpaqueGround(ID3D11Device device, ID3D11DeviceContext1 context,
                GpuDensityFieldPreviewFrame frame, ID3D11Buffer fieldConstants)
            {
                if (groundReceiverFailed || frame.TransparentBackground || !HasUsableOccupancy(frame) ||
                    occupancyUsesCells || frame.ClippingBox.Min.DistanceTo(Point3d.Origin) > .001)
                    return null;
                try
                {
                    opaqueGround ??= new OpaqueGroundReceiver(device, LoadRequiredShader);
                    float contrast = frame.VolumeContrast > 0 ? frame.VolumeContrast : frame.PreviewScale;
                    opaqueGround.Update(context, fieldConstants, OccupancyShaderResourceView,
                        occupancyBlocksX, occupancyBlocksY, occupancyRevision, contrast);
                    return opaqueGround;
                }
                catch (Exception ex)
                {
                    DisposeCom(opaqueGround);
                    opaqueGround = null;
                    groundReceiverFailed = true;
                    WriteStatus("opaque_ground_fallback " + ex.Message);
                    return null;
                }
            }

            static byte[] LoadRequiredShader(string name)
            {
                using (Stream stream = typeof(GpuDensityFieldD3DRenderer).Assembly.GetManifestResourceStream("Nuclei5.GpuShaders." + name + ".cso"))
                {
                    if (stream == null) throw new InvalidOperationException("Missing opaque shader " + name);
                    using (var buffer = new MemoryStream()) { stream.CopyTo(buffer); return buffer.ToArray(); }
                }
            }
            bool newRendererFailed;

            public bool TryDrawNewRenderer(ID3D11Device device, ID3D11DeviceContext1 context, Guid viewportId,
                ID3D11PixelShader volumeRayShader)
            {
                if (newRendererFailed) return false;
                try
                {
                    if (newRenderer == null)
                    {
                        newRenderer = new NewVolumeD3DRenderer(device,
                            LoadShaderBytecode("DensityPreviewNewRay", "PSNewRenderer", "ps_5_0"),
                            LoadShaderBytecode("DensityPreviewNewComposite", "PSNewComposite", "ps_5_0"));
                        WriteStatus("new_renderer_ready screen_scale=0.5 temporal=false");
                    }
                    return newRenderer.TryDraw(context, viewportId, volumeRayShader: volumeRayShader);
                }
                catch (Exception ex)
                {
                    DisableNewRenderer();
                    newRendererFailed = true;
                    WriteStatus("new_renderer_fallback exception=" + ex.GetType().Name + " message=" + ex.Message);
                    return false;
                }
            }

            public void DisableNewRenderer()
            {
                if (newRenderer != null) newRenderer.Dispose();
                newRenderer = null;
                newRendererFailed = false;
                DisposeCom(opaqueRenderer);
                opaqueRenderer = null;
                opaqueRendererFailed = false;
            }

            public void DisableAdaptiveRenderer()
            {
                DisposeCom(adaptiveRenderer);
                adaptiveRenderer = null;
            }

            public bool TryDrawAdaptive(ID3D11Device device, ID3D11DeviceContext1 context, Guid viewportId,
                ID3D11Buffer fieldConstants, NewVolumeD3DRenderer.TileProjection projection)
            {
                const string defines = "#define NUCLEI_VOLUME_REFERENCE\n#define NUCLEI_VOLUME_FLAT\n#define NUCLEI_VOLUME_ADAPTIVE\n";
                if (adaptiveRenderer == null)
                {
                    adaptiveRenderer = new NewVolumeD3DRenderer(device,
                        LoadShaderBytecode("DensityPreviewAdaptiveRay", "PSAdaptiveRay", "ps_5_0", defines),
                        LoadShaderBytecode("DensityPreviewAdaptiveComposite", "PSAdaptiveComposite", "ps_5_0", defines),
                        LoadShaderBytecode("DensityPreviewProjectTiles", "CSProjectTiles", "cs_5_0", defines));
                }
                projection.FieldConstants = fieldConstants;
                projection.Density = ShaderResourceView;
                projection.Bricks = OccupancyShaderResourceView;
                projection.BricksX = occupancyBlocksX;
                projection.BricksY = occupancyBlocksY;
                projection.BricksZ = occupancyBlocksZ;
                projection.BrickRevision = occupancyRevision;
                return adaptiveRenderer.TryDraw(context, viewportId, projection);
            }

            public ID3D11Texture2D GetAdaptiveTileTexture(Guid viewportId)
            {
                return adaptiveRenderer == null ? null : adaptiveRenderer.GetTileTexture(viewportId);
            }

            public long[] GetAdaptiveCacheStamp(Guid viewportId)
            {
                ID3D11Texture2D tile = GetAdaptiveTileTexture(viewportId);
                return tile == null ? null : new[] { occupancyRevision, adaptiveRenderer.GetTileBuilds(viewportId),
                    tile.NativePointer.ToInt64() };
            }

            public ID3D11ShaderResourceView ShaderResourceView;
            public ID3D11ShaderResourceView GradientShaderResourceView;
            public ID3D11ShaderResourceView OccupancyShaderResourceView;
            ID3D11Texture2D occupancyTexture;
            ID3D11UnorderedAccessView occupancyTextureView;
            public ID3D11ShaderResourceView ShadowShaderResourceView;
            ID3D11Texture2D shadowTexture;
            ID3D11UnorderedAccessView shadowTextureView;
            readonly ID3D11Texture2D[] historyTextures = new ID3D11Texture2D[2];
            readonly ID3D11RenderTargetView[] historyRenderTargetViews = new ID3D11RenderTargetView[2];
            readonly ID3D11ShaderResourceView[] historyShaderResourceViews = new ID3D11ShaderResourceView[2];
            int historyReadIndex;
            IntPtr sharedHandle = IntPtr.Zero;
            IntPtr gradientSharedHandle = IntPtr.Zero;
            int width;
            int height;
            bool colorTexture;
            ID3D11Texture2D compositeTexture;
            long compositeVersion = long.MinValue;
            int occupancyWidth;
            int occupancyHeight;
            int occupancyBlocksX;
            int occupancyBlocksY;
            int occupancyBlocksZ;
            bool occupancyUsesCells;
            int occupancyResX, occupancyResY, occupancyResZ, occupancyColumns;
            long occupancyRevision;
            TraversalGridTexture hierarchy, distanceA, distanceB;
            long occupancyVersion = long.MinValue;
            int occupancyValueIndex = int.MinValue;
            long shadowVersion = long.MinValue;
            int shadowValueIndex = int.MinValue;
            int historyWidth;
            int historyHeight;
            long historyVersion = long.MinValue;
            int historyFrameCount;
            ulong historyCameraHash;

            public bool NeedsFancyRefinement
            {
                get { return historyFrameCount > 0 && historyFrameCount < 24; }
            }

            public int HistoryFrameCount
            {
                get { return historyFrameCount; }
            }

            public void InvalidateFancyHistory()
            {
                historyVersion = long.MinValue;
                historyFrameCount = 0;
                historyCameraHash = 0;
            }

            public void DisableFancyResources()
            {
                if (shadowTexture == null && historyTextures[0] == null) return;
                DisposeFancyResources();
            }

            public bool HasOccupancyTexture
            {
                get { return OccupancyShaderResourceView != null; }
            }

            public bool HasUsableOccupancy(GpuDensityFieldPreviewFrame frame)
            {
                return OccupancyShaderResourceView != null
                    && occupancyVersion == frame.Version
                    && occupancyValueIndex == frame.ValueIndex;
            }

            public bool TryUpdate(ID3D11Device device, ID3D11DeviceContext context,
                GpuDensityFieldPreviewFrame frame, bool useCellBricks)
            {
                if (frame.PlanarArgb != null) return UpdateComposite(device, context, frame);
                if (compositeTexture != null)
                {
                    DisposeCom(compositeTexture);
                    compositeTexture = null;
                }
                bool densityCurrent = ShaderResourceView != null
                    && sharedHandle == frame.SharedHandle
                    && width == frame.Width
                    && height == frame.Height
                    && colorTexture == frame.ColorTexture;
                if (!densityCurrent && !OpenDensityTexture(device, frame))
                {
                    return false;
                }

                if (!UpdateGradientTexture(device, frame))
                {
                    return false;
                }

                return EnsureOccupancyTexture(device, frame, useCellBricks);
            }

            bool UpdateComposite(ID3D11Device device, ID3D11DeviceContext context, GpuDensityFieldPreviewFrame frame)
            {
                if (compositeTexture == null || width != frame.Width || height != frame.Height)
                {
                    DisposeCom(ShaderResourceView);
                    ShaderResourceView = null;
                    DisposeCom(compositeTexture);
                    compositeTexture = null;
                    DisposeOccupancyTexture();
                    sharedHandle = IntPtr.Zero;
                    width = frame.Width;
                    height = frame.Height;
                    var description = new Texture2DDescription(Format.B8G8R8A8_UNorm, width, height, 1, 1,
                        BindFlags.ShaderResource, ResourceUsage.Default, CpuAccessFlags.None, 1, 0, ResourceOptionFlags.None);
                    compositeTexture = device.CreateTexture2D(description, null);
                    ShaderResourceView = device.CreateShaderResourceView(compositeTexture);
                    compositeVersion = long.MinValue;
                }
                if (compositeVersion != frame.Version)
                {
                    context.UpdateSubresourceSafe(frame.PlanarArgb, compositeTexture, srcBytesPerElement: sizeof(int),
                        subresource: 0, rowPitch: checked(width * sizeof(int)), depthPitch: 0, isCompressedResource: false);
                    compositeVersion = frame.Version;
                }
                return true;
            }

            bool OpenDensityTexture(ID3D11Device device, GpuDensityFieldPreviewFrame frame)
            {
                DisposeCom(ShaderResourceView);
                ShaderResourceView = null;
                sharedHandle = IntPtr.Zero;
                occupancyVersion = long.MinValue;
                occupancyValueIndex = int.MinValue;

                try
                {
                    ID3D11Texture2D sharedTexture = device.OpenSharedResource<ID3D11Texture2D>(frame.SharedHandle);
                    try
                    {
                        ShaderResourceView = device.CreateShaderResourceView(
                            sharedTexture,
                            new ShaderResourceViewDescription(
                                sharedTexture,
                                ShaderResourceViewDimension.Texture2D,
                                frame.ColorTexture ? Format.R32G32B32A32_Float : Format.R32_Float,
                                0,
                                1,
                                0,
                                1));

                        sharedHandle = frame.SharedHandle;
                        width = frame.Width;
                        height = frame.Height;
                        colorTexture = frame.ColorTexture;
                        return true;
                    }
                    finally
                    {
                        DisposeCom(sharedTexture);
                    }
                }
                catch (Exception ex)
                {
                    WriteStatus("open_shared_failed handle=0x" + frame.SharedHandle.ToInt64().ToString("X", CultureInfo.InvariantCulture)
                        + " exception=" + ex.GetType().FullName
                        + " message=" + ex.Message);
                    return false;
                }
            }

            bool UpdateGradientTexture(ID3D11Device device, GpuDensityFieldPreviewFrame frame)
            {
                if (!frame.HasGradientTexture)
                {
                    DisposeCom(GradientShaderResourceView);
                    GradientShaderResourceView = null;
                    gradientSharedHandle = IntPtr.Zero;
                    return true;
                }

                if (GradientShaderResourceView != null && gradientSharedHandle == frame.GradientSharedHandle)
                {
                    return true;
                }

                DisposeCom(GradientShaderResourceView);
                GradientShaderResourceView = null;
                gradientSharedHandle = IntPtr.Zero;
                try
                {
                    ID3D11Texture2D sharedTexture = device.OpenSharedResource<ID3D11Texture2D>(frame.GradientSharedHandle);
                    try
                    {
                        GradientShaderResourceView = device.CreateShaderResourceView(
                            sharedTexture,
                            new ShaderResourceViewDescription(
                                sharedTexture,
                                ShaderResourceViewDimension.Texture2D,
                                Format.R16G16B16A16_Float,
                                0,
                                1,
                                0,
                                1));
                        gradientSharedHandle = frame.GradientSharedHandle;
                        return true;
                    }
                    finally
                    {
                        DisposeCom(sharedTexture);
                    }
                }
                catch (Exception ex)
                {
                    WriteStatus("open_gradient_shared_failed handle=0x" + frame.GradientSharedHandle.ToInt64().ToString("X", CultureInfo.InvariantCulture)
                        + " exception=" + ex.GetType().FullName
                        + " message=" + ex.Message);
                    return false;
                }
            }

            bool EnsureOccupancyTexture(ID3D11Device device, GpuDensityFieldPreviewFrame frame, bool useCellBricks)
            {
                if (!frame.VolumeMode)
                {
                    DisposeOccupancyTexture();
                    return true;
                }

                const int blockSize = 4;
                int cornerAdjustment = useCellBricks ? 1 : 0;
                int blocksX = Math.Max(1, (frame.ResX - cornerAdjustment + blockSize - 1) / blockSize);
                int blocksY = Math.Max(1, (frame.ResY - cornerAdjustment + blockSize - 1) / blockSize);
                int blocksZ = Math.Max(1, (frame.ResZ - cornerAdjustment + blockSize - 1) / blockSize);
                int columns = Math.Max(1, frame.AtlasColumns);
                int rows = Math.Max(1, (blocksZ + columns - 1) / columns);
                int requiredWidth = blocksX * columns;
                int requiredHeight = blocksY * rows;
                if (useCellBricks != occupancyUsesCells
                    || (useCellBricks && (frame.ResX != occupancyResX || frame.ResY != occupancyResY
                        || frame.ResZ != occupancyResZ || columns != occupancyColumns)))
                {
                    occupancyVersion = long.MinValue;
                    occupancyUsesCells = useCellBricks;
                    occupancyResX = frame.ResX;
                    occupancyResY = frame.ResY;
                    occupancyResZ = frame.ResZ;
                    occupancyColumns = columns;
                }
                if (OccupancyShaderResourceView != null
                    && occupancyBlocksX == blocksX
                    && occupancyBlocksY == blocksY
                    && occupancyBlocksZ == blocksZ
                    && occupancyWidth == requiredWidth
                    && occupancyHeight == requiredHeight)
                {
                    return true;
                }

                DisposeOccupancyTexture();
                Texture2DDescription description = new Texture2DDescription(
                    Format.R32_Float,
                    requiredWidth,
                    requiredHeight,
                    1,
                    1,
                    BindFlags.UnorderedAccess | BindFlags.ShaderResource,
                    ResourceUsage.Default,
                    CpuAccessFlags.None,
                    1,
                    0,
                    ResourceOptionFlags.None);
                occupancyTexture = device.CreateTexture2D(description, null);
                occupancyTextureView = device.CreateUnorderedAccessView(
                    occupancyTexture,
                    new UnorderedAccessViewDescription(
                        occupancyTexture,
                        UnorderedAccessViewDimension.Texture2D,
                        Format.R32_Float,
                        0,
                        0,
                        0));
                OccupancyShaderResourceView = device.CreateShaderResourceView(
                    occupancyTexture,
                    new ShaderResourceViewDescription(
                        occupancyTexture,
                        ShaderResourceViewDimension.Texture2D,
                        Format.R32_Float,
                        0,
                        1,
                        0,
                        1));
                occupancyWidth = requiredWidth;
                occupancyHeight = requiredHeight;
                occupancyBlocksX = blocksX;
                occupancyBlocksY = blocksY;
                occupancyBlocksZ = blocksZ;
                occupancyVersion = long.MinValue;
                return true;
            }

            public void UpdateOccupancy(
                ID3D11DeviceContext1 context,
                ID3D11ComputeShader shader,
                ID3D11Buffer constants,
                GpuDensityFieldPreviewFrame frame)
            {
                if (shader == null
                    || occupancyTextureView == null
                    || ShaderResourceView == null
                    || occupancyVersion == frame.Version && occupancyValueIndex == frame.ValueIndex)
                {
                    return;
                }

                context.CSSetShader(shader);
                context.CSSetConstantBuffer(0, constants);
                context.CSSetShaderResource(0, ShaderResourceView);
                context.CSSetUnorderedAccessView(0, occupancyTextureView, -1);
                context.Dispatch(
                    (occupancyBlocksX + 3) / 4,
                    (occupancyBlocksY + 3) / 4,
                    (occupancyBlocksZ + 3) / 4);
                context.CSSetUnorderedAccessView(0, null, -1);
                context.CSSetShaderResource(0, null);
                context.CSSetConstantBuffer(0, null);
                context.CSSetShader(null);
                occupancyVersion = frame.Version;
                occupancyValueIndex = frame.ValueIndex;
                occupancyRevision++;
            }

            public ID3D11ShaderResourceView HierarchyView => hierarchy == null ? null : hierarchy.View;

            public ID3D11Texture2D[] GetHierarchyTextures()
            {
                return hierarchy == null ? null : new[] { occupancyTexture, hierarchy.Texture };
            }

            public void UpdateHierarchy(ID3D11Device device, ID3D11DeviceContext1 context, ID3D11ComputeShader shader,
                ID3D11Buffer constants, GpuDensityFieldPreviewFrame frame)
            {
                int x = (occupancyBlocksX + 3) / 4;
                int y = (occupancyBlocksY + 3) / 4;
                int z = (occupancyBlocksZ + 3) / 4;
                int columns = Math.Max(1, frame.AtlasColumns);
                int width = x * columns;
                int height = y * ((z + columns - 1) / columns);
                if (hierarchy == null || hierarchy.Width != width || hierarchy.Height != height)
                {
                    var replacement = new TraversalGridTexture(device, width, height);
                    DisposeCom(hierarchy);
                    hierarchy = replacement;
                }
                if (hierarchy.Revision == occupancyRevision) return;

                context.PSSetShaderResource(7, null);
                DispatchTraversalGrid(context, shader, constants, OccupancyShaderResourceView, hierarchy, x, y, z);
                hierarchy.Revision = occupancyRevision;
            }

            public ID3D11ShaderResourceView DistanceView => distanceA == null ? null : distanceA.View;

            public ID3D11Texture2D[] GetDistanceTextures()
            {
                return distanceA == null ? null : new[] { occupancyTexture, distanceA.Texture };
            }

            public void UpdateDistance(ID3D11Device device, ID3D11DeviceContext1 context, ID3D11ComputeShader initialize,
                ID3D11ComputeShader propagate, ID3D11Buffer constants)
            {
                if (distanceA == null)
                {
                    var first = new TraversalGridTexture(device, occupancyWidth, occupancyHeight);
                    try { distanceB = new TraversalGridTexture(device, occupancyWidth, occupancyHeight); }
                    catch { first.Dispose(); throw; }
                    distanceA = first;
                }
                if (distanceA.Revision == occupancyRevision) return;
                context.PSSetShaderResource(7, null);
                DispatchTraversalGrid(context, initialize, constants, OccupancyShaderResourceView, distanceA,
                    occupancyBlocksX, occupancyBlocksY, occupancyBlocksZ);
                const int passCount = 8;
                TraversalGridTexture from = distanceA, to = distanceB;
                for (int i = 0; i < passCount; i++)
                {
                    DispatchTraversalGrid(context, propagate, constants, from.View, to,
                        occupancyBlocksX, occupancyBlocksY, occupancyBlocksZ);
                    TraversalGridTexture swap = from;
                    from = to;
                    to = swap;
                }
                // The even pass count returns the complete map to A.
                distanceA.Revision = occupancyRevision;
            }

            static void DispatchTraversalGrid(ID3D11DeviceContext1 context, ID3D11ComputeShader shader,
                ID3D11Buffer constants, ID3D11ShaderResourceView source, TraversalGridTexture target, int x, int y, int z)
            {
                context.CSSetShader(shader);
                context.CSSetConstantBuffer(0, constants);
                context.CSSetShaderResource(3, source);
                context.CSSetUnorderedAccessView(0, target.Output, -1);
                try { context.Dispatch((x + 3) / 4, (y + 3) / 4, (z + 3) / 4); }
                finally
                {
                    context.CSSetUnorderedAccessView(0, null, -1);
                    context.CSSetShaderResource(3, null);
                }
            }

            public void EnsureFancyResources(ID3D11Device device, int viewportWidth, int viewportHeight)
            {
                if (shadowTexture == null && occupancyWidth > 0 && occupancyHeight > 0)
                {
                    Texture2DDescription shadowDescription = new Texture2DDescription(
                        Format.R32_Float, occupancyWidth, occupancyHeight, 1, 1,
                        BindFlags.UnorderedAccess | BindFlags.ShaderResource, ResourceUsage.Default,
                        CpuAccessFlags.None, 1, 0, ResourceOptionFlags.None);
                    shadowTexture = device.CreateTexture2D(shadowDescription, null);
                    shadowTextureView = device.CreateUnorderedAccessView(shadowTexture);
                    ShadowShaderResourceView = device.CreateShaderResourceView(shadowTexture);
                    shadowVersion = long.MinValue;
                }

                viewportWidth = Math.Max(1, viewportWidth);
                viewportHeight = Math.Max(1, viewportHeight);
                if (historyTextures[0] != null && historyWidth == viewportWidth && historyHeight == viewportHeight) return;

                DisposeHistoryTexture();
                Texture2DDescription historyDescription = new Texture2DDescription(
                    Format.R16G16B16A16_Float, viewportWidth, viewportHeight, 1, 1,
                    BindFlags.RenderTarget | BindFlags.ShaderResource, ResourceUsage.Default,
                    CpuAccessFlags.None, 1, 0, ResourceOptionFlags.None);
                for (int i = 0; i < 2; i++)
                {
                    historyTextures[i] = device.CreateTexture2D(historyDescription, null);
                    historyRenderTargetViews[i] = device.CreateRenderTargetView(historyTextures[i]);
                    historyShaderResourceViews[i] = device.CreateShaderResourceView(historyTextures[i]);
                }
                historyWidth = viewportWidth;
                historyHeight = viewportHeight;
                InvalidateFancyHistory();
            }

            public void UpdateShadow(
                ID3D11DeviceContext1 context,
                ID3D11ComputeShader shader,
                ID3D11Buffer constants,
                GpuDensityFieldPreviewFrame frame)
            {
                if (!frame.FancyRender || shader == null || shadowTextureView == null || OccupancyShaderResourceView == null
                    || shadowVersion == frame.Version && shadowValueIndex == frame.ValueIndex) return;

                context.CSSetShader(shader);
                context.CSSetConstantBuffer(0, constants);
                context.CSSetShaderResource(3, OccupancyShaderResourceView);
                context.CSSetUnorderedAccessView(1, shadowTextureView, -1);
                context.Dispatch((occupancyBlocksX + 3) / 4, (occupancyBlocksY + 3) / 4, (occupancyBlocksZ + 3) / 4);
                context.CSSetUnorderedAccessView(1, null, -1);
                context.CSSetShaderResource(3, null);
                context.CSSetConstantBuffer(0, null);
                context.CSSetShader(null);
                shadowVersion = frame.Version;
                shadowValueIndex = frame.ValueIndex;
            }

            public bool PrepareFancyHistory(ulong cameraHash, long version)
            {
                if (historyTextures[0] == null) return false;
                if (historyVersion != version || historyCameraHash != cameraHash)
                {
                    historyVersion = version;
                    historyCameraHash = cameraHash;
                    historyFrameCount = 0;
                    historyReadIndex = 0;
                }
                return true;
            }

            public ID3D11RenderTargetView HistoryWriteTarget
            {
                get { return historyRenderTargetViews[1 - historyReadIndex]; }
            }

            public ID3D11ShaderResourceView HistoryReadView
            {
                get { return historyFrameCount > 0 ? historyShaderResourceViews[historyReadIndex] : null; }
            }

            public ID3D11ShaderResourceView HistoryWriteView
            {
                get { return historyShaderResourceViews[1 - historyReadIndex]; }
            }

            public void AdvanceFancyHistory()
            {
                historyReadIndex = 1 - historyReadIndex;
                if (historyFrameCount < 24) historyFrameCount++;
            }

            void DisposeHistoryTexture()
            {
                for (int i = 0; i < 2; i++)
                {
                    DisposeCom(historyShaderResourceViews[i]);
                    DisposeCom(historyRenderTargetViews[i]);
                    DisposeCom(historyTextures[i]);
                    historyShaderResourceViews[i] = null;
                    historyRenderTargetViews[i] = null;
                    historyTextures[i] = null;
                }
                historyWidth = 0;
                historyHeight = 0;
                InvalidateFancyHistory();
            }

            void DisposeFancyResources()
            {
                DisposeCom(ShadowShaderResourceView);
                DisposeCom(shadowTextureView);
                DisposeCom(shadowTexture);
                ShadowShaderResourceView = null;
                shadowTextureView = null;
                shadowTexture = null;
                shadowVersion = long.MinValue;
                shadowValueIndex = int.MinValue;
                DisposeHistoryTexture();
            }

            void DisposeOccupancyTexture()
            {
                DisposeCom(hierarchy);
                hierarchy = null;
                DisposeCom(distanceA);
                DisposeCom(distanceB);
                distanceA = null;
                distanceB = null;
                DisposeCom(OccupancyShaderResourceView);
                DisposeCom(occupancyTextureView);
                DisposeCom(occupancyTexture);
                OccupancyShaderResourceView = null;
                DisposeCom(opaqueGround);
                opaqueGround = null;
                occupancyTextureView = null;
                occupancyTexture = null;
                occupancyWidth = 0;
                occupancyHeight = 0;
                occupancyBlocksX = 0;
                occupancyBlocksY = 0;
                occupancyBlocksZ = 0;
                occupancyVersion = long.MinValue;
                occupancyValueIndex = int.MinValue;
            }

            public void Dispose()
            {
                DisableNewRenderer();
                DisableAdaptiveRenderer();
                DisposeCom(ShaderResourceView);
                DisposeCom(GradientShaderResourceView);
                DisposeCom(compositeTexture);
                compositeTexture = null;
                DisposeOccupancyTexture();
                DisposeFancyResources();
                ShaderResourceView = null;
                GradientShaderResourceView = null;
                sharedHandle = IntPtr.Zero;
                gradientSharedHandle = IntPtr.Zero;
                width = 0;
                height = 0;
                colorTexture = false;
            }
        }

        sealed class TraversalGridTexture : IDisposable
        {
            public readonly int Width, Height;
            public ID3D11Texture2D Texture { get; private set; }
            public ID3D11ShaderResourceView View { get; private set; }
            public ID3D11UnorderedAccessView Output { get; private set; }
            public long Revision = long.MinValue;

            public TraversalGridTexture(ID3D11Device device, int width, int height)
            {
                Width = width;
                Height = height;
                try
                {
                    Texture = device.CreateTexture2D(new Texture2DDescription(Format.R32_Float, width, height, 1, 1,
                        BindFlags.UnorderedAccess | BindFlags.ShaderResource, ResourceUsage.Default,
                        CpuAccessFlags.None, 1, 0, ResourceOptionFlags.None));
                    View = device.CreateShaderResourceView(Texture);
                    Output = device.CreateUnorderedAccessView(Texture);
                }
                catch { Dispose(); throw; }
            }

            public void Dispose()
            {
                DisposeCom(Output);
                DisposeCom(View);
                DisposeCom(Texture);
                Output = null;
                View = null;
                Texture = null;
            }
        }

        sealed class D3DStateSnapshot : IDisposable
        {
            readonly ID3D11InputLayout inputLayout;
            readonly PrimitiveTopology primitiveTopology;
            readonly ID3D11VertexShader vertexShader;
            readonly ID3D11GeometryShader geometryShader;
            readonly ID3D11PixelShader pixelShader;
            readonly ID3D11Buffer[] vertexConstantBuffers = new ID3D11Buffer[1];
            readonly ID3D11Buffer[] pixelConstantBuffers = new ID3D11Buffer[1];
            readonly int[] vertexFirstConstants = new int[1];
            readonly int[] vertexConstantCounts = new int[1];
            readonly int[] pixelFirstConstants = new int[1];
            readonly int[] pixelConstantCounts = new int[1];
            readonly ID3D11ShaderResourceView[] pixelResources = new ID3D11ShaderResourceView[8];
            readonly ID3D11ComputeShader computeShader;
            readonly ID3D11Buffer[] computeConstantBuffers = new ID3D11Buffer[1];
            readonly int[] computeFirstConstants = new int[1];
            readonly int[] computeConstantCounts = new int[1];
            readonly ID3D11ShaderResourceView[] computeResources = new ID3D11ShaderResourceView[11];
            readonly ID3D11UnorderedAccessView[] computeUnorderedAccessViews = new ID3D11UnorderedAccessView[8];
            readonly ID3D11SamplerState[] pixelSamplers = new ID3D11SamplerState[1];
            readonly ID3D11BlendState blendState;
            readonly ID3D11DepthStencilState depthStencilState;
            readonly int stencilRef;
            readonly ID3D11RasterizerState rasterizerState;
            bool restored;

            D3DStateSnapshot(ID3D11DeviceContext1 context)
            {
                inputLayout = context.IAGetInputLayout();
                primitiveTopology = context.IAGetPrimitiveTopology();
                vertexShader = context.VSGetShader();
                geometryShader = context.GSGetShader();
                pixelShader = context.PSGetShader();
                context.VSGetConstantBuffers1(0, 1, vertexConstantBuffers, vertexFirstConstants, vertexConstantCounts);
                context.PSGetConstantBuffers1(0, 1, pixelConstantBuffers, pixelFirstConstants, pixelConstantCounts);
                context.PSGetShaderResources(0, pixelResources);
                context.PSGetSamplers(0, pixelSamplers);
                int computeClassInstanceCount = 0;
                context.CSGetShader(out computeShader, null, ref computeClassInstanceCount);
                context.CSGetConstantBuffers1(0, 1, computeConstantBuffers, computeFirstConstants, computeConstantCounts);
                context.CSGetShaderResources(0, computeResources);
                context.CSGetUnorderedAccessViews(0, computeUnorderedAccessViews.Length, computeUnorderedAccessViews);
                blendState = context.OMGetBlendState();
                context.OMGetDepthStencilState(out depthStencilState, out stencilRef);
                rasterizerState = context.RSGetState();
            }

            public static D3DStateSnapshot Capture(ID3D11DeviceContext1 context)
            {
                return new D3DStateSnapshot(context);
            }

            public void Restore(ID3D11DeviceContext1 context)
            {
                if (restored) return;
                restored = true;

                context.IASetInputLayout(inputLayout);
                context.IASetPrimitiveTopology(primitiveTopology);
                context.VSSetShader(vertexShader);
                context.GSSetShader(geometryShader);
                context.PSSetShader(pixelShader);
                context.VSSetConstantBuffers1(0, vertexConstantBuffers, vertexFirstConstants, vertexConstantCounts);
                context.PSSetConstantBuffers1(0, pixelConstantBuffers, pixelFirstConstants, pixelConstantCounts);
                context.PSSetShaderResources(0, pixelResources);
                context.PSSetSamplers(0, pixelSamplers);
                context.CSSetShader(computeShader);
                context.CSSetConstantBuffers1(0, computeConstantBuffers, computeFirstConstants, computeConstantCounts);
                context.CSSetShaderResources(0, computeResources);
                context.CSSetUnorderedAccessViews(
                    0,
                    computeUnorderedAccessViews,
                    new int[] { -1, -1, -1, -1, -1, -1, -1, -1 });
                context.OMSetBlendState(blendState);
                context.OMSetDepthStencilState(depthStencilState, stencilRef);
                context.RSSetState(rasterizerState);
            }

            public void Dispose()
            {
                DisposeCom(inputLayout);
                DisposeCom(vertexShader);
                DisposeCom(geometryShader);
                DisposeCom(pixelShader);
                DisposeCom(vertexConstantBuffers[0]);
                DisposeCom(pixelConstantBuffers[0]);
                for (int i = 0; i < pixelResources.Length; i++) DisposeCom(pixelResources[i]);
                DisposeCom(pixelSamplers[0]);
                DisposeCom(computeShader);
                DisposeCom(computeConstantBuffers[0]);
                for (int i = 0; i < computeResources.Length; i++) DisposeCom(computeResources[i]);
                for (int i = 0; i < computeUnorderedAccessViews.Length; i++) DisposeCom(computeUnorderedAccessViews[i]);
                DisposeCom(blendState);
                DisposeCom(depthStencilState);
                DisposeCom(rasterizerState);
            }
        }

        const string ShaderSource = @"
cbuffer FieldConstants : register(b0)
{
    float4 ScreenToUv0;
    float4 ScreenToUv1;
    float4 ScreenToUv2;
    float4 UnusedTransform;
    float4 ViewportAndTexture;
    float4 Thresholds;
    float4 CustomColor;
    float4 Unused2;
    float4 Style;
    row_major float4x4 ScreenToWorld;
    float4 VolumeBox;
    float4 VolumeGrid;
    float4 VolumeAtlas;
};

// Draw-uniform specialization. The host checks these exact values before binding the shader.
#ifdef NUCLEI_HIGH_VOLUME_V2
#define FIELD_FANCY 0.0f
#define FIELD_RENDERER_VERSION 2.0f
#define FIELD_VOLUME_MODE 1.0f
#define FIELD_FOOD_OVERLAY 0.0f
#else
#define FIELD_FANCY UnusedTransform.y
#define FIELD_RENDERER_VERSION VolumeAtlas.w
#define FIELD_VOLUME_MODE VolumeBox.w
#define FIELD_FOOD_OVERLAY Style.w
#endif

Texture2D<float4> DensityTexture : register(t0);
Texture2D<float4> GradientTexture : register(t1);
Texture2D<float4> TransferTexture : register(t2);
Texture2D<float> OccupancyTexture : register(t3);
Texture2D<float> ShadowTexture : register(t4);
Texture2D<float4> HistoryTexture : register(t5);
RWTexture2D<float> OccupancyOutput : register(u0);
RWTexture2D<float> ShadowOutput : register(u1);
SamplerState AtlasSampler : register(s0);

struct VSOutput
{
    float4 Position : SV_POSITION;
};

VSOutput VSMain(uint vertexId : SV_VertexID)
{
    VSOutput output;
    if (vertexId == 0)
    {
        output.Position = float4(-1.0, -1.0, 0.52, 1.0);
    }
    else if (vertexId == 1)
    {
        output.Position = float4(-1.0, 3.0, 0.52, 1.0);
    }
    else
    {
        output.Position = float4(3.0, -1.0, 0.52, 1.0);
    }

    return output;
}

float2 ScreenToUv(float2 screen)
{
    float denom = dot(ScreenToUv2.xyz, float3(screen, 1.0));
    if (abs(denom) <= 0.000001)
    {
        return float2(-10.0, -10.0);
    }

    float u = dot(ScreenToUv0.xyz, float3(screen, 1.0)) / denom;
    float v = dot(ScreenToUv1.xyz, float3(screen, 1.0)) / denom;
    return float2(u, v);
}

bool InPreviewRange(float value)
{
    if (FIELD_FOOD_OVERLAY > 0.5) return value > 0.0;
    if (Thresholds.w > 0.5 && Thresholds.w < 1.5 && value >= 0.0 && value < 0.01) return true;
    bool allowZero = Thresholds.w > 0.5 && Thresholds.w < 1.5;
    return (allowZero || value > 0.001) && value >= Thresholds.x && value <= Thresholds.y;
}

bool IsDynamicColorPreview()
{
    return Thresholds.w > 5.5;
}

float PreviewValue(float4 sample)
{
    if (!IsDynamicColorPreview()) return sample.r;
    if (Thresholds.w > 12.5) return sample.a;

    if (Thresholds.w < 6.5) return sample.a;
    if (Thresholds.w < 7.5) return sample.r;
    if (Thresholds.w < 8.5) return sample.g;
    if (Thresholds.w < 9.5) return sample.b;
    if (Thresholds.w < 10.5) return max(sample.g, sample.b);
    return max(sample.r, max(sample.g, sample.b));
}

float3 PreviewColor(float value, float n)
{
    float glow = smoothstep(0.08, 0.95, n);
    float hot = smoothstep(0.55, 1.0, n);
    float3 baseColor = lerp(float3(0.01, 0.025, 0.035), float3(0.10, 0.92, 0.72), glow);
    float3 color = lerp(baseColor, float3(1.0, 0.78, 0.28), hot);
    if (Thresholds.z > 0.5)
    {
        return CustomColor.rgb;
    }

    if (Thresholds.w < 6.5)
    {
        return float3(n, n, n);
    }

    if (Thresholds.w < 7.5)
    {
        return (FIELD_VOLUME_MODE > 0.5 ? float3(1.0, 0.800, 0.219) : float3(0.874510, 1.0, 0.482353)) * n;
    }

    if (Thresholds.w < 8.5)
    {
        return float3(0.223529, 1.0, 0.666667) * n;
    }

    if (Thresholds.w < 9.5)
    {
        return float3(1.0, 0.0, 0.392157) * n;
    }

    return color;
}

float3 PreviewSampleColor(float4 sample, float value, float n)
{
    if (Thresholds.w > 12.5)
        return (Thresholds.z > 0.5 ? CustomColor.rgb : float3(1.0, 1.0, 1.0)) * saturate(sample.a * Style.y);
    if (IsDynamicColorPreview())
    {
        float foodVisual = saturate(sample.a * Style.y);
        float slimeVisual = saturate(sample.r * Style.y);
        float foodPheromoneVisual = saturate(sample.g * Style.y);
        float basePheromoneVisual = saturate(sample.b * Style.y);
        float3 slimeColor = Thresholds.z > 0.5 ? CustomColor.rgb : (FIELD_VOLUME_MODE > 0.5 ? float3(1.0, 0.800, 0.219) : float3(0.874510, 1.0, 0.482353));
        float3 foodPheromoneColor = Thresholds.z > 0.5 && Thresholds.w < 8.5 ? CustomColor.rgb : float3(0.223529, 1.0, 0.666667);
        float3 basePheromoneColor = Thresholds.z > 0.5 && Thresholds.w < 9.5 ? CustomColor.rgb : float3(1.0, 0.0, 0.392157);

        float3 foreground = 0.0;
        float foregroundStrength = 0.0;
        if (Thresholds.w > 6.5 && Thresholds.w < 7.5)
        {
            foreground = slimeColor * slimeVisual;
            foregroundStrength = slimeVisual;
        }
        else if (Thresholds.w < 8.5 && Thresholds.w > 7.5)
        {
            foreground = foodPheromoneColor * foodPheromoneVisual;
            foregroundStrength = foodPheromoneVisual;
        }
        else if (Thresholds.w < 9.5 && Thresholds.w > 8.5)
        {
            foreground = basePheromoneColor * basePheromoneVisual;
            foregroundStrength = basePheromoneVisual;
        }
        else if (Thresholds.w < 10.5 && Thresholds.w > 9.5)
        {
            foreground = foodPheromoneColor * foodPheromoneVisual + basePheromoneColor * basePheromoneVisual;
            foregroundStrength = max(foodPheromoneVisual, basePheromoneVisual);
        }
        else if (Thresholds.w > 10.5)
        {
            foreground = slimeColor * slimeVisual
                + foodPheromoneColor * foodPheromoneVisual
                + basePheromoneColor * basePheromoneVisual;
            foregroundStrength = max(slimeVisual, max(foodPheromoneVisual, basePheromoneVisual));
        }

        return saturate(foreground);
    }

    return PreviewColor(value, n);
}

float4 RenderPlane(VSOutput input)
{
    float2 uv = ScreenToUv(input.Position.xy);
    if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0)
    {
        clip(-1.0);
    }

    if (Thresholds.z < -0.5) return DensityTexture.SampleLevel(AtlasSampler, saturate(uv), 0.0);

    float2 textureSize = max(ViewportAndTexture.zw, float2(1.0, 1.0));
    int2 texel = clamp((int2)floor(saturate(uv) * textureSize), int2(0, 0), (int2)textureSize - int2(1, 1));
    float4 sample = DensityTexture.Load(int3(texel, 0));
    float value = PreviewValue(sample);
    bool inRange = InPreviewRange(value);
    float n = saturate(value * Style.y);

    if (Style.z <= 0.5)
    {
        if (!inRange)
        {
            clip(-1.0);
        }
    }

    float3 color = PreviewSampleColor(sample, value, n);
    if (Thresholds.z > 0.5 && !IsDynamicColorPreview())
    {
        color = CustomColor.rgb * n;
    }
    else if (Thresholds.w > 0.5 && Thresholds.w < 1.5 && value < 0.01)
    {
        color = float3(0.113725, 0.074510, 0.207843);
    }

    if (Style.z > 0.5 && !inRange)
    {
        color = float3(0.0, 0.0, 0.0);
    }
    float alpha = Style.z > 0.5 || FIELD_FOOD_OVERLAY > 0.5 ? 1.0 : saturate(0.12 + n * Style.x);
    return float4(color, alpha);
}

float3 ScreenToWorldPoint(float2 screen, float depth)
{
    float4 world = mul(ScreenToWorld, float4(screen.x, screen.y, depth, 1.0));
    if (abs(world.w) <= 0.000001)
    {
        return world.xyz;
    }

    return world.xyz / world.w;
}

bool IntersectVolumeBox(float3 origin, float3 direction, out float enterT, out float exitT)
{
    float3 safeDirection = direction;
    safeDirection.x = abs(safeDirection.x) < 0.000001 ? (safeDirection.x < 0.0 ? -0.000001 : 0.000001) : safeDirection.x;
    safeDirection.y = abs(safeDirection.y) < 0.000001 ? (safeDirection.y < 0.0 ? -0.000001 : 0.000001) : safeDirection.y;
    safeDirection.z = abs(safeDirection.z) < 0.000001 ? (safeDirection.z < 0.0 ? -0.000001 : 0.000001) : safeDirection.z;

    float3 boxMin = float3(0.0, 0.0, 0.0);
    float3 boxMax = max(VolumeBox.xyz, float3(0.0001, 0.0001, 0.0001));
    float3 invDirection = 1.0 / safeDirection;
    float3 t0 = (boxMin - origin) * invDirection;
    float3 t1 = (boxMax - origin) * invDirection;
    float3 tNear = min(t0, t1);
    float3 tFar = max(t0, t1);
    enterT = max(max(tNear.x, tNear.y), tNear.z);
    exitT = min(min(tFar.x, tFar.y), tFar.z);
    return exitT > max(enterT, 0.0);
}

float4 SampleVolumeAtlasSlice(float2 voxelCoord, int z)
{
    int resX = max((int)VolumeGrid.x, 1);
    int resY = max((int)VolumeGrid.y, 1);
    int resZ = max((int)VolumeGrid.z, 1);
    int columns = max((int)VolumeGrid.w, 1);
    int rows = max((int)VolumeAtlas.x, 1);

    z = clamp(z, 0, resZ - 1);
    int column = z % columns;
    int row = z / columns;
    if (row >= rows)
    {
        return 0.0;
    }

    float2 atlasSize = max(ViewportAndTexture.zw, float2(1.0, 1.0));
    float2 clampedVoxel = clamp(voxelCoord, float2(0.0, 0.0), float2((float)(resX - 1), (float)(resY - 1)));
    float2 atlasPixel = float2((float)(column * resX), (float)(row * resY)) + clampedVoxel + 0.5;
    return DensityTexture.SampleLevel(AtlasSampler, atlasPixel / atlasSize, 0.0);
}

float4 SampleVolumeAtlasTrilinear(float3 worldPosition)
{
    int resX = max((int)VolumeGrid.x, 1);
    int resY = max((int)VolumeGrid.y, 1);
    int resZ = max((int)VolumeGrid.z, 1);

    float3 normalized = saturate(worldPosition / max(VolumeBox.xyz, float3(0.0001, 0.0001, 0.0001)));
    float3 coord = normalized * float3((float)max(resX - 1, 0), (float)max(resY - 1, 0), (float)max(resZ - 1, 0));
    int z0 = clamp((int)floor(coord.z), 0, resZ - 1);
    int z1 = min(z0 + 1, resZ - 1);
    float zBlend = frac(coord.z);
    float4 lower = SampleVolumeAtlasSlice(coord.xy, z0);
    float4 upper = SampleVolumeAtlasSlice(coord.xy, z1);
    return lerp(lower, upper, zBlend);
}

float4 LoadVolumeAtlasVoxel(int x, int y, int z);

float CubicWeight(float x)
{
    x = abs(x);
    if (x <= 1.0) return 1.0 - 2.5 * x * x + 1.5 * x * x * x;
    if (x < 2.0) return 2.0 - 4.0 * x + 2.5 * x * x - 0.5 * x * x * x;
    return 0.0;
}

float4 SampleVolumeAtlasTricubic(float3 worldPosition)
{
    int3 resolution = max((int3)VolumeGrid.xyz, int3(1, 1, 1));
    float3 normalized = saturate(worldPosition / max(VolumeBox.xyz, 0.0001));
    float3 coordinate = normalized * max(float3(resolution - 1), 0.0);
    int3 baseVoxel = (int3)floor(coordinate);
    float4 result = 0.0;
    float totalWeight = 0.0;
    float4 minimumSample = 1000000.0;
    float4 maximumSample = -1000000.0;
    [unroll]
    for (int z = -1; z <= 2; z++)
    {
        [unroll]
        for (int y = -1; y <= 2; y++)
        {
            [unroll]
            for (int x = -1; x <= 2; x++)
            {
                int3 voxel = clamp(baseVoxel + int3(x, y, z), 0, resolution - 1);
                float weight = CubicWeight((float)x - frac(coordinate.x))
                    * CubicWeight((float)y - frac(coordinate.y))
                    * CubicWeight((float)z - frac(coordinate.z));
                float4 voxelSample = LoadVolumeAtlasVoxel(voxel.x, voxel.y, voxel.z);
                result += voxelSample * weight;
                totalWeight += weight;
                minimumSample = min(minimumSample, voxelSample);
                maximumSample = max(maximumSample, voxelSample);
            }
        }
    }
    return clamp(result / max(totalWeight, 0.0001), minimumSample, maximumSample);
}

float4 SampleFancyVolume(float3 worldPosition)
{
    return FIELD_FANCY > 0.5 ? SampleVolumeAtlasTricubic(worldPosition) : SampleVolumeAtlasTrilinear(worldPosition);
}

float OccupancyPreviewValue(float4 sample)
{
    if (Thresholds.w > 0.5 && Thresholds.w < 1.5)
        return sample.r >= 0.0 && sample.r < 0.01 ? 1.0 : max(sample.r, 0.0);
    if (Thresholds.w < 5.5) return sample.r;
    if (Thresholds.w > 12.5) return sample.a;

    if (Thresholds.w < 6.5) return sample.a;
    if (Thresholds.w < 7.5) return sample.r;
    if (Thresholds.w < 8.5) return sample.g;
    if (Thresholds.w < 9.5) return sample.b;
    if (Thresholds.w < 10.5) return max(sample.g, sample.b);
    return max(sample.r, max(sample.g, sample.b));
}

float4 LoadVolumeAtlasVoxel(int x, int y, int z)
{
    int columns = max((int)VolumeGrid.w, 1);
    int column = z % columns;
    int row = z / columns;
    int2 atlasPixel = int2(column * max((int)VolumeGrid.x, 1) + x, row * max((int)VolumeGrid.y, 1) + y);
    return DensityTexture.Load(int3(atlasPixel, 0));
}

[numthreads(4, 4, 4)]
void CSBuildOccupancy(uint3 id : SV_DispatchThreadID)
{
    const int blockSize = 4;
    int blocksX = max(((int)VolumeGrid.x + blockSize - 1) / blockSize, 1);
    int blocksY = max(((int)VolumeGrid.y + blockSize - 1) / blockSize, 1);
    int blocksZ = max(((int)VolumeGrid.z + blockSize - 1) / blockSize, 1);
    if (id.x >= blocksX || id.y >= blocksY || id.z >= blocksZ) return;

    float maximumValue = 0.0;
    [unroll]
    for (int offsetZ = 0; offsetZ < blockSize; offsetZ++)
    {
        int z = (int)id.z * blockSize + offsetZ;
        if (z >= (int)VolumeGrid.z) break;
        [unroll]
        for (int offsetY = 0; offsetY < blockSize; offsetY++)
        {
            int y = (int)id.y * blockSize + offsetY;
            if (y >= (int)VolumeGrid.y) break;
            [unroll]
            for (int offsetX = 0; offsetX < blockSize; offsetX++)
            {
                int x = (int)id.x * blockSize + offsetX;
                if (x >= (int)VolumeGrid.x) break;
                maximumValue = max(maximumValue, OccupancyPreviewValue(LoadVolumeAtlasVoxel(x, y, z)));
            }
        }
    }

    int columns = max((int)VolumeGrid.w, 1);
    int column = (int)id.z % columns;
    int row = (int)id.z / columns;
    int2 atlasPixel = int2(column * blocksX + (int)id.x, row * blocksY + (int)id.y);
    OccupancyOutput[atlasPixel] = maximumValue;
}

#if defined(NUCLEI_VOLUME_FLAT) || defined(NUCLEI_VOLUME_CELL_OCCUPANCY) || defined(NUCLEI_VOLUME_HIERARCHY) || defined(NUCLEI_VOLUME_DISTANCE)
static const int CellBrickSize = 4;

int3 CellBrickGrid()
{
    return max(((int3)VolumeGrid.xyz + CellBrickSize - 2) / CellBrickSize, int3(1, 1, 1));
}

int2 CellBrickAtlasPixel(int3 brick, int3 grid)
{
    int columns = max((int)VolumeGrid.w, 1);
    return int2(brick.z % columns * grid.x + brick.x, brick.z / columns * grid.y + brick.y);
}

int3 CellHierarchyGrid(int3 leafGrid)
{
    return (leafGrid + 3) / 4;
}
#endif

#ifdef NUCLEI_VOLUME_DISTANCE
static const float CellDistanceCap = 8.0;

[numthreads(4, 4, 4)]
void CSInitializeCellDistance(uint3 id : SV_DispatchThreadID)
{
    int3 grid = CellBrickGrid();
    int3 brick = (int3)id;
    if (any(brick >= grid)) return;
    int2 pixel = CellBrickAtlasPixel(brick, grid);
    OccupancyOutput[pixel] = OccupancyTexture.Load(int3(pixel, 0)) > 0.0 ? 0.0 : CellDistanceCap;
}

[numthreads(4, 4, 4)]
void CSPropagateCellDistance(uint3 id : SV_DispatchThreadID)
{
    int3 grid = CellBrickGrid();
    int3 brick = (int3)id;
    if (any(brick >= grid)) return;
    int2 pixel = CellBrickAtlasPixel(brick, grid);
    float nearest = OccupancyTexture.Load(int3(pixel, 0));
    if (nearest > 0.0)
    {
        [unroll]
        for (int z = -1; z <= 1; z++)
        {
            [unroll]
            for (int y = -1; y <= 1; y++)
            {
                [unroll]
                for (int x = -1; x <= 1; x++)
                {
                    if (x != 0 || y != 0 || z != 0)
                    {
                        int3 neighbor = brick + int3(x, y, z);
                        if (all(neighbor >= 0) && all(neighbor < grid))
                            nearest = min(nearest, 1.0 + OccupancyTexture.Load(int3(CellBrickAtlasPixel(neighbor, grid), 0)));
                    }
                }
            }
        }
    }
    OccupancyOutput[pixel] = min(nearest, CellDistanceCap);
}
#endif

#ifdef NUCLEI_VOLUME_HIERARCHY
[numthreads(4, 4, 4)]
void CSBuildCellHierarchy(uint3 id : SV_DispatchThreadID)
{
    int3 leafGrid = CellBrickGrid();
    int3 parentGrid = CellHierarchyGrid(leafGrid);
    int3 parent = (int3)id;
    if (any(parent >= parentGrid)) return;
    int2 output = CellBrickAtlasPixel(parent, parentGrid);
    int3 first = parent * 4;
    int3 end = min(first + 4, leafGrid);
    [loop]
    for (int z = first.z; z < end.z; z++)
    {
        [loop]
        for (int y = first.y; y < end.y; y++)
        {
            [loop]
            for (int x = first.x; x < end.x; x++)
            {
                if (OccupancyTexture.Load(int3(CellBrickAtlasPixel(int3(x, y, z), leafGrid), 0)) > 0.0)
                {
                    OccupancyOutput[output] = 1.0;
                    return;
                }
            }
        }
    }
    OccupancyOutput[output] = 0.0;
}
#endif

#ifdef NUCLEI_VOLUME_CELL_OCCUPANCY
bool CellBrickHasDensity(int3 brick)
{
    int3 first = brick * CellBrickSize;
    int3 last = min(first + CellBrickSize, (int3)VolumeGrid.xyz - 1);
    // Include both boundary faces. Trilinear interpolation and nearest food
    // sampling can select any of the five samples spanning four cells.
    [loop]
    for (int z = first.z; z <= last.z; z++)
    {
        [loop]
        for (int y = first.y; y <= last.y; y++)
        {
            [loop]
            for (int x = first.x; x <= last.x; x++)
            {
                if (OccupancyPreviewValue(LoadVolumeAtlasVoxel(x, y, z)) > 0.0) return true;
            }
        }
    }
    return false;
}

[numthreads(4, 4, 4)]
void CSBuildCellOccupancy(uint3 id : SV_DispatchThreadID)
{
    int3 grid = CellBrickGrid();
    if (any((int3)id >= grid)) return;
    int3 brick = (int3)id;
    OccupancyOutput[CellBrickAtlasPixel(brick, grid)] = CellBrickHasDensity(brick) ? 1.0 : 0.0;
}
#endif

[numthreads(4, 4, 4)]
void CSBuildShadow(uint3 id : SV_DispatchThreadID)
{
    const int blockSize = 4;
    int blocksX = max(((int)VolumeGrid.x + blockSize - 1) / blockSize, 1);
    int blocksY = max(((int)VolumeGrid.y + blockSize - 1) / blockSize, 1);
    int blocksZ = max(((int)VolumeGrid.z + blockSize - 1) / blockSize, 1);
    if (id.x >= blocksX || id.y >= blocksY || id.z >= blocksZ) return;

    int columns = max((int)VolumeGrid.w, 1);
    float opticalDepth = 0.0;
    [loop]
    for (int step = 1; step <= 24; step++)
    {
        int3 sampleBlock = int3((int)id.x - step, (int)id.y - step, (int)id.z + step);
        if (any(sampleBlock < 0) || sampleBlock.x >= blocksX || sampleBlock.y >= blocksY || sampleBlock.z >= blocksZ) break;
        int sampleColumn = sampleBlock.z % columns;
        int sampleRow = sampleBlock.z / columns;
        float density = OccupancyTexture.Load(int3(sampleColumn * blocksX + sampleBlock.x, sampleRow * blocksY + sampleBlock.y, 0));
        opticalDepth += saturate(density * Style.y) * 0.12;
        if (opticalDepth > 4.0) break;
    }

    int column = (int)id.z % columns;
    int row = (int)id.z / columns;
    ShadowOutput[int2(column * blocksX + (int)id.x, row * blocksY + (int)id.y)] = exp(-opticalDepth);
}

float SampleShadow(float3 worldPosition)
{
    if (FIELD_FANCY < 0.5) return 1.0;
    const int blockSize = 4;
    int blocksX = max(((int)VolumeGrid.x + blockSize - 1) / blockSize, 1);
    int blocksY = max(((int)VolumeGrid.y + blockSize - 1) / blockSize, 1);
    int blocksZ = max(((int)VolumeGrid.z + blockSize - 1) / blockSize, 1);
    float3 normalized = saturate(worldPosition / max(VolumeBox.xyz, float3(0.0001, 0.0001, 0.0001)));
    int3 block = clamp((int3)floor(normalized * VolumeGrid.xyz / blockSize), 0, int3(blocksX - 1, blocksY - 1, blocksZ - 1));
    int columns = max((int)VolumeGrid.w, 1);
    int column = block.z % columns;
    int row = block.z / columns;
    return ShadowTexture.Load(int3(column * blocksX + block.x, row * blocksY + block.y, 0));
}

float SampleOccupancy(float3 worldPosition)
{
    if (UnusedTransform.x < 0.5) return 1.0;

    const int blockSize = 4;
    int blocksX = max(((int)VolumeGrid.x + blockSize - 1) / blockSize, 1);
    int blocksY = max(((int)VolumeGrid.y + blockSize - 1) / blockSize, 1);
    int blocksZ = max(((int)VolumeGrid.z + blockSize - 1) / blockSize, 1);
    float3 normalized = saturate(worldPosition / max(VolumeBox.xyz, float3(0.0001, 0.0001, 0.0001)));
    int3 block = clamp((int3)floor(normalized * float3(VolumeGrid.xyz) / blockSize), int3(0, 0, 0), int3(blocksX - 1, blocksY - 1, blocksZ - 1));
    int columns = max((int)VolumeGrid.w, 1);
    int column = block.z % columns;
    int row = block.z / columns;
    return OccupancyTexture.Load(int3(column * blocksX + block.x, row * blocksY + block.y, 0));
}

float4 SampleGradientAtlasSlice(float2 voxelCoord, int z)
{
    int resX = max((int)VolumeGrid.x, 1);
    int resY = max((int)VolumeGrid.y, 1);
    int resZ = max((int)VolumeGrid.z, 1);
    int columns = max((int)VolumeGrid.w, 1);
    int rows = max((int)VolumeAtlas.x, 1);

    z = clamp(z, 0, resZ - 1);
    int column = z % columns;
    int row = z / columns;
    if (row >= rows) return 0.0;

    float2 atlasSize = max(ViewportAndTexture.zw, float2(1.0, 1.0));
    float2 clampedVoxel = clamp(voxelCoord, float2(0.0, 0.0), float2((float)(resX - 1), (float)(resY - 1)));
    float2 atlasPixel = float2((float)(column * resX), (float)(row * resY)) + clampedVoxel + 0.5;
    return GradientTexture.SampleLevel(AtlasSampler, atlasPixel / atlasSize, 0.0);
}

float4 SampleGradientAtlasTrilinear(float3 worldPosition)
{
    int resX = max((int)VolumeGrid.x, 1);
    int resY = max((int)VolumeGrid.y, 1);
    int resZ = max((int)VolumeGrid.z, 1);
    float3 normalized = saturate(worldPosition / max(VolumeBox.xyz, float3(0.0001, 0.0001, 0.0001)));
    float3 coord = normalized * float3((float)max(resX - 1, 0), (float)max(resY - 1, 0), (float)max(resZ - 1, 0));
    int z0 = clamp((int)floor(coord.z), 0, resZ - 1);
    int z1 = min(z0 + 1, resZ - 1);
    return lerp(SampleGradientAtlasSlice(coord.xy, z0), SampleGradientAtlasSlice(coord.xy, z1), frac(coord.z));
}

float3 EstimateVolumeGradient(float3 worldPosition)
{
    int resX = max((int)VolumeGrid.x, 1);
    int resY = max((int)VolumeGrid.y, 1);
    int resZ = max((int)VolumeGrid.z, 1);
    float3 voxelStep = VolumeBox.xyz / max(float3((float)resX, (float)resY, (float)resZ), float3(1.0, 1.0, 1.0));

    float dx = PreviewValue(SampleVolumeAtlasTrilinear(worldPosition + float3(voxelStep.x, 0.0, 0.0)))
        - PreviewValue(SampleVolumeAtlasTrilinear(worldPosition - float3(voxelStep.x, 0.0, 0.0)));
    float dy = PreviewValue(SampleVolumeAtlasTrilinear(worldPosition + float3(0.0, voxelStep.y, 0.0)))
        - PreviewValue(SampleVolumeAtlasTrilinear(worldPosition - float3(0.0, voxelStep.y, 0.0)));
    float dz = PreviewValue(SampleVolumeAtlasTrilinear(worldPosition + float3(0.0, 0.0, voxelStep.z)))
        - PreviewValue(SampleVolumeAtlasTrilinear(worldPosition - float3(0.0, 0.0, voxelStep.z)));

    return float3(dx, dy, dz);
}

float3 EstimateBroadVolumeGradient(float3 worldPosition)
{
    int resX = max((int)VolumeGrid.x, 1);
    int resY = max((int)VolumeGrid.y, 1);
    int resZ = max((int)VolumeGrid.z, 1);
    float3 voxelStep = VolumeBox.xyz / max(float3((float)resX, (float)resY, (float)resZ), float3(1.0, 1.0, 1.0));
    float3 nearStep = voxelStep * 2.5;
    float3 farStep = voxelStep * 5.0;

    float3 nearGradient = float3(
        PreviewValue(SampleVolumeAtlasTrilinear(worldPosition + float3(nearStep.x, 0.0, 0.0)))
            - PreviewValue(SampleVolumeAtlasTrilinear(worldPosition - float3(nearStep.x, 0.0, 0.0))),
        PreviewValue(SampleVolumeAtlasTrilinear(worldPosition + float3(0.0, nearStep.y, 0.0)))
            - PreviewValue(SampleVolumeAtlasTrilinear(worldPosition - float3(0.0, nearStep.y, 0.0))),
        PreviewValue(SampleVolumeAtlasTrilinear(worldPosition + float3(0.0, 0.0, nearStep.z)))
            - PreviewValue(SampleVolumeAtlasTrilinear(worldPosition - float3(0.0, 0.0, nearStep.z))));
    float3 farGradient = float3(
        PreviewValue(SampleVolumeAtlasTrilinear(worldPosition + float3(farStep.x, 0.0, 0.0)))
            - PreviewValue(SampleVolumeAtlasTrilinear(worldPosition - float3(farStep.x, 0.0, 0.0))),
        PreviewValue(SampleVolumeAtlasTrilinear(worldPosition + float3(0.0, farStep.y, 0.0)))
            - PreviewValue(SampleVolumeAtlasTrilinear(worldPosition - float3(0.0, farStep.y, 0.0))),
        PreviewValue(SampleVolumeAtlasTrilinear(worldPosition + float3(0.0, 0.0, farStep.z)))
            - PreviewValue(SampleVolumeAtlasTrilinear(worldPosition - float3(0.0, 0.0, farStep.z))));

    return lerp(nearGradient, farGradient, 0.62);
}

float VolumeTransfer(float normalizedValue)
{
    float visible = smoothstep(0.02, 0.16, normalizedValue);
    return visible * pow(saturate(normalizedValue), 0.82);
}

float3 VolumeTransferV2(float previousValue, float normalizedValue, float gradientMagnitude)
{
    float intervalDensity = saturate((previousValue + normalizedValue) * 0.5);
    float intervalSpan = abs(normalizedValue - previousValue);
    float relativeGradient = max(gradientMagnitude / max(intervalDensity, 0.08), intervalSpan);
    float boundaryCoordinate = smoothstep(0.06, 0.45, relativeGradient);
    float2 transferUv = (float2(saturate(previousValue), saturate(normalizedValue)) * 63.0 + 0.5) / 64.0;
    float4 integrated = TransferTexture.SampleLevel(
        AtlasSampler,
        transferUv,
        0.0);
    float edge = pow(boundaryCoordinate, 1.2);
    float densityContrast = smoothstep(0.025, 0.22, intervalDensity);
    float visual = integrated.r
        * lerp(0.055, 1.85, edge)
        * lerp(0.40, 1.14, densityContrast);
    float emission = (integrated.g + 1.61 * pow(edge, 1.35))
        * lerp(0.90, 1.08, densityContrast);
    float ridge = max(integrated.b, integrated.r) * edge;
    return float3(visual, emission, ridge);
}

float ToneMapVolumeV2(float value)
{
    value = max(value, 0.0);
    return pow(1.0 - exp(-value * 1.50), 0.96);
}

float3 ToneMapVolumeV2(float3 color)
{
    if (Thresholds.z < 0.5 && Thresholds.w > 6.5 && Thresholds.w < 7.5)
    {
        // Preserve the approved slime hue through shading.
        float peak = max(color.r, max(color.g, color.b));
        float exposure = 1.75;
        return color / max(peak, 0.000001) * saturate(ToneMapVolumeV2(peak) * exposure);
    }
    color = float3(ToneMapVolumeV2(color.r), ToneMapVolumeV2(color.g), ToneMapVolumeV2(color.b));
    float luminance = dot(color, float3(0.2126, 0.7152, 0.0722));
    return saturate(lerp(luminance.xxx, color, 1.42) * 1.13);
}

bool IsInsideVolume(float3 position)
{
    return all(position >= 0.0) && all(position <= VolumeBox.xyz);
}

float3 VolumeBoundaryNormal(float3 position)
{
    float3 boxMaximum = max(VolumeBox.xyz, float3(0.0001, 0.0001, 0.0001));
    float3 minimumDistance = abs(position);
    float3 maximumDistance = abs(boxMaximum - position);
    float closestDistance = min(
        min(minimumDistance.x, minimumDistance.y),
        min(minimumDistance.z, min(maximumDistance.x, min(maximumDistance.y, maximumDistance.z))));

    if (minimumDistance.x <= closestDistance + 0.00001) return float3(-1.0, 0.0, 0.0);
    if (maximumDistance.x <= closestDistance + 0.00001) return float3(1.0, 0.0, 0.0);
    if (minimumDistance.y <= closestDistance + 0.00001) return float3(0.0, -1.0, 0.0);
    if (maximumDistance.y <= closestDistance + 0.00001) return float3(0.0, 1.0, 0.0);
    if (minimumDistance.z <= closestDistance + 0.00001) return float3(0.0, 0.0, -1.0);
    return float3(0.0, 0.0, 1.0);
}

float4 SampleBoundaryCap(float3 boundaryPosition, float3 rayDirection, float voxelSize, float solidityScale)
{
    float3 outwardNormal = VolumeBoundaryNormal(boundaryPosition);
    float3 samplePosition = clamp(
        boundaryPosition - outwardNormal * voxelSize * 0.55,
        float3(0.0, 0.0, 0.0),
        VolumeBox.xyz);
#ifdef NUCLEI_VOLUME_REFERENCE
    float4 sample = SampleVolumeAtlasTrilinear(samplePosition);
#else
    float4 sample = SampleFancyVolume(samplePosition);
#endif
    float value = PreviewValue(sample);
    if (!InPreviewRange(value))
    {
        return float4(0.0, 0.0, 0.0, 0.0);
    }

    bool blockedSample = Thresholds.w > 0.5 && Thresholds.w < 1.5 && value >= 0.0 && value < 0.01;
    float normalizedValue = blockedSample ? 1.0 : saturate(value * Style.y);
    float presence = sqrt(saturate(VolumeTransfer(normalizedValue)));
    if (presence <= 0.0001)
    {
        return float4(0.0, 0.0, 0.0, 0.0);
    }

    float visual = max(VolumeTransfer(normalizedValue), normalizedValue);
    float3 color = PreviewSampleColor(sample, value, visual);
    if (blockedSample) color = float3(0.113725, 0.074510, 0.207843);
    if (Thresholds.z > 0.5 && !IsDynamicColorPreview() && !blockedSample)
    {
        color = CustomColor.rgb * visual;
    }

    float3 surfaceNormal = outwardNormal;
    if (dot(surfaceNormal, rayDirection) > 0.0) surfaceNormal = -surfaceNormal;
    float3 lightDirection = normalize(-rayDirection + float3(-0.32, -0.24, 0.52));
    float diffuse = saturate(dot(surfaceNormal, lightDirection));
    float rim = pow(1.0 - saturate(dot(surfaceNormal, -rayDirection)), 2.2);
    float skyLight = lerp(0.96, 1.04, saturate(surfaceNormal.z * 0.5 + 0.5));
    float lighting = (0.84 + diffuse * 0.14 + rim * 0.02) * skyLight;
    color *= lighting;

    return float4(color, presence * 0.28 * solidityScale);
}

float CoarseVolumeShadow(float3 position, float3 lightDirection, float voxelSize)
{
    float opticalDepth = 0.0;
    [unroll]
    for (int shadowIndex = 0; shadowIndex < 4; shadowIndex++)
    {
        float distanceInVoxels = 2.0 + shadowIndex * 2.5;
        float3 shadowPosition = position + lightDirection * voxelSize * distanceInVoxels;
        if (!IsInsideVolume(shadowPosition))
        {
            break;
        }

        float shadowValue = PreviewValue(SampleVolumeAtlasTrilinear(shadowPosition));
        float shadowDensity = VolumeTransfer(saturate(shadowValue * Style.y));
        opticalDepth += shadowDensity * 0.34;
    }

    return lerp(0.82, 1.0, exp(-opticalDepth));
}

float RayPositionToDepth(float3 nearWorld, float3 farWorld, float3 worldPosition, float2 screen)
{
    float3 ray = farWorld - nearWorld;
    float rayLength = max(length(ray), 0.000001);
    float q = saturate(dot(worldPosition - nearWorld, ray / rayLength) / rayLength);
    float w0 = ScreenToWorld[3][0] * screen.x + ScreenToWorld[3][1] * screen.y + ScreenToWorld[3][3];
    float perspective = ScreenToWorld[3][2];
    float denominator = w0 + perspective * (1.0 - q);
    if (abs(denominator) <= 0.000001)
    {
        return q;
    }

    return saturate((q * w0) / denominator);
}

float3 ShadeVolume(float3 color, float3 worldPosition, float3 rayDirection, float depthAlongRay)
{
    float3 gradient = EstimateVolumeGradient(worldPosition);
    float gradientStrength = length(gradient);
    float depthCue = lerp(1.06, 0.72, saturate(depthAlongRay));
    if (gradientStrength <= 0.00001)
    {
        return color * depthCue;
    }

    float3 normal = normalize(gradient);
    float3 lightDirection = normalize(-rayDirection + float3(-0.25, -0.35, 0.45));
    float diffuse = abs(dot(normal, lightDirection));
    float facing = abs(dot(normal, -rayDirection));
    float lighting = 0.62 + diffuse * 0.34 + pow(1.0 - facing, 2.0) * 0.12;
    return color * lighting * depthCue;
}

#ifdef NUCLEI_VOLUME_REFERENCE
float LatticeSampleT(float startT, float exitT, float stepLength, int index, int steps)
{
    return index == steps ? exitT : min(startT + index * stepLength, exitT);
}
#endif

#ifdef NUCLEI_VOLUME_FLAT
Texture2D<float> TraversalMetadata : register(t7);

float3 CellSampleIndex(float3 position)
{
    return saturate(position / max(VolumeBox.xyz, float3(0.0001, 0.0001, 0.0001))) * (VolumeGrid.xyz - 1.0);
}

int3 CellBrickAt(float3 index, int3 brickGrid)
{
    return min((int3)floor(index / CellBrickSize), brickGrid - 1);
}

float CellBrickExit(float coordinate, float direction, float low, float high)
{
    if (direction == 0.0) return 3.402823e+38;
    return max(0.0, ((direction > 0.0 ? high : low) - coordinate) / direction);
}

int ResumeCellLattice(float3 rayOrigin, float3 direction, float startT, float exitT, float stepLength,
    int index, int steps, float sampleT, float3 coordinates, int3 firstBrick, int3 lastBrick, int3 brickGrid)
{
    float3 indexDirection = direction / max(VolumeBox.xyz, float3(0.0001, 0.0001, 0.0001)) * (VolumeGrid.xyz - 1.0);
    float3 low = firstBrick * CellBrickSize;
    float3 high = min((lastBrick + 1) * CellBrickSize, VolumeGrid.xyz - 1.0);
    float3 exitDistances = float3(
        CellBrickExit(coordinates.x, indexDirection.x, low.x, high.x),
        CellBrickExit(coordinates.y, indexDirection.y, low.y, high.y),
        CellBrickExit(coordinates.z, indexDirection.z, low.z, high.z));
    float boundary = min(exitT, sampleT + min(exitDistances.x, min(exitDistances.y, exitDistances.z)));
    int resume = clamp((int)ceil((boundary - startT) / stepLength), index + 1, steps + 1);
    // Check the last sample skipped with the same coordinate computation as
    // the sampler. This protects ties and any rounding across a brick face.
    float last = LatticeSampleT(startT, exitT, stepLength, resume - 1, steps);
    int3 lastSkipped = CellBrickAt(CellSampleIndex(rayOrigin + direction * last), brickGrid);
    if (any(lastSkipped < firstBrick) || any(lastSkipped > lastBrick))
        return index + 1;
    return resume;
}
#endif

#ifdef NUCLEI_VOLUME_REFERENCE
float4 RenderVolume(VSOutput input, out float representativeDepth, out uint4 contributingSamples, float referenceSpacing)
#else
float4 RenderVolume(VSOutput input, out float representativeDepth)
#endif
{
#ifdef NUCLEI_VOLUME_REFERENCE
    contributingSamples = 0;
#endif
    float3 nearWorld = ScreenToWorldPoint(input.Position.xy, 0.0);
    float3 farWorld = ScreenToWorldPoint(input.Position.xy, 1.0);
    float3 viewDirection = normalize(farWorld - nearWorld);
    float volumeDiagonal = length(VolumeBox.xyz);
    bool perspectiveProjection = Unused2.w > 0.5;
    float3 rayOrigin = perspectiveProjection
        ? Unused2.xyz
        : nearWorld - viewDirection * (volumeDiagonal + 1.0);
    float3 direction = perspectiveProjection
        ? normalize(farWorld - rayOrigin)
        : viewDirection;
    representativeDepth = input.Position.z;

    float enterT;
    float exitT;
    if (!IntersectVolumeBox(rayOrigin, direction, enterT, exitT))
    {
#ifdef NUCLEI_VOLUME_REFERENCE
        return 0.0;
#else
        clip(-1.0);
#endif
    }

    float startT = max(enterT, 0.0);
    float travel = max(exitT - startT, 0.0001);
    int configuredSteps = clamp((int)VolumeAtlas.y, 8, 256);
    bool version2 = FIELD_RENDERER_VERSION > 1.5;

    float3 voxelExtent = VolumeBox.xyz / max(VolumeGrid.xyz, float3(1.0, 1.0, 1.0));
    float voxelSize = max(min(voxelExtent.x, min(voxelExtent.y, voxelExtent.z)), 0.0001);
    int maxSteps = clamp(configuredSteps, 24, 256);
    int steps = clamp((int)ceil((travel / voxelSize) * 0.82), 24, maxSteps);
#ifdef NUCLEI_VOLUME_REFERENCE
    if (referenceSpacing > 0.0)
    {
        steps = max(1, (int)ceil(travel / (voxelSize * referenceSpacing)));
    }
#endif
    float baseStepLength = travel / (float)steps;
#ifdef NUCLEI_VOLUME_REFERENCE
    float t = startT;
#else
    float temporalNoise = frac(sin(dot(input.Position.xy, float2(12.9898, 78.233)) + UnusedTransform.z * 37.719) * 43758.5453);
    float t = startT + (FIELD_FANCY > 0.5 ? temporalNoise * baseStepLength : 0.0);
#endif

    float4 accumulated = float4(0.0, 0.0, 0.0, 0.0);
    float strongestContribution = 0.0;
    float3 strongestPosition = rayOrigin + direction * startT;
    float strongestDepth = 0.0;
    float3 representativePositionAccumulator = 0.0;
    float representativeWeight = 0.0;
    float representativeDepthMoment = 0.0;
    float representativeDepthMoment2 = 0.0;
    float ridgePeak = 0.0;
    float3 ridgeColor = 0.0;
    bool firstSurfaceFound = false;
    float3 firstSurfacePosition = 0.0;
    float3 firstSurfaceNormal = 0.0;
    float3 firstSurfaceColor = 0.0;
    float firstSurfaceStrength = 0.0;
    float firstSurfaceDepth = 0.0;
    float3 startPosition = strongestPosition;
    if (enterT >= 0.0)
    {
        float4 entryCap = SampleBoundaryCap(startPosition, direction, voxelSize, 1.0);
        if (entryCap.a > 0.0)
        {
            float entryContribution = entryCap.a;
            accumulated.rgb += entryContribution * entryCap.rgb;
            accumulated.a += entryContribution;
            representativePositionAccumulator += entryContribution * startPosition;
            representativeWeight += entryContribution;
        }
    }
    float previousNormalizedValue = saturate(PreviewValue(SampleVolumeAtlasTrilinear(startPosition)) * Style.y);
    float nextStepScale = 1.0;
#ifdef NUCLEI_STRICT_FAST_SAMPLES
    // Brick lookups skip empty space without spending an interior integration sample.
    int interiorSamplesLeft = min(configuredSteps, 128);
#endif

    [loop]
#ifdef NUCLEI_VOLUME_REFERENCE
    for (int i = 0; i < steps; i++)
    {
        if (accumulated.a > 0.985)
        {
            break;
        }
        // The lattice index sets the sample independently of the preceding
        // step. Round the final sample to the exact exit face.
        float sampleT = LatticeSampleT(startT, exitT, baseStepLength, i + 1, steps);
        float localStepLength = sampleT - t;
        float3 position = rayOrigin + direction * sampleT;
#ifdef NUCLEI_VOLUME_FLAT
        if (previousNormalizedValue == 0.0)
        {
            float3 coordinates = CellSampleIndex(position);
            int3 brickGrid = CellBrickGrid();
            int3 brick = CellBrickAt(coordinates, brickGrid);
            if (OccupancyTexture.Load(int3(CellBrickAtlasPixel(brick, brickGrid), 0)) == 0.0)
            {
                // Zero current and previous density give zero extinction even
                // with a nonzero gradient. A nonzero predecessor is evaluated
                // normally because the transfer integrates across the interval.
                int3 first = brick, last = brick;
                if ((int)ScreenToUv2.z == 1)
                {
                    int3 parent = brick / 4;
                    int3 parentGrid = CellHierarchyGrid(brickGrid);
                    if (TraversalMetadata.Load(int3(CellBrickAtlasPixel(parent, parentGrid), 0)) == 0.0)
                    {
                        first = parent * 4;
                        last = min(first + 3, brickGrid - 1);
                    }
                }
                else if ((int)ScreenToUv2.z == 2)
                {
                    int radius = max(0, (int)TraversalMetadata.Load(int3(CellBrickAtlasPixel(brick, brickGrid), 0)) - 1);
                    first = max(0, brick - radius);
                    last = min(brick + radius, brickGrid - 1);
                }
                int resume = ResumeCellLattice(rayOrigin, direction, startT, exitT, baseStepLength,
                    i + 1, steps, sampleT, coordinates, first, last, brickGrid);
                t = LatticeSampleT(startT, exitT, baseStepLength, resume - 1, steps);
                i = resume - 2;
                continue;
            }
        }
#endif
        float4 sample = SampleVolumeAtlasTrilinear(position);
#else
    for (int i = 0; i < 256; i++)
    {
        if (t >= exitT - 0.000001 || accumulated.a > 0.985)
        {
            break;
        }

        float3 currentPosition = rayOrigin + direction * t;
        float occupancy = SampleOccupancy(currentPosition);
        if (FIELD_FOOD_OVERLAY > 0.5 ? occupancy <= 0.0 : occupancy * Style.y < 0.006)
        {
            float blockWorldSize = voxelSize * 4.0;
            float3 blockCoord = floor(currentPosition / blockWorldSize);
            float3 blockMin = blockCoord * blockWorldSize;
            float3 blockMax = min(blockMin + blockWorldSize, VolumeBox.xyz);
            float3 safeDirection = direction;
            safeDirection.x = abs(safeDirection.x) < 0.000001 ? (safeDirection.x < 0.0 ? -0.000001 : 0.000001) : safeDirection.x;
            safeDirection.y = abs(safeDirection.y) < 0.000001 ? (safeDirection.y < 0.0 ? -0.000001 : 0.000001) : safeDirection.y;
            safeDirection.z = abs(safeDirection.z) < 0.000001 ? (safeDirection.z < 0.0 ? -0.000001 : 0.000001) : safeDirection.z;
            float3 boundary = float3(
                safeDirection.x > 0.0 ? blockMax.x : blockMin.x,
                safeDirection.y > 0.0 ? blockMax.y : blockMin.y,
                safeDirection.z > 0.0 ? blockMax.z : blockMin.z);
            float3 axisDistance = (boundary - currentPosition) / safeDirection;
            float skipDistance = min(axisDistance.x, min(axisDistance.y, axisDistance.z));
            t = min(exitT, t + max(skipDistance, baseStepLength) + voxelSize * 0.001);
            previousNormalizedValue = 0.0;
            continue;
        }

        int remainingIterations = max(256 - i, 1);
#ifdef NUCLEI_STRICT_FAST_SAMPLES
        if (interiorSamplesLeft == 0) break;
        remainingIterations = min(remainingIterations, interiorSamplesLeft);
#endif
        float minimumStepToFinish = (exitT - t) / remainingIterations;
        float localStepLength = max(baseStepLength * nextStepScale, minimumStepToFinish);
        float sampleT = min(t + localStepLength, exitT);
#ifdef NUCLEI_STRICT_FAST_SAMPLES
        // Avoid losing the exit to floating-point rounding when this is the last sample.
        if (interiorSamplesLeft == 1) sampleT = exitT;
        interiorSamplesLeft--;
#endif
        localStepLength = sampleT - t;
        float3 position = rayOrigin + direction * sampleT;
        float4 sample = SampleFancyVolume(position);
#endif
        // Edible food occupies authored voxels; interpolation must not inflate
        // it into rounded blobs. Both Ant Food and combined modes read the same
        // atlas channel and use the same moderately opaque material below.
        if (IsDynamicColorPreview())
        {
            int3 foodVoxel = (int3)round(saturate(position / VolumeBox.xyz) * (VolumeGrid.xyz - 1.0));
            sample.a = LoadVolumeAtlasVoxel(foodVoxel.x, foodVoxel.y, foodVoxel.z).a;
        }
        float value = PreviewValue(sample);
        bool foodSample = FIELD_FOOD_OVERLAY > 0.5 && sample.a > 0.0;
        // Food keeps its own material even when a stronger pheromone occupies
        // the same voxel. Otherwise partially consumed food changes appearance
        // simply by switching between standalone and combined previews.
        if (foodSample) value = sample.a;
        bool blockedSample = Thresholds.w > 0.5 && Thresholds.w < 1.5 && value >= 0.0 && value < 0.01;
        float normalizedValue = blockedSample ? 1.0 : saturate(value * Style.y);
        float4 gradientSample = version2 ? SampleGradientAtlasTrilinear(position) : 0.0;
        float gradientMagnitude = gradientSample.a * Style.y;
        nextStepScale = 1.0;
        if (InPreviewRange(value))
        {
            float3 transferSample = version2
                ? VolumeTransferV2(previousNormalizedValue, normalizedValue, gradientMagnitude)
                : float3(VolumeTransfer(normalizedValue), 1.0, 0.0);
            if (foodSample) transferSample = float3(sqrt(saturate(sample.a * Style.y)), 1.0, 0.0);
            if (blockedSample) transferSample = float3(1.0, 1.0, 0.0);
            float visual = transferSample.r;
            float emission = transferSample.g;
            float boundary = transferSample.b;
            float extinctionScale = version2 ? 0.076 : 0.075;
            if (foodSample || blockedSample) extinctionScale = 0.25;
            float opticalDepth = visual * VolumeAtlas.z * extinctionScale * (localStepLength / voxelSize);
            float sampleAlpha = 1.0 - exp(-opticalDepth);
            float contribution = (1.0 - accumulated.a) * sampleAlpha;
#ifdef NUCLEI_VOLUME_REFERENCE
            // Four exactly represented 24-bit masks in an RGBA32F diagnostic target.
            if (ScreenToUv2.w > 0.5 && contribution > 0.0 && i < 96)
            {
                uint lane = (uint)i / 24u;
                uint bit = 1u << ((uint)i % 24u);
                contributingSamples |= uint4(lane == 0u ? bit : 0u, lane == 1u ? bit : 0u,
                    lane == 2u ? bit : 0u, lane == 3u ? bit : 0u);
            }
#endif
            float3 color = PreviewSampleColor(sample, value, visual);
            if (foodSample)
                color = Thresholds.w > 12.5 && Thresholds.z > 0.5 ? CustomColor.rgb : float3(0.82, 0.86, 0.90);
            if (blockedSample) color = float3(0.113725, 0.074510, 0.207843);
            if (Thresholds.z > 0.5 && !IsDynamicColorPreview() && !blockedSample)
            {
                color = CustomColor.rgb * visual;
            }

            if (version2 && !foodSample)
            {
                float3 normal = gradientSample.xyz;
                float normalLength = length(normal);
                float3 lightDirection = normalize(-direction + float3(-0.25, -0.35, 0.45));
                float lighting = 0.38;
                if (normalLength > 0.0001)
                {
                    normal /= normalLength;
                    float diffuse = saturate(dot(normal, lightDirection));
                    float backLight = saturate(dot(-normal, lightDirection));
                    float facing = abs(dot(normal, -direction));
                    lighting += diffuse * 0.70 + backLight * 0.16 + pow(1.0 - facing, 2.0) * 0.10;
                }

                float sampleDepth = saturate((sampleT - startT) / travel);
                color *= emission * lighting * lerp(1.10, 0.38, sampleDepth);

#ifndef NUCLEI_VOLUME_REFERENCE
                if (FIELD_FANCY > 0.5 && !firstSurfaceFound && normalLength > 0.0001)
                {
                    float probeDistance = voxelSize * 1.75;
                    float densityBefore = saturate(PreviewValue(SampleVolumeAtlasTrilinear(position - direction * probeDistance)) * Style.y);
                    float densityAfter = saturate(PreviewValue(SampleVolumeAtlasTrilinear(position + direction * probeDistance)) * Style.y);
                    float coherentTransition = abs(densityAfter - densityBefore);
                    float surfaceSignal = smoothstep(0.14, 0.48, boundary)
                        * smoothstep(0.055, 0.24, normalizedValue)
                        * smoothstep(0.045, 0.22, coherentTransition);
                    if (surfaceSignal > 0.14)
                    {
                        float3 broadGradient = EstimateBroadVolumeGradient(position) * Style.y;
                        float broadGradientMagnitude = length(broadGradient);
                        surfaceSignal *= smoothstep(0.035, 0.22, broadGradientMagnitude);
                        if (surfaceSignal > 0.14)
                        {
                            firstSurfaceFound = true;
                            firstSurfacePosition = position;
                            firstSurfaceNormal = broadGradient;
                            firstSurfaceColor = Thresholds.z > 0.5 && !IsDynamicColorPreview()
                                ? CustomColor.rgb
                                : PreviewSampleColor(sample, value, max(visual, normalizedValue));
                            firstSurfaceStrength = surfaceSignal;
                            firstSurfaceDepth = sampleDepth;
                        }
                    }
                }
#endif

                if (boundary > 0.12)
                {
                    nextStepScale = 0.72;
                }
                else if (normalizedValue < 0.006 && previousNormalizedValue < 0.006 && gradientMagnitude < 0.006)
                {
                    nextStepScale = 1.35;
                }
            }

            accumulated.rgb += contribution * color;
            accumulated.a += contribution;

            if (version2 && contribution > 0.0)
            {
                representativePositionAccumulator += contribution * position;
                representativeWeight += contribution;
                float normalizedDepth = saturate((sampleT - startT) / travel);
                representativeDepthMoment += contribution * normalizedDepth;
                representativeDepthMoment2 += contribution * normalizedDepth * normalizedDepth;

                float ridgeScore = boundary * normalizedValue;
                if (ridgeScore > ridgePeak)
                {
                    ridgePeak = ridgeScore;
                    ridgeColor = color;
                }
            }

            if (contribution > strongestContribution)
            {
                strongestContribution = contribution;
                strongestPosition = position;
                strongestDepth = saturate((sampleT - startT) / travel);
            }
        }
        else if (version2 && normalizedValue < 0.006 && previousNormalizedValue < 0.006 && gradientMagnitude < 0.006)
        {
            nextStepScale = 1.35;
        }

        previousNormalizedValue = normalizedValue;
        t = sampleT;
    }

    if (accumulated.a < 0.985)
    {
        float3 exitPosition = rayOrigin + direction * exitT;
        float4 exitCap = SampleBoundaryCap(exitPosition, direction, voxelSize, 0.60);
        float exitContribution = (1.0 - accumulated.a) * exitCap.a;
        if (exitContribution > 0.0)
        {
            accumulated.rgb += exitContribution * exitCap.rgb;
            accumulated.a += exitContribution;
            representativePositionAccumulator += exitContribution * exitPosition;
            representativeWeight += exitContribution;
            representativeDepthMoment += exitContribution;
            representativeDepthMoment2 += exitContribution;
        }
    }

    if (accumulated.a <= 0.002)
    {
#ifdef NUCLEI_VOLUME_REFERENCE
        return 0.0;
#else
        clip(-1.0);
#endif
    }

    float3 color = accumulated.rgb / max(accumulated.a, 0.001);
    if (version2)
    {
        float3 representativePosition = representativeWeight > 0.0001
            ? representativePositionAccumulator / representativeWeight
            : strongestPosition;
        representativeDepth = RayPositionToDepth(nearWorld, farWorld, representativePosition, input.Position.xy);
        float weightedDepth = representativeDepthMoment / max(representativeWeight, 0.0001);
        float depthVariance = max(0.0, representativeDepthMoment2 / max(representativeWeight, 0.0001) - weightedDepth * weightedDepth);
        float depthSeparation = lerp(0.92, 1.08, saturate(sqrt(depthVariance) * 3.5));
        float3 lightDirection = normalize(-direction + float3(-0.25, -0.35, 0.45));
        float shadow = CoarseVolumeShadow(representativePosition, lightDirection, voxelSize);
        float ridgeBlend = 0.10 * smoothstep(0.04, 0.32, ridgePeak);
        color = lerp(color, max(color, ridgeColor * 0.82), ridgeBlend);
        color = ToneMapVolumeV2(color * shadow * depthSeparation);
#ifndef NUCLEI_VOLUME_REFERENCE
        if (FIELD_FANCY > 0.5 && firstSurfaceFound)
        {
            float3 surfaceNormal = normalize(firstSurfaceNormal);
            if (dot(surfaceNormal, direction) > 0.0) surfaceNormal = -surfaceNormal;
            float3 surfaceLightDirection = normalize(-direction + float3(-0.32, -0.24, 0.52));
            float diffuse = saturate(dot(surfaceNormal, surfaceLightDirection));
            float rim = pow(1.0 - saturate(dot(surfaceNormal, -direction)), 2.2);
            float skyLight = 0.72 + 0.28 * saturate(surfaceNormal.z * 0.5 + 0.5);
            float surfaceLighting = (0.58 + diffuse * 0.42 + rim * 0.08) * skyLight;
            float3 surfaceColor = ToneMapVolumeV2(firstSurfaceColor * surfaceLighting * 1.10);
            float surfaceBlend = saturate(0.10 + firstSurfaceStrength * 0.24)
                * lerp(1.0, 0.72, firstSurfaceDepth);
            color = lerp(color, surfaceColor, surfaceBlend);
            accumulated.a = saturate(accumulated.a + (1.0 - accumulated.a) * surfaceBlend * 0.16);
        }
#endif
    }
    else
    {
        color = ShadeVolume(color, strongestPosition, direction, strongestDepth);
    }
    if (Thresholds.z < 0.5 && Thresholds.w > 6.5 && Thresholds.w < 7.5)
    {
        // Match the visible brightness of the default slime trail reference.
        accumulated.a = 1.0 - pow(saturate(1.0 - accumulated.a), 1.8);
    }
    return float4(color, accumulated.a);
}

#ifndef NUCLEI_VOLUME_REFERENCE
float4 PSMain(VSOutput input) : SV_Target
{
    float4 current;
    if (FIELD_VOLUME_MODE > 0.5)
    {
        float representativeDepth;
        current = RenderVolume(input, representativeDepth);
    }
    else
    {
        current = RenderPlane(input);
    }

    if (FIELD_FANCY > 0.5 && UnusedTransform.z > 0.5)
    {
        float4 previous = HistoryTexture.Load(int3((int2)input.Position.xy, 0));
        float blendWeight = 1.0 / min(UnusedTransform.z + 1.0, 24.0);
        return lerp(previous, current, blendWeight);
    }
    return current;
}

float4 PSComposite(VSOutput input) : SV_Target
{
    return HistoryTexture.Load(int3((int2)input.Position.xy, 0));
}
#endif

#ifdef NUCLEI_VOLUME_REFERENCE
float4 PSReference(VSOutput input) : SV_Target
{
    // One deterministic ray per raster pixel. The probe resolves a larger
    // diagnostic raster in linear premultiplied RGBA for subpixel sampling.
    input.Position.xy += float2(ScreenToUv0.w, ScreenToUv1.w);
    float representativeDepth;
    uint4 contributingSamples;
    float4 color = RenderVolume(input, representativeDepth, contributingSamples, UnusedTransform.w);
    if (ScreenToUv2.w > 0.5) return (float4)contributingSamples;
    return float4(color.rgb * color.a, color.a);
}
#endif

// Kept in separate entry points: PSMain and its original constants are unchanged.
cbuffer NewRendererConstants : register(b1)
{
    float4 FullRasterViewport;
    float4 ReducedRayMapping;
#ifdef NUCLEI_VOLUME_ADAPTIVE
    row_major float4x4 AdaptiveWorldToScreen;
    float4 AdaptiveSettings;
#endif
};

#ifdef NUCLEI_VOLUME_ADAPTIVE
Texture2D<uint> AdaptiveTileTexture : register(t6);
RWTexture2D<uint> AdaptiveTileOutput : register(u0);
static const int TileSize = 16;

uint BrickDetailReasons(int3 brick, int3 grid)
{
    uint reasons = 0u;
    [unroll]
    for (int axis = 0; axis < 3; axis++)
    {
        int3 offset = int3(axis == 0, axis == 1, axis == 2);
        int3 low = brick - offset;
        int3 high = brick + offset;
        if (any(low < 0) || any(high >= grid)
            || OccupancyTexture.Load(int3(CellBrickAtlasPixel(clamp(low, 0, grid - 1), grid), 0)) == 0.0
            || OccupancyTexture.Load(int3(CellBrickAtlasPixel(clamp(high, 0, grid - 1), grid), 0)) == 0.0)
            reasons |= 2u;
    }

    int3 first = brick * CellBrickSize;
    int3 last = min(first + CellBrickSize, (int3)VolumeGrid.xyz - 1);
    float4 lowValue = LoadVolumeAtlasVoxel(first.x, first.y, first.z);
    float4 highValue = lowValue;
    [loop]
    for (int z = first.z; z <= last.z; z++)
    {
        [loop]
        for (int y = first.y; y <= last.y; y++)
        {
            [loop]
            for (int x = first.x; x <= last.x; x++)
            {
                float4 value = LoadVolumeAtlasVoxel(x, y, z);
                lowValue = min(lowValue, value);
                highValue = max(highValue, value);
            }
        }
    }
    bool4 variable = lowValue < highValue;
    if (any((variable && lowValue <= Thresholds.x && highValue >= Thresholds.x)
         || (variable && lowValue <= Thresholds.y && highValue >= Thresholds.y)))
        reasons |= 4u;
    if (any(highValue - lowValue > AdaptiveSettings.z)) reasons |= 8u;
    return reasons;
}

[numthreads(4, 4, 4)]
void CSProjectTiles(uint3 id : SV_DispatchThreadID)
{
    int3 grid = CellBrickGrid();
    int3 brick = (int3)id;
    if (any(brick >= grid) || OccupancyTexture.Load(int3(CellBrickAtlasPixel(brick, grid), 0)) == 0.0) return;
    uint reasons = AdaptiveSettings.w > 0.5 ? 1u : BrickDetailReasons(brick, grid);
    if (reasons == 0u) return;

    float3 lastIndex = VolumeGrid.xyz - 1.0;
    float3 indexToWorld = VolumeBox.xyz / max(lastIndex, 1.0);
    float3 minimum = max(0, brick * CellBrickSize - 1) * indexToWorld;
    float3 maximum = min(lastIndex, (brick + 1) * CellBrickSize + 1) * indexToWorld;
    float2 low = 3.402823e+38;
    float2 high = -3.402823e+38;
    bool nearCrossing = false;
    [unroll]
    for (uint corner = 0; corner < 8; corner++)
    {
        float3 position = lerp(minimum, maximum, float3(corner & 1u, (corner >> 1u) & 1u, (corner >> 2u) & 1u));
        float4 screen = mul(AdaptiveWorldToScreen, float4(position, 1.0));
        if (screen.w <= 0.000001 || screen.z < 0.0)
            nearCrossing = true;
        else
        {
            float2 pixel = screen.xy / screen.w;
            low = min(low, pixel);
            high = max(high, pixel);
        }
    }
    int2 tiles = (int2)ceil(FullRasterViewport.zw / TileSize);
    int2 begin = 0, end = tiles - 1;
    if (nearCrossing)
    {
        reasons |= 16u;
    }
    else
    {
        // The extra pixel covers the screen reconstruction footprint.
        float2 localLow = low - FullRasterViewport.xy - 1.0;
        float2 localHigh = high - FullRasterViewport.xy + 1.0;
        if (any(localHigh < 0.0) || any(localLow >= FullRasterViewport.zw)) return;
        begin = (int2)floor(clamp(localLow, 0.0, FullRasterViewport.zw) / TileSize);
        end = min((int2)floor(clamp(localHigh, 0.0, FullRasterViewport.zw) / TileSize), tiles - 1);
    }
    [loop]
    for (int y = begin.y; y <= end.y; y++)
    {
        [loop]
        for (int x = begin.x; x <= end.x; x++)
        {
            InterlockedOr(AdaptiveTileOutput[int2(x, y)], reasons);
        }
    }
}

float4 PSAdaptiveRay(VSOutput input) : SV_Target
{
    input.Position.xy = FullRasterViewport.xy + input.Position.xy * ReducedRayMapping.xy;
    float representativeDepth;
    uint4 contributingSamples;
    float4 color = RenderVolume(input, representativeDepth, contributingSamples, 0.0);
    return float4(color.rgb * color.a, color.a);
}

float4 PSAdaptiveComposite(VSOutput input) : SV_Target
{
    float2 local = input.Position.xy - FullRasterViewport.xy;
    int2 tile = (int2)floor(local / TileSize);
    if (AdaptiveTileTexture.Load(int3(tile, 0)) == 0u)
        return HistoryTexture.SampleLevel(AtlasSampler, local * ReducedRayMapping.zw, 0);

    float2 center = input.Position.xy;
    uint grid = (uint)AdaptiveSettings.x;
    float4 result = 0.0;
    [loop]
    for (uint index = 0; index < grid * grid; index++)
    {
        input.Position.xy = center + (float2(index % grid, index / grid) + 0.5) / grid - 0.5;
        float representativeDepth;
        uint4 contributingSamples;
        float4 color = RenderVolume(input, representativeDepth, contributingSamples, AdaptiveSettings.y);
        result += float4(color.rgb * color.a, color.a);
    }
    return result / (grid * grid);
}
#endif

#ifndef NUCLEI_VOLUME_REFERENCE
float4 PSNewRenderer(VSOutput input) : SV_Target
{
    input.Position.xy = FullRasterViewport.xy + input.Position.xy * ReducedRayMapping.xy;
    float representativeDepth;
    float4 color = RenderVolume(input, representativeDepth);
    return float4(color.rgb * color.a, color.a);
}

float4 PSNewComposite(VSOutput input) : SV_Target
{
    float2 uv = (input.Position.xy - FullRasterViewport.xy) * ReducedRayMapping.zw;
    return HistoryTexture.SampleLevel(AtlasSampler, uv, 0);
}
#endif
";
    }
}
