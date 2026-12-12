using System.Numerics;

namespace RayQueryLab.UI.Controls;

public sealed class UITextBlock : UIElement
{
    public string Text { get; set; } = string.Empty;
    public float FontSize { get; set; } = 16;
    public Vector4 TextColor { get; set; } = Vector4.One;

    public UIHorizontalAlignment HorizontalAlignment { get; set; } = UIHorizontalAlignment.Left;
    public UIVerticalAlignment VerticalAlignment { get; set; } = UIVerticalAlignment.Center;

    public UITextBlock()
    {
        Size = new Vector2(200, 30);
    }

    protected override void Draw(UIRenderer renderer)
    {
        renderer.DrawTextInRect(Text, Vector2.Zero, Size, FontSize, TextColor, HorizontalAlignment, VerticalAlignment);
    }
}
