using RayQueryLab.Platform;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Vortice;
using Vortice.Direct3D;
using Vortice.Direct3D12;
using Vortice.Direct3D12.Debug;
using Vortice.Dxc;
using Vortice.DXGI;
using Vortice.Mathematics;
using static Vortice.Direct3D12.D3D12;
using static Vortice.DXGI.DXGI;


namespace RayQueryLab.Graphics;




[StructLayout(LayoutKind.Sequential)]
public struct Vertex
{
    public Vector3 Position;
    public Vector3 Color;

    public Vertex(Vector3 position, Vector3 color)
    {
        Position = position;
        Color = color;
    }
}

public sealed class GraphicsDevice : IDisposable
{
    public IDXGIFactory4 Factory { get; }
    public ID3D12Device Device { get; }
    public AdapterDescription1 AdapterDescription { get; }

    public GraphicsDevice(uint adapterIndex = 0)
    {
        EnableDebugLayer();

        Factory = CreateDXGIFactory1<IDXGIFactory4>();

        try
        {
            EnumerateAdapters();

            Factory.EnumAdapters1(adapterIndex, out IDXGIAdapter1? adapter).CheckError();

            using IDXGIAdapter1 selectedAdapter = adapter!;

            AdapterDescription = selectedAdapter.Description1;

            if ((AdapterDescription.Flags & AdapterFlags.Software) != 0)
                throw new InvalidOperationException("Software adapter is not supported.");

            Device = D3D12CreateDevice<ID3D12Device>(selectedAdapter, FeatureLevel.Level_12_2);

            Console.WriteLine($"\nSelected GPU: {AdapterDescription.Description}");
            Console.WriteLine("Direct3D 12 device created successfully.");
        }
        catch
        {
            Factory.Dispose();
            throw;
        }
    }

    private void EnumerateAdapters()
    {
        Console.WriteLine("Available adapters:\n");

        for (uint i = 0; Factory.EnumAdapters1(i, out IDXGIAdapter1? adapter).Success; i++)
        {
            using IDXGIAdapter1 current = adapter!;

            AdapterDescription1 description = current.Description1;
            double memory = (double)description.DedicatedVideoMemory / (1024.0 * 1024.0 * 1024.0);

            Console.WriteLine($"[{i}] {description.Description} - {memory:F2} GiB");
        }
    }

    private static void EnableDebugLayer()
    {
#if DEBUG
        if (D3D12GetDebugInterface(out ID3D12Debug? debug).Success)
        {
            using ID3D12Debug controller = debug!;
            controller.EnableDebugLayer();

            Console.WriteLine("D3D12 Debug Layer enabled.");
        }
#endif
    }


    public void PrintFeatures()
    {
        Console.WriteLine("\nGPU Features:");

        Console.WriteLine($"Resource Binding: {Device.Options.ResourceBindingTier}");
        Console.WriteLine($"Wave Operations: {Device.Options1.WaveOps}");
        Console.WriteLine($"Barycentrics: {Device.Options3.BarycentricsSupported}");
        Console.WriteLine($"Native FP16: {Device.Options4.Native16BitShaderOpsSupported}");
        Console.WriteLine($"Raytracing: {Device.Options5.RaytracingTier}");
        Console.WriteLine($"VRS: {Device.Options6.VariableShadingRateTier}");
        Console.WriteLine($"Mesh Shaders: {Device.Options7.MeshShaderTier}");
        Console.WriteLine($"Sampler Feedback: {Device.Options7.SamplerFeedbackTier}");
        Console.WriteLine($"Enhanced Barriers: {Device.Options12.EnhancedBarriersSupported}");
    }

    public void Dispose()
    {
        Device.Dispose();
        Factory.Dispose();
    }
}

public sealed class CommandQueue : IDisposable
{
    public ID3D12CommandQueue Handle { get; }
    public CommandListType Type { get; }

    public CommandQueue(ID3D12Device device, CommandListType type = CommandListType.Direct)
    {
        Type = type;

        CommandQueueDescription description = new()
        {
            Type = type,
            Priority = 0,
            Flags = CommandQueueFlags.None,
            NodeMask = 0
        };

        Handle = device.CreateCommandQueue(description);
        Console.WriteLine($"Command Queue created: {Type}");
    }

    public void Execute(CommandBuffer commands)
    {
        if (commands.Type != Type)
            throw new InvalidOperationException("Incompatible command list type.");

        Handle.ExecuteCommandList(commands.Handle);
    }


    public void Dispose()
    {
        Handle.Dispose();
    }
}

public sealed class CommandBuffer : IDisposable
{
    public ID3D12CommandAllocator Allocator { get; }
    public ID3D12GraphicsCommandList7 Handle { get; }
    public CommandListType Type { get; }

    public CommandBuffer(ID3D12Device device, CommandListType type = CommandListType.Direct)
    {
        Type = type;

        Allocator = device.CreateCommandAllocator(type);
        Handle = device.CreateCommandList<ID3D12GraphicsCommandList7>(type, Allocator);

        Handle.Close();

        Console.WriteLine($"Command Buffer created: {Type}");
    }

