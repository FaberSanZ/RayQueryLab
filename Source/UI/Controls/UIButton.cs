using System.Numerics;

namespace RayQueryLab.UI.Controls;

public sealed class UIButton : UIElement
{
    public Vector4 NormalColor { get; set; } = new(0.15f, 0.40f, 0.85f, 1);
    public Vector4 HoverColor { get; set; } = new(0.30f, 0.65f, 1.0f, 1);
    public Vector4 PressedColor { get; set; } = new(0.06f, 0.20f, 0.50f, 1);
    public Vector4 BorderColor { get; set; } = new(0.6f, 0.8f, 1, 1);

    public float CornerRadius { get; set; } = 12;


    public string Text { get; set; } = string.Empty;
    public float FontSize { get; set; } = 18;
    public Vector4 TextColor { get; set; } = Vector4.One;

    // Event that is triggered when the button is clicked
    public event Action? Clicked;

    protected override bool AcceptsPointer => true;

    public UIButton()
    {
        Size = new Vector2(180, 48);
    }

    internal override void OnClick()
    {
        Clicked?.Invoke();
    }

    protected override void Draw(UIRenderer renderer)
    {
        bool pressed = IsPressed && IsHovered;

        Vector4 color = pressed ? PressedColor : IsHovered ? HoverColor : NormalColor;

        Vector4 darkColor = Vector4.Lerp(color, new Vector4(0, 0, 0, color.W), 0.06f);

        UIShadow shadow = new(new Vector4(0, 0, 0, 0.18f), new Vector2(0, 2), 4);

        // Draw the button background with a linear gradient and a shadow
        renderer.DrawLinearGradient(Vector2.Zero, Size, color, darkColor, Vector2.UnitY, new Vector4(CornerRadius), BorderColor, 1, shadow: pressed ? default : shadow);

        // Draw the text in the center of the button
        renderer.DrawTextInRect(Text, Vector2.Zero, Size, FontSize, TextColor, UIHorizontalAlignment.Center, UIVerticalAlignment.Center);
    }
}