using System.Numerics;

namespace RayQueryLab.UI.Controls;

public sealed class UIToggleSwitch : UIToggleControl
{
    public Vector4 CheckedColor { get; set; } = new(0.12f, 0.65f, 0.38f, 1);
    public Vector4 UncheckedColor { get; set; } = new(0.15f, 0.19f, 0.25f, 1);
    public Vector4 ThumbColor { get; set; } = new(0.90f, 0.94f, 0.98f, 1);

    public UIToggleSwitch()
    {
        Size = new Vector2(76, 34);
    }

    protected override void Draw(UIRenderer renderer)
    {
        if (Size.X <= 0 || Size.Y <= 0) return;

        float radius = MathF.Min(Size.X, Size.Y) * 0.5f;

        Vector4 color = IsChecked ? CheckedColor : UncheckedColor;

        if (IsHovered)
            color = Vector4.Lerp(color, Vector4.One, IsPressed ? 0.05f : 0.12f);

        renderer.DrawRoundedRectangle(Vector2.Zero, Size, color, radius);

        float thumbRadius = radius - 4;

        if (thumbRadius <= 0) return;

        float x = IsChecked ? Size.X - radius : radius;

        renderer.DrawCircle(new Vector2(x, Size.Y * 0.5f), thumbRadius, ThumbColor);
    }
}