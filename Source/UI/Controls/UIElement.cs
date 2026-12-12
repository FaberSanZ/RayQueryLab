using System.Numerics;

namespace RayQueryLab.UI;

public abstract class UIElement
{
    public UIContainer? Parent { get; internal set; }

    public Vector2 Position { get; set; }
    public Vector2 Size { get; set; }

    public bool IsVisible { get; set; } = true;
    public bool IsEnabled { get; set; } = true;

    public bool IsHovered { get; internal set; }
    public bool IsPressed { get; internal set; }

    public Matrix4x4 Transform { get; set; } = Matrix4x4.Identity;

    public Matrix4x4 LocalMatrix => Transform * Matrix4x4.CreateTranslation(Position.X, Position.Y, 0);

    protected virtual bool AcceptsPointer => false;

    public Matrix4x4 WorldMatrix => Parent == null ? LocalMatrix : LocalMatrix * Parent.WorldMatrix;

    public void Render(UIRenderer renderer)
    {
        if (!IsVisible) return;

        renderer.PushTransform(LocalMatrix);

        try
        {
            Draw(renderer);
        }
        finally
        {
            renderer.PopTransform();
        }
    }

    protected abstract void Draw(UIRenderer renderer);

    public bool TryScreenToLocal(Vector2 screenPosition, out Vector2 localPosition)
    {
        localPosition = default;

        Matrix4x4 world = WorldMatrix;
        float determinant = world.M11 * world.M22 - world.M12 * world.M21;

        if (!float.IsFinite(determinant) || MathF.Abs(determinant) < 0.00001f)
            return false;

        float x = screenPosition.X - world.M41;
        float y = screenPosition.Y - world.M42;

        localPosition.X = (x * world.M22 - y * world.M21) / determinant;
        localPosition.Y = (y * world.M11 - x * world.M12) / determinant;

        return float.IsFinite(localPosition.X) && float.IsFinite(localPosition.Y);
    }

    public bool ContainsPoint(Vector2 screenPosition)
    {
        if (!TryScreenToLocal(screenPosition, out Vector2 local))
            return false;

        return local.X >= 0 && local.Y >= 0 && local.X < Size.X && local.Y < Size.Y;
    }

    internal virtual UIElement? HitTest(Vector2 screenPosition)
    {
        return IsVisible && IsEnabled && AcceptsPointer && ContainsPoint(screenPosition) ? this : null;
    }

    internal virtual void OnClick() { }
    internal virtual void OnPointerDown(Vector2 position) { }
    internal virtual void OnPointerMove(Vector2 position) { }
}