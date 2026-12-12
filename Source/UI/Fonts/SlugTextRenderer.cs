using System.Numerics;
using System.Runtime.InteropServices;
using RayQueryLab.Graphics;
using Vortice.Direct3D;
using Vortice.Direct3D12;
using Vortice.DXGI;

namespace RayQueryLab.UI.Fonts;

public sealed class SlugTextRenderer : IDisposable
{
    private const int MaxInstances = 8192;
    private const int CurveDescriptorIndex = 5;
    private const int BandDescriptorIndex = 6;

    [StructLayout(LayoutKind.Sequential)]
    private struct GlyphInstance
    {
        public Vector4 Rect;
        public Vector4 EmRect;
        public Vector4 Color;

        public int BandX;
        public int BandY;
        public int BandMaxX;
        public int BandMaxY;

        public Matrix4x4 World;

        public Vector4 ClipRect;
    }

    private readonly SlugFont _font;
    private readonly DescriptorHeap _heap;

    private readonly ID3D12RootSignature _rootSignature;
    private readonly ID3D12PipelineState _pipeline;

    private readonly ID3D12Resource _curveTexture;
    private readonly ID3D12Resource _bandTexture;

    private readonly ID3D12Resource[] _buffers;
    private readonly GlyphInstance[] _instances = new GlyphInstance[MaxInstances];

    private Matrix4x4 _viewProjection;
    private Vector4 _viewportClip;

    private int _frameIndex;
    private int _count;

    public int InstanceCount => _count;

