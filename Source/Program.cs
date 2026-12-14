using RayQueryLab.Graphics;
using RayQueryLab.Platform;
using RayQueryLab.UI;
using RayQueryLab.UI.Controls;
using RayQueryLab.UI.Fonts;
using RayQueryLab.Geometry;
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
        const float spacing = 1.6f;

        Matrix4x4[] worlds = new Matrix4x4[cubeCount];

        int columns = (int)Math.Ceiling(Math.Sqrt(cubeCount));
        int rows = (cubeCount + columns - 1) / columns;

        float sceneSize = MathF.Max(10.0f, Math.Max(columns, rows) * spacing + 2.0f);
        Matrix4x4 groundWorld = Matrix4x4.CreateScale(sceneSize / 10.0f, 1.0f, sceneSize / 10.0f);

        // Hustle Color Palette
        Vector4 appBg = C(10, 36, 79);
        Vector4 panelBg = C(10, 16, 25);
        Vector4 panelBorder = C(36, 56, 84);

        Vector4 textPrimary = C(238, 244, 250);
        Vector4 textMuted = C(153, 169, 189);
        Vector4 textDark = C(6, 25, 23);

        Vector4 hustlePrimary = C(38, 211, 173);
        Vector4 hustleHover = C(78, 226, 194);
        Vector4 hustlePressed = C(18, 145, 120);
        Vector4 hustleBorder = C(60, 220, 185);

        Vector4 controlDark = C(19, 29, 44);
        Vector4 controlBorder = C(49, 73, 108);
        Vector4 sliderTrack = C(27, 41, 62);
        Vector4 sliderThumb = C(228, 242, 238);

        Vector4 healthStart = C(239, 73, 73);
        Vector4 healthEnd = C(217, 54, 61);
        Vector4 manaStart = C(52, 168, 255);
        Vector4 manaEnd = C(39, 143, 232);

        Vector4 goldColor = C(255, 204, 128);
        Vector4 purpleColor = C(180, 155, 255);

        Color4 clearColor = new(appBg.X, appBg.Y, appBg.Z, appBg.W);

        // Graphics Device
        using GameWindow window = new("Xultaik - Slug Text Rendering | DirectX 12", 1280, 720);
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

        // Terrain Pipeline
        byte[] terrainVS = ShaderCompiler.Compile("Terrain.hlsl", "VSMain", "vs_6_6");
        byte[] terrainPS = ShaderCompiler.Compile("Terrain.hlsl", "PSMain", "ps_6_6");

        using PipelineState terrainPipeline = new(graphics.Device, rootSignature, terrainVS, terrainPS, swapChain.Format);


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
            0, 2, 1, 0, 3, 2,
            4, 5, 6, 4, 6, 7,
            0, 4, 7, 0, 7, 3,
            1, 2, 6, 1, 6, 5,
            3, 7, 6, 3, 6, 2,
            0, 1, 5, 0, 5, 4,

            8, 10, 9, 8, 11, 10
        ];

        // GPU Resources
        using DescriptorHeap resourceHeap = new(graphics.Device, DescriptorHeapType.ConstantBufferViewShaderResourceViewUnorderedAccessView, 1024, true);
        using StructuredBuffer<Vertex> vertexBuffer = new(graphics.Device, vertices);
        using StructuredBuffer<uint> indexBuffer = new(graphics.Device, indices);

        // Terrain Geometry
        var terrain = TerrainMesh.Create(20.0f, 256);

        using StructuredBuffer<Vertex> terrainVertices = new(graphics.Device, terrain.Vertices);
        using StructuredBuffer<uint> terrainIndices = new(graphics.Device, terrain.Indices);

        const uint terrainDescriptorIndex = 7;

        terrainVertices.CreateSRV(graphics.Device, resourceHeap.GetCpuHandle((int)terrainDescriptorIndex));

        Console.WriteLine($"Terrain: {terrain.Vertices.Length:N0} vertices | {terrain.Indices.Length / 3:N0} triangles");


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

        using TopLevelAS tlas0 = new(rayDevice, resourceHeap, 2, cubeCount + 1);
        using TopLevelAS tlas1 = new(rayDevice, resourceHeap, 3, cubeCount + 1);
        using TopLevelAS tlas2 = new(rayDevice, resourceHeap, 4, cubeCount + 1);

        TopLevelAS[] topLevels = [tlas0, tlas1, tlas2];

        bool[] tlasBuilt = new bool[SwapChain.BufferCount];
        bool shadowMapBuilt = false;

        const uint vertexBufferIndex = 0;

        vertexBuffer.CreateSRV(graphics.Device, resourceHeap.GetCpuHandle((int)vertexBufferIndex));

        // Scene Camera
        float aspectRatio = swapChain.Width / (float)swapChain.Height;

        Matrix4x4 view = Matrix4x4.CreateLookAt(new Vector3(sceneSize * 0.8f, sceneSize * 0.8f, sceneSize * 0.95f), new Vector3(0.0f, 0.5f, 0.0f), Vector3.UnitY);
        Matrix4x4 projection = Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI / 3.0f, aspectRatio, 0.1f, sceneSize * 5.0f);
        Matrix4x4 viewProjection = view * projection;


        Matrix4x4 terrainView = Matrix4x4.CreateLookAt(new Vector3(15, 14, 17), Vector3.Zero, Vector3.UnitY);
        Matrix4x4 terrainProjection = Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI / 3.0f, aspectRatio, 0.1f, 100.0f);
        Matrix4x4 terrainViewProjection = terrainView * terrainProjection;

        Vector3 lightDirection = Vector3.Normalize(new Vector3(-0.5f, 1.0f, 0.4f));

        Matrix4x4 lightView = Matrix4x4.CreateLookAt(lightDirection * sceneSize * 1.5f, Vector3.Zero, Vector3.UnitY);
        Matrix4x4 lightProjection = Matrix4x4.CreateOrthographic(sceneSize * 1.6f, sceneSize * 1.6f, 0.1f, sceneSize * 4.0f);
        Matrix4x4 lightViewProjection = lightView * lightProjection;

        // Render Settings
        uint renderMode = 0;
        float wireWidth = 1.5f;

        bool showScene = false;
        bool showTerrain = false;
        bool animateText = true;

        float textTime = 0;
        float previousTime = 0;

        Stopwatch timer = Stopwatch.StartNew();

        // Keyboard Input
        window.KeyDown += key =>
        {
            switch (key)
            {
                case 0x70: renderMode = 0; break;
                case 0x71: renderMode = 1; break;
                case 0x72: renderMode = 2; break;
                case 0x73: renderMode = 3; break;
                case 0x74: renderMode = 4; break;
                case 0x75: renderMode = 5; break;
                case 0x76: renderMode = 6; break;
                case 0x77: renderMode = 7; break;
                case 0x79: showTerrain = !showTerrain; break; // F10

                case 0x78:
                    animateText = !animateText;
                    break;

                case 0x26: wireWidth = Math.Min(wireWidth + 0.5f, 8.0f); break;
                case 0x28: wireWidth = Math.Max(wireWidth - 0.5f, 0.5f); break;
            }
        };

        // UI Renderer
        using var ui = new UIRenderer(graphics.Device, swapChain.Format);

        // Slug Font
        string fontPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "arial.ttf");

        SlugFont font = new(fontPath);

        using var slug = new SlugTextRenderer(graphics.Device, queue, fence, resourceHeap, swapChain.Format, font);

        // UI Root
        UIContainer root = new()
        {
            Size = new Vector2(swapChain.Width, swapChain.Height)
        };

        // Controls Panel
        UIContainer panel = new()
        {
            Position = new Vector2(48, 156),
            Size = new Vector2(464, 488),
            BackgroundColor = panelBg,
            BorderColor = panelBorder,
            BorderThickness = 1,
            CornerRadius = 10
        };

        // Typography Panel
        UIContainer typographyPanel = new()
        {
            Position = new Vector2(544, 156),
            Size = new Vector2(688, 488),
            BackgroundColor = panelBg,
            BorderColor = panelBorder,
            BorderThickness = 1,
            CornerRadius = 10
        };

        // Header Badge
        UIContainer badge = new()
        {
            Position = new Vector2(1044, 50),
            Size = new Vector2(188, 44),
            BackgroundColor = panelBg,
            BorderColor = panelBorder,
            BorderThickness = 1,
            CornerRadius = 8
        };

        // Reset Button
        UIButton resetButton = new()
        {
            Position = new Vector2(24, 82),
            Size = new Vector2(416, 42),
            NormalColor = hustlePrimary,
            HoverColor = hustleHover,
            PressedColor = hustlePressed,
            BorderColor = hustleBorder,
            CornerRadius = 6,
            Text = "Reset Settings",
            FontSize = 18,
            TextColor = new Vector4(0.024f, 0.098f, 0.09f, 1),
        };

        // Checkbox
        UICheckBox checkBox = new()
        {
            Position = new Vector2(24, 144),
            Size = new Vector2(26),
            IsChecked = true,
            CheckedColor = C(16, 128, 104),
            UncheckedColor = controlDark,
            BorderColor = controlBorder,
            CornerRadius = 4
        };

        // Toggle Switch
        UIToggleSwitch toggleSwitch = new()
        {
            Position = new Vector2(244, 143),
            Size = new Vector2(58, 28),
            IsChecked = false,
            CheckedColor = hustlePrimary,
            UncheckedColor = sliderTrack,
            ThumbColor = textPrimary
        };

        // Slider
        UISlider slider = new()
        {
            Position = new Vector2(24, 216),
            Size = new Vector2(416, 28),
            Value = 0.8f,
            TrackColor = sliderTrack,
            FillColor = hustlePrimary,
            ThumbColor = sliderThumb
        };

        // Health Bar
        UIProgressBar healthBar = new()
        {
            Position = new Vector2(24, 294),
            Size = new Vector2(416, 20),
            Padding = 3,
            Value = slider.Value,
            TrackColor = controlDark,
            BorderColor = controlBorder,
            StartColor = healthStart,
            EndColor = healthEnd
        };

        // Mana Bar
        UIProgressBar manaBar = new()
        {
            Position = new Vector2(24, 363),
            Size = new Vector2(416, 20),
            Padding = 3,
            Value = 0.65f,
            TrackColor = controlDark,
            BorderColor = controlBorder,
            StartColor = manaStart,
            EndColor = manaEnd
        };


        UITextBlock manaToggleLabel = new()
        {
            Text = "Show mana",
            Position = checkBox.Position + new Vector2(checkBox.Size.X + 12, 0),
            Size = new Vector2(160, checkBox.Size.Y),
            FontSize = 15,
            TextColor = textPrimary
        };

        UITextBlock sceneLabel = new()
        {
            Text = "Scene 3D",
            Position = toggleSwitch.Position + new Vector2(toggleSwitch.Size.X + 12, 0),
            Size = new Vector2(110, toggleSwitch.Size.Y),
            FontSize = 15,
            TextColor = textPrimary
        };

        UITextBlock healthValueLabel = new()
        {
            Text = $"{slider.Value * 100:0}%",
            Position = slider.Position - new Vector2(0, 28),
            Size = new Vector2(slider.Size.X, 24),
            FontSize = 18,
            TextColor = hustlePrimary,
            HorizontalAlignment = UIHorizontalAlignment.Right
        };

        UITextBlock sliderLabel = new()
        {
            Text = "Health amount",
            Position = healthValueLabel.Position,
            Size = healthValueLabel.Size,
            FontSize = 16,
            TextColor = textMuted
        };

        UITextBlock healthLabel = new()
        {
            Text = "Health",
            Position = healthBar.Position - new Vector2(0, 26),
            Size = new Vector2(200, 22),
            FontSize = 16,
            TextColor = textPrimary
        };

        UITextBlock manaLabel = new()
        {
            Text = "Mana",
            Position = manaBar.Position - new Vector2(0, 26),
            Size = new Vector2(200, 22),
            FontSize = 16,
            TextColor = textPrimary
        };



        // UI Hierarchy
        panel.Add(resetButton);
        panel.Add(checkBox);
        panel.Add(toggleSwitch);
        panel.Add(slider);
        panel.Add(healthBar);
        panel.Add(manaBar);

        // 
        panel.Add(manaToggleLabel);
        panel.Add(sceneLabel);
        panel.Add(sliderLabel);
        panel.Add(healthValueLabel);
        panel.Add(healthLabel);
        panel.Add(manaLabel);

        root.Add(panel);
        root.Add(typographyPanel);
        root.Add(badge);

        // UI Events
        slider.ValueChanged += value =>
        {
            healthBar.Value = value;
            healthValueLabel.Text = $"{value * 100:0}%";
        };

        checkBox.CheckedChanged += value =>
        {
            manaBar.IsVisible = value;
            manaLabel.IsVisible = value;
        };
        toggleSwitch.CheckedChanged += value =>
        {
            showScene = value;
            panel.BackgroundColor = value ? C(10, 16, 25, 230) : panelBg;
            typographyPanel.BackgroundColor = value ? C(10, 16, 25, 205) : panelBg;
        };

        resetButton.Clicked += () =>
        {
            slider.Value = 0.8f;
            healthBar.Value = slider.Value;
            manaBar.Value = 0.65f;

            checkBox.IsChecked = true;
            toggleSwitch.IsChecked = false;

            animateText = true;
            textTime = 0;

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
                    previousTime = (float)timer.Elapsed.TotalSeconds;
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
                float deltaTime = MathF.Max(time - previousTime, 0);

                previousTime = time;

                if (animateText)
                    textTime += deltaTime;

                if (showTerrain)
                {
                    commands.SetRenderTarget(swapChain.CurrentRTV, depthBuffer.View);
                    commands.ClearDepth(depthBuffer.View);

                    commands.SetPipeline(terrainPipeline, rootSignature);
                    commands.SetRenderSettings(renderMode, wireWidth, 0, 0);

                    commands.SetGeometry(terrainDescriptorIndex);
                    commands.SetIndexBuffer(terrainIndices);
                    commands.SetViewProjection(terrainViewProjection);
                    commands.SetTransform(Matrix4x4.Identity);

                    commands.DrawIndexed(terrainIndices.Count);
                }
                else if (showScene)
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

                if (showTerrain)
                {
                    input.Cancel();

                    slug.Begin(frameIndex, viewportSize);

                    slug.DrawText("XULTAIK / TERRAIN LAB", new(32, 35), 14, hustlePrimary);
                    slug.DrawText("GPU Terrain Deformation", new(32, 76), 36, textPrimary);
                    slug.DrawText("GPU Pro 360 / Chapter 18", new(32, 102), 16, textMuted);

                    slug.DrawText($"{terrain.Vertices.Length:N0} vertices", new(32, 650), 16, textPrimary);
                    slug.DrawText($"{terrain.Indices.Length / 3:N0} triangles / 1 terrain draw call", new(32, 674), 16, textPrimary);
                    slug.DrawText("F1: Shaded | F3: Wireframe | F4: Overlay | F5: Normals | F10: UI Playground", new(32, 698), 14, textMuted);

                    slug.End(commands);
                }


                    input.Move(window.TryGetMousePosition(out Vector2 mousePosition, input.HasCapture) ? ToUIPosition(mousePosition) : null);


                slug.Begin(frameIndex, viewportSize);
                ui.Begin(frameIndex, viewportSize, slug);

                root.Render(ui);

                Vector2 origin = panel.Position;
                Vector2 typographyOrigin = typographyPanel.Position;

                // Panel Dividers
                ui.DrawRectangle(origin + new Vector2(24, 418), new Vector2(416, 1), panelBorder);

                ui.DrawRectangle(typographyOrigin + new Vector2(24, 190), new Vector2(640, 1), panelBorder);
                ui.DrawRectangle(typographyOrigin + new Vector2(24, 326), new Vector2(640, 1), panelBorder);

                ui.End(commands);

                // Slug Text Pass

                // Header
                slug.DrawText("XULTAIK / GRAPHICS LAB", new(48, 48), 14, hustlePrimary);
                slug.DrawText("Slug Text Rendering", new(48, 98), 46, textPrimary);
                slug.DrawText("DirectX 12 / C# / HLSL / GPU vector typography", new(48, 124), 16, textMuted);

                slug.DrawCenteredText("VECTOR UI", badge.Position, badge.Size, 16, hustlePrimary);

                // Controls Panel Header
                slug.DrawText("Interactive controls", origin + new Vector2(24, 42), 23, textPrimary);
                slug.DrawText("SDF geometry / Hustle-inspired palette", origin + new Vector2(24, 64), 13, textMuted);



                slug.DrawText("Interactive / Retained Mode UI", origin + new Vector2(24, 446), 14, textMuted);

                // Typography Panel Header
                slug.DrawText("Typography", typographyOrigin + new Vector2(24, 42), 23, textPrimary);
                slug.DrawText("Quadratic Bezier outlines / No bitmap atlas", typographyOrigin + new Vector2(24, 65), 13, textMuted);

                // Large Text
                slug.DrawText("KARIO", typographyOrigin + new Vector2(24, 146), 68, goldColor);
                slug.DrawText("68 px / Gold", typographyOrigin + new Vector2(24, 170), 14, textMuted);

                slug.DrawText("Vector text", typographyOrigin + new Vector2(350, 135), 38, hustlePrimary);
                slug.DrawText("38 px / Teal", typographyOrigin + new Vector2(350, 170), 14, textMuted);

                // Rotation Labels
                slug.DrawText("Z rotation", typographyOrigin + new Vector2(24, 219), 14, textMuted);
                slug.DrawText("Y rotation / 3D", typographyOrigin + new Vector2(350, 219), 14, textMuted);

                // Rotation Z
                float rotationZ = -0.22f + MathF.Sin(textTime * 1.2f) * 0.10f;

                Matrix4x4 rotationZWorld = Matrix4x4.CreateRotationZ(rotationZ) * Matrix4x4.CreateTranslation(typographyOrigin.X + 166, typographyOrigin.Y + 265, 0);

                slug.DrawCenteredText("ROTATION Z", new(-140, -35), new(280, 70), 34, textPrimary, rotationZWorld);

                // Rotation Y
                float rotationY = MathF.Sin(textTime * 1.3f) * 0.85f;

                Matrix4x4 rotationYWorld = Matrix4x4.CreateRotationY(rotationY) * Matrix4x4.CreateTranslation(typographyOrigin.X + 505, typographyOrigin.Y + 265, 0);

                slug.DrawCenteredText("3D TEXT", new(-140, -35), new(280, 70), 44, purpleColor, rotationYWorld);

                // Animation Labels
                slug.DrawText("Animated size", typographyOrigin + new Vector2(24, 354), 14, textMuted);
                slug.DrawText("Animated opacity", typographyOrigin + new Vector2(350, 354), 14, textMuted);

                // Animated Font Size
                float animatedFontSize = 38 + MathF.Sin(textTime * 2) * 14;

                slug.DrawCenteredText("Scale", typographyOrigin + new Vector2(24, 375), new(284, 70), animatedFontSize, textPrimary);

                // Animated Opacity
                float opacity = 0.65f + MathF.Sin(textTime * 1.8f) * 0.35f;
                Vector4 fadeColor = new(hustlePrimary.X, hustlePrimary.Y, hustlePrimary.Z, opacity);

                slug.DrawCenteredText("Fade", typographyOrigin + new Vector2(350, 375), new(310, 70), 40, fadeColor);

                // Small Font Example
                slug.DrawText("12 px / ABC abc 0123456789", typographyOrigin + new Vector2(24, 464), 12, textMuted);

                // Footer
                slug.DrawText("SDF CONTROLS + SLUG VECTOR TEXT", new(48, 684), 14, textMuted);

                string statusText = animateText ? "F9: Pause text animations" : "F9: Resume text animations";

                float statusWidth = font.MeasureWidth(statusText, 14);

                slug.DrawText(statusText, new(1232 - statusWidth, 684), 14, textMuted);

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

    private static Vector4 C(byte r, byte g, byte b, byte a = 255)
    {
        return new Vector4(r / 255f, g / 255f, b / 255f, a / 255f);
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