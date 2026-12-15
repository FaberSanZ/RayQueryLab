using RayQueryLab.Animation;
using RayQueryLab.Geometry;
using RayQueryLab.Graphics;
using RayQueryLab.Graphs;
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
    private enum Lab { UI, Scene, Terrain }

    public static void Main()
    {
        const int cubeCount = 1000;
        const bool animate = true;
        const float spacing = 1.6f;
        const int sceneViewportWidth = 912;
        const uint vertexBufferIndex = 0;
        const uint terrainDescriptorIndex = 7;

        Matrix4x4[] worlds = new Matrix4x4[cubeCount];
        int columns = (int)Math.Ceiling(Math.Sqrt(cubeCount));
        int rows = (cubeCount + columns - 1) / columns;
        float sceneSize = MathF.Max(10.0f, Math.Max(columns, rows) * spacing + 2.0f);
        Matrix4x4 groundWorld = Matrix4x4.CreateScale(sceneSize / 10.0f, 1.0f, sceneSize / 10.0f);

        // Hustle-inspired palette
        Vector4 appBg = C(10, 36, 79), panelBg = C(10, 16, 25), panelBorder = C(36, 56, 84);
        Vector4 textPrimary = C(238, 244, 250), textMuted = C(153, 169, 189), textDark = C(6, 25, 23);
        Vector4 hustlePrimary = C(38, 211, 173), hustleHover = C(78, 226, 194), hustlePressed = C(18, 145, 120), hustleBorder = C(60, 220, 185);
        Vector4 controlDark = C(19, 29, 44), controlBorder = C(49, 73, 108), sliderTrack = C(27, 41, 62), sliderThumb = C(228, 242, 238);
        Vector4 healthStart = C(239, 73, 73), healthEnd = C(217, 54, 61), manaStart = C(52, 168, 255), manaEnd = C(39, 143, 232);
        Vector4 goldColor = C(255, 204, 128), purpleColor = C(180, 155, 255);
        Color4 clearColor = new(appBg.X, appBg.Y, appBg.Z, appBg.W);

        // Graphics device and frame resources
        using GameWindow window = new("Xultaik - Graphics Lab | DirectX 12", 1280, 720);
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

        // Graphics pipelines
        byte[] vertexShader = ShaderCompiler.Compile("Triangle.hlsl", "VSMain", "vs_6_6");
        byte[] pixelShader = ShaderCompiler.Compile("Triangle.hlsl", "PSMain", "ps_6_6");
        byte[] rayQueryShader = ShaderCompiler.Compile("Triangle.hlsl", "PSRayQuery", "ps_6_6");
        byte[] terrainVS = ShaderCompiler.Compile("Terrain.hlsl", "VSMain", "vs_6_6");
        byte[] terrainPS = ShaderCompiler.Compile("Terrain.hlsl", "PSMain", "ps_6_6");
        using RootSignature rootSignature = new(graphics.Device);
        using PipelineState pipeline = new(graphics.Device, rootSignature, vertexShader, pixelShader, swapChain.Format);
        using PipelineState shadowPipeline = new(graphics.Device, rootSignature, vertexShader, [], swapChain.Format, depthOnly: true);
        using PipelineState rayPipeline = new(graphics.Device, rootSignature, vertexShader, rayQueryShader, swapChain.Format);
        using PipelineState terrainPipeline = new(graphics.Device, rootSignature, terrainVS, terrainPS, swapChain.Format);

        // Cube and ground geometry (unchanged)
        Vertex[] vertices =
        [
            new(new Vector3(-0.5f, -0.5f, -0.5f), new Vector3(1.0f, 0.2f, 0.2f)),
            new(new Vector3( 0.5f, -0.5f, -0.5f), new Vector3(0.2f, 1.0f, 0.2f)),
            new(new Vector3( 0.5f,  0.5f, -0.5f), new Vector3(0.2f, 0.2f, 1.0f)),
            new(new Vector3(-0.5f,  0.5f, -0.5f), new Vector3(1.0f, 1.0f, 0.2f)),
            new(new Vector3(-0.5f, -0.5f,  0.5f), new Vector3(1.0f, 0.2f, 1.0f)),
            new(new Vector3( 0.5f, -0.5f,  0.5f), new Vector3(0.2f, 1.0f, 1.0f)),
            new(new Vector3( 0.5f,  0.5f,  0.5f), new Vector3(1.0f, 1.0f, 1.0f)),
            new(new Vector3(-0.5f,  0.5f,  0.5f), new Vector3(1.0f, 0.5f, 0.2f)),
            new(new Vector3(-5, 0, -5), new Vector3(0.3f)),
            new(new Vector3( 5, 0, -5), new Vector3(0.3f)),
            new(new Vector3( 5, 0,  5), new Vector3(0.3f)),
            new(new Vector3(-5, 0,  5), new Vector3(0.3f))
        ];
        uint[] indices =
        [
            0, 2, 1, 0, 3, 2, 4, 5, 6, 4, 6, 7,
            0, 4, 7, 0, 7, 3, 1, 2, 6, 1, 6, 5,
            3, 7, 6, 3, 6, 2, 0, 1, 5, 0, 5, 4,
            8, 10, 9, 8, 11, 10
        ];

        // Shared descriptor heap: 0 geometry, 1 shadow, 2-4 TLAS, 5-6 Slug, 7 terrain.
        using DescriptorHeap resourceHeap = new(graphics.Device, DescriptorHeapType.ConstantBufferViewShaderResourceViewUnorderedAccessView, 1024, true);
        using StructuredBuffer<Vertex> vertexBuffer = new(graphics.Device, vertices);
        using StructuredBuffer<uint> indexBuffer = new(graphics.Device, indices);
        vertexBuffer.CreateSRV(graphics.Device, resourceHeap.GetCpuHandle((int)vertexBufferIndex));


        const uint reflectionIndexDescriptor = 20;

        indexBuffer.CreateSRV(graphics.Device, resourceHeap.GetCpuHandle((int)reflectionIndexDescriptor));

        var terrain = TerrainMesh.Create(20.0f, 256);
        using StructuredBuffer<Vertex> terrainVertices = new(graphics.Device, terrain.Vertices);
        using StructuredBuffer<uint> terrainIndices = new(graphics.Device, terrain.Indices);
        terrainVertices.CreateSRV(graphics.Device, resourceHeap.GetCpuHandle((int)terrainDescriptorIndex));
        Console.WriteLine($"Terrain: {terrain.Vertices.Length:N0} vertices | {terrain.Indices.Length / 3:N0} triangles");

        using DepthBuffer depthBuffer = new(graphics.Device, swapChain.Width, swapChain.Height);
        using ShadowMap shadowMap = new(graphics.Device, resourceHeap, 2048);
        using GpuProfiler profiler = new(graphics.Device, queue, SwapChain.BufferCount);

        // Ray tracing: only the original cube/ground scene uses these acceleration structures.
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

        // Cameras: the dedicated 3D labs reserve the right side for the inspector.
        int labViewportWidth = Math.Min(sceneViewportWidth, swapChain.Width);
        float aspectRatio = swapChain.Width / (float)swapChain.Height;
        float labAspectRatio = labViewportWidth / (float)swapChain.Height;
        Vector3 cameraPosition = new(sceneSize * 0.8f, sceneSize * 0.8f, sceneSize * 0.95f);

        Matrix4x4 view = Matrix4x4.CreateLookAt(cameraPosition, new Vector3(0, 0.5f, 0), Vector3.UnitY); Matrix4x4 viewProjection = view * Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI / 3, aspectRatio, 0.1f, sceneSize * 5);
        Matrix4x4 labViewProjection = view * Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI / 3, labAspectRatio, 0.1f, sceneSize * 5);
        Matrix4x4 terrainProjection = Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI / 3, labAspectRatio, 0.1f, 100);
        Vector3 lightDirection = Vector3.Normalize(new Vector3(-0.5f, 1, 0.4f));
        Matrix4x4 lightView = Matrix4x4.CreateLookAt(lightDirection * sceneSize * 1.5f, Vector3.Zero, Vector3.UnitY);
        Matrix4x4 lightViewProjection = lightView * Matrix4x4.CreateOrthographic(sceneSize * 1.6f, sceneSize * 1.6f, 0.1f, sceneSize * 4);

        // Independent state for each lab. No keyboard shortcuts are required.
        Lab activeLab = Lab.UI;
        uint renderMode = 0, terrainRenderMode = 0;
        float sceneWireWidth = 1.5f, terrainWireWidth = 0.5f;
        float terrainYaw = 0.72f, terrainDistance = 27.0f;
        bool showScene = false, animateText = true;
        float textTime = 0;

        using var ui = new UIRenderer(graphics.Device, swapChain.Format);
        string fontPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "arial.ttf");
        SlugFont font = new(fontPath);
        using var slug = new SlugTextRenderer(graphics.Device, queue, fence, resourceHeap, swapChain.Format, font);

        // UI construction helpers. All coordinates are in the parent's local space.
        UIContainer root = new() { Size = new Vector2(swapChain.Width, swapChain.Height) };
        UIContainer CreatePanel(UIContainer parent, Vector2 position, Vector2 size)
        {
            UIContainer result = new() { Position = position, Size = size, BackgroundColor = panelBg, BorderColor = panelBorder, BorderThickness = 1, CornerRadius = 8 };
            parent.Add(result);
            return result;
        }

        UITextBlock Label(UIContainer parent, string text, Vector2 position, Vector2 size, float fontSize, Vector4 color, UIHorizontalAlignment alignment = UIHorizontalAlignment.Left)
        {
            UITextBlock result = new() { Text = text, Position = position, Size = size, FontSize = fontSize, TextColor = color, HorizontalAlignment = alignment };
            parent.Add(result);
            return result;
        }

        UIButton Button(UIContainer parent, string text, Vector2 position, Vector2 size, Action? clicked = null, bool primary = false)
        {
            UIButton result = new() { Text = text, Position = position, Size = size, FontSize = 16, TextColor = primary ? textDark : textPrimary, NormalColor = primary ? hustlePrimary : controlDark, HoverColor = primary ? hustleHover : controlBorder, PressedColor = hustlePressed, BorderColor = primary ? hustleBorder : controlBorder, CornerRadius = 5 };
            if (clicked != null) result.Clicked += clicked;
            parent.Add(result);
            return result;
        }

        UISlider Slider(UIContainer parent, Vector2 position, Vector2 size, float value)
        {
            UISlider result = new() { Position = position, Size = size, Value = value, TrackColor = sliderTrack, FillColor = hustlePrimary, ThumbColor = sliderThumb };
            parent.Add(result);
            return result;
        }

        void Divider(UIContainer parent, float y, float width)
        {
            parent.Add(new UIContainer { Position = new Vector2(16, y), Size = new Vector2(width, 1), BackgroundColor = panelBorder, CornerRadius = 0 });
        }

        void SetSelected(UIButton button, bool selected)
        {
            button.NormalColor = selected ? hustlePrimary : controlDark;
            button.HoverColor = selected ? hustleHover : controlBorder;
            button.TextColor = selected ? textDark : textPrimary;
            button.BorderColor = selected ? hustleBorder : controlBorder;
        }

        void ModeButtons(UIContainer parent, (string Text, uint Mode)[] modes, Action<uint> changed, uint initialMode)
        {
            List<(uint Mode, UIButton Button)> buttons = new();
            void Select(uint mode)
            {
                changed(mode);
                foreach (var item in buttons) SetSelected(item.Button, item.Mode == mode);
            }

            for (int i = 0; i < modes.Length; i++)
            {
                uint mode = modes[i].Mode;
                UIButton button = Button(parent, modes[i].Text, new Vector2(16 + i % 2 * 148, 82 + i / 2 * 42), new Vector2(140, 34), () => Select(mode));
                buttons.Add((mode, button));
            }
            Select(initialMode);
        }

        // Navigation and page roots
        UIContainer uiPage = new() { Size = root.Size };
        UIContainer scenePage = new() { Size = root.Size, IsVisible = false };
        UIContainer terrainPage = new() { Size = root.Size, IsVisible = false };
        root.Add(uiPage);
        root.Add(scenePage);
        root.Add(terrainPage);
        Label(root, "XULTAIK / GRAPHICS LAB", new(48, 22), new(580, 30), 15, hustlePrimary);
        List<(Lab Lab, UIButton Button)> navigation = new();
        void SelectLab(Lab lab)
        {
            activeLab = lab;
            uiPage.IsVisible = lab == Lab.UI;
            scenePage.IsVisible = lab == Lab.Scene;
            terrainPage.IsVisible = lab == Lab.Terrain;
            foreach (var item in navigation) SetSelected(item.Button, item.Lab == lab);
        }

        (string Text, Lab Lab)[] pages = [("UI Playground", Lab.UI), ("Scene 3D", Lab.Scene), ("Terrain Lab", Lab.Terrain)];
        for (int i = 0; i < pages.Length; i++)
        {
            Lab lab = pages[i].Lab;
            UIButton nav = Button(root, pages[i].Text, new(704 + i * 180, 20), new(168, 38), () => SelectLab(lab));
            navigation.Add((lab, nav));
        }
        SelectLab(Lab.UI);

        // UI Playground: keep the original controls and Slug animation examples.
        Label(uiPage, "Slug Text Rendering", new(48, 65), new(800, 48), 46, textPrimary);
        Label(uiPage, "DirectX 12 / C# / HLSL / GPU vector typography", new(48, 113), new(800, 24), 16, textMuted);
        UIContainer panel = CreatePanel(uiPage, new(48, 156), new(464, 488));
        UIContainer typographyPanel = CreatePanel(uiPage, new(544, 156), new(688, 488));


        typographyPanel.IsVisible = false;

        AnimationCurve animationCurve = new(
            new CurveKey(0.0f, 0.0f),
            new CurveKey(0.3f, 0.8f),
            new CurveKey(0.6f, 0.4f),
            new CurveKey(1.0f, 1.0f)
        );

        UICurveEditor curveEditor = new(animationCurve)
        {
            Position = new Vector2(544, 156),
            Size = new Vector2(688, 488)
        };

        uiPage.Add(curveEditor);



        panel.IsVisible = false;
        typographyPanel.IsVisible = false;
        curveEditor.IsVisible = false;

        NodeGraph materialGraph = new();

        GraphNode colorNode = new("Base Color", new Vector2(40, 60));
        GraphPort colorOutput = colorNode.AddOutput("Color", GraphPortType.Float3);

        GraphNode tintNode = new("Tint", new Vector2(40, 210));
        GraphPort tintOutput = tintNode.AddOutput("Color", GraphPortType.Float3);

        GraphNode multiplyNode = new("Multiply", new Vector2(340, 110));
        GraphPort multiplyA = multiplyNode.AddInput("A", GraphPortType.Float3);
        GraphPort multiplyB = multiplyNode.AddInput("B", GraphPortType.Float3);
        GraphPort multiplyOutput = multiplyNode.AddOutput("Result", GraphPortType.Float3);

        GraphNode roughnessNode = new("Roughness", new Vector2(340, 300));
        GraphPort roughnessOutput = roughnessNode.AddOutput("Value", GraphPortType.Float);

        GraphNode materialNode = new("PBR Material", new Vector2(720, 110));
        GraphPort baseColorInput = materialNode.AddInput("Base Color", GraphPortType.Float3);
        GraphPort roughnessInput = materialNode.AddInput("Roughness", GraphPortType.Float);
        materialNode.AddInput("Metallic", GraphPortType.Float);
        materialNode.AddInput("Normal", GraphPortType.Float3);
        materialNode.AddInput("Emission", GraphPortType.Float3);

        materialGraph.AddNode(colorNode);
        materialGraph.AddNode(tintNode);
        materialGraph.AddNode(multiplyNode);
        materialGraph.AddNode(roughnessNode);
        materialGraph.AddNode(materialNode);

        materialGraph.Connect(colorOutput, multiplyA);
        materialGraph.Connect(tintOutput, multiplyB);
        materialGraph.Connect(multiplyOutput, baseColorInput);
        materialGraph.Connect(roughnessOutput, roughnessInput);

        UINodeGraph nodeGraph = new(materialGraph)
        {
            Position = new Vector2(48, 156),
            Size = new Vector2(1184, 488)
        };

        uiPage.Add(nodeGraph);



        Label(panel, "Interactive controls", new(24, 18), new(416, 30), 23, textPrimary);
        Label(panel, "SDF geometry / Hustle-inspired palette", new(24, 48), new(416, 22), 13, textMuted);
        UIButton resetButton = Button(panel, "Reset settings", new(24, 82), new(416, 42), primary: true);
        resetButton.FontSize = 18;

        UICheckBox checkBox = new() { Position = new(24, 144), Size = new(26), IsChecked = true, CheckedColor = C(16, 128, 104), UncheckedColor = controlDark, BorderColor = controlBorder, CornerRadius = 4 };
        UIToggleSwitch toggleSwitch = new() { Position = new(244, 143), Size = new(58, 28), IsChecked = false, CheckedColor = hustlePrimary, UncheckedColor = sliderTrack, ThumbColor = textPrimary };
        panel.Add(checkBox);
        panel.Add(toggleSwitch);
        Label(panel, "Show mana", new(62, 144), new(160, 26), 15, textPrimary);
        Label(panel, "Scene 3D", new(314, 143), new(110, 28), 15, textPrimary);
        UISlider slider = Slider(panel, new(24, 216), new(416, 28), 0.8f);
        Label(panel, "Health amount", new(24, 188), new(250, 24), 16, textMuted);
        UITextBlock healthValueLabel = Label(panel, "80%", new(300, 188), new(140, 24), 18, hustlePrimary, UIHorizontalAlignment.Right);

        UIProgressBar healthBar = new() { Position = new(24, 294), Size = new(416, 20), Padding = 3, Value = slider.Value, TrackColor = controlDark, BorderColor = controlBorder, StartColor = healthStart, EndColor = healthEnd };
        UIProgressBar manaBar = new() { Position = new(24, 363), Size = new(416, 20), Padding = 3, Value = 0.65f, TrackColor = controlDark, BorderColor = controlBorder, StartColor = manaStart, EndColor = manaEnd };
        panel.Add(healthBar);
        panel.Add(manaBar);
        Label(panel, "Health", new(24, 268), new(200, 22), 16, textPrimary);
        UITextBlock manaLabel = Label(panel, "Mana", new(24, 337), new(200, 22), 16, textPrimary);
        Divider(panel, 418, 432);
        Label(panel, "Retained Mode UI", new(24, 432), new(210, 34), 14, textMuted);
        UIButton animationButton = Button(panel, "Pause animations", new(246, 432), new(194, 34));
        animationButton.Clicked += () =>
        {
            animateText = !animateText;
            animationButton.Text = animateText ? "Pause animations" : "Resume animations";
        };

        slider.ValueChanged += value => { healthBar.Value = value; healthValueLabel.Text = $"{value * 100:0}%"; };
        checkBox.CheckedChanged += value => { manaBar.IsVisible = value; manaLabel.IsVisible = value; };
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
            healthValueLabel.Text = "80%";
            manaBar.Value = 0.65f;
            checkBox.IsChecked = true;
            toggleSwitch.IsChecked = false;
            animateText = true;
            textTime = 0;
            animationButton.Text = "Pause animations";
        };

        // Typography is now entirely part of the UI tree, including animated labels.
        Label(typographyPanel, "Typography", new(24, 18), new(640, 30), 23, textPrimary);
        Label(typographyPanel, "Quadratic Bezier outlines / No bitmap atlas", new(24, 48), new(640, 22), 13, textMuted);
        Label(typographyPanel, "KARIO", new(24, 76), new(310, 78), 68, goldColor);
        Label(typographyPanel, "68 px / Gold", new(24, 154), new(310, 24), 14, textMuted);
        Label(typographyPanel, "Vector text", new(350, 82), new(310, 66), 38, hustlePrimary);
        Label(typographyPanel, "38 px / Teal", new(350, 154), new(310, 24), 14, textMuted);
        Divider(typographyPanel, 190, 656);
        Label(typographyPanel, "Z rotation", new(24, 200), new(284, 24), 14, textMuted);
        Label(typographyPanel, "Y rotation / 3D", new(350, 200), new(310, 24), 14, textMuted);
        UITextBlock rotateZ = Label(typographyPanel, "ROTATION Z", new(24, 230), new(284, 70), 34, textPrimary, UIHorizontalAlignment.Center);
        UITextBlock rotateY = Label(typographyPanel, "3D TEXT", new(350, 230), new(310, 70), 44, purpleColor, UIHorizontalAlignment.Center);
        Divider(typographyPanel, 326, 656);
        Label(typographyPanel, "Animated size", new(24, 336), new(284, 24), 14, textMuted);
        Label(typographyPanel, "Animated opacity", new(350, 336), new(310, 24), 14, textMuted);
        UITextBlock scaleText = Label(typographyPanel, "Scale", new(24, 375), new(284, 70), 38, textPrimary, UIHorizontalAlignment.Center);
        UITextBlock fadeText = Label(typographyPanel, "Fade", new(350, 375), new(310, 70), 40, hustlePrimary, UIHorizontalAlignment.Center);
        Label(typographyPanel, "12 px / ABC abc 0123456789", new(24, 450), new(640, 24), 12, textMuted);
        Label(uiPage, "SDF CONTROLS + SLUG VECTOR TEXT", new(48, 662), new(600, 32), 14, textMuted);
        Label(uiPage, "2 UI draw calls / C# / DX12 / HLSL", new(720, 662), new(512, 32), 14, textMuted, UIHorizontalAlignment.Right);

        // Scene 3D lab: all eight existing render modes are accessible through buttons.
        Label(scenePage, "Scene 3D", new(48, 65), new(800, 48), 40, textPrimary);
        Label(scenePage, "100 animated cubes / Raster and Ray Query", new(48, 113), new(800, 24), 16, textMuted);
        UIContainer sceneInspector = CreatePanel(scenePage, new(928, 150), new(320, 480));
        Label(sceneInspector, "Scene settings", new(16, 14), new(288, 32), 22, textPrimary);
        Label(sceneInspector, "Render mode", new(16, 52), new(288, 24), 14, textMuted);
        ModeButtons(sceneInspector, [("Lambert", 0u), ("Barycentrics", 1u), ("Wireframe", 2u), ("Overlay", 3u), ("Normals", 4u), ("Unlit", 5u), ("Shadow map", 6u), ("Ray Query", 7u)], mode => renderMode = mode, 0);
        Divider(sceneInspector, 258, 288);
        Label(sceneInspector, "Wire width", new(16, 272), new(180, 24), 15, textPrimary);
        UITextBlock sceneWireLabel = Label(sceneInspector, "1.50 px", new(196, 272), new(108, 24), 15, hustlePrimary, UIHorizontalAlignment.Right);
        UISlider sceneWire = Slider(sceneInspector, new(16, 300), new(288, 28), (sceneWireWidth - 0.5f) / 7.5f);
        sceneWire.ValueChanged += value => { sceneWireWidth = 0.5f + value * 7.5f; sceneWireLabel.Text = $"{sceneWireWidth:F2} px"; };
        Button(sceneInspector, "Reset wire width", new(16, 348), new(288, 36), () => sceneWire.Value = (1.5f - 0.5f) / 7.5f);
        Button(sceneInspector, "Ray Traced Reflections", new(16, 394), new(288, 36), () => renderMode = 15);
        Label(sceneInspector, "Shadow map and DXR are available", new(16, 402), new(288, 24), 13, textMuted);
        Label(sceneInspector, "only in the original cube scene.", new(16, 426), new(288, 24), 13, textMuted);
        Label(scenePage, "100 cubes / Vertex Pulling / GPU Profiler", new(48, 662), new(850, 32), 15, textMuted);

        // Terrain lab: a single indexed draw, six modes, independent camera and wire width.
        Label(terrainPage, "GPU Terrain Deformation", new(48, 65), new(850, 48), 40, textPrimary);
        Label(terrainPage, "GPU Pro 360 / Chapter 18 / Analytical prototype", new(48, 113), new(850, 24), 16, textMuted);
        UIContainer terrainInspector = CreatePanel(terrainPage, new(928, 150), new(320, 530));
        Label(terrainInspector, "Terrain settings", new(16, 14), new(288, 32), 22, textPrimary);
        Label(terrainInspector, "Render mode", new(16, 52), new(288, 24), 14, textMuted);
        ModeButtons(terrainInspector, [("Shaded", 0u), ("Barycentrics", 1u), ("Wireframe", 2u), ("Overlay", 3u), ("Normals", 4u), ("Unlit", 5u)], mode => terrainRenderMode = mode, 0);
        Divider(terrainInspector, 214, 288);
        Label(terrainInspector, "Camera orbit", new(16, 224), new(180, 24), 15, textPrimary);
        UITextBlock orbitLabel = Label(terrainInspector, "41 deg", new(196, 224), new(108, 24), 15, hustlePrimary, UIHorizontalAlignment.Right);
        UISlider orbitSlider = Slider(terrainInspector, new(16, 252), new(288, 28), (terrainYaw + MathF.PI) / (2 * MathF.PI));
        orbitSlider.ValueChanged += value => { terrainYaw = -MathF.PI + value * (2 * MathF.PI); orbitLabel.Text = $"{terrainYaw * 180 / MathF.PI:0} deg"; };
        Label(terrainInspector, "Camera distance", new(16, 286), new(180, 24), 15, textPrimary);
        UITextBlock distanceLabel = Label(terrainInspector, "27.0 m", new(196, 286), new(108, 24), 15, hustlePrimary, UIHorizontalAlignment.Right);
        UISlider zoomSlider = Slider(terrainInspector, new(16, 314), new(288, 28), (terrainDistance - 23) / 22);
        zoomSlider.ValueChanged += value => { terrainDistance = 23 + value * 22; distanceLabel.Text = $"{terrainDistance:F1} m"; };
        Label(terrainInspector, "Wire width", new(16, 348), new(180, 24), 15, textPrimary);
        UITextBlock terrainWireLabel = Label(terrainInspector, "0.50 px", new(196, 348), new(108, 24), 15, hustlePrimary, UIHorizontalAlignment.Right);
        UISlider terrainWire = Slider(terrainInspector, new(16, 376), new(288, 28), (terrainWireWidth - 0.5f) / 7.5f);
        terrainWire.ValueChanged += value => { terrainWireWidth = 0.5f + value * 7.5f; terrainWireLabel.Text = $"{terrainWireWidth:F2} px"; };
        Button(terrainInspector, "Reset view", new(16, 416), new(288, 36), () =>
        {
            orbitSlider.Value = (0.72f + MathF.PI) / (2 * MathF.PI);
            zoomSlider.Value = (27.0f - 23) / 22;
            terrainWire.Value = 0;
        });
        Label(terrainInspector, "Static analytical depressions", new(16, 464), new(288, 24), 13, textMuted);
        Label(terrainInspector, "Depth / radius: fixed in Terrain.hlsl", new(16, 488), new(288, 24), 13, textMuted);
        Label(terrainPage, $"{terrain.Vertices.Length:N0} vertices / {terrain.Indices.Length / 3:N0} triangles", new(48, 650), new(850, 24), 16, textPrimary);
        Label(terrainPage, "20 x 20 m / 256 x 256 grid / 1 terrain draw call", new(48, 678), new(850, 24), 14, textMuted);

        // Mouse input is shared by every lab. Hidden pages do not receive input.
        UIInput input = new(root);
        Vector2 ToUIPosition(Vector2 position) => new(position.X * swapChain.Width / Math.Max(window.Width, 1), position.Y * swapChain.Height / Math.Max(window.Height, 1));
        window.LeftMouseDown += position => input.PointerDown(ToUIPosition(position));
        window.LeftMouseUp += position => input.PointerUp(ToUIPosition(position));
        window.MouseCaptureLost += input.Cancel;

        Stopwatch timer = Stopwatch.StartNew();
        float previousTime = 0;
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
                input.Move(window.TryGetMousePosition(out Vector2 mousePosition, input.HasCapture) ? ToUIPosition(mousePosition) : null);

                bool drawTerrain = activeLab == Lab.Terrain;
                bool drawScene = activeLab == Lab.Scene || (activeLab == Lab.UI && showScene);
                // Separate profiling buckets: scene 0-7, terrain 8-13, UI-only 14.
                uint profileMode = drawTerrain ? 8u + terrainRenderMode : drawScene ? renderMode : 14u;
                profiler.ReadCompletedFrame(frameIndex, profileMode);

                CommandBuffer commands = frame.Commands;
                ID3D12Resource backBuffer = swapChain.CurrentBackBuffer;
                TopLevelAS tlas = topLevels[frameIndex];
                float time = (float)timer.Elapsed.TotalSeconds;

                // Delta time is clamped to avoid large jumps when the window is minimized or the debugger is paused.
                float deltaTime = MathF.Max(time - previousTime, 0);
                previousTime = time;
                profiler.UpdateFrameTime(deltaTime);


                if (activeLab == Lab.UI && animateText) textTime += deltaTime;

                if (activeLab == Lab.UI)
                {
                    rotateZ.Transform = AroundCenter(rotateZ.Size, Matrix4x4.CreateRotationZ(-0.22f + MathF.Sin(textTime * 1.2f) * 0.10f));
                    rotateY.Transform = AroundCenter(rotateY.Size, Matrix4x4.CreateRotationY(MathF.Sin(textTime * 1.3f) * 0.85f));
                    scaleText.FontSize = 38 + MathF.Sin(textTime * 2) * 14;
                    fadeText.TextColor = new Vector4(hustlePrimary.X, hustlePrimary.Y, hustlePrimary.Z, 0.65f + MathF.Sin(textTime * 1.8f) * 0.35f);
                }

                // CPU-side animation only. Never record GPU draws before Begin().
                if (drawScene)
                {
                    float sceneTime = animate ? time : 0;
                    for (int i = 0; i < worlds.Length; i++)
                    {
                        float x = (i % columns - (columns - 1) * 0.5f) * spacing;
                        float z = (i / columns - (rows - 1) * 0.5f) * spacing;
                        float rotation = sceneTime * (i % 2 == 0 ? 1.0f : -0.7f) + i * 0.13f;
                        worlds[i] = Matrix4x4.CreateRotationY(rotation) * Matrix4x4.CreateTranslation(x, 0.5f, z);
                    }
                }

                // Begin recording the frame before any GPU commands.
                commands.Begin();
                profiler.Timestamp(commands, frameIndex, 0);
                commands.SetResourceHeap(resourceHeap);

                if (drawScene && (renderMode == 7 || renderMode == 15) && (animate || !tlasBuilt[frameIndex]))
                {
                    tlas.Build(commands, cubeBLAS, groundBLAS, worlds, groundWorld);
                    tlasBuilt[frameIndex] = true;
                }

                if (drawScene && renderMode == 6 && (animate || !shadowMapBuilt))
                {
                    shadowMap.BeginWrite(commands);
                    commands.SetRenderTarget(default, shadowMap.View);
                    commands.ClearDepth(shadowMap.View);
                    commands.SetPipeline(shadowPipeline, rootSignature);
                    commands.SetViewport(shadowMap.Size, shadowMap.Size);
                    commands.SetIndexBuffer(indexBuffer);
                    commands.SetGeometry(vertexBufferIndex);
                    commands.SetViewProjection(lightViewProjection);
                    DrawScene(commands, worlds, groundWorld);
                    shadowMap.EndWrite(commands);
                    shadowMapBuilt = true;
                }
                profiler.Timestamp(commands, frameIndex, 1);

                // Main pass: transition and clear the back buffer before drawing.
                commands.BeginRenderTarget(backBuffer);
                commands.SetRenderTarget(swapChain.CurrentRTV);
                commands.ClearRenderTarget(swapChain.CurrentRTV, clearColor);
                commands.SetViewport(swapChain.Width, swapChain.Height);

                if (drawTerrain)
                {
                    const float pitch = 0.56f;
                    float horizontalDistance = terrainDistance * MathF.Cos(pitch);
                    Vector3 eye = new(MathF.Sin(terrainYaw) * horizontalDistance, terrainDistance * MathF.Sin(pitch), MathF.Cos(terrainYaw) * horizontalDistance);
                    Matrix4x4 terrainViewProjection = Matrix4x4.CreateLookAt(eye, Vector3.Zero, Vector3.UnitY) * terrainProjection;
                    commands.SetRenderTarget(swapChain.CurrentRTV, depthBuffer.View);
                    commands.ClearDepth(depthBuffer.View);
                    commands.SetViewport(labViewportWidth, swapChain.Height);
                    commands.SetPipeline(terrainPipeline, rootSignature);
                    commands.SetRenderSettings(terrainRenderMode, terrainWireWidth, 0, 0);
                    commands.SetGeometry(terrainDescriptorIndex);
                    commands.SetIndexBuffer(terrainIndices);
                    commands.SetViewProjection(terrainViewProjection);
                    commands.SetTransform(Matrix4x4.Identity);
                    commands.DrawIndexed(terrainIndices.Count);
                }
                else if (drawScene)
                {
                    commands.SetRenderTarget(swapChain.CurrentRTV, depthBuffer.View);
                    commands.ClearDepth(depthBuffer.View);
                    commands.SetViewport(activeLab == Lab.Scene ? labViewportWidth : swapChain.Width, swapChain.Height);
                    commands.SetPipeline(renderMode == 7 || renderMode == 15 ? rayPipeline : pipeline, rootSignature);
                    commands.SetRenderSettings(renderMode, sceneWireWidth, ShadowMap.DescriptorIndex, tlas.DescriptorIndex);
                    commands.SetGeometry(vertexBufferIndex);
                    commands.SetIndexBuffer(indexBuffer);
                    commands.SetViewProjection(activeLab == Lab.Scene ? labViewProjection : viewProjection);
                    commands.SetLightViewProjection(lightViewProjection);
                    commands.SetCameraPosition(cameraPosition);
                    DrawScene(commands, worlds, groundWorld);
                }

                profiler.Timestamp(commands, frameIndex, 2);

                // UI Pass
                commands.SetRenderTarget(swapChain.CurrentRTV);
                commands.SetViewport(swapChain.Width, swapChain.Height);

                Vector2 viewportSize = new(swapChain.Width, swapChain.Height);

                slug.Begin(frameIndex, viewportSize);
                ui.Begin(frameIndex, viewportSize, slug);

                root.Render(ui);

                // Performance HUD
                Vector4 profilerColor = C(238, 244, 250);
                Vector4 profilerAccent = C(38, 211, 173);

                slug.DrawText($"FPS: {profiler.FPS:F1} | Frame: {profiler.FrameMs:F2} ms | GPU: {profiler.GpuMs:F3} ms", new(32, 22), 14, profilerAccent);

                if (activeLab == Lab.Scene)
                {
                    string prepassName = renderMode is 7 or 15 ? "TLAS pass" : renderMode == 6 ? "Shadow pass" : "Prepass";

                    ulong blasBytes = cubeBLAS.ResultSize + groundBLAS.ResultSize;
                    ulong blasScratch = cubeBLAS.ScratchSize + groundBLAS.ScratchSize;

                    ulong tlasBytes = 0;
                    ulong tlasScratch = 0;
                    ulong instanceBytes = 0;

                    foreach (TopLevelAS accelerationStructure in topLevels)
                    {
                        tlasBytes += accelerationStructure.ResultSize;
                        tlasScratch += accelerationStructure.ScratchSize;
                        instanceBytes += accelerationStructure.InstanceBufferSize;
                    }

                    uint sceneTriangles = cubeBLAS.TriangleCount * (uint)worlds.Length + groundBLAS.TriangleCount;

                    float hudX = 32;
                    float hudY = 164;
                    float lineHeight = 21;

                    slug.DrawText("GPU PERFORMANCE", new(hudX, hudY), 15, profilerAccent);

                    hudY += lineHeight;
                    slug.DrawText($"{prepassName}: {profiler.PrepassMs:F3} ms", new(hudX, hudY), 14, profilerColor);

                    hudY += lineHeight;
                    slug.DrawText($"Main pass: {profiler.MainMs:F3} ms", new(hudX, hudY), 14, profilerColor);

                    hudY += lineHeight;
                    slug.DrawText($"UI pass: {profiler.UIMs:F3} ms", new(hudX, hudY), 14, profilerColor);

                    hudY += lineHeight * 2;
                    slug.DrawText("ACCELERATION STRUCTURES", new(hudX, hudY), 15, profilerAccent);

                    hudY += lineHeight;
                    slug.DrawText($"BLAS: 2 | {blasBytes / 1024.0:F2} KiB", new(hudX, hudY), 14, profilerColor);

                    hudY += lineHeight;
                    slug.DrawText($"BLAS scratch: {blasScratch / 1024.0:F2} KiB", new(hudX, hudY), 14, profilerColor);

                    hudY += lineHeight;
                    slug.DrawText($"TLAS: {topLevels.Length} | {tlasBytes / 1024.0:F2} KiB", new(hudX, hudY), 14, profilerColor);

                    hudY += lineHeight;
                    slug.DrawText($"TLAS scratch: {tlasScratch / 1024.0:F2} KiB", new(hudX, hudY), 14, profilerColor);

                    hudY += lineHeight;
                    slug.DrawText($"Instance buffers: {instanceBytes / 1024.0:F2} KiB", new(hudX, hudY), 14, profilerColor);

                    hudY += lineHeight;
                    slug.DrawText($"Instances: {tlas.InstanceCount:N0}", new(hudX, hudY), 14, profilerColor);

                    hudY += lineHeight;
                    slug.DrawText($"Scene triangles: {sceneTriangles:N0}", new(hudX, hudY), 14, profilerColor);
                }

                ui.End(commands);
                slug.End(commands);

                commands.EndRenderTarget(backBuffer);

                profiler.Timestamp(commands, frameIndex, 3);
                profiler.Resolve(commands, frameIndex, profileMode);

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

    private static Matrix4x4 AroundCenter(Vector2 size, Matrix4x4 transform)
    {
        Vector3 center = new(size * 0.5f, 0);
        return Matrix4x4.CreateTranslation(-center) * transform * Matrix4x4.CreateTranslation(center);
    }

    private static Vector4 C(byte r, byte g, byte b, byte a = 255) => new(r / 255f, g / 255f, b / 255f, a / 255f);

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
