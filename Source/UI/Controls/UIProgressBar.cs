using System.Numerics;

namespace RayQueryLab.UI.Controls;

public sealed class UIProgressBar : UIElement
{
    public float Value { get; set; } = 1.0f;
    public float Padding { get; set; } = 4.0f;

    public Vector4 TrackColor { get; set; } = new(0.04f, 0.05f, 0.08f, 1);
    public Vector4 BorderColor { get; set; } = new(0.35f, 0.35f, 0.4f, 1);

    public Vector4 StartColor { get; set; } = new(0.95f, 0.25f, 0.2f, 1);
    public Vector4 EndColor { get; set; } = new(0.4f, 0.04f, 0.06f, 1);

    public UIProgressBar()
    {
        Size = new Vector2(280, 26);
    }

    protected override void Draw(UIRenderer renderer)
    {
        if (Size.X <= 0 || Size.Y <= 0) return;

        float radius = Size.Y * 0.5f;
        float progress = Math.Clamp(Value, 0.0f, 1.0f);
        float padding = MathF.Max(Padding, 0);

        UIShadow trackShadow = new(new Vector4(0, 0, 0, 0.75f), new Vector2(0, 3), 4, 1);

        renderer.DrawRoundedRectangle(Vector2.Zero, Size, TrackColor, radius, BorderColor, 1, innerShadow: trackShadow);

        Vector2 fillPosition = new(padding);
        Vector2 fillSize = Vector2.Max(Size - new Vector2(padding * 2), Vector2.Zero);

        fillSize.X *= progress;

        if (fillSize.X <= 0 || fillSize.Y <= 0) return;

        renderer.DrawLinearGradient(fillPosition, fillSize, StartColor, EndColor, Vector2.UnitY, new Vector4(fillSize.Y * 0.5f));
    }
}