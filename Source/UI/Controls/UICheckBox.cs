using System.Numerics;

namespace RayQueryLab.UI.Controls;

public sealed class UICheckBox : UIToggleControl
{
    public Vector4 CheckedColor { get; set; } = new(0.12f, 0.55f, 0.35f, 1);
    public Vector4 UncheckedColor { get; set; } = new(0.08f, 0.11f, 0.16f, 1);
    public Vector4 BorderColor { get; set; } = new(0.45f, 0.55f, 0.65f, 1);

    public float CornerRadius { get; set; } = 6;

    public UICheckBox()
    {
        Size = new Vector2(34);
    }

    protected override void Draw(UIRenderer renderer)
    {
        if (Size.X <= 0 || Size.Y <= 0) return;

        Vector4 color = IsChecked ? CheckedColor : UncheckedColor;

        if (IsHovered)
            color = Vector4.Lerp(color, Vector4.One, IsPressed ? 0.05f : 0.15f);

        renderer.DrawRoundedRectangle(Vector2.Zero, Size, color, CornerRadius, BorderColor, 1.5f);

        if (!IsChecked) return;

        float side = MathF.Min(Size.X, Size.Y);
        Vector2 center = Size * 0.5f;

        Vector2 a = center + new Vector2(-0.23f, -0.01f) * side;
        Vector2 b = center + new Vector2(-0.06f, 0.18f) * side;
        Vector2 c = center + new Vector2(0.26f, -0.18f) * side;

        DrawStroke(renderer, a, b, side * 0.09f);
        DrawStroke(renderer, b, c, side * 0.09f);
    }

    private static void DrawStroke(UIRenderer renderer, Vector2 start, Vector2 end, float thickness)
    {
        Vector2 direction = end - start;

        float length = direction.Length();
        float angle = MathF.Atan2(direction.Y, direction.X);

        Matrix4x4 transform = Matrix4x4.CreateRotationZ(angle) * Matrix4x4.CreateTranslation(start.X, start.Y, 0);

        renderer.PushTransform(transform);

        renderer.DrawRoundedRectangle(new Vector2(-thickness * 0.5f), new Vector2(length + thickness, thickness), Vector4.One, thickness * 0.5f);

        renderer.PopTransform();
    }
}