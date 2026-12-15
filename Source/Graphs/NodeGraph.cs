namespace RayQueryLab.Graphs;

public sealed class NodeGraph
{
    private readonly List<GraphNode> _nodes = [];
    private readonly List<GraphConnection> _connections = [];

    public IReadOnlyList<GraphNode> Nodes => _nodes;
    public IReadOnlyList<GraphConnection> Connections => _connections;

    public event Action? Changed;

    public void AddNode(GraphNode node)
    {
        if (_nodes.Contains(node)) return;

        _nodes.Add(node);
        Changed?.Invoke();
    }

    public void RemoveNode(GraphNode node)
    {
        if (!_nodes.Remove(node)) return;

        _connections.RemoveAll(c => c.Input.Node == node || c.Output.Node == node);

        Changed?.Invoke();
    }

    public bool CanConnect(GraphPort output, GraphPort input)
    {
        if (output.Direction != GraphPortDirection.Output) return false;
        if (input.Direction != GraphPortDirection.Input) return false;
        if (output.Node == input.Node) return false;
        if (output.Type != input.Type) return false;

        if (!_nodes.Contains(output.Node) || !_nodes.Contains(input.Node))
            return false;

        if (HasPath(input.Node, output.Node))
            return false;

        return true;
    }

    public bool Connect(GraphPort output, GraphPort input)
    {
        if (!CanConnect(output, input)) return false;

        _connections.RemoveAll(c => c.Input == input);
        _connections.Add(new GraphConnection(output, input));

        Changed?.Invoke();

        return true;
    }

    public void Disconnect(GraphPort input)
    {
        if (_connections.RemoveAll(c => c.Input == input) > 0)
            Changed?.Invoke();
    }

    private bool HasPath(GraphNode start, GraphNode target)
    {
        HashSet<GraphNode> visited = [];
        Stack<GraphNode> pending = new();

        pending.Push(start);

        while (pending.TryPop(out GraphNode? current))
        {
            if (current == target) return true;
            if (!visited.Add(current)) continue;

            foreach (GraphConnection connection in _connections)
            {
                if (connection.Output.Node == current)
                    pending.Push(connection.Input.Node);
            }
        }

        return false;
    }
}