    public void Begin()
    {
        Allocator.Reset();
        Handle.Reset(Allocator, null);
    }


    public void BeginRenderTarget(ID3D12Resource resource)
    {
        TextureBarrier barrier = new()
        {
            SyncBefore = BarrierSync.None,
            SyncAfter = BarrierSync.RenderTarget,
            AccessBefore = BarrierAccess.NoAccess,
            AccessAfter = BarrierAccess.RenderTarget,
            LayoutBefore = BarrierLayout.Present,
            LayoutAfter = BarrierLayout.RenderTarget,
            Resource = resource,
            Subresources = default
        };

        Handle.Barrier(new BarrierGroup(new[] { barrier }));
    }

    public void EndRenderTarget(ID3D12Resource resource)
    {
        TextureBarrier barrier = new()
        {
            SyncBefore = BarrierSync.RenderTarget,
            SyncAfter = BarrierSync.None,
            AccessBefore = BarrierAccess.RenderTarget,
            AccessAfter = BarrierAccess.NoAccess,
            LayoutBefore = BarrierLayout.RenderTarget,
            LayoutAfter = BarrierLayout.Present,
            Resource = resource,
            Subresources = default
        };

        Handle.Barrier(new BarrierGroup(new[] { barrier }));
    }
    public void SetPipeline(PipelineState pipeline, RootSignature rootSignature)
    {
        Handle.SetPipelineState(pipeline.Handle);
        Handle.SetGraphicsRootSignature(rootSignature.Handle);
    }

    public void SetRenderTarget(CpuDescriptorHandle rtv)
    {
        Handle.OMSetRenderTargets(rtv);
    }

    public void SetViewport(int width, int height)
    {
        Handle.RSSetViewport(0, 0, width, height);
        Handle.RSSetScissorRect(width, height);
    }

    public void Draw(uint vertexCount, uint instanceCount = 1)
    {
        Handle.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        Handle.DrawInstanced(vertexCount, instanceCount, 0, 0);
    }
    public void ClearRenderTarget(CpuDescriptorHandle rtv, Color4 color)
    {
        Handle.ClearRenderTargetView(rtv, color);
    }

    public void SetRenderSettings(uint mode, float wireWidth, uint shadowMapIndex, uint tlasIndex)
    {
        Handle.SetGraphicsRoot32BitConstant(0, mode, 0);
        Handle.SetGraphicsRoot32BitConstant(0, wireWidth, 1);
        Handle.SetGraphicsRoot32BitConstant(0, shadowMapIndex, 2);
        Handle.SetGraphicsRoot32BitConstant(0, tlasIndex, 3);
    }


    public void SetLightViewProjection(Matrix4x4 lightViewProjection)
    {
        Handle.SetGraphicsRoot32BitConstants(4, ref lightViewProjection, 0);
    }

    public void SetResourceHeap(DescriptorHeap heap)
    {
        Handle.SetDescriptorHeaps(heap.Handle);
    }

    public void SetGeometry(uint descriptorIndex)
    {
        Handle.SetGraphicsRoot32BitConstant(1, descriptorIndex, 0);
    }

    public void SetRenderTarget(CpuDescriptorHandle rtv, CpuDescriptorHandle? dsv = null)
    {
        Handle.OMSetRenderTargets(rtv, dsv);
    }

    public void ClearDepth(CpuDescriptorHandle dsv)
    {
        Handle.ClearDepthStencilView(dsv, ClearFlags.Depth, 1.0f, 0);
    }

    public void SetTransform(Matrix4x4 world)
    {
        Handle.SetGraphicsRoot32BitConstants(3, ref world, 0);
    }

    public void SetIndexBuffer(StructuredBuffer<uint> indices)
    {
        Handle.IASetIndexBuffer(indices.Handle.GPUVirtualAddress, checked((uint)indices.SizeInBytes), Format.R32_UInt);
    }

    public void DrawIndexed(uint indexCount, uint startIndex = 0)
    {
        Handle.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        Handle.DrawIndexedInstanced(indexCount, 1, startIndex, 0, 0);
    }

    public void SetViewProjection(Matrix4x4 viewProjection)
    {
        Handle.SetGraphicsRoot32BitConstants(2, ref viewProjection, 0);
    }


    public void SetCameraPosition(Vector3 position)
    {
        Vector4 camera = new(position, 1.0f);
        Handle.SetGraphicsRoot32BitConstants(5, ref camera, 0);
    }

    public void End()
    {
        Handle.Close();
    }

    public void Dispose()
    {
        Handle.Dispose();
        Allocator.Dispose();
    }
}

public sealed class Fence : IDisposable
{
    private readonly CommandQueue _queue;
    private readonly AutoResetEvent _event;
    private ulong _value;

    public ID3D12Fence Handle { get; }
    public ulong CurrentValue => _value;
    public ulong CompletedValue => Handle.CompletedValue;

