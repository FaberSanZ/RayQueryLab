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

    public bool ContainsPoint(Vector2 screenPosition)
    {
        Matrix4x4 world = WorldMatrix;

        float determinant = world.M11 * world.M22 - world.M12 * world.M21;

        if (MathF.Abs(determinant) < 0.00001f) return false;

        float x = screenPosition.X - world.M41;
        float y = screenPosition.Y - world.M42;

        float localX = (x * world.M22 - y * world.M21) / determinant;
        float localY = (y * world.M11 - x * world.M12) / determinant;

        return localX >= 0 && localY >= 0 && localX < Size.X && localY < Size.Y;
    }

    internal virtual UIElement? HitTest(Vector2 screenPosition)
    {
        return IsVisible && IsEnabled && AcceptsPointer && ContainsPoint(screenPosition) ? this : null;
    }

    internal virtual void OnClick() { }
}