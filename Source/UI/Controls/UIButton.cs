using System.Numerics;

namespace RayQueryLab.UI.Controls;

public sealed class UIButton : UIElement
{
    public Vector4 NormalColor { get; set; } = new(0.15f, 0.40f, 0.85f, 1);
    public Vector4 HoverColor { get; set; } = new(0.30f, 0.65f, 1.0f, 1);
    public Vector4 PressedColor { get; set; } = new(0.06f, 0.20f, 0.50f, 1);
    public Vector4 BorderColor { get; set; } = new(0.6f, 0.8f, 1, 1);

    public float CornerRadius { get; set; } = 12;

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

        Vector4 darkColor = new(color.X * 0.45f, color.Y * 0.45f, color.Z * 0.45f, color.W);

        UIShadow outerShadow = new(new Vector4(0, 0, 0, 0.6f), new Vector2(0, 5), 8, 1);
        UIShadow innerShadow = new(new Vector4(0, 0, 0, 0.8f), new Vector2(0, 5), 8, 2);

        renderer.DrawLinearGradient(Vector2.Zero, Size, color, darkColor, Vector2.UnitY, new Vector4(CornerRadius), BorderColor, 2, shadow: pressed ? default : outerShadow, innerShadow: pressed ? innerShadow : default);
    }
}