    public SlugTextRenderer(ID3D12Device device, CommandQueue queue, Fence fence, DescriptorHeap heap, Format format, SlugFont font, int frameCount = 3)
    {
        _font = font;
        _heap = heap;

        _curveTexture = CreateTexture(device, queue, fence, Format.R16G16B16A16_Float, font.CurveData, font.CurveHeight, 8);
        _bandTexture = CreateTexture(device, queue, fence, Format.R16G16_UInt, font.BandData, font.BandHeight, 4);

        _curveTexture.Name = "Slug Curve Texture";
        _bandTexture.Name = "Slug Band Texture";

        CreateSRV(device, _curveTexture, Format.R16G16B16A16_Float, CurveDescriptorIndex);
        CreateSRV(device, _bandTexture, Format.R16G16_UInt, BandDescriptorIndex);

        RootSignatureDescription1 rootDescription = new()
        {
            Flags = RootSignatureFlags.None,
            Parameters =
            [
                new RootParameter1(new RootConstants(0, 0, 16), ShaderVisibility.Vertex),
                new RootParameter1(RootParameterType.ShaderResourceView, new RootDescriptor1(2, 0, RootDescriptorFlags.DataVolatile), ShaderVisibility.Vertex),
                new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.ShaderResourceView, 2, 0)), ShaderVisibility.Pixel)
            ],
            StaticSamplers = []
        };

        _rootSignature = device.CreateRootSignature(rootDescription);
        _rootSignature.Name = "Slug Text Root Signature";

        var depthStencil = DepthStencilDescription.Default;

        depthStencil.DepthEnable = false;
        depthStencil.DepthWriteMask = DepthWriteMask.Zero;
        depthStencil.StencilEnable = false;

        GraphicsPipelineStateDescription description = new()
        {
            RootSignature = _rootSignature,
            VertexShader = ShaderCompiler.Compile("SlugTextVS.hlsl", "VSMain", "vs_6_6"),
            PixelShader = ShaderCompiler.Compile("SlugPixelShader.hlsl", "PSUI", "ps_6_6"),
            RasterizerState = RasterizerDescription.CullNone,
            BlendState = BlendDescription.AlphaBlend,
            DepthStencilState = depthStencil,
            PrimitiveTopologyType = PrimitiveTopologyType.Triangle,
            SampleMask = uint.MaxValue,
            SampleDescription = new SampleDescription(1, 0),
            RenderTargetFormats = [format],
            DepthStencilFormat = Format.Unknown
        };

        _pipeline = device.CreateGraphicsPipelineState(description);
        _pipeline.Name = "Slug Text Pipeline";

        ulong bufferSize = (ulong)(MaxInstances * Marshal.SizeOf<GlyphInstance>());

        _buffers = new ID3D12Resource[frameCount];

        for (int i = 0; i < frameCount; i++)
        {
            _buffers[i] = device.CreateCommittedResource(HeapType.Upload, ResourceDescription.Buffer(bufferSize), ResourceStates.GenericRead);
            _buffers[i].Name = $"Slug Instance Buffer [{i}]";
        }
    }

    public void Begin(int frameIndex, Vector2 viewportSize)
    {
        _frameIndex = frameIndex;
        _count = 0;

        _viewportClip = new Vector4(0, 0, viewportSize.X, viewportSize.Y);
        _viewProjection = Matrix4x4.CreateOrthographicOffCenter(0, viewportSize.X, viewportSize.Y, 0, -4096, 4096);
    }

    public void DrawText(ReadOnlySpan<char> text, Vector2 baseline, float fontSize, Vector4 color, Matrix4x4? world = null, Vector4? clipRect = null)
    {
        if (!float.IsFinite(fontSize) || fontSize <= 0 || text.IsEmpty) return;

        Matrix4x4 transform = world ?? Matrix4x4.Identity;
        Vector4 clip = clipRect ?? _viewportClip;

        if (clip.X >= clip.Z || clip.Y >= clip.W) return;

        float penX = baseline.X;
        float padding = 1.5f / fontSize;

        for (int i = 0; i < text.Length; i++)
        {
            char character = text[i];

            if (i > 0)
                penX += _font.GetKerning(text[i - 1], character) * fontSize;

            SlugGlyph glyph = _font.GetGlyph(character);

            if (glyph.HasShape)
            {
                if (_count >= MaxInstances)
                    throw new InvalidOperationException("Slug instance capacity exceeded.");

                Vector2 min = new(glyph.Bounds.X - padding, glyph.Bounds.Y - padding);
                Vector2 max = new(glyph.Bounds.Z + padding, glyph.Bounds.W + padding);

                Vector2 position = new Vector2(penX, baseline.Y) + min * fontSize;
                Vector2 size = (max - min) * fontSize;

                _instances[_count++] = new GlyphInstance
                {
                    Rect = new Vector4(position.X, position.Y, size.X, size.Y),
                    EmRect = new Vector4(min.X, min.Y, max.X, max.Y),
                    Color = color,
                    BandX = glyph.BandX,
                    BandY = glyph.BandY,
                    BandMaxX = 0,
                    BandMaxY = 0,
                    World = transform,
                    ClipRect = clip
                };
            }

            penX += glyph.Advance * fontSize;
        }
    }


    public void DrawTextInRect(ReadOnlySpan<char> text, Vector2 position, Vector2 size, float fontSize, Vector4 color, UIHorizontalAlignment horizontal = UIHorizontalAlignment.Left, UIVerticalAlignment vertical = UIVerticalAlignment.Center, Matrix4x4? world = null, Vector4? clipRect = null)
    {
        if (text.IsEmpty || !float.IsFinite(fontSize) || fontSize <= 0 || size.X <= 0 || size.Y <= 0) return;

        float width = _font.MeasureWidth(text, fontSize);
        float height = (_font.Ascent - _font.Descent) * fontSize;

        float x = horizontal switch
        {
            UIHorizontalAlignment.Center => (size.X - width) * 0.5f,
            UIHorizontalAlignment.Right => size.X - width,
            _ => 0
        };

        float y = vertical switch
        {
            UIVerticalAlignment.Center => (size.Y - height) * 0.5f,
            UIVerticalAlignment.Bottom => size.Y - height,
            _ => 0
        };

        Vector2 baseline = position + new Vector2(x, y + _font.Ascent * fontSize);

        DrawText(text, baseline, fontSize, color, world, clipRect);
    }

    public void DrawCenteredText(ReadOnlySpan<char> text, Vector2 position, Vector2 size, float fontSize, Vector4 color, Matrix4x4? world = null)
    {
        DrawTextInRect(text, position, size, fontSize, color, UIHorizontalAlignment.Center, UIVerticalAlignment.Center, world);
    }

    public void End(CommandBuffer commands)
    {
        if (_count == 0) return;

        ID3D12Resource buffer = _buffers[_frameIndex];

        buffer.SetData<GlyphInstance>(_instances.AsSpan(0, _count));

        commands.SetResourceHeap(_heap);

        commands.Handle.SetGraphicsRootSignature(_rootSignature);
        commands.Handle.SetPipelineState(_pipeline);

        commands.Handle.SetGraphicsRoot32BitConstants(0, _viewProjection, 0);
        commands.Handle.SetGraphicsRootShaderResourceView(1, buffer.GPUVirtualAddress);
        commands.Handle.SetGraphicsRootDescriptorTable(2, _heap.GetGpuHandle(CurveDescriptorIndex));

        commands.Handle.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        commands.Handle.DrawInstanced(6, (uint)_count, 0, 0);
    }

    private static ID3D12Resource CreateTexture(ID3D12Device device, CommandQueue queue, Fence fence, Format format, ushort[] data, int height, int bytesPerTexel)
    {
        const uint width = SlugFont.TextureWidth;

        uint rowPitch = width * (uint)bytesPerTexel;

        ulong size = (ulong)rowPitch * (uint)height;

        ResourceDescription description = ResourceDescription.Texture2D(format, width, (uint)height, mipLevels: 1);

        ID3D12Resource texture = device.CreateCommittedResource(HeapType.Default, description, ResourceStates.CopyDest);

        using ID3D12Resource upload = device.CreateCommittedResource(HeapType.Upload, ResourceDescription.Buffer(size), ResourceStates.GenericRead);

        upload.SetData<ushort>(data);

        PlacedSubresourceFootPrint footprint = new()
        {
            Offset = 0,
            Footprint = new SubresourceFootPrint(format, width, (uint)height, 1, rowPitch)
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

    public void Dispose()
    {
        foreach (var buffer in _buffers)
            buffer.Dispose();

        _pipeline.Dispose();
        _rootSignature.Dispose();

        _curveTexture.Dispose();
        _bandTexture.Dispose();
    }
}