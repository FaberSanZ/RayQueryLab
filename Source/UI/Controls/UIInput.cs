using System.Numerics;

namespace RayQueryLab.UI;

public sealed class UIInput
{
    private readonly UIContainer _root;

    private UIElement? _hovered;
    private UIElement? _captured;

    public bool HasCapture => _captured != null;

    public UIInput(UIContainer root)
    {
        _root = root;
    }

    public void Move(Vector2? position)
    {
        if (_captured != null && !IsActive(_captured))
            ClearCapture();

        UIElement? target = position.HasValue ? _root.HitTest(position.Value) : null;

        if (!ReferenceEquals(target, _hovered))
        {
            if (_hovered != null)
                _hovered.IsHovered = false;

            _hovered = target;

            if (_hovered != null)
                _hovered.IsHovered = true;
        }

        if (position.HasValue)
            _captured?.OnPointerMove(position.Value);
    }

    public void PointerDown(Vector2 position)
    {
        ClearCapture();
        Move(position);

        _captured = _hovered;

        if (_captured != null)
        {
            _captured.IsPressed = true;
            _captured.OnPointerDown(position);
        }
    }

    public void PointerUp(Vector2 position)
    {
        Move(position);

        UIElement? target = _captured;

        ClearCapture();

        if (target != null && ReferenceEquals(target, _hovered) && IsActive(target))
            target.OnClick();
    }

    private bool IsActive(UIElement element)
    {
        for (UIElement? node = element; node != null; node = node.Parent)
        {
            if (!node.IsVisible || !node.IsEnabled)
                return false;

            if (ReferenceEquals(node, _root))
                return true;
        }

        return false;
    }

    private void ClearCapture()
    {
        if (_captured != null)
            _captured.IsPressed = false;

        _captured = null;
    }

    public void Cancel()
    {
        ClearCapture();
        Move(null);
    }
}