namespace PenForLang.Tools.Cli.Preview;

/// <summary>Подписи на холсте контурами шрифта (метки — по-русски, поэтому нужен шрифт с кириллицей).</summary>
internal sealed class TextPainter(TtfFont font)
{
    /// <summary>Рисует строку с левым краем в <paramref name="x"/> (или по центру) и базовой линией <paramref name="baseline"/>.</summary>
    public void Draw(Canvas canvas, string text, double x, double baseline, double pixelSize, Rgb color, bool center = false)
    {
        double scale = pixelSize / font.UnitsPerEm;
        double pen = center ? x - (Measure(text, pixelSize) / 2) : x;
        foreach (char c in text)
        {
            int glyph = font.GlyphIndex(c);
            var polygons = new List<IReadOnlyList<(double X, double Y)>>();
            foreach (List<(double X, double Y)> contour in font.Contours(glyph))
            {
                polygons.Add([.. contour.Select(p => (pen + (p.X * scale), baseline - (p.Y * scale)))]);
            }

            canvas.Fill(polygons, color);
            pen += font.Advance(glyph) * scale;
        }
    }

    /// <summary>Ширина строки в пикселях.</summary>
    public double Measure(string text, double pixelSize) =>
        text.Sum(c => font.Advance(font.GlyphIndex(c))) * pixelSize / font.UnitsPerEm;
}