    public Fence(ID3D12Device device, CommandQueue queue)
    {
        _queue = queue;
        Handle = device.CreateFence(0, FenceFlags.None);
        _event = new AutoResetEvent(false);

        Console.WriteLine("Fence created.");
    }

    public ulong Signal()
    {
        ulong value = _value + 1;
        _queue.Handle.Signal(Handle, value).CheckError();
        _value = value;

        return value;
    }

    public void Wait(ulong value)
    {
        if (CompletedValue == ulong.MaxValue)
            throw new InvalidOperationException("GPU device removed.");

        if (CompletedValue >= value) return;

        Handle.SetEventOnCompletion(value, _event).CheckError();
        _event.WaitOne();

        if (CompletedValue == ulong.MaxValue)
            throw new InvalidOperationException("GPU device removed.");
    }

    public void Flush()
    {
        Wait(Signal());
    }

    public void Dispose()
    {
        _event.Dispose();
        Handle.Dispose();
    }
}

public sealed class DescriptorHeap : IDisposable
{
    private readonly CpuDescriptorHandle _cpuStart;
    private readonly GpuDescriptorHandle _gpuStart;

    public ID3D12DescriptorHeap Handle { get; }
    public DescriptorHeapType Type { get; }
    public int Capacity { get; }
    public uint IncrementSize { get; }
    public bool ShaderVisible { get; }

    public DescriptorHeap(ID3D12Device device, DescriptorHeapType type, int capacity, bool shaderVisible = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);

        if (shaderVisible && (type == DescriptorHeapType.RenderTargetView || type == DescriptorHeapType.DepthStencilView))
            throw new ArgumentException("This descriptor heap cannot be shader visible.");

        Type = type;
        Capacity = capacity;
        ShaderVisible = shaderVisible;

        DescriptorHeapFlags flags = shaderVisible ? DescriptorHeapFlags.ShaderVisible : DescriptorHeapFlags.None;

        Handle = device.CreateDescriptorHeap(new DescriptorHeapDescription(type, (uint)capacity, flags));

        IncrementSize = device.GetDescriptorHandleIncrementSize(type);
        _cpuStart = Handle.GetCPUDescriptorHandleForHeapStart();
        _gpuStart = shaderVisible ? Handle.GetGPUDescriptorHandleForHeapStart() : default;

        Console.WriteLine($"Descriptor Heap created: {Type} | Capacity: {Capacity} | Increment: {IncrementSize} bytes");
    }

    public CpuDescriptorHandle GetCpuHandle(int index)
    {
        ValidateIndex(index);

        return new CpuDescriptorHandle(_cpuStart, index, IncrementSize);
    }

    public GpuDescriptorHandle GetGpuHandle(int index)
    {
        if (!ShaderVisible)
            throw new InvalidOperationException("Descriptor heap is not shader visible.");

        ValidateIndex(index);

        return new GpuDescriptorHandle(_gpuStart, index, IncrementSize);
    }

    private void ValidateIndex(int index)
    {
        if ((uint)index >= (uint)Capacity)
            throw new ArgumentOutOfRangeException(nameof(index));
    }

    public void Dispose()
    {
        Handle.Dispose();
    }
}

public sealed class SwapChain : IDisposable
{
    public const int BufferCount = 3;

    private readonly ID3D12Resource[] _backBuffers = new ID3D12Resource[BufferCount];
    private readonly DescriptorHeap _rtvHeap;

    public IDXGISwapChain3 Handle { get; }
    public Format Format { get; } = Format.R8G8B8A8_UNorm;

    public int Width { get; }
    public int Height { get; }
    public bool TearingSupported { get; }

    public int CurrentIndex => (int)Handle.CurrentBackBufferIndex;
    public ID3D12Resource CurrentBackBuffer => _backBuffers[CurrentIndex];
    public CpuDescriptorHandle CurrentRTV => _rtvHeap.GetCpuHandle(CurrentIndex);

