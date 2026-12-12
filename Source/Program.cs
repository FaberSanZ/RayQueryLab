using RayQueryLab.Graphics;
using RayQueryLab.Platform;
using RayQueryLab.UI;
using System.Diagnostics;
using System.Numerics;
using Vortice.Direct3D12;
using Vortice.Mathematics;
using RayQueryLab.UI.Controls;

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

        // Pipelines
        using RootSignature rootSignature = new(graphics.Device);
        using PipelineState pipeline = new(graphics.Device, rootSignature, vertexShader, pixelShader, swapChain.Format);
        using PipelineState shadowPipeline = new(graphics.Device, rootSignature, vertexShader, [], swapChain.Format, depthOnly: true);

        byte[] rayQueryShader = ShaderCompiler.Compile("Triangle.hlsl", "PSRayQuery", "ps_6_6");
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

        Stopwatch timer = Stopwatch.StartNew();

        // Input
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


        // UI Controls

        UIContainer root = new();

        UIContainer hud = new()
        {
            Position = new Vector2(235, 640),
            Size = new Vector2(320, 100),
            BackgroundColor = new Vector4(0.035f, 0.055f, 0.09f, 0.95f),
            BorderColor = new Vector4(0.94f, 0.81f, 0.51f, 1),
            BorderThickness = 2,
            CornerRadius = 14
        };

        UIProgressBar healthBar = new()
        {
            Position = new Vector2(20, 16),
            Value = 0.8f
        };

        UIProgressBar manaBar = new()
        {
            Position = new Vector2(20, 58),
            Value = 0.65f,
            StartColor = new Vector4(0.25f, 0.75f, 1, 1),
            EndColor = new Vector4(0.02f, 0.15f, 0.5f, 1)
        };

        UIButton button = new()
        {
            Position = new Vector2(950, 190),
            Size = new Vector2(250, 44)
        };

        hud.Add(healthBar);
        hud.Add(manaBar);

        root.Add(hud);
        root.Add(button);

        bool animateVitals = true;

        button.Clicked += () =>
        {
            animateVitals = !animateVitals;

            button.NormalColor = animateVitals ? new Vector4(0.15f, 0.40f, 0.85f, 1) : new Vector4(0.10f, 0.65f, 0.35f, 1);

            Console.WriteLine($"Animate Vitals: {animateVitals}");
        };

        UIInput input = new(root);

        window.LeftMouseDown += input.PointerDown;
        window.LeftMouseUp += input.PointerUp;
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

                // Update objects
                for (int i = 0; i < worlds.Length; i++)
                {
                    float x = (i % columns - (columns - 1) * 0.5f) * spacing;
                    float z = (i / columns - (rows - 1) * 0.5f) * spacing;
                    float rotation = time * (i % 2 == 0 ? 1.0f : -0.7f) + i * 0.13f;

                    worlds[i] = Matrix4x4.CreateRotationY(rotation) * Matrix4x4.CreateTranslation(x, 0.5f, z);
                }

                commands.Begin();

                profiler.Timestamp(commands, frameIndex, 0);

                commands.SetResourceHeap(resourceHeap);
                commands.SetIndexBuffer(indexBuffer);

                // TLAS Pass
                if (renderMode == 7 && (animate || !tlasBuilt[frameIndex]))
                {
                    tlas.Build(commands, cubeBLAS, groundBLAS, worlds, groundWorld);
                    tlasBuilt[frameIndex] = true;
                }

                // Shadow Map Pass
                if (renderMode == 6 && (animate || !shadowMapBuilt))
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

                commands.SetRenderTarget(swapChain.CurrentRTV, depthBuffer.View);
                commands.ClearRenderTarget(swapChain.CurrentRTV, clearColor);
                commands.ClearDepth(depthBuffer.View);

                commands.SetPipeline(renderMode == 7 ? rayPipeline : pipeline, rootSignature);
                commands.SetRenderSettings(renderMode, wireWidth, ShadowMap.DescriptorIndex, tlas.DescriptorIndex);
                commands.SetGeometry(vertexBufferIndex);
                commands.SetViewport(swapChain.Width, swapChain.Height);
                commands.SetViewProjection(viewProjection);
                commands.SetLightViewProjection(lightViewProjection);

                DrawScene(commands, worlds, groundWorld);



                commands.SetRenderTarget(swapChain.CurrentRTV);
                commands.SetViewport(swapChain.Width, swapChain.Height);


                Vector2 viewportSize = new(swapChain.Width, swapChain.Height);

                ui.Begin(frameIndex, viewportSize);

                Vector4 goldLight = new(0.94f, 0.81f, 0.51f, 1);
                Vector4 goldDark = new(0.41f, 0.25f, 0.10f, 1);
                Vector4 blueLight = new(0.2f, 0.65f, 1, 1);
                Vector4 blueDark = new(0.03f, 0.08f, 0.3f, 1);
                Vector4 greenLight = new(0.3f, 0.8f, 0.6f, 1);
                Vector4 greenDark = new(0.02f, 0.2f, 0.15f, 1);
                Vector4 purpleLight = new(0.7f, 0.35f, 0.9f, 1);
                Vector4 purpleDark = new(0.15f, 0.03f, 0.25f, 1);

                UIShadow goldShadow = new(new Vector4(0, 0, 0, 0.7f), new Vector2(0, 12), 14, 3);
                UIShadow blueShadow = new(new Vector4(0, 0, 0, 0.8f), new Vector2(8, 12), 20, 2);
                UIShadow greenShadow = new(new Vector4(0, 0, 0, 0.6f), new Vector2(0, 16), 24, 4);
                UIShadow purpleShadow = new(new Vector4(0.5f, 0.1f, 0.9f, 0.6f), Vector2.Zero, 24, 6);

                ui.DrawLinearGradient(new(50, 50), new(250, 120), goldLight, goldDark, Vector2.UnitY, new Vector4(16), goldLight, 2, goldShadow);

                ui.DrawRadialGradient(new(350, 50), new(250, 120), blueLight, blueDark, new Vector4(20), shadow: blueShadow);

                ui.DrawLinearGradient(new(650, 50), new(250, 120), greenLight, greenDark, Vector2.One, new Vector4(32, 0, 32, 0), shadow: greenShadow);

                ui.DrawRadialGradient(new(950, 50), new(250, 120), purpleLight, purpleDark, new Vector4(60), shadow: purpleShadow);
                // Clipping test: a scrolling list inside a fixed rectangular viewport.
                Vector2 panelPosition = new(50, 230);
                Vector2 panelSize = new(400, 340);
                Vector2 clipPosition = panelPosition + new Vector2(16, 58);
                Vector2 clipSize = new(panelSize.X - 32, panelSize.Y - 74);
                Vector4 panelColor = new(0.035f, 0.055f, 0.09f, 0.95f);

                ui.DrawRoundedRectangle(panelPosition, panelSize, panelColor, 16);
                ui.DrawLinearGradient(panelPosition, new Vector2(panelSize.X, 44), goldLight, goldDark, Vector2.UnitY, new Vector4(16, 16, 0, 0));

                // Only the list items and their shadows use this clipping rectangle.
                //ui.SetClipRect(clipPosition, clipSize);
                ui.PushClipRect(clipPosition, clipSize);

                float scrollOffset = 75.0f + 70.0f * MathF.Sin(time * 1.2f);

                for (int i = 0; i < 7; i++)
                {
                    Vector2 itemPosition = clipPosition + new Vector2(4, i * 64 - scrollOffset);
                    Vector4 itemStart = i % 2 == 0 ? blueLight : greenLight;
                    Vector4 itemEnd = i % 2 == 0 ? blueDark : greenDark;
                    ui.DrawLinearGradient(itemPosition, new Vector2(clipSize.X - 8, 52), itemStart, itemEnd, Vector2.UnitY, new Vector4(10), goldLight, 1, blueShadow);
                }

                // Restore the viewport clip before drawing the panel border and other UI.
                //ui.ResetClipRect();
                ui.PopClipRect();
                ui.DrawBorder(panelPosition, panelSize, goldLight, 2, 16);
                ui.DrawBorder(clipPosition, clipSize, new Vector4(1, 1, 1, 0.5f), 1);
                ui.DrawCircle(new Vector2(500, 270), 25, goldLight);


                // new test 

                // Nested Clipping Test
                Vector2 parentPosition = new(570, 250);
                Vector2 parentSize = new(280, 200);

                Vector2 childPosition = new(730, 330);
                Vector2 childSize = new(190, 170);

                ui.DrawRoundedRectangle(parentPosition, parentSize, panelColor, 12);

                ui.PushClipRect(parentPosition, parentSize);

                ui.DrawLinearGradient(new(582, 262), new(250, 48), goldLight, goldDark, Vector2.UnitY, new Vector4(8));

                ui.PushClipRect(childPosition, childSize);

                ui.DrawRadialGradient(new(680, 300), new(290, 240), purpleLight, purpleDark, new Vector4(14), shadow: purpleShadow);

                ui.PopClipRect();

                ui.DrawRoundedRectangle(new(590, 400), new(100, 36), greenLight, 8);

                ui.PopClipRect();

                ui.DrawBorder(parentPosition, parentSize, goldLight, 2);
                ui.DrawBorder(childPosition, childSize, new Vector4(1, 1, 1, 0.65f), 2);




                // Inner Shadow Test
                UIShadow insetShadow = new(new Vector4(0, 0, 0, 0.85f), new Vector2(0, 10), 12, 3);
                UIShadow insetGlow = new(new Vector4(0.3f, 0.1f, 1, 0.9f), Vector2.Zero, 18, 4);

                // Normal Button
                ui.DrawLinearGradient(new(950, 250), new(250, 100), goldLight, goldDark, Vector2.UnitY, new Vector4(16), goldLight, 2, goldShadow);

                // Pressed Button
                ui.DrawLinearGradient(new(950, 380), new(250, 100), goldLight, goldDark, Vector2.UnitY, new Vector4(16), goldLight, 2, innerShadow: insetShadow);

                // Inner Glow
                ui.DrawRoundedRectangle(new(950, 510), new(250, 100), purpleDark, 20, purpleLight, 2, innerShadow: insetGlow);





                // Angular Gradient Test
                float angularRotation = time * 0.9f % MathF.Tau;

                // Static Angular Gradient
                ui.DrawAngularGradient(new(480, 540), new(150, 150), goldLight, goldDark, 0, new Vector4(75), goldLight, 2, goldShadow);

                // Animated Angular Gradient
                ui.DrawAngularGradient(new(660, 540), new(150, 150), blueLight, blueDark, angularRotation, new Vector4(75), blueLight, 2, blueShadow);

                // Angular Gradient with Inner Shadow
                ui.DrawAngularGradient(new(830, 550), new(100, 120), purpleLight, purpleDark, MathF.PI / 4, new Vector4(16), purpleLight, 2, innerShadow: insetShadow);




                // First UI Controls
                // Retained Mode UI
                if (animateVitals)
                {
                    healthBar.Value = 0.5f + MathF.Sin(time * 1.4f) * 0.45f;
                    manaBar.Value = 0.65f + MathF.Cos(time) * 0.25f;
                }

                hud.Transform = Matrix4x4.CreateTranslation(-160, -50, 0) * Matrix4x4.CreateRotationY(MathF.Sin(time) * 0.65f) * Matrix4x4.CreateRotationZ(MathF.Sin(time * 0.7f) * 0.06f);

                input.Move(window.TryGetMousePosition(out Vector2 mousePosition) ? mousePosition : null);

                root.Render(ui);

                ui.End(commands);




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