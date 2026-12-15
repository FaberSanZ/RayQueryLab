using System.Numerics;
using RayQueryLab.Animation;

namespace RayQueryLab.UI.Controls;

public sealed class UICurveEditor : UIElement
{
    private const float Padding = 36;
    private const float KeyRadius = 5;
    private const int SampleCount = 128;

    private int _selectedKey = -1;

    public AnimationCurve Curve { get; }

    public event Action? CurveChanged;

    public Vector4 BackgroundColor { get; set; } = new(0.04f, 0.065f, 0.10f, 1);
    public Vector4 GridColor { get; set; } = new(0.13f, 0.19f, 0.26f, 1);
    public Vector4 CurveColor { get; set; } = new(0.15f, 0.83f, 0.68f, 1);
    public Vector4 SelectedColor { get; set; } = new(1.0f, 0.75f, 0.35f, 1);
    public Vector4 TextColor { get; set; } = new(0.60f, 0.67f, 0.75f, 1);

    protected override bool AcceptsPointer => true;

    private Vector2 GraphPosition => new(Padding, 16);
    private Vector2 GraphSize => Vector2.Max(Size - new Vector2(Padding + 16, 48), Vector2.One);

    public UICurveEditor(AnimationCurve curve)
    {
        Curve = curve;
        Size = new Vector2(640, 360);
    }

    private Vector2 ToGraph(float time, float value)
    {
        return GraphPosition + new Vector2(time, 1 - value) * GraphSize;
    }

    private Vector2 FromGraph(Vector2 position)
    {
        Vector2 normalized = (position - GraphPosition) / GraphSize;

        return new Vector2(normalized.X, 1 - normalized.Y);
    }

    internal override void OnPointerDown(Vector2 position)
    {
        _selectedKey = -1;

        if (!TryScreenToLocal(position, out Vector2 local))
            return;

        float nearest = 12 * 12;

        for (int i = 0; i < Curve.Keys.Count; i++)
        {
            CurveKey key = Curve.Keys[i];

            float distance = Vector2.DistanceSquared(local, ToGraph(key.Time, key.Value));

            if (distance >= nearest) continue;

            nearest = distance;
            _selectedKey = i;
        }
    }

    internal override void OnPointerMove(Vector2 position)
    {
        if (!IsPressed || _selectedKey < 0 || _selectedKey >= Curve.Keys.Count)
            return;

        if (!TryScreenToLocal(position, out Vector2 local))
            return;

        Vector2 value = FromGraph(local);

        int index = _selectedKey;
        CurveKey key = Curve.Keys[index];

        float minTime = index > 0 ? Curve.Keys[index - 1].Time + 0.001f : 0;
        float maxTime = index < Curve.Keys.Count - 1 ? Curve.Keys[index + 1].Time - 0.001f : 1;

        if (minTime > maxTime) return;

        float time = Math.Clamp(value.X, minTime, maxTime);
        float height = Math.Clamp(value.Y, 0, 1);

        if (index == 0 || index == Curve.Keys.Count - 1)
            time = key.Time;

        CurveKey updated = key with { Time = time, Value = height };

        if (updated == key) return;

        Curve.SetKey(index, updated);

        CurveChanged?.Invoke();
    }

    protected override void Draw(UIRenderer renderer)
    {
        if (Size.X <= 64 || Size.Y <= 64) return;

        renderer.DrawRoundedRectangle(Vector2.Zero, Size, BackgroundColor, 8);

        DrawGrid(renderer);
        DrawCurve(renderer);
        DrawKeys(renderer);
    }

    private void DrawGrid(UIRenderer renderer)
    {
        for (int i = 0; i <= 10; i++)
        {
            float t = i / 10.0f;

            renderer.DrawLine(ToGraph(t, 0), ToGraph(t, 1), 1, GridColor);

            if (i % 2 == 0)
                renderer.DrawTextInRect($"{t:0.0}", ToGraph(t, 0) + new Vector2(-16, 8), new Vector2(32, 20), 12, TextColor, UIHorizontalAlignment.Center);
        }

        for (int i = 0; i <= 5; i++)
        {
            float value = i / 5.0f;

            renderer.DrawLine(ToGraph(0, value), ToGraph(1, value), 1, GridColor);

            renderer.DrawTextInRect($"{value:0.0}", ToGraph(0, value) + new Vector2(-34, -10), new Vector2(28, 20), 12, TextColor, UIHorizontalAlignment.Right);
        }
    }

    private void DrawCurve(UIRenderer renderer)
    {
        if (Curve.Keys.Count == 0) return;

        Vector2 previous = ToGraph(0, Math.Clamp(Curve.Evaluate(0), 0, 1));

        for (int i = 1; i <= SampleCount; i++)
        {
            float time = i / (float)SampleCount;
            float value = Math.Clamp(Curve.Evaluate(time), 0, 1);

            Vector2 current = ToGraph(time, value);

            renderer.DrawLine(previous, current, 2, CurveColor);

            previous = current;
        }
    }

    private void DrawKeys(UIRenderer renderer)
    {
        for (int i = 0; i < Curve.Keys.Count; i++)
        {
            CurveKey key = Curve.Keys[i];

            Vector2 center = ToGraph(key.Time, key.Value);
            Vector4 color = i == _selectedKey ? SelectedColor : CurveColor;

            renderer.DrawCircle(center, KeyRadius + 2, BackgroundColor);
            renderer.DrawCircle(center, KeyRadius, color);
        }
    }
}