    public SwapChain(GraphicsDevice graphics, CommandQueue queue, GameWindow window, DescriptorHeap rtvHeap)
    {
        if (queue.Type != CommandListType.Direct)
            throw new ArgumentException("Swap Chain requires a Direct Command Queue.");

        if (rtvHeap.Type != DescriptorHeapType.RenderTargetView || rtvHeap.Capacity < BufferCount)
            throw new ArgumentException("Invalid RTV Descriptor Heap.");

        _rtvHeap = rtvHeap;

        Width = window.Width;
        Height = window.Height;

        using IDXGIFactory5? factory5 = graphics.Factory.QueryInterfaceOrNull<IDXGIFactory5>();
        TearingSupported = factory5 != null && (bool)factory5.PresentAllowTearing;

        SwapChainDescription1 description = new()
        {
            Width = (uint)Width,
            Height = (uint)Height,
            Format = Format,
            BufferCount = BufferCount,
            BufferUsage = Usage.RenderTargetOutput,
            SampleDescription = new SampleDescription(1, 0),
            Scaling = Scaling.Stretch,
            SwapEffect = SwapEffect.FlipDiscard,
            AlphaMode = AlphaMode.Ignore,
            Flags = TearingSupported ? SwapChainFlags.AllowTearing : SwapChainFlags.None
        };

        using IDXGISwapChain1 swapChain = graphics.Factory.CreateSwapChainForHwnd(queue.Handle, window.Handle, description);

        Handle = swapChain.QueryInterface<IDXGISwapChain3>();

        try
        {
            graphics.Factory.MakeWindowAssociation(window.Handle, WindowAssociationFlags.IgnoreAltEnter);

            for (int i = 0; i < BufferCount; i++)
            {
                _backBuffers[i] = Handle.GetBuffer<ID3D12Resource>((uint)i);
                _backBuffers[i].Name = $"BackBuffer {i}";

                graphics.Device.CreateRenderTargetView(_backBuffers[i], null, _rtvHeap.GetCpuHandle(i));
            }
        }
        catch
        {
            Dispose();
            throw;
        }

        Console.WriteLine($"Swap Chain created: {Width}x{Height}");
        Console.WriteLine($"Back Buffers: {BufferCount}");
        Console.WriteLine($"Tearing Supported: {TearingSupported}");
        Console.WriteLine($"Current Back Buffer: {CurrentIndex}");
    }

    public void Present(bool vsync = false)
    {
        PresentFlags flags = !vsync && TearingSupported ? PresentFlags.AllowTearing : PresentFlags.None;

        Handle.Present(vsync ? 1u : 0u, flags).CheckError();
    }

    public void Dispose()
    {
        foreach (ID3D12Resource resource in _backBuffers)
            resource?.Dispose();

        Handle.Dispose();
    }
}

public sealed class FrameContext : IDisposable
{
    public CommandBuffer Commands { get; }
    public ulong FenceValue { get; set; }

    public FrameContext(ID3D12Device device, CommandListType type = CommandListType.Direct)
    {
        Commands = new CommandBuffer(device, type);
        FenceValue = 0;
    }

    public void Dispose()
    {
        Commands.Dispose();
    }
}

public sealed class RootSignature : IDisposable
{
    public ID3D12RootSignature Handle { get; }

    public RootSignature(ID3D12Device device)
    {
        const RootSignatureFlags DirectlyIndexedResourceHeap = (RootSignatureFlags)0x400;

        RootSignatureDescription1 description = new()
        {
            Flags = DirectlyIndexedResourceHeap | RootSignatureFlags.AllowInputAssemblerInputLayout,
            Parameters =
[
    new RootParameter1(new RootConstants(0, 0, 4), ShaderVisibility.Pixel),
    new RootParameter1(new RootConstants(1, 0, 1), ShaderVisibility.All),
    new RootParameter1(new RootConstants(2, 0, 16), ShaderVisibility.Vertex),
    new RootParameter1(new RootConstants(3, 0, 16), ShaderVisibility.Vertex),
    new RootParameter1(new RootConstants(4, 0, 16), ShaderVisibility.Pixel),
    new RootParameter1(new RootConstants(5, 0, 4), ShaderVisibility.Pixel)
],
            StaticSamplers = []
        };

        Handle = device.CreateRootSignature(description);
        Handle.Name = "Graphics Root Signature";

        Console.WriteLine("Root Signature 1.1 created.");
    }

    public void Dispose()
    {
        Handle.Dispose();
    }
}

public sealed class PipelineState : IDisposable
{
    public ID3D12PipelineState Handle { get; }

    public PipelineState(ID3D12Device device, RootSignature rootSignature, byte[] vertexShader, byte[] pixelShader, Format renderTargetFormat, bool depthOnly = false)
    {


        GraphicsPipelineStateDescription description = new()
        {
            RootSignature = rootSignature.Handle,
            VertexShader = vertexShader,
            PixelShader = depthOnly ? ReadOnlyMemory<byte>.Empty : pixelShader,

            RasterizerState = RasterizerDescription.CullNone,
            BlendState = BlendDescription.Opaque,
            DepthStencilState = DepthStencilDescription.Default,

            PrimitiveTopologyType = PrimitiveTopologyType.Triangle,
            SampleMask = uint.MaxValue,
            SampleDescription = new SampleDescription(1, 0),

            RenderTargetFormats = depthOnly ? [] : [renderTargetFormat],
            DepthStencilFormat = DepthBuffer.DepthFormat,

        };

        Handle = device.CreateGraphicsPipelineState(description);
        Handle.Name = depthOnly ? "Shadow Depth Pipeline" : "Main Graphics Pipeline";

        Console.WriteLine("Graphics Pipeline State created.");
    }

    public void Dispose()
    {
        Handle.Dispose();
    }
}

public static class ShaderCompiler
{
    public static byte[] Compile(string fileName, string entryPoint, string profile)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Shaders", fileName);
        string source = File.ReadAllText(path);

        string[] arguments =
        [
            path,
            "-E", entryPoint,
            "-T", profile,
            "-HV", "2021",
            "-O3"
        ];

