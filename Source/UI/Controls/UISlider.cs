using System.Numerics;

namespace RayQueryLab.UI.Controls;

public sealed class UISlider : UIElement
{
    private float _value = 0.5f;

    public event Action<float>? ValueChanged;

    public Vector4 TrackColor { get; set; } = new(0.05f, 0.07f, 0.11f, 1);
    public Vector4 FillColor { get; set; } = new(0.20f, 0.50f, 0.95f, 1);
    public Vector4 ThumbColor { get; set; } = new(0.80f, 0.90f, 1.0f, 1);

    protected override bool AcceptsPointer => true;

    public float Value
    {
        get => _value;
        set
        {
            if (!float.IsFinite(value))
                throw new ArgumentOutOfRangeException(nameof(value));

            float clamped = Math.Clamp(value, 0.0f, 1.0f);

            if (_value == clamped) return;

            _value = clamped;
            ValueChanged?.Invoke(_value);
        }
    }

    public UISlider()
    {
        Size = new Vector2(280, 34);
    }

    internal override void OnPointerDown(Vector2 position)
    {
        UpdateValue(position);
    }

    internal override void OnPointerMove(Vector2 position)
    {
        UpdateValue(position);
    }

    private void UpdateValue(Vector2 position)
    {
        if (!TryScreenToLocal(position, out Vector2 local))
            return;

        float radius = MathF.Min(Size.X, Size.Y) * 0.5f;
        float travel = Size.X - radius * 2;

        if (travel <= 0) return;

        Value = (local.X - radius) / travel;
    }

    protected override void Draw(UIRenderer renderer)
    {
        if (Size.X <= 0 || Size.Y <= 0) return;

        float radius = MathF.Min(Size.X, Size.Y) * 0.5f;
        float travel = Size.X - radius * 2;
        float trackHeight = MathF.Min(8, Size.Y);
        float centerY = Size.Y * 0.5f;

        Vector2 trackPosition = new(radius, centerY - trackHeight * 0.5f);

        renderer.DrawRoundedRectangle(trackPosition, new Vector2(travel, trackHeight), TrackColor, trackHeight * 0.5f);

        if (Value > 0)
            renderer.DrawRoundedRectangle(trackPosition, new Vector2(travel * Value, trackHeight), FillColor, trackHeight * 0.5f);

        float thumbX = radius + travel * Value;

        Vector4 color = IsHovered || IsPressed ? Vector4.One : ThumbColor;

        renderer.DrawCircle(new Vector2(thumbX, centerY), radius * 0.8f, color);
    }
}