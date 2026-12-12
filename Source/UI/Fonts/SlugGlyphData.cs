using System.Numerics;

namespace RayQueryLab.UI.Fonts;

public readonly record struct SlugCurve(Vector2 P1, Vector2 P2, Vector2 P3)
{
    public float MaxX => MathF.Max(P1.X, MathF.Max(P2.X, P3.X));
    public float MaxY => MathF.Max(P1.Y, MathF.Max(P2.Y, P3.Y));
}

public sealed class SlugGlyphData
{
    public const int TextureWidth = 4096;

    public ushort[] CurveData { get; } = new ushort[TextureWidth * 4];
    public ushort[] BandData { get; } = new ushort[TextureWidth * 2];

    public SlugGlyphData(SlugCurve[] curves)
    {
        ArgumentNullException.ThrowIfNull(curves);

        if (curves.Length > TextureWidth / 2)
            throw new ArgumentException("Curve texture capacity exceeded.");

        BuildCurves(curves);
        BuildBands(curves);
    }

    private void BuildCurves(SlugCurve[] curves)
    {
        for (int i = 0; i < curves.Length; i++)
        {
            SlugCurve curve = curves[i];

            int offset = i * 8;

            CurveData[offset + 0] = ToHalf(curve.P1.X);
            CurveData[offset + 1] = ToHalf(curve.P1.Y);
            CurveData[offset + 2] = ToHalf(curve.P2.X);
            CurveData[offset + 3] = ToHalf(curve.P2.Y);

            CurveData[offset + 4] = ToHalf(curve.P3.X);
            CurveData[offset + 5] = ToHalf(curve.P3.Y);
        }
    }

    private void BuildBands(SlugCurve[] curves)
    {
        int[] horizontal = Enumerable.Range(0, curves.Length)
            .Where(i => curves[i].P1.Y != curves[i].P2.Y || curves[i].P2.Y != curves[i].P3.Y)
            .OrderByDescending(i => curves[i].MaxX)
            .ToArray();

        int[] vertical = Enumerable.Range(0, curves.Length)
            .Where(i => curves[i].P1.X != curves[i].P2.X || curves[i].P2.X != curves[i].P3.X)
            .OrderByDescending(i => curves[i].MaxY)
            .ToArray();

        if (2 + horizontal.Length + vertical.Length > TextureWidth)
            throw new InvalidOperationException("Band texture capacity exceeded.");

        int horizontalOffset = 2;
        int verticalOffset = horizontalOffset + horizontal.Length;

        WriteBand(0, horizontal.Length, horizontalOffset);
        WriteBand(1, vertical.Length, verticalOffset);

        for (int i = 0; i < horizontal.Length; i++)
            WriteBand(horizontalOffset + i, horizontal[i] * 2, 0);

        for (int i = 0; i < vertical.Length; i++)
            WriteBand(verticalOffset + i, vertical[i] * 2, 0);
    }

    private void WriteBand(int texel, int x, int y)
    {
        BandData[texel * 2] = checked((ushort)x);
        BandData[texel * 2 + 1] = checked((ushort)y);
    }

    private static ushort ToHalf(float value)
    {
        return BitConverter.HalfToUInt16Bits((Half)value);
    }

    public static SlugGlyphData CreateLetterO()
    {
        SlugCurve[] curves =
        [
            // Outer contour
            new(new(0.5f, 0.1f), new(0.9f, 0.1f), new(0.9f, 0.5f)),
            new(new(0.9f, 0.5f), new(0.9f, 0.9f), new(0.5f, 0.9f)),
            new(new(0.5f, 0.9f), new(0.1f, 0.9f), new(0.1f, 0.5f)),
            new(new(0.1f, 0.5f), new(0.1f, 0.1f), new(0.5f, 0.1f)),

            // Inner contour — reverse winding
            new(new(0.5f, 0.3f), new(0.3f, 0.3f), new(0.3f, 0.5f)),
            new(new(0.3f, 0.5f), new(0.3f, 0.7f), new(0.5f, 0.7f)),
            new(new(0.5f, 0.7f), new(0.7f, 0.7f), new(0.7f, 0.5f)),
            new(new(0.7f, 0.5f), new(0.7f, 0.3f), new(0.5f, 0.3f))
        ];

        return new SlugGlyphData(curves);
    }
}