        using IDxcResult result = DxcCompiler.Compile(source, arguments);

        if (result.GetStatus().Failure)
            throw new InvalidOperationException(result.GetErrors());

        byte[] bytecode = result.GetObjectBytecodeArray();

        Console.WriteLine($"Shader compiled: {fileName} | {entryPoint} | {profile} | {bytecode.Length} bytes");

        return bytecode;
    }
}

public sealed class StructuredBuffer<T> : IDisposable where T : unmanaged
{
    public ID3D12Resource Handle { get; }
    public uint Count { get; }
    public uint Stride { get; }
    public ulong SizeInBytes { get; }

    public StructuredBuffer(ID3D12Device device, ReadOnlySpan<T> data)
    {
        if (data.IsEmpty)
            throw new ArgumentException("Buffer data cannot be empty.");

        Count = (uint)data.Length;
        Stride = (uint)Unsafe.SizeOf<T>();
        SizeInBytes = (ulong)Count * Stride;

        if (Stride % 4 != 0 || Stride > 2048)
            throw new ArgumentException("Invalid structured buffer stride.");

        Handle = device.CreateCommittedResource(HeapType.Upload, ResourceDescription.Buffer(SizeInBytes), ResourceStates.GenericRead);
        Handle.Name = $"StructuredBuffer<{typeof(T).Name}>";

        Handle.SetData(data);

        Console.WriteLine($"Structured Buffer created: {Count} elements | Stride: {Stride} | Size: {SizeInBytes} bytes");
    }

    public void CreateSRV(ID3D12Device device, CpuDescriptorHandle destination)
    {
        ShaderResourceViewDescription description = new()
        {
            Format = Format.Unknown,
            ViewDimension = Vortice.Direct3D12.ShaderResourceViewDimension.Buffer,
            Shader4ComponentMapping = ShaderComponentMapping.Default,
            Buffer = new()
            {
                FirstElement = 0,
                NumElements = Count,
                StructureByteStride = Stride
            }
        };

        device.CreateShaderResourceView(Handle, description, destination);
    }

    public void Dispose()
    {
        Handle.Dispose();
    }
}

public sealed class DepthBuffer : IDisposable
{
    private readonly DescriptorHeap _heap;

    public const Format DepthFormat = Format.D32_Float;

    public ID3D12Resource Handle { get; }
    public CpuDescriptorHandle View => _heap.GetCpuHandle(0);

    public DepthBuffer(ID3D12Device device, int width, int height)
    {
        _heap = new DescriptorHeap(device, DescriptorHeapType.DepthStencilView, 1);

        ResourceDescription description = ResourceDescription.Texture2D(DepthFormat, (uint)width, (uint)height, mipLevels: 1, flags: ResourceFlags.AllowDepthStencil);

        ClearValue clearValue = new(DepthFormat, 1.0f, 0);

        Handle = device.CreateCommittedResource(HeapType.Default, description, ResourceStates.DepthWrite, clearValue);
        Handle.Name = "Depth Buffer";

        DepthStencilViewDescription viewDescription = new()
        {
            Format = DepthFormat,
            ViewDimension = DepthStencilViewDimension.Texture2D
        };

        device.CreateDepthStencilView(Handle, viewDescription, View);

        Console.WriteLine($"Depth Buffer created: {width}x{height}");
    }

    public void Dispose()
    {
        Handle.Dispose();
        _heap.Dispose();
    }
}

public sealed class ShadowMap : IDisposable
{
    private readonly DescriptorHeap _dsvHeap;
    private bool _isReadable;

    public const uint DescriptorIndex = 1;

    public ID3D12Resource Handle { get; }
    public int Size { get; }
    public CpuDescriptorHandle View => _dsvHeap.GetCpuHandle(0);

    public ShadowMap(ID3D12Device device, DescriptorHeap resourceHeap, int size = 2048)
    {
        Size = size;

        _dsvHeap = new DescriptorHeap(device, DescriptorHeapType.DepthStencilView, 1);

        ResourceDescription description = ResourceDescription.Texture2D(Format.R32_Typeless, (uint)size, (uint)size, mipLevels: 1, flags: ResourceFlags.AllowDepthStencil);

        ClearValue clearValue = new(Format.D32_Float, 1.0f, 0);

        Handle = device.CreateCommittedResource(HeapType.Default, description, ResourceStates.Common, clearValue);
        Handle.Name = "Directional Shadow Map";

        DepthStencilViewDescription dsv = new()
        {
            Format = Format.D32_Float,
            ViewDimension = DepthStencilViewDimension.Texture2D
        };

        device.CreateDepthStencilView(Handle, dsv, View);

        ShaderResourceViewDescription srv = new()
        {
            Format = Format.R32_Float,
            ViewDimension = Vortice.Direct3D12.ShaderResourceViewDimension.Texture2D,
            Shader4ComponentMapping = ShaderComponentMapping.Default,
            Texture2D = new()
            {
                MipLevels = 1
            }
        };

        device.CreateShaderResourceView(Handle, srv, resourceHeap.GetCpuHandle((int)DescriptorIndex));

        Console.WriteLine($"Shadow Map created: {Size}x{Size}");
    }

