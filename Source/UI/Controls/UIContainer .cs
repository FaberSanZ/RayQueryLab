using System.Numerics;

namespace RayQueryLab.UI;

public class UIContainer : UIElement
{
    private readonly List<UIElement> _children = new();

    public IReadOnlyList<UIElement> Children => _children;

    public Vector4 BackgroundColor { get; set; }
    public Vector4 BorderColor { get; set; }

    public float CornerRadius { get; set; } = 12;
    public float BorderThickness { get; set; } = 0;

    public void Add(UIElement child)
    {
        ArgumentNullException.ThrowIfNull(child);

        if (child.Parent != null)
            throw new InvalidOperationException("UI element already has a parent.");

        for (UIElement? node = this; node != null; node = node.Parent)
        {
            if (ReferenceEquals(node, child))
                throw new InvalidOperationException("Circular UI hierarchy.");
        }

        child.Parent = this;
        _children.Add(child);
    }

    public bool Remove(UIElement child)
    {
        if (!_children.Remove(child)) return false;

        child.Parent = null;
        return true;
    }

    protected override void Draw(UIRenderer renderer)
    {
        if (BackgroundColor.W > 0 || (BorderColor.W > 0 && BorderThickness > 0))
            renderer.DrawRoundedRectangle(Vector2.Zero, Size, BackgroundColor, CornerRadius, BorderColor, BorderThickness);

        foreach (UIElement child in _children)
            child.Render(renderer);
    }

    internal override UIElement? HitTest(Vector2 screenPosition)
    {
        if (!IsVisible || !IsEnabled) return null;

        for (int i = _children.Count - 1; i >= 0; i--)
        {
            UIElement? hit = _children[i].HitTest(screenPosition);

            if (hit != null) return hit;
        }

        return base.HitTest(screenPosition);
    }
}