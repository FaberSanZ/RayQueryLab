using System.Numerics;
using static StbTrueTypeSharp.StbTrueType;

namespace RayQueryLab.UI.Fonts;

public readonly record struct SlugGlyph(Vector4 Bounds, float Advance, int BandX, int BandY, bool HasShape);

public sealed unsafe class SlugFont
{
    public const int TextureWidth = 4096;

    private const int FirstCharacter = 32;
    private const int CharacterCount = 95;

    private readonly SlugGlyph[] _glyphs = new SlugGlyph[CharacterCount];
    private readonly float[,] _kerning = new float[CharacterCount, CharacterCount];

    public ushort[] CurveData { get; }
    public ushort[] BandData { get; }

    public int CurveHeight => CurveData.Length / (TextureWidth * 4);
    public int BandHeight => BandData.Length / (TextureWidth * 2);

    public float Ascent { get; }
    public float Descent { get; }
    public float LineGap { get; }

    public SlugFont(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);

        using var font = CreateFont(bytes, 0) ?? throw new InvalidOperationException("Invalid TrueType font.");

        if (font.glyf == 0)
            throw new NotSupportedException("Only quadratic TrueType outlines are supported.");

        float scale = stbtt_ScaleForMappingEmToPixels(font, 1);

        int ascent = 0, descent = 0, lineGap = 0;

        stbtt_GetFontVMetrics(font, &ascent, &descent, &lineGap);

        Ascent = ascent * scale;
        Descent = descent * scale;
        LineGap = lineGap * scale;

        List<ushort> curves = new();
        List<ushort> bands = new();

        for (int i = 0; i < CharacterCount; i++)
        {
            int codepoint = FirstCharacter + i;

            int advance = 0, bearing = 0;

            stbtt_GetCodepointHMetrics(font, codepoint, &advance, &bearing);

            List<SlugCurve> outline = ReadOutline(font, codepoint, scale);

            _glyphs[i] = PackGlyph(outline, advance * scale, curves, bands);
        }

        for (int i = 0; i < CharacterCount; i++)
        {
            for (int j = 0; j < CharacterCount; j++)
                _kerning[i, j] = stbtt_GetCodepointKernAdvance(font, FirstCharacter + i, FirstCharacter + j) * scale;
        }

        CurveData = PadTexture(curves, 4);
        BandData = PadTexture(bands, 2);