    public void BeginWrite(CommandBuffer commands)
    {
        TextureBarrier barrier = new()
        {
            SyncBefore = _isReadable ? BarrierSync.PixelShading : BarrierSync.None,
            SyncAfter = BarrierSync.DepthStencil,
            AccessBefore = _isReadable ? BarrierAccess.ShaderResource : BarrierAccess.NoAccess,
            AccessAfter = BarrierAccess.DepthStencilWrite,
            LayoutBefore = _isReadable ? BarrierLayout.ShaderResource : BarrierLayout.Common,
            LayoutAfter = BarrierLayout.DepthStencilWrite,
            Resource = Handle,
            Subresources = default
        };

        commands.Handle.Barrier(new BarrierGroup(new[] { barrier }));

        _isReadable = false;
    }

    public void EndWrite(CommandBuffer commands)
    {
        TextureBarrier barrier = new()
        {
            SyncBefore = BarrierSync.DepthStencil,
            SyncAfter = BarrierSync.PixelShading,
            AccessBefore = BarrierAccess.DepthStencilWrite,
            AccessAfter = BarrierAccess.ShaderResource,
            LayoutBefore = BarrierLayout.DepthStencilWrite,
            LayoutAfter = BarrierLayout.ShaderResource,
            Resource = Handle,
            Subresources = default
        };

        commands.Handle.Barrier(new BarrierGroup(new[] { barrier }));

        _isReadable = true;
    }

    public void Dispose()
    {
        Handle.Dispose();
        _dsvHeap.Dispose();
    }
}

public sealed class GpuProfiler : IDisposable
{
    private const int QueriesPerFrame = 4;
    private const int BytesPerFrame = QueriesPerFrame * sizeof(ulong);

    private readonly ID3D12QueryHeap _queryHeap;
    private readonly ID3D12Resource _readback;
    private readonly ulong _frequency;

    private readonly bool[] _pending;
    private readonly uint[] _modes;

    private readonly Stopwatch _reportTimer = Stopwatch.StartNew();

    private uint _reportMode = uint.MaxValue;
    private int _samples;
    private int _cpuSamples;

    private double _prepassSum;
    private double _mainSum;
    private double _uiSum;
    private double _totalSum;
    private double _frameSum;

    public double FPS { get; private set; }
    public double FrameMs { get; private set; }
    public double GpuMs { get; private set; }
    public double PrepassMs { get; private set; }
    public double MainMs { get; private set; }
    public double UIMs { get; private set; }

    public GpuProfiler(ID3D12Device device, CommandQueue queue, int frameCount)
    {
        queue.Handle.GetTimestampFrequency(out ulong frequency).CheckError();

        _frequency = frequency;
        _pending = new bool[frameCount];
        _modes = new uint[frameCount];

        _queryHeap = device.CreateQueryHeap<ID3D12QueryHeap>(new QueryHeapDescription(QueryHeapType.Timestamp, (uint)(frameCount * QueriesPerFrame)));
        _readback = device.CreateCommittedResource(HeapType.Readback, ResourceDescription.Buffer((ulong)(frameCount * BytesPerFrame)), ResourceStates.CopyDest);

        _queryHeap.Name = "GPU Timestamp Heap";
        _readback.Name = "GPU Timestamp Readback";
    }

    public void UpdateFrameTime(double deltaTime)
    {
        if (deltaTime <= 0 || !double.IsFinite(deltaTime)) return;

        _frameSum += deltaTime * 1000.0;
        _cpuSamples++;
    }

    public void Timestamp(CommandBuffer commands, int frameIndex, int timestampIndex)
    {
        uint index = (uint)(frameIndex * QueriesPerFrame + timestampIndex);

        commands.Handle.EndQuery(_queryHeap, QueryType.Timestamp, index);
    }

    public void Resolve(CommandBuffer commands, int frameIndex, uint renderMode)
    {
        uint firstQuery = (uint)(frameIndex * QueriesPerFrame);
        ulong offset = (ulong)(frameIndex * BytesPerFrame);

        commands.Handle.ResolveQueryData(_queryHeap, QueryType.Timestamp, firstQuery, QueriesPerFrame, _readback, offset);

        _pending[frameIndex] = true;
        _modes[frameIndex] = renderMode;
    }

