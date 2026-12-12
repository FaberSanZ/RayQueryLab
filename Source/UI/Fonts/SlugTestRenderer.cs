using System.Numerics;
using RayQueryLab.Graphics;
using Vortice.Direct3D;
using Vortice.Direct3D12;
using Vortice.DXGI;

namespace RayQueryLab.UI.Fonts;

public sealed class SlugTestRenderer : IDisposable
{
    private const int CurveDescriptorIndex = 5;
    private const int BandDescriptorIndex = 6;

    private readonly DescriptorHeap _heap;
    private readonly ID3D12RootSignature _rootSignature;
    private readonly ID3D12PipelineState _pipeline;

    private readonly ID3D12Resource _curveTexture;
    private readonly ID3D12Resource _bandTexture;

    public SlugTestRenderer(ID3D12Device device, CommandQueue queue, Fence fence, DescriptorHeap heap, Format renderTargetFormat)
    {
        _heap = heap;

        SlugGlyphData data = SlugGlyphData.CreateLetterO();

        _curveTexture = CreateTexture(device, queue, fence, Format.R16G16B16A16_Float, data.CurveData, 8);
        _bandTexture = CreateTexture(device, queue, fence, Format.R16G16_UInt, data.BandData, 4);

        _curveTexture.Name = "Slug Curve Texture";
        _bandTexture.Name = "Slug Band Texture";

        CreateSRV(device, _curveTexture, Format.R16G16B16A16_Float, CurveDescriptorIndex);
        CreateSRV(device, _bandTexture, Format.R16G16_UInt, BandDescriptorIndex);

        RootSignatureDescription1 rootDescription = new()
        {
            Flags = RootSignatureFlags.None,
            Parameters =
            [
                new RootParameter1(new RootConstants(0, 0, 20), ShaderVisibility.Vertex),
                new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.ShaderResourceView, 2, 0)), ShaderVisibility.Pixel)
            ],
            StaticSamplers = []
        };

        _rootSignature = device.CreateRootSignature(rootDescription);
        _rootSignature.Name = "Slug Root Signature";

        var depthStencil = DepthStencilDescription.Default;

        depthStencil.DepthEnable = false;
        depthStencil.DepthWriteMask = DepthWriteMask.Zero;
        depthStencil.StencilEnable = false;

        GraphicsPipelineStateDescription description = new()
        {
            RootSignature = _rootSignature,
            VertexShader = ShaderCompiler.Compile("SlugTestVS.hlsl", "VSMain", "vs_6_6"),
            PixelShader = ShaderCompiler.Compile("SlugPixelShader.hlsl", "main", "ps_6_6"),
            RasterizerState = RasterizerDescription.CullNone,
            BlendState = BlendDescription.AlphaBlend,
            DepthStencilState = depthStencil,
            PrimitiveTopologyType = PrimitiveTopologyType.Triangle,
            SampleMask = uint.MaxValue,
            SampleDescription = new SampleDescription(1, 0),
            RenderTargetFormats = [renderTargetFormat],
            DepthStencilFormat = Format.Unknown
        };

        _pipeline = device.CreateGraphicsPipelineState(description);
        _pipeline.Name = "Slug Pipeline";
    }

    private static ID3D12Resource CreateTexture(ID3D12Device device, CommandQueue queue, Fence fence, Format format, ushort[] data, int bytesPerTexel)
    {
        const uint width = SlugGlyphData.TextureWidth;

        uint rowPitch = width * (uint)bytesPerTexel;

        ResourceDescription description = ResourceDescription.Texture2D(format, width, 1, mipLevels: 1);

        ID3D12Resource texture = device.CreateCommittedResource(HeapType.Default, description, ResourceStates.CopyDest);

        using ID3D12Resource upload = device.CreateCommittedResource(HeapType.Upload, ResourceDescription.Buffer(rowPitch), ResourceStates.GenericRead);

        upload.SetData<ushort>(data);

        PlacedSubresourceFootPrint footprint = new()
        {
            Offset = 0,
            Footprint = new SubresourceFootPrint(format, width, 1, 1, rowPitch)
        };

        using CommandBuffer commands = new(device, queue.Type);

        commands.Begin();

        TextureCopyLocation destination = new(texture, 0);
        TextureCopyLocation source = new(upload, footprint);

        commands.Handle.CopyTextureRegion(destination, 0, 0, 0, source);
        commands.Handle.ResourceBarrierTransition(texture, ResourceStates.CopyDest, ResourceStates.PixelShaderResource);

        commands.End();

        queue.Execute(commands);
        fence.Flush();

        return texture;
    }

    private void CreateSRV(ID3D12Device device, ID3D12Resource texture, Format format, int descriptorIndex)
    {
        ShaderResourceViewDescription description = new()
        {
            Format = format,
            ViewDimension = Vortice.Direct3D12.ShaderResourceViewDimension.Texture2D,
            Shader4ComponentMapping = ShaderComponentMapping.Default,
            Texture2D = new()
            {
                MipLevels = 1
            }
        };

        device.CreateShaderResourceView(texture, description, _heap.GetCpuHandle(descriptorIndex));
    }

    public void Draw(CommandBuffer commands, Matrix4x4 world, Matrix4x4 viewProjection, Vector4 color)
    {
        Matrix4x4 worldViewProjection = world * viewProjection;

        commands.SetResourceHeap(_heap);

        commands.Handle.SetGraphicsRootSignature(_rootSignature);
        commands.Handle.SetPipelineState(_pipeline);

        commands.Handle.SetGraphicsRoot32BitConstants(0, ref worldViewProjection, 0);
        commands.Handle.SetGraphicsRoot32BitConstants(0, ref color, 16);

        commands.Handle.SetGraphicsRootDescriptorTable(1, _heap.GetGpuHandle(CurveDescriptorIndex));

        commands.Handle.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        commands.Handle.DrawInstanced(6, 1, 0, 0);
    }

    public void Dispose()
    {
        _pipeline.Dispose();
        _rootSignature.Dispose();

        _curveTexture.Dispose();
        _bandTexture.Dispose();
    }
}