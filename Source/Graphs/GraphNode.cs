using System.Numerics;

namespace RayQueryLab.Graphs;

public sealed record GraphConnection(GraphPort Output, GraphPort Input);

public sealed class GraphNode
{
    private readonly List<GraphPort> _inputs = [];
    private readonly List<GraphPort> _outputs = [];

    public Guid Id { get; } = Guid.NewGuid();
    public string Title { get; set; }
    public Vector2 Position { get; set; }

    public IReadOnlyList<GraphPort> Inputs => _inputs;
    public IReadOnlyList<GraphPort> Outputs => _outputs;

    public GraphNode(string title, Vector2 position)
    {
        Title = title;
        Position = position;
    }

    public GraphPort AddInput(string name, GraphPortType type)
    {
        GraphPort port = new(this, name, type, GraphPortDirection.Input);

        _inputs.Add(port);

        return port;
    }

    public GraphPort AddOutput(string name, GraphPortType type)
    {
        GraphPort port = new(this, name, type, GraphPortDirection.Output);

        _outputs.Add(port);

        return port;
    }
}