    public void ReadCompletedFrame(int frameIndex, uint activeMode)
    {
        if (_reportMode != activeMode)
        {
            _reportMode = activeMode;

            PrepassMs = 0;
            MainMs = 0;
            UIMs = 0;
            GpuMs = 0;

            ResetAverage();
        }

        if (!_pending[frameIndex]) return;

        _pending[frameIndex] = false;

        if (_modes[frameIndex] != activeMode) return;

        Span<ulong> timestamps = stackalloc ulong[QueriesPerFrame];

        _readback.GetData<ulong>(timestamps, frameIndex * BytesPerFrame);

        _prepassSum += ToMilliseconds(timestamps[0], timestamps[1]);
        _mainSum += ToMilliseconds(timestamps[1], timestamps[2]);
        _uiSum += ToMilliseconds(timestamps[2], timestamps[3]);
        _totalSum += ToMilliseconds(timestamps[0], timestamps[3]);

        _samples++;

        if (_reportTimer.ElapsedMilliseconds < 500) return;

        PrepassMs = _prepassSum / _samples;
        MainMs = _mainSum / _samples;
        UIMs = _uiSum / _samples;
        GpuMs = _totalSum / _samples;

        if (_cpuSamples > 0)
        {
            FrameMs = _frameSum / _cpuSamples;
            FPS = 1000.0 / FrameMs;
        }

        ResetAverage();
    }

    private double ToMilliseconds(ulong begin, ulong end)
    {
        return (end - begin) * 1000.0 / _frequency;
    }

    private void ResetAverage()
    {
        _samples = 0;
        _cpuSamples = 0;

        _prepassSum = 0;
        _mainSum = 0;
        _uiSum = 0;
        _totalSum = 0;
        _frameSum = 0;

        _reportTimer.Restart();
    }

    public void Dispose()
    {
        _readback.Dispose();
        _queryHeap.Dispose();
    }
}

public sealed class BottomLevelAS : IDisposable
{
    private readonly ID3D12Resource _scratch;
    private readonly BuildRaytracingAccelerationStructureInputs _inputs;

    public ID3D12Resource Handle { get; }
    public ulong GPUAddress => Handle.GPUVirtualAddress;

    public ulong ResultSize => Handle.Description.Width;
    public ulong ScratchSize => _scratch.Description.Width;
    public uint TriangleCount { get; }


    public BottomLevelAS(ID3D12Device5 device, StructuredBuffer<Vertex> vertices, StructuredBuffer<uint> indices, uint vertexCount, uint indexCount, uint startIndex)
    {
        RaytracingGeometryTrianglesDescription triangles = new()
        {
            VertexBuffer = new GpuVirtualAddressAndStride(vertices.Handle.GPUVirtualAddress, vertices.Stride),
            VertexFormat = Format.R32G32B32_Float,
            VertexCount = vertexCount,
            IndexBuffer = indices.Handle.GPUVirtualAddress + (ulong)startIndex * sizeof(uint),
            IndexFormat = Format.R32_UInt,
            IndexCount = indexCount
        };

        TriangleCount = indexCount / 3;

        RaytracingGeometryDescription geometry = new(triangles, RaytracingGeometryFlags.Opaque);

        _inputs = new BuildRaytracingAccelerationStructureInputs
        {
            Type = RaytracingAccelerationStructureType.BottomLevel,
            Flags = RaytracingAccelerationStructureBuildFlags.None,
            Layout = ElementsLayout.Array,
            DescriptorsCount = 1,
            GeometryDescriptions = [geometry]
        };

        var info = device.GetRaytracingAccelerationStructurePrebuildInfo(_inputs);

        if (info.ResultDataMaxSizeInBytes == 0)
            throw new InvalidOperationException("Invalid BLAS size.");

        _scratch = device.CreateCommittedResource(HeapType.Default, ResourceDescription.Buffer(info.ScratchDataSizeInBytes, ResourceFlags.AllowUnorderedAccess), ResourceStates.UnorderedAccess);

        Handle = device.CreateCommittedResource(HeapType.Default, ResourceDescription.Buffer(info.ResultDataMaxSizeInBytes, ResourceFlags.AllowUnorderedAccess), ResourceStates.RaytracingAccelerationStructure);

        Handle.Name = "Bottom Level AS";
        _scratch.Name = "BLAS Scratch";

        Console.WriteLine($"BLAS created | Triangles: {indexCount / 3} | Result: {info.ResultDataMaxSizeInBytes} bytes | Scratch: {info.ScratchDataSizeInBytes} bytes");
    }

    public void Build(CommandBuffer commands)
    {
        BuildRaytracingAccelerationStructureDescription description = new()
        {
            Inputs = _inputs,
            DestinationAccelerationStructureData = GPUAddress,
            ScratchAccelerationStructureData = _scratch.GPUVirtualAddress
        };

        commands.Handle.BuildRaytracingAccelerationStructure(description);
        commands.Handle.ResourceBarrierUnorderedAccessView(Handle);
    }

    public void Dispose()
    {
        _scratch.Dispose();
        Handle.Dispose();
    }
}

public sealed class TopLevelAS : IDisposable
{
    private readonly ID3D12Resource _scratch;
    private readonly ID3D12Resource _instances;
    private readonly BuildRaytracingAccelerationStructureInputs _inputs;

    private bool _isBuilt;

    public ID3D12Resource Handle { get; }
    public uint DescriptorIndex { get; }
    private readonly RaytracingInstanceDescription[] _instanceData;

    public int InstanceCount { get; }


