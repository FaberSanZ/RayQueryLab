namespace RayQueryLab.Graphs;

public enum GraphPortType
{
    Float,
    Float2,
    Float3,
    Float4,
    Boolean,
    Texture2D
}

public enum GraphPortDirection
{
    Input,
    Output
}

public sealed class GraphPort
{
    public Guid Id { get; } = Guid.NewGuid();
    public GraphNode Node { get; }
    public string Name { get; }
    public GraphPortType Type { get; }
    public GraphPortDirection Direction { get; }

    internal GraphPort(GraphNode node, string name, GraphPortType type, GraphPortDirection direction)
    {
        Node = node;
        Name = name;
        Type = type;
        Direction = direction;
    }
}