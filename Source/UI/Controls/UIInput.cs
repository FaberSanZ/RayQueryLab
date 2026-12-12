using System.Numerics;

namespace RayQueryLab.UI;

public sealed class UIInput
{
    private readonly UIContainer _root;

    private UIElement? _hovered;
    private UIElement? _captured;

    public UIInput(UIContainer root)
    {
        _root = root;
    }

    public void Move(Vector2? position)
    {
        UIElement? target = position.HasValue ? _root.HitTest(position.Value) : null;

        if (ReferenceEquals(target, _hovered)) return;

        if (_hovered != null)
            _hovered.IsHovered = false;

        _hovered = target;

        if (_hovered != null)
            _hovered.IsHovered = true;
    }

    public void PointerDown(Vector2 position)
    {
        Move(position);

        if (_captured != null)
            _captured.IsPressed = false;

        _captured = _hovered;

        if (_captured != null)
            _captured.IsPressed = true;
    }

    public void PointerUp(Vector2 position)
    {
        Move(position);

        UIElement? target = _captured;
        _captured = null;

        if (target == null) return;

        target.IsPressed = false;

        if (ReferenceEquals(target, _hovered))
            target.OnClick();
    }

    public void Cancel()
    {
        if (_captured != null)
            _captured.IsPressed = false;

        _captured = null;

        Move(null);
    }
}