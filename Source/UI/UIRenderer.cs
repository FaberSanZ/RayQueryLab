using System.Numerics;
using System.Runtime.InteropServices;
using RayQueryLab.Graphics;
using Vortice.Direct3D;
using Vortice.Direct3D12;
using Vortice.DXGI;
using RayQueryLab.UI.Fonts;

namespace RayQueryLab.UI;

[StructLayout(LayoutKind.Sequential)]
public struct UIInstance
{
    public Vector2 Position;
    public Vector2 Size;
    public Vector4 Color;
    public Vector4 BorderColor;
    public Vector4 CornerRadius;
    public float BorderThickness;
    public Vector4 GradientColor;
    public Vector2 GradientDirection;
    public UIGradientType GradientType;
    public Vector4 ShadowColor;
    public Vector2 ShadowOffset;
    public float ShadowBlur;
    public float ShadowSpread;
    public Vector4 ClipRect;

    public Vector4 InnerShadowColor;
    public Vector2 InnerShadowOffset;
    public float InnerShadowBlur;
    public float InnerShadowSpread;

    public Matrix4x4 World;
}

public enum UIGradientType : uint
{
    Linear = 0,
    Radial = 1,
    Angular = 2
}

public readonly record struct UIShadow(Vector4 Color, Vector2 Offset, float Blur, float Spread = 0);


public enum UIHorizontalAlignment
{
    Left,
    Center,
    Right
}

public enum UIVerticalAlignment
{
    Top,
    Center,
    Bottom
}

public sealed class UIRenderer : IDisposable
{
    private const int MaxInstances = 8192;
    private const int MaxClipDepth = 64;
    private const int MaxTransformDepth = 64;

    private readonly ID3D12RootSignature _rootSignature;
    private readonly ID3D12PipelineState _pipeline;
    private readonly ID3D12Resource[] _buffers;
    private readonly UIInstance[] _instances = new UIInstance[MaxInstances];

    private int _count;
    private int _frameIndex;
    private Vector4 _viewport;
    private Vector4 _clipRect;

    private Matrix4x4 _viewProjection;
    private Matrix4x4 _world = Matrix4x4.Identity;
    private readonly Matrix4x4[] _transformStack = new Matrix4x4[MaxTransformDepth];
    private int _transformDepth;

    private readonly Vector4[] _clipStack = new Vector4[MaxClipDepth];
    private int _clipDepth;
    private SlugTextRenderer? _textRenderer;

    public int InstanceCount => _count;

    public UIRenderer(ID3D12Device device, Format format, int frameCount = 3)
    {
        RootSignatureDescription1 rootDescription = new()
        {
            Flags = RootSignatureFlags.None,
            Parameters =
            [
                new RootParameter1(new RootConstants(0, 0, 4 * 4), ShaderVisibility.Vertex),
                new RootParameter1(RootParameterType.ShaderResourceView, new RootDescriptor1(0, 0, RootDescriptorFlags.DataVolatile), ShaderVisibility.Vertex)
            ],
            StaticSamplers = []
        };

        _rootSignature = device.CreateRootSignature(rootDescription);
        _rootSignature.Name = "UI Root Signature";

        var depthStencil = DepthStencilDescription.Default;
        depthStencil.DepthEnable = false;
        depthStencil.DepthWriteMask = DepthWriteMask.Zero;
        depthStencil.StencilEnable = false;

        GraphicsPipelineStateDescription description = new()
        {
            RootSignature = _rootSignature,
            VertexShader = ShaderCompiler.Compile("UI.hlsl", "VSMain", "vs_6_6"),
            PixelShader = ShaderCompiler.Compile("UI.hlsl", "PSMain", "ps_6_6"),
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
        _pipeline.Name = "UI Pipeline";

        ulong bufferSize = (ulong)(MaxInstances * Marshal.SizeOf<UIInstance>());
        _buffers = new ID3D12Resource[frameCount];

        for (int i = 0; i < frameCount; i++)
        {
            _buffers[i] = device.CreateCommittedResource(HeapType.Upload, ResourceDescription.Buffer(bufferSize), ResourceStates.GenericRead);
            _buffers[i].Name = $"UI Instance Buffer [{i}]";
        }
    }

    public void Begin(int frameIndex, Vector2 viewportSize, SlugTextRenderer? textRenderer = null)
    {
        _frameIndex = frameIndex;
        _viewport = new Vector4(viewportSize, 0, 0);
        _viewProjection = Matrix4x4.CreateOrthographicOffCenter(0, viewportSize.X, viewportSize.Y, 0, -4096, 4096);

        _textRenderer = textRenderer;
        _count = 0;
        _transformDepth = 0;
        _world = Matrix4x4.Identity;

        ResetClipRect();
    }

    // ClipRect stores screen-space left, top, right and bottom (exclusive).
    // The current rectangle is copied into each new instance, not applied retroactively.
    public void SetClipRect(Vector2 position, Vector2 size)
    {
        Vector4 parent = _clipDepth > 0 ? _clipStack[_clipDepth - 1] : new Vector4(0, 0, _viewport.X, _viewport.Y);

        Vector2 parentMin = new(parent.X, parent.Y);
        Vector2 parentMax = new(parent.Z, parent.W);

        Vector2 min = Vector2.Clamp(position, parentMin, parentMax);
        Vector2 max = Vector2.Clamp(position + Vector2.Max(size, Vector2.Zero), parentMin, parentMax);

        _clipRect = new Vector4(min.X, min.Y, max.X, max.Y);
    }

    public void ResetClipRect()
    {
        _clipDepth = 0;
        _clipRect = new Vector4(0, 0, _viewport.X, _viewport.Y);
    }

    public void PushClipRect(Vector2 position, Vector2 size)
    {
        if (_clipDepth >= MaxClipDepth)
            throw new InvalidOperationException("UI clip stack overflow.");

        _clipStack[_clipDepth++] = _clipRect;

        SetClipRect(position, size);
    }

    public void PopClipRect()
    {
        if (_clipDepth == 0)
            throw new InvalidOperationException("UI clip stack underflow.");

        _clipRect = _clipStack[--_clipDepth];
    }


    public void SetTransform(Matrix4x4 transform)
    {
        _world = _transformDepth > 0 ? transform * _transformStack[_transformDepth - 1] : transform;
    }

    public void ResetTransform()
    {
        SetTransform(Matrix4x4.Identity);
    }

    public void PushTransform(Matrix4x4 transform)
    {
        if (_transformDepth >= MaxTransformDepth)
            throw new InvalidOperationException("UI transform stack overflow.");

        _transformStack[_transformDepth++] = _world;

        SetTransform(transform);
    }

    public void PopTransform()
    {
        if (_transformDepth == 0)
            throw new InvalidOperationException("UI transform stack underflow.");

        _world = _transformStack[--_transformDepth];
    }

    public void DrawRectangle(Vector2 position, Vector2 size, Vector4 color)
    {
        DrawRoundedRectangle(position, size, color, 0.0f);
    }

    public void DrawRoundedRectangle(Vector2 position, Vector2 size, Vector4 color, float radius, Vector4 borderColor = default, float borderThickness = 0, UIShadow shadow = default, UIShadow innerShadow = default)
    {
        DrawRoundedRectangle(position, size, color, new Vector4(radius), borderColor, borderThickness, shadow, innerShadow);
    }

    public void DrawRoundedRectangle(Vector2 position, Vector2 size, Vector4 color, Vector4 cornerRadius, Vector4 borderColor = default, float borderThickness = 0, UIShadow shadow = default, UIShadow innerShadow = default)
    {
        DrawLinearGradient(position, size, color, color, Vector2.UnitY, cornerRadius, borderColor, borderThickness, shadow, innerShadow);
    }

    public void DrawLinearGradient(Vector2 position, Vector2 size, Vector4 startColor, Vector4 endColor, Vector2 direction, Vector4 cornerRadius = default, Vector4 borderColor = default, float borderThickness = 0, UIShadow shadow = default, UIShadow innerShadow = default)
    {
        DrawGradient(position, size, startColor, endColor, direction, UIGradientType.Linear, cornerRadius, borderColor, borderThickness, shadow, innerShadow);
    }

    public void DrawRadialGradient(Vector2 position, Vector2 size, Vector4 startColor, Vector4 endColor, Vector4 cornerRadius = default, Vector4 borderColor = default, float borderThickness = 0, UIShadow shadow = default, UIShadow innerShadow = default)
    {
        DrawGradient(position, size, startColor, endColor, Vector2.Zero, UIGradientType.Radial, cornerRadius, borderColor, borderThickness, shadow, innerShadow);
    }

    public void DrawAngularGradient(Vector2 position, Vector2 size, Vector4 startColor, Vector4 endColor, float startAngleRadians = 0, Vector4 cornerRadius = default, Vector4 borderColor = default, float borderThickness = 0, UIShadow shadow = default, UIShadow innerShadow = default)
    {
        DrawGradient(position, size, startColor, endColor, new Vector2(startAngleRadians, 0), UIGradientType.Angular, cornerRadius, borderColor, borderThickness, shadow, innerShadow);
    }

    private void DrawGradient(Vector2 position, Vector2 size, Vector4 startColor, Vector4 endColor, Vector2 direction, UIGradientType gradientType, Vector4 cornerRadius, Vector4 borderColor, float borderThickness, UIShadow shadow, UIShadow innerShadow)
    {
        if (size.X <= 0 || size.Y <= 0) 
            return;

        if (_clipRect.X >= _clipRect.Z || _clipRect.Y >= _clipRect.W) 
            return;

        if (_count >= MaxInstances) 
            throw new InvalidOperationException("UI instance capacity exceeded.");

        _instances[_count++] = new UIInstance
        {
            Position = position,
            Size = size,
            Color = startColor,
            BorderColor = borderColor,
            CornerRadius = cornerRadius,
            BorderThickness = borderThickness,
            GradientColor = endColor,
            GradientDirection = direction,
            GradientType = gradientType,
            ShadowColor = shadow.Color,
            ShadowOffset = shadow.Offset,
            ShadowBlur = MathF.Max(shadow.Blur, 0),
            ShadowSpread = MathF.Max(shadow.Spread, 0),
            ClipRect = _clipRect,
            InnerShadowColor = innerShadow.Color,
            InnerShadowOffset = innerShadow.Offset,
            InnerShadowBlur = MathF.Max(innerShadow.Blur, 0),
            InnerShadowSpread = MathF.Max(innerShadow.Spread, 0),
            World = _world
        };
    }

    public void DrawBorder(Vector2 position, Vector2 size, Vector4 color, float thickness, float radius = 0)
    {
        DrawRoundedRectangle(position, size, Vector4.Zero, radius, color, thickness);
    }

    public void DrawBorder(Vector2 position, Vector2 size, Vector4 color, float thickness, Vector4 cornerRadius)
    {
        DrawRoundedRectangle(position, size, Vector4.Zero, cornerRadius, color, thickness);
    }

    public void DrawCircle(Vector2 center, float radius, Vector4 color)
    {
        DrawRoundedRectangle(center - new Vector2(radius), new Vector2(radius * 2), color, radius);
    }


    public void DrawTextInRect(ReadOnlySpan<char> text, Vector2 position, Vector2 size, float fontSize, Vector4 color, UIHorizontalAlignment horizontal = UIHorizontalAlignment.Left, UIVerticalAlignment vertical = UIVerticalAlignment.Center)
    {
        if (text.IsEmpty) return;

        SlugTextRenderer renderer = _textRenderer ?? throw new InvalidOperationException("No text renderer attached.");

        renderer.DrawTextInRect(text, position, size, fontSize, color, horizontal, vertical, _world, _clipRect);
    }


    public void DrawLine(Vector2 start, Vector2 end, float thickness, Vector4 color)
    {
        Vector2 delta = end - start;
        float length = delta.Length();

        if (length <= 0.00001f || thickness <= 0)
            return;

        float angle = MathF.Atan2(delta.Y, delta.X);
        Matrix4x4 transform = Matrix4x4.CreateRotationZ(angle) * Matrix4x4.CreateTranslation(start.X, start.Y, 0);

        PushTransform(transform);

        try
        {
            DrawRoundedRectangle(new Vector2(-thickness * 0.5f, -thickness * 0.5f), new Vector2(length + thickness, thickness), color, thickness * 0.5f);
        }
        finally
        {
            PopTransform();
        }
    }


    public static Vector2 EvaluateBezier(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
    {
        float u = 1.0f - t;
        float uu = u * u;
        float tt = t * t;

        return uu * u * p0 + 3 * uu * t * p1 + 3 * u * tt * p2 + tt * t * p3;
    }

    public void DrawBezier(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float thickness, Vector4 color, int segments = 32)
    {
        segments = Math.Clamp(segments, 1, 128);

        Vector2 previous = p0;

        for (int i = 1; i <= segments; i++)
        {
            float t = i / (float)segments;
            Vector2 current = EvaluateBezier(p0, p1, p2, p3, t);

            DrawLine(previous, current, thickness, color);

            previous = current;
        }
    }
    public void End(CommandBuffer cmd)
    {
        if (_count == 0) return;

        ID3D12Resource buffer = _buffers[_frameIndex];
        buffer.SetData<UIInstance>(_instances.AsSpan(0, _count));

        cmd.Handle.SetGraphicsRootSignature(_rootSignature);
        cmd.Handle.SetPipelineState(_pipeline);
        cmd.Handle.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        cmd.Handle.SetGraphicsRoot32BitConstants(0, ref _viewProjection, 0);
        cmd.Handle.SetGraphicsRootShaderResourceView(1, buffer.GPUVirtualAddress);
        cmd.Handle.DrawInstanced(6, (uint)_count, 0, 0);
    }

    public void Dispose()
    {
        foreach (var buffer in _buffers)
            buffer.Dispose();

        _pipeline.Dispose();
        _rootSignature.Dispose();
    }
}