    public ulong ResultSize => Handle.Description.Width;
    public ulong ScratchSize => _scratch.Description.Width;
    public ulong InstanceBufferSize => _instances.Description.Width;

    public TopLevelAS(ID3D12Device5 device, DescriptorHeap resourceHeap, uint descriptorIndex, int instanceCount)
    {

        InstanceCount = instanceCount;
        _instanceData = new RaytracingInstanceDescription[instanceCount];

        DescriptorIndex = descriptorIndex;

        ulong instanceBufferSize = (ulong)(Unsafe.SizeOf<RaytracingInstanceDescription>() * InstanceCount);

        _instances = device.CreateCommittedResource(HeapType.Upload, ResourceDescription.Buffer(instanceBufferSize), ResourceStates.GenericRead);

        _inputs = new BuildRaytracingAccelerationStructureInputs
        {
            Type = RaytracingAccelerationStructureType.TopLevel,
            Flags = RaytracingAccelerationStructureBuildFlags.AllowUpdate,
            Layout = ElementsLayout.Array,
            DescriptorsCount = (uint)InstanceCount,
            InstanceDescriptions = _instances.GPUVirtualAddress
        };

        var info = device.GetRaytracingAccelerationStructurePrebuildInfo(_inputs);

        if (info.ResultDataMaxSizeInBytes == 0)
            throw new InvalidOperationException("Invalid TLAS size.");

        //_scratch = device.CreateCommittedResource(HeapType.Default, ResourceDescription.Buffer(info.ScratchDataSizeInBytes, ResourceFlags.AllowUnorderedAccess), ResourceStates.UnorderedAccess);

        // Use the maximum of scratch and update scratch sizes to ensure enough space for both build and update operations
        ulong scratchSize = Math.Max(info.ScratchDataSizeInBytes, info.UpdateScratchDataSizeInBytes);
        _scratch = device.CreateCommittedResource(HeapType.Default, ResourceDescription.Buffer(scratchSize, ResourceFlags.AllowUnorderedAccess), ResourceStates.UnorderedAccess);


        Handle = device.CreateCommittedResource(HeapType.Default, ResourceDescription.Buffer(info.ResultDataMaxSizeInBytes, ResourceFlags.AllowUnorderedAccess), ResourceStates.RaytracingAccelerationStructure);

        Handle.Name = $"Top Level AS {descriptorIndex}";

        ShaderResourceViewDescription srv = new()
        {
            Format = Format.Unknown,
            ViewDimension = Vortice.Direct3D12.ShaderResourceViewDimension.RaytracingAccelerationStructure,
            Shader4ComponentMapping = ShaderComponentMapping.Default,
            RaytracingAccelerationStructure = new()
            {
                Location = Handle.GPUVirtualAddress
            }
        };

        device.CreateShaderResourceView(null, srv, resourceHeap.GetCpuHandle((int)descriptorIndex));

        Console.WriteLine($"TLAS created | Instances: {InstanceCount} | Result: {info.ResultDataMaxSizeInBytes} bytes");
    }

    private static RaytracingInstanceDescription CreateInstance(BottomLevelAS blas, Matrix4x4 world, uint instanceId)
    {
        return new RaytracingInstanceDescription
        {
            Transform = new Matrix3x4(
                world.M11, world.M21, world.M31, world.M41,
                world.M12, world.M22, world.M32, world.M42,
                world.M13, world.M23, world.M33, world.M43),

            InstanceID = (UInt24)instanceId,
            InstanceMask = 0xFF,
            Flags = RaytracingInstanceFlags.None,
            AccelerationStructure = blas.GPUAddress
        };
    }

    public void Build(CommandBuffer commands, BottomLevelAS cube, BottomLevelAS ground, ReadOnlySpan<Matrix4x4> worlds, Matrix4x4 groundWorld)
    {
        if (worlds.Length + 1 != InstanceCount)
            throw new ArgumentException("Invalid instance count.");

        for (int i = 0; i < worlds.Length; i++)
            _instanceData[i] = CreateInstance(cube, worlds[i], 0);

        _instanceData[worlds.Length] = CreateInstance(ground, groundWorld, 1);

        _instances.SetData<RaytracingInstanceDescription>(_instanceData);

        BuildRaytracingAccelerationStructureInputs inputs = _inputs;

        if (_isBuilt)
            inputs.Flags |= RaytracingAccelerationStructureBuildFlags.PerformUpdate;

        BuildRaytracingAccelerationStructureDescription description = new()
        {
            Inputs = inputs,
            SourceAccelerationStructureData = _isBuilt ? Handle.GPUVirtualAddress : 0UL,
            DestinationAccelerationStructureData = Handle.GPUVirtualAddress,
            ScratchAccelerationStructureData = _scratch.GPUVirtualAddress
        };

        commands.Handle.BuildRaytracingAccelerationStructure(description);
        commands.Handle.ResourceBarrierUnorderedAccessView(Handle);

        _isBuilt = true;
    }
    public void Dispose()
    {
        _instances.Dispose();
        _scratch.Dispose();
        Handle.Dispose();
    }
}