        Console.WriteLine($"Slug Font: {Path.GetFileName(path)}");
        Console.WriteLine($"Glyphs: {CharacterCount}");
        Console.WriteLine($"Curve Texture: {TextureWidth}x{CurveHeight}");
        Console.WriteLine($"Band Texture: {TextureWidth}x{BandHeight}");
    }

    private static int GetIndex(char character)
    {
        return character >= 32 && character <= 126 ? character - FirstCharacter : '?' - FirstCharacter;
    }

    public SlugGlyph GetGlyph(char character)
    {
        return _glyphs[GetIndex(character)];
    }

    public float GetKerning(char left, char right)
    {
        return _kerning[GetIndex(left), GetIndex(right)];
    }

    public float MeasureWidth(ReadOnlySpan<char> text, float fontSize)
    {
        float width = 0;

        for (int i = 0; i < text.Length; i++)
        {
            if (i > 0)
                width += GetKerning(text[i - 1], text[i]);

            width += GetGlyph(text[i]).Advance;
        }

        return width * fontSize;
    }

    private static List<SlugCurve> ReadOutline(stbtt_fontinfo font, int codepoint, float scale)
    {
        List<SlugCurve> curves = new();

        stbtt_vertex* vertices = null;

        int count = stbtt_GetCodepointShape(font, codepoint, &vertices);

        Vector2 current = Vector2.Zero;
        Vector2 start = Vector2.Zero;
        bool contourOpen = false;

        try
        {
            for (int i = 0; i < count; i++)
            {
                stbtt_vertex vertex = vertices[i];

                Vector2 point = new(vertex.x * scale, -vertex.y * scale);
                Vector2 control = new(vertex.cx * scale, -vertex.cy * scale);

                switch (vertex.type)
                {
                    case STBTT_vmove:
                        if (contourOpen)
                            AddLine(curves, current, start);

                        current = start = point;
                        contourOpen = true;
                        break;

                    case STBTT_vline:
                        AddLine(curves, current, point);
                        current = point;
                        break;

                    case STBTT_vcurve:
                        if (current != point || current != control)
                            curves.Add(new SlugCurve(current, control, point));

                        current = point;
                        break;

                    default:
                        throw new NotSupportedException("Unsupported font curve.");
                }
            }

            if (contourOpen)
                AddLine(curves, current, start);
        }
        finally
        {
            if (vertices != null)
                stbtt_FreeShape(font, vertices);
        }

        return curves;
    }

    private static void AddLine(List<SlugCurve> curves, Vector2 start, Vector2 end)
    {
        if (start == end) return;

        curves.Add(new SlugCurve(start, (start + end) * 0.5f, end));
    }

    private static SlugGlyph PackGlyph(List<SlugCurve> curves, float advance, List<ushort> curveData, List<ushort> bandData)
    {
        if (curves.Count == 0)
            return new SlugGlyph(Vector4.Zero, advance, 0, 0, false);

        int[] locations = new int[curves.Count];

        Vector2 min = new(float.MaxValue);
        Vector2 max = new(float.MinValue);

        for (int i = 0; i < curves.Count; i++)
        {
            SlugCurve curve = curves[i];

            min = Vector2.Min(min, Vector2.Min(curve.P1, Vector2.Min(curve.P2, curve.P3)));
            max = Vector2.Max(max, Vector2.Max(curve.P1, Vector2.Max(curve.P2, curve.P3)));

            locations[i] = curveData.Count / 4;

            curveData.Add(ToHalf(curve.P1.X));
            curveData.Add(ToHalf(curve.P1.Y));
            curveData.Add(ToHalf(curve.P2.X));
            curveData.Add(ToHalf(curve.P2.Y));

            curveData.Add(ToHalf(curve.P3.X));
            curveData.Add(ToHalf(curve.P3.Y));
            curveData.Add(0);
            curveData.Add(0);
        }

        int[] horizontal = Enumerable.Range(0, curves.Count)
            .Where(i => curves[i].P1.Y != curves[i].P2.Y || curves[i].P2.Y != curves[i].P3.Y)
            .OrderByDescending(i => curves[i].MaxX)
            .ToArray();

        int[] vertical = Enumerable.Range(0, curves.Count)
            .Where(i => curves[i].P1.X != curves[i].P2.X || curves[i].P2.X != curves[i].P3.X)
            .OrderByDescending(i => curves[i].MaxY)
            .ToArray();

        int required = 2 + horizontal.Length + vertical.Length;

        if (required > TextureWidth)
            throw new InvalidOperationException("Glyph band capacity exceeded.");

        int bandStart = bandData.Count / 2;

        // Keep each glyph band block inside one texture row.
        while (bandStart % TextureWidth + required > TextureWidth)
        {
            bandData.Add(0);
            bandData.Add(0);
            bandStart++;
        }

        WriteBand(bandData, horizontal.Length, 2);
        WriteBand(bandData, vertical.Length, 2 + horizontal.Length);

        foreach (int index in horizontal)
            WriteBand(bandData, locations[index] % TextureWidth, locations[index] / TextureWidth);

        foreach (int index in vertical)
            WriteBand(bandData, locations[index] % TextureWidth, locations[index] / TextureWidth);

        Vector4 bounds = new(min.X, min.Y, max.X, max.Y);

        return new SlugGlyph(bounds, advance, bandStart % TextureWidth, bandStart / TextureWidth, true);
    }

    private static void WriteBand(List<ushort> data, int x, int y)
    {
        data.Add(checked((ushort)x));
        data.Add(checked((ushort)y));
    }

    private static ushort[] PadTexture(List<ushort> data, int channels)
    {
        int rowSize = TextureWidth * channels;
        int height = Math.Max(1, (data.Count + rowSize - 1) / rowSize);

        ushort[] result = new ushort[rowSize * height];

        data.CopyTo(result);

        return result;
    }

    private static ushort ToHalf(float value)
    {
        return BitConverter.HalfToUInt16Bits((Half)value);
    }
}