using RayQueryLab.Graphics;
using RayQueryLab.Platform;
using RayQueryLab.UI;
using RayQueryLab.UI.Controls;
using RayQueryLab.UI.Fonts;
using System.Diagnostics;
using System.Numerics;
using Vortice.Direct3D12;
using Vortice.Mathematics;

internal static class Program
{
    public static void Main()
    {
        const int cubeCount = 100;
        const bool animate = true;

        Matrix4x4[] worlds = new Matrix4x4[cubeCount];

        int columns = (int)Math.Ceiling(Math.Sqrt(cubeCount));
        int rows = (cubeCount + columns - 1) / columns;

        const float spacing = 1.6f;

        float sceneSize = MathF.Max(10.0f, Math.Max(columns, rows) * spacing + 2.0f);

        Matrix4x4 groundWorld = Matrix4x4.CreateScale(sceneSize / 10.0f, 1.0f, sceneSize / 10.0f);

        // Graphics Device
        using GameWindow window = new("DX12 - Ray Query Lab", 1280, 720);
        using GraphicsDevice graphics = new(0);
        using CommandQueue queue = new(graphics.Device);
        using Fence fence = new(graphics.Device, queue);
        using DescriptorHeap rtvHeap = new(graphics.Device, DescriptorHeapType.RenderTargetView, SwapChain.BufferCount);
        using SwapChain swapChain = new(graphics, queue, window, rtvHeap);

        using FrameContext frame0 = new(graphics.Device, queue.Type);
        using FrameContext frame1 = new(graphics.Device, queue.Type);
        using FrameContext frame2 = new(graphics.Device, queue.Type);

        FrameContext[] frames = [frame0, frame1, frame2];

        graphics.PrintFeatures();

        // Shaders
        byte[] vertexShader = ShaderCompiler.Compile("Triangle.hlsl", "VSMain", "vs_6_6");
        byte[] pixelShader = ShaderCompiler.Compile("Triangle.hlsl", "PSMain", "ps_6_6");
        byte[] rayQueryShader = ShaderCompiler.Compile("Triangle.hlsl", "PSRayQuery", "ps_6_6");

        // Pipelines
        using RootSignature rootSignature = new(graphics.Device);
        using PipelineState pipeline = new(graphics.Device, rootSignature, vertexShader, pixelShader, swapChain.Format);
        using PipelineState shadowPipeline = new(graphics.Device, rootSignature, vertexShader, [], swapChain.Format, depthOnly: true);
        using PipelineState rayPipeline = new(graphics.Device, rootSignature, vertexShader, rayQueryShader, swapChain.Format);

        Color4 clearColor = new(0.05f, 0.15f, 0.30f, 1.0f);

        // Geometry
        Vertex[] vertices =
        [
            // Cube
            new(new Vector3(-0.5f, -0.5f, -0.5f), new Vector3(1.0f, 0.2f, 0.2f)),
            new(new Vector3( 0.5f, -0.5f, -0.5f), new Vector3(0.2f, 1.0f, 0.2f)),
            new(new Vector3( 0.5f,  0.5f, -0.5f), new Vector3(0.2f, 0.2f, 1.0f)),
            new(new Vector3(-0.5f,  0.5f, -0.5f), new Vector3(1.0f, 1.0f, 0.2f)),

            new(new Vector3(-0.5f, -0.5f,  0.5f), new Vector3(1.0f, 0.2f, 1.0f)),
            new(new Vector3( 0.5f, -0.5f,  0.5f), new Vector3(0.2f, 1.0f, 1.0f)),
            new(new Vector3( 0.5f,  0.5f,  0.5f), new Vector3(1.0f, 1.0f, 1.0f)),
            new(new Vector3(-0.5f,  0.5f,  0.5f), new Vector3(1.0f, 0.5f, 0.2f)),

            // Ground
            new(new Vector3(-5.0f, 0.0f, -5.0f), new Vector3(0.3f)),
            new(new Vector3( 5.0f, 0.0f, -5.0f), new Vector3(0.3f)),
            new(new Vector3( 5.0f, 0.0f,  5.0f), new Vector3(0.3f)),
            new(new Vector3(-5.0f, 0.0f,  5.0f), new Vector3(0.3f))
        ];

        uint[] indices =
        [
            // Cube
            0, 2, 1, 0, 3, 2,
            4, 5, 6, 4, 6, 7,
            0, 4, 7, 0, 7, 3,
            1, 2, 6, 1, 6, 5,
            3, 7, 6, 3, 6, 2,
            0, 1, 5, 0, 5, 4,

            // Ground
            8, 10, 9, 8, 11, 10
        ];

        // GPU Resources
        using DescriptorHeap resourceHeap = new(graphics.Device, DescriptorHeapType.ConstantBufferViewShaderResourceViewUnorderedAccessView, 1024, true);
        using StructuredBuffer<Vertex> vertexBuffer = new(graphics.Device, vertices);
        using StructuredBuffer<uint> indexBuffer = new(graphics.Device, indices);
        using DepthBuffer depthBuffer = new(graphics.Device, swapChain.Width, swapChain.Height);
        using ShadowMap shadowMap = new(graphics.Device, resourceHeap, 2048);
        using GpuProfiler profiler = new(graphics.Device, queue, SwapChain.BufferCount);

        // Ray Tracing
        using ID3D12Device5 rayDevice = graphics.Device.QueryInterface<ID3D12Device5>();

        using BottomLevelAS cubeBLAS = new(rayDevice, vertexBuffer, indexBuffer, 8, 36, 0);
        using BottomLevelAS groundBLAS = new(rayDevice, vertexBuffer, indexBuffer, 12, 6, 36);

        using CommandBuffer buildCommands = new(graphics.Device, queue.Type);

        buildCommands.Begin();

        cubeBLAS.Build(buildCommands);
        groundBLAS.Build(buildCommands);

        buildCommands.End();

        queue.Execute(buildCommands);
        fence.Flush();

        Console.WriteLine("Static BLAS build completed.");

        using TopLevelAS tlas0 = new(rayDevice, resourceHeap, 2, cubeCount + 1);
        using TopLevelAS tlas1 = new(rayDevice, resourceHeap, 3, cubeCount + 1);
        using TopLevelAS tlas2 = new(rayDevice, resourceHeap, 4, cubeCount + 1);

        TopLevelAS[] topLevels = [tlas0, tlas1, tlas2];

        bool[] tlasBuilt = new bool[SwapChain.BufferCount];
        bool shadowMapBuilt = false;

        const uint vertexBufferIndex = 0;

        vertexBuffer.CreateSRV(graphics.Device, resourceHeap.GetCpuHandle((int)vertexBufferIndex));

        // Camera
        float aspectRatio = swapChain.Width / (float)swapChain.Height;

        Matrix4x4 view = Matrix4x4.CreateLookAt(new Vector3(sceneSize * 0.8f, sceneSize * 0.8f, sceneSize * 0.95f), new Vector3(0.0f, 0.5f, 0.0f), Vector3.UnitY);
        Matrix4x4 projection = Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI / 3.0f, aspectRatio, 0.1f, sceneSize * 5.0f);
        Matrix4x4 viewProjection = view * projection;

        Vector3 lightDirection = Vector3.Normalize(new Vector3(-0.5f, 1.0f, 0.4f));

        Matrix4x4 lightView = Matrix4x4.CreateLookAt(lightDirection * sceneSize * 1.5f, Vector3.Zero, Vector3.UnitY);
        Matrix4x4 lightProjection = Matrix4x4.CreateOrthographic(sceneSize * 1.6f, sceneSize * 1.6f, 0.1f, sceneSize * 4.0f);
        Matrix4x4 lightViewProjection = lightView * lightProjection;

        // Render Settings
        uint renderMode = 0;
        float wireWidth = 1.5f;
        bool showScene = false;

        Stopwatch timer = Stopwatch.StartNew();

        // Keyboard Input
        window.KeyDown += key =>
        {
            switch (key)
            {
                case 0x70: renderMode = 0; break; // F1 - Lambert
                case 0x71: renderMode = 1; break; // F2 - Barycentrics
                case 0x72: renderMode = 2; break; // F3 - Wireframe
                case 0x73: renderMode = 3; break; // F4 - Overlay
                case 0x74: renderMode = 4; break; // F5 - Normals
                case 0x75: renderMode = 5; break; // F6 - Unlit
                case 0x76: renderMode = 6; break; // F7 - Shadow Map
                case 0x77: renderMode = 7; break; // F8 - Ray Query

                case 0x26: wireWidth = Math.Min(wireWidth + 0.5f, 8.0f); break;
                case 0x28: wireWidth = Math.Max(wireWidth - 0.5f, 0.5f); break;
            }

            Console.WriteLine($"Key: 0x{key:X} | RenderMode: {renderMode} | WireWidth: {wireWidth:F1}");
        };

        // UI Renderer
        using var ui = new UIRenderer(graphics.Device, swapChain.Format);
        string fontPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "arial.ttf");

        SlugFont font = new(fontPath);

        using var slug = new SlugTextRenderer(graphics.Device, queue, fence, resourceHeap, swapChain.Format, font);

        // UI Root
        UIContainer root = new()
        {
            Size = new Vector2(swapChain.Width, swapChain.Height)
        };


        Vector4 appBg = C(10, 36, 79);   // azul fondo
        Vector4 panelBg = C(10, 16, 25);   // panel oscuro
        Vector4 panelBorder = C(36, 56, 84);   // borde sobrio
        Vector4 textPrimary = C(238, 244, 250);
        Vector4 textMuted = C(153, 169, 189);

        Vector4 hustlePrimary = C(38, 211, 173); // verde/teal Hustle
        Vector4 hustleHover = C(78, 226, 194);
        Vector4 hustlePressed = C(18, 145, 120);
        Vector4 hustleBorder = C(121, 239, 214);

        Vector4 controlDark = C(19, 29, 44);
        Vector4 controlBorder = C(49, 73, 108);

        Vector4 sliderTrack = C(7, 12, 20);
        Vector4 sliderThumb = C(228, 242, 238);

        Vector4 healthStart = C(239, 73, 73);
        Vector4 healthEnd = C(154, 18, 26);

        Vector4 manaStart = C(52, 168, 255);
        Vector4 manaEnd = C(12, 84, 194);


        // Main Panel
        UIContainer panel = new()
        {
            Position = (root.Size - new Vector2(460, 360)) * 0.5f,
            Size = new Vector2(460, 360),
            BackgroundColor = panelBg,
            BorderColor = panelBorder,
            BorderThickness = 1.2f,
            CornerRadius = 12
        };

        // Button
        UIButton resetButton = new()
        {
            Position = new Vector2(24, 24),
            Size = new Vector2(412, 44)
        };

        // CheckBox
        UICheckBox checkBox = new()
        {
            Position = new Vector2(24, 94),
            IsChecked = true
        };

        // Toggle Switch
        UIToggleSwitch toggleSwitch = new()
        {
            Position = new Vector2(246, 94),
            IsChecked = false
        };

        // Slider
        UISlider slider = new()
        {
            Position = new Vector2(24, 168),
            Size = new Vector2(412, 36),
            Value = 0.8f
        };

        // Health Bar
        UIProgressBar healthBar = new()
        {
            Position = new Vector2(24, 254),
            Size = new Vector2(412, 28),
            Value = slider.Value
        };

        // Mana Bar
        UIProgressBar manaBar = new()
        {
            Position = new Vector2(24, 304),
            Size = new Vector2(412, 28),
            Value = 0.65f,
            StartColor = new Vector4(0.25f, 0.75f, 1, 1),
            EndColor = new Vector4(0.02f, 0.15f, 0.5f, 1)
        };

        // UI Hierarchy
        panel.Add(resetButton);
        panel.Add(checkBox);
        panel.Add(toggleSwitch);
        panel.Add(slider);
        panel.Add(healthBar);
        panel.Add(manaBar);

        root.Add(panel);

        // UI Events
        slider.ValueChanged += value => healthBar.Value = value;
        checkBox.CheckedChanged += value => manaBar.IsVisible = value;
        toggleSwitch.CheckedChanged += value => showScene = value;

        resetButton.Clicked += () =>
        {
            slider.Value = 0.8f;
            healthBar.Value = slider.Value;
            manaBar.Value = 0.65f;

            checkBox.IsChecked = true;
            toggleSwitch.IsChecked = false;

            Console.WriteLine("UI Reset");
        };

        // UI Input
        UIInput input = new(root);

        Vector2 ToUIPosition(Vector2 position)
        {
            return new Vector2(position.X * swapChain.Width / Math.Max(window.Width, 1), position.Y * swapChain.Height / Math.Max(window.Height, 1));
        }

        window.LeftMouseDown += position => input.PointerDown(ToUIPosition(position));
        window.LeftMouseUp += position => input.PointerUp(ToUIPosition(position));
        window.MouseCaptureLost += input.Cancel;

        // Game Loop
        try
        {
            while (window.PumpMessages())
            {
                if (window.IsMinimized)
                {
                    Thread.Sleep(10);
                    continue;
                }

                int frameIndex = swapChain.CurrentIndex;
                FrameContext frame = frames[frameIndex];

                fence.Wait(frame.FenceValue);
                profiler.ReadCompletedFrame(frameIndex, renderMode);

                CommandBuffer commands = frame.Commands;
                ID3D12Resource backBuffer = swapChain.CurrentBackBuffer;
                TopLevelAS tlas = topLevels[frameIndex];

                float time = animate ? (float)timer.Elapsed.TotalSeconds : 0.0f;

                // Update Scene
                if (showScene)
                {
                    for (int i = 0; i < worlds.Length; i++)
                    {
                        float x = (i % columns - (columns - 1) * 0.5f) * spacing;
                        float z = (i / columns - (rows - 1) * 0.5f) * spacing;
                        float rotation = time * (i % 2 == 0 ? 1.0f : -0.7f) + i * 0.13f;

                        worlds[i] = Matrix4x4.CreateRotationY(rotation) * Matrix4x4.CreateTranslation(x, 0.5f, z);
                    }
                }

                // Begin Frame
                commands.Begin();

                profiler.Timestamp(commands, frameIndex, 0);

                commands.SetResourceHeap(resourceHeap);
                commands.SetIndexBuffer(indexBuffer);

                // TLAS Pass
                if (showScene && renderMode == 7 && (animate || !tlasBuilt[frameIndex]))
                {
                    tlas.Build(commands, cubeBLAS, groundBLAS, worlds, groundWorld);
                    tlasBuilt[frameIndex] = true;
                }

                // Shadow Map Pass
                if (showScene && renderMode == 6 && (animate || !shadowMapBuilt))
                {
                    shadowMap.BeginWrite(commands);

                    commands.SetRenderTarget(default, shadowMap.View);
                    commands.ClearDepth(shadowMap.View);

                    commands.SetPipeline(shadowPipeline, rootSignature);
                    commands.SetViewport(shadowMap.Size, shadowMap.Size);
                    commands.SetGeometry(vertexBufferIndex);
                    commands.SetViewProjection(lightViewProjection);

                    DrawScene(commands, worlds, groundWorld);

                    shadowMap.EndWrite(commands);
                    shadowMapBuilt = true;
                }

                profiler.Timestamp(commands, frameIndex, 1);

                // Main Pass
                commands.BeginRenderTarget(backBuffer);

                commands.SetRenderTarget(swapChain.CurrentRTV);
                commands.ClearRenderTarget(swapChain.CurrentRTV, clearColor);
                commands.SetViewport(swapChain.Width, swapChain.Height);

                // Scene Pass
                if (showScene)
                {
                    commands.SetRenderTarget(swapChain.CurrentRTV, depthBuffer.View);
                    commands.ClearDepth(depthBuffer.View);

                    commands.SetPipeline(renderMode == 7 ? rayPipeline : pipeline, rootSignature);
                    commands.SetRenderSettings(renderMode, wireWidth, ShadowMap.DescriptorIndex, tlas.DescriptorIndex);
                    commands.SetGeometry(vertexBufferIndex);
                    commands.SetViewProjection(viewProjection);
                    commands.SetLightViewProjection(lightViewProjection);

                    DrawScene(commands, worlds, groundWorld);
                }

                // UI Pass
                commands.SetRenderTarget(swapChain.CurrentRTV);
                commands.SetViewport(swapChain.Width, swapChain.Height);

                Vector2 viewportSize = new(swapChain.Width, swapChain.Height);

                input.Move(window.TryGetMousePosition(out Vector2 mousePosition, input.HasCapture) ? ToUIPosition(mousePosition) : null);

                ui.Begin(frameIndex, viewportSize);

                root.Render(ui);




                ui.End(commands);




                // Slug Text Pass
                slug.Begin(frameIndex, viewportSize);

                Vector2 origin = panel.Position;

                Vector4 textColor = new(0.85f, 0.90f, 0.96f, 1);

                // Title
                slug.DrawCenteredText("UI PLAYGROUND", origin - new Vector2(0, 44), new Vector2(panel.Size.X, 36), 24, textColor);

                // Button
                slug.DrawCenteredText("Reset settings", origin + resetButton.Position, resetButton.Size, 20, Vector4.One);

                // Checkbox
                slug.DrawText("Show mana", origin + checkBox.Position + new Vector2(44, 23), 16, textColor);

                // Toggle Switch
                slug.DrawText("Scene 3D", origin + toggleSwitch.Position + new Vector2(86, 23), 16, textColor);

                // Slider
                slug.DrawText($"Health amount: {MathF.Round(slider.Value * 100)}%", origin + new Vector2(24, 156), 18, textColor);

                // Health Bar
                slug.DrawText("Health", origin + new Vector2(24, 245), 16, textColor);

                // Mana Bar
                if (manaBar.IsVisible)
                    slug.DrawText("Mana", origin + new Vector2(24, 295), 16, textColor);


                slug.DrawText("KARIO", new(50, 100), 64, new Vector4(1, 0.8f, 0.4f, 1));
                slug.DrawText("New Game", new(50, 160), 32, Vector4.One);
                slug.DrawText("Health: 100", new(50, 200), 24, new Vector4(1, 0.2f, 0.2f, 1));
                slug.DrawText("Version 0.1", new(50, 240), 16, new Vector4(1, 1, 1, 0.5f));

                slug.End(commands);



                // End Frame
                commands.EndRenderTarget(backBuffer);

                profiler.Timestamp(commands, frameIndex, 2);
                profiler.Resolve(commands, frameIndex, renderMode);

                commands.End();

                queue.Execute(commands);
                swapChain.Present(vsync: false);

                frame.FenceValue = fence.Signal();
            }
        }
        finally
        {
            fence.Flush();
        }
    }

    private static void DrawScene(CommandBuffer commands, ReadOnlySpan<Matrix4x4> worlds, Matrix4x4 groundWorld)
    {
        foreach (Matrix4x4 world in worlds)
        {
            commands.SetTransform(world);
            commands.DrawIndexed(36);
        }

        commands.SetTransform(groundWorld);
        commands.DrawIndexed(6, 36);
    }
}