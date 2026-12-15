using System.Numerics;
using RayQueryLab.Graphs;

namespace RayQueryLab.UI.Controls;

public sealed class UINodeGraph : UIElement
{
    private const float NodeWidth = 160;
    private const float HeaderHeight = 30;
    private const float PortSpacing = 26;
    private const float PortRadius = 5;

    private GraphNode? _selectedNode;
    private GraphNode? _dragNode;
    private GraphPort? _dragPort;

    private Vector2 _dragOffset;
    private Vector2 _pointer;
    private Vector2 _pan;
    private Vector2 _panStart;
    private Vector2 _pointerStart;

    private bool _panning;

    public NodeGraph Graph { get; }

    public Vector4 BackgroundColor { get; set; } = new(0.035f, 0.055f, 0.085f, 1);
    public Vector4 GridColor { get; set; } = new(0.12f, 0.18f, 0.25f, 1);
    public Vector4 NodeColor { get; set; } = new(0.075f, 0.11f, 0.16f, 1);
    public Vector4 HeaderColor { get; set; } = new(0.10f, 0.24f, 0.24f, 1);
    public Vector4 BorderColor { get; set; } = new(0.18f, 0.26f, 0.35f, 1);
    public Vector4 SelectedColor { get; set; } = new(0.15f, 0.83f, 0.68f, 1);
    public Vector4 TextColor { get; set; } = new(0.88f, 0.92f, 0.96f, 1);

    protected override bool AcceptsPointer => true;

    public UINodeGraph(NodeGraph graph)
    {
        Graph = graph;
        Size = new Vector2(800, 480);
    }

    private float GetNodeHeight(GraphNode node)
    {
        return HeaderHeight + Math.Max(1, Math.Max(node.Inputs.Count, node.Outputs.Count)) * PortSpacing + 12;
    }

    private Vector2 GetNodePosition(GraphNode node)
    {
        return node.Position + _pan;
    }

    private Vector2 GetPortPosition(GraphPort port)
    {
        GraphNode node = port.Node;

        bool output = port.Direction == GraphPortDirection.Output;

        IReadOnlyList<GraphPort> ports = output ? node.Outputs : node.Inputs;

        int index = 0;

        while (index < ports.Count && ports[index] != port)
            index++;

        return GetNodePosition(node) + new Vector2(output ? NodeWidth : 0, HeaderHeight + 16 + index * PortSpacing);
    }

    private static Vector4 GetPortColor(GraphPortType type)
    {
        return type switch
        {
            GraphPortType.Float => new(0.35f, 0.75f, 1, 1),
            GraphPortType.Float2 => new(0.65f, 0.55f, 1, 1),
            GraphPortType.Float3 => new(0.15f, 0.83f, 0.68f, 1),
            GraphPortType.Float4 => new(1, 0.70f, 0.30f, 1),
            GraphPortType.Boolean => new(0.95f, 0.35f, 0.40f, 1),
            GraphPortType.Texture2D => new(0.95f, 0.85f, 0.35f, 1),
            _ => Vector4.One
        };
    }

    private GraphPort? FindPort(Vector2 position, GraphPortDirection direction)
    {
        for (int i = Graph.Nodes.Count - 1; i >= 0; i--)
        {
            GraphNode node = Graph.Nodes[i];

            IReadOnlyList<GraphPort> ports = direction == GraphPortDirection.Input ? node.Inputs : node.Outputs;

            foreach (GraphPort port in ports)
            {
                if (Vector2.DistanceSquared(position, GetPortPosition(port)) <= 100)
                    return port;
            }
        }

        return null;
    }

    private GraphNode? FindNode(Vector2 position)
    {
        for (int i = Graph.Nodes.Count - 1; i >= 0; i--)
        {
            GraphNode node = Graph.Nodes[i];
            Vector2 local = position - GetNodePosition(node);

            if (local.X >= 0 && local.X <= NodeWidth && local.Y >= 0 && local.Y <= GetNodeHeight(node))
                return node;
        }

        return null;
    }

    internal override void OnPointerDown(Vector2 position)
    {
        if (!TryScreenToLocal(position, out _pointer))
            return;

        _dragNode = null;
        _dragPort = FindPort(_pointer, GraphPortDirection.Output);
        _panning = false;

        if (_dragPort != null)
            return;

        _selectedNode = FindNode(_pointer);

        if (_selectedNode != null)
        {
            _dragNode = _selectedNode;
            _dragOffset = _pointer - GetNodePosition(_dragNode);
        }
        else
        {
            _panning = true;
            _panStart = _pan;
            _pointerStart = _pointer;
        }
    }

