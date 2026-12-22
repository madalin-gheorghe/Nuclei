using System;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace Nuclei5
{
    internal sealed class OpaqueGroundReceiver : IDisposable
    {
        const int Padding = 22;
        readonly ID3D11Device device;
        readonly ID3D11ComputeShader project, blurX, blurY;
        readonly ID3D11PixelShader receiver, previewOnlyReceiver;
        readonly ID3D11DepthStencilState floorDepthTest, previewOnlyDepth;
        readonly ID3D11BlendState attenuate;
        readonly ID3D11Texture2D[] textures = new ID3D11Texture2D[2];
        readonly ID3D11ShaderResourceView[] inputs = new ID3D11ShaderResourceView[2];
        readonly ID3D11UnorderedAccessView[] outputs = new ID3D11UnorderedAccessView[2];
        int width,height;
        long revision=long.MinValue;
        float lastContrast;

        public OpaqueGroundReceiver(ID3D11Device device, Func<string, byte[]> loadShader)
        {
            this.device=device;
            try
            {
                project=device.CreateComputeShader(loadShader("GroundProject"),null);
                blurX=device.CreateComputeShader(loadShader("GroundFilterX"),null);
                blurY=device.CreateComputeShader(loadShader("GroundFilterY"),null);
                receiver=device.CreatePixelShader(loadShader("GroundReceiver"),null);
                previewOnlyReceiver=device.CreatePixelShader(loadShader("GroundPreviewOnly"),null);
                floorDepthTest=device.CreateDepthStencilState(new DepthStencilDescription(true,DepthWriteMask.Zero,ComparisonFunction.LessEqual));
                previewOnlyDepth=device.CreateDepthStencilState(new DepthStencilDescription(false,DepthWriteMask.Zero,ComparisonFunction.Always));
                var blend=BlendDescription.AlphaBlend;
                blend.RenderTarget[0].RenderTargetWriteMask=ColorWriteEnable.Red|ColorWriteEnable.Green|ColorWriteEnable.Blue;
                attenuate=device.CreateBlendState(blend);
            }
            catch { Dispose(); throw; }
        }

        public void Update(ID3D11DeviceContext1 ctx, ID3D11Buffer field, ID3D11ShaderResourceView occupancy,
            int x, int y, long version,float contrast)
        {
            int w=x+2*Padding,h=y+2*Padding;
            if (width!=w || height!=h)
            {
                DisposeTargets();
                width=w;height=h;
                for(int i=0;i<2;++i)
                {
                    textures[i]=device.CreateTexture2D(new Texture2DDescription(Format.R32G32_Float,w,h,1,1,
                        BindFlags.UnorderedAccess|BindFlags.ShaderResource,ResourceUsage.Default,CpuAccessFlags.None));
                    inputs[i]=device.CreateShaderResourceView(textures[i]);
                    outputs[i]=device.CreateUnorderedAccessView(textures[i]);
                }
                revision=long.MinValue;
            }
            if(revision==version && lastContrast==contrast)return;
            using var shader=ctx.CSGetShader();
            var oldBrick=new ID3D11ShaderResourceView[1];
            var oldInput=new ID3D11ShaderResourceView[1];
            var oldOutput=new ID3D11UnorderedAccessView[1];
            var oldCB=new ID3D11Buffer[1];
            var first=new int[1];
            var counts=new int[1];
            ctx.CSGetShaderResources(3,oldBrick);
            ctx.CSGetShaderResources(10,oldInput);
            ctx.CSGetUnorderedAccessViews(2,1,oldOutput);
            ctx.CSGetConstantBuffers1(0,1,oldCB,first,counts);
            try
            {
                ctx.CSSetConstantBuffer(0,field);
                ctx.CSSetShaderResource(3,occupancy);
                int gx=(w+7)/8,gy=(h+7)/8;
                void Pass(ID3D11ComputeShader stage,int input,int output)
                {
                    ctx.CSSetShader(stage);
                    ctx.CSSetShaderResource(10,input<0?null:inputs[input]);
                    ctx.CSSetUnorderedAccessView(2,outputs[output],-1);
                    ctx.Dispatch(gx,gy,1);
                    ctx.CSSetUnorderedAccessView(2,null,-1);
                    ctx.CSSetShaderResource(10,null);
                }
                Pass(project,-1,0);
                Pass(blurX,0,1);
                Pass(blurY,1,0);
                revision=version;
                lastContrast=contrast;
            }
            finally
            {
                ctx.CSSetUnorderedAccessView(2,oldOutput[0],-1);
                ctx.CSSetShaderResource(3,oldBrick[0]);
                ctx.CSSetShaderResource(10,oldInput[0]);
                ctx.CSSetConstantBuffers1(0,1,oldCB,first,counts);
                ctx.CSSetShader(shader);
                oldBrick[0]?.Dispose();oldInput[0]?.Dispose();oldOutput[0]?.Dispose();oldCB[0]?.Dispose();
            }
        }

        public void Draw(ID3D11DeviceContext1 ctx, ID3D11DepthStencilView depth, bool previewOnly)
        {
            // Depth-test the virtual floor at its projected position against Rhino geometry.
            if((depth==null && !previewOnly) || inputs[0]==null)return;
            var old=new ID3D11ShaderResourceView[1];
            ctx.PSGetShaderResources(10,old);
            ctx.OMGetDepthStencilState(out var priorDepth,out var stencil);
            try
            {
                ctx.OMSetDepthStencilState(previewOnly?previewOnlyDepth:floorDepthTest,0);
                ctx.OMSetBlendState(attenuate);
                ctx.PSSetShader(previewOnly?previewOnlyReceiver:receiver);
                ctx.PSSetShaderResource(10,inputs[0]);
                ctx.Draw(3,0);
            }
            finally
            {
                ctx.PSSetShaderResource(10,old[0]);
                ctx.OMSetDepthStencilState(priorDepth,stencil);
                old[0]?.Dispose();
                priorDepth?.Dispose();
            }
        }

        void DisposeTargets()
        {
            for(int i=0;i<2;++i)
            {
                outputs[i]?.Dispose();inputs[i]?.Dispose();textures[i]?.Dispose();
            }
        }

        public void Dispose()
        {
            DisposeTargets();
            project?.Dispose();blurX?.Dispose();blurY?.Dispose();receiver?.Dispose();previewOnlyReceiver?.Dispose();
            floorDepthTest?.Dispose();previewOnlyDepth?.Dispose();attenuate?.Dispose();
        }
    }
}