    internal override void OnPointerMove(Vector2 position)
    {
        if (!IsPressed || !TryScreenToLocal(position, out _pointer))
            return;

        if (_dragNode != null)
            _dragNode.Position = _pointer - _dragOffset - _pan;
        else if (_panning)
            _pan = _panStart + _pointer - _pointerStart;
    }

    internal override void OnClick()
    {
        if (_dragPort != null)
        {
            GraphPort? input = FindPort(_pointer, GraphPortDirection.Input);

            if (input != null)
                Graph.Connect(_dragPort, input);
        }

        _dragPort = null;
        _dragNode = null;
        _panning = false;
    }

    protected override void Draw(UIRenderer renderer)
    {
        if (Size.X <= 0 || Size.Y <= 0) return;

        renderer.DrawRoundedRectangle(Vector2.Zero, Size, BackgroundColor, 8);

        DrawGrid(renderer);

        foreach (GraphConnection connection in Graph.Connections)
            DrawConnection(renderer, GetPortPosition(connection.Output), GetPortPosition(connection.Input), GetPortColor(connection.Output.Type));

        if (IsPressed && _dragPort != null)
        {
            GraphPort? target = FindPort(_pointer, GraphPortDirection.Input);

            Vector4 color = target == null || Graph.CanConnect(_dragPort, target) ? GetPortColor(_dragPort.Type) : new Vector4(1, 0.25f, 0.25f, 1);

            DrawConnection(renderer, GetPortPosition(_dragPort), _pointer, color);
        }

        foreach (GraphNode node in Graph.Nodes)
            DrawNode(renderer, node);
    }

    private void DrawGrid(UIRenderer renderer)
    {
        const float spacing = 24;

        float startX = (_pan.X % spacing + spacing) % spacing;
        float startY = (_pan.Y % spacing + spacing) % spacing;

        for (float x = startX; x < Size.X; x += spacing)
        {
            for (float y = startY; y < Size.Y; y += spacing)
                renderer.DrawCircle(new Vector2(x, y), 0.8f, GridColor);
        }
    }

    private void DrawConnection(UIRenderer renderer, Vector2 start, Vector2 end, Vector4 color)
    {
        float distance = MathF.Max(40, MathF.Abs(end.X - start.X) * 0.5f);

        Vector2 p1 = start + new Vector2(distance, 0);
        Vector2 p2 = end - new Vector2(distance, 0);

        renderer.DrawBezier(start, p1, p2, end, 2.5f, color);
    }

    private void DrawNode(UIRenderer renderer, GraphNode node)
    {
        Vector2 position = GetNodePosition(node);
        Vector2 size = new(NodeWidth, GetNodeHeight(node));

        Vector4 border = node == _selectedNode ? SelectedColor : BorderColor;

        renderer.DrawRoundedRectangle(position, size, NodeColor, 7, border, 1.5f);
        renderer.DrawRoundedRectangle(position, new Vector2(NodeWidth, HeaderHeight), HeaderColor, new Vector4(7, 7, 0, 0));

        renderer.DrawTextInRect(node.Title, position + new Vector2(12, 0), new Vector2(NodeWidth - 24, HeaderHeight), 15, TextColor);

        foreach (GraphPort port in node.Inputs)
            DrawPort(renderer, port);

        foreach (GraphPort port in node.Outputs)
            DrawPort(renderer, port);
    }

    private void DrawPort(UIRenderer renderer, GraphPort port)
    {
        Vector2 position = GetPortPosition(port);
        Vector4 color = GetPortColor(port.Type);

        renderer.DrawCircle(position, PortRadius + 2, BackgroundColor);
        renderer.DrawCircle(position, PortRadius, color);

        bool output = port.Direction == GraphPortDirection.Output;

        Vector2 labelPosition = position + new Vector2(output ? -78 : 12, -10);

        renderer.DrawTextInRect(port.Name, labelPosition, new Vector2(66, 20), 12, TextColor, output ? UIHorizontalAlignment.Right : UIHorizontalAlignment.Left);
    }
}