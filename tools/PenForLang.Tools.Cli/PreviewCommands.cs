using System.CommandLine;
using PenForLang.Core.Geometry;
using PenForLang.Glyphs;
using PenForLang.Glyphs.Loading;
using PenForLang.Tools.Cli.Preview;

namespace PenForLang.Tools.Cli;

/// <summary>
/// Команда <c>pfl preview</c>: PNG-листы для авторинга и показа владельцу (R2). Только рендер в файл, без окон.
/// <c>letters</c> — траектории глифов поверх серого контура буквы из шрифта-подложки, приведённого к линейкам стиля;
/// <c>words</c> — слова, собранные из глифов с соединениями.
/// </summary>
public static class PreviewCommands
{
    private const string DefaultFont = "tools/assets/fonts/playwrite-us-trad/PlaywriteUSTrad-wght.ttf";
    private const string DefaultLabelFont = @"C:\Windows\Fonts\arial.ttf";
    private const string DefaultShift = "s=-0.45";
    private const string DefaultLetters = "aitnds";
    private const string DefaultWords = "at,it,in,an,tin,tan,sit,sad,dad,did,and,ant,ants,sand,stand";

    private static readonly Rgb Ink = new(24, 72, 190);
    private static readonly Rgb Deferred = new(205, 40, 40);
    private static readonly Rgb Grey = new(150, 150, 150);
    private static readonly Rgb Underlay = new(205, 205, 205);
    private static readonly Rgb TextColor = new(40, 40, 40);

    /// <summary>Создаёт команду <c>preview</c>.</summary>
    public static Command CreatePreviewCommand()
    {
        var kind = new Argument<string>("kind") { Description = "'letters' (glyphs over the font underlay) or 'words' (words assembled from glyphs with joins)." };
        var style = new Argument<string>("style") { Description = "Style package directory or style id." };
        var output = new Option<string>("--output", "-o") { Description = "Output PNG file.", Required = true };
        var letters = new Option<string>("--letters") { Description = "Letters for 'letters'.", DefaultValueFactory = _ => DefaultLetters };
        var words = new Option<string>("--words") { Description = "Comma-separated words for 'words'.", DefaultValueFactory = _ => DefaultWords };
        var perRow = new Option<int>("--per-row") { Description = "Words per row.", DefaultValueFactory = _ => 3 };
        var font = new Option<string>("--font") { Description = "Underlay font (authoring only).", DefaultValueFactory = _ => DefaultFont };
        var labelFont = new Option<string>("--label-font") { Description = "Font for captions (needs Cyrillic).", DefaultValueFactory = _ => DefaultLabelFont };
        var shift = new Option<string>("--underlay-shift") { Description = "Per-letter horizontal shift of the underlay in x-heights, e.g. 's=0.3,n=-0.1' (to match bodies, not left edges).", DefaultValueFactory = _ => DefaultShift };
        var content = new Option<string?>("--content") { Description = "Content root with styles/." };

        var command = new Command("preview", "Render a PNG sheet: 'letters' (glyph trajectories over the underlay font contour) or 'words' (words from glyphs with joins).");
        command.Arguments.Add(kind);
        command.Arguments.Add(style);
        foreach (Option option in new Option[] { output, letters, words, perRow, font, labelFont, shift, content })
        {
            command.Options.Add(option);
        }

        command.SetAction(parse =>
        {
            TextWriter error = parse.InvocationConfiguration.Error;
            if (!StyleCommands.TryOpenPackage(parse.GetRequiredValue(style), parse.GetValue(content), error, out DirectoryContentSource? source, out string? directory))
            {
                return StyleCommands.ExitUsage;
            }

            StyleLoadResult loaded = StyleLoader.Load(source, directory);
            if (loaded.Pack is not { } pack)
            {
                error.WriteLine("error: the style package is invalid; run 'pfl validate'.");
                return StyleCommands.ExitInvalid;
            }

            string labelPath = parse.GetRequiredValue(labelFont);
            string underlayPath = parse.GetRequiredValue(font);
            if (!File.Exists(labelPath) && File.Exists(underlayPath))
            {
                labelPath = underlayPath;
            }

            if (!File.Exists(labelPath))
            {
                error.WriteLine($"error: caption font '{labelPath}' not found.");
                return StyleCommands.ExitUsage;
            }

            var painter = new TextPainter(TtfFont.Load(labelPath));
            string outputFile = parse.GetRequiredValue(output);
            Canvas canvas;
            switch (parse.GetRequiredValue(kind))
            {
                case "letters":
                    if (!File.Exists(underlayPath))
                    {
                        error.WriteLine($"error: underlay font '{underlayPath}' not found.");
                        return StyleCommands.ExitUsage;
                    }

                    canvas = DrawLetters(pack, parse.GetRequiredValue(letters), TtfFont.Load(underlayPath), painter, ParseShifts(parse.GetRequiredValue(shift)));
                    break;
                case "words":
                    canvas = DrawWords(pack, parse.GetRequiredValue(words).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), Math.Max(1, parse.GetValue(perRow)), painter);
                    break;
                default:
                    error.WriteLine("error: kind must be 'letters' or 'words'.");
                    return StyleCommands.ExitUsage;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputFile))!);
            canvas.SavePng(outputFile);
            parse.InvocationConfiguration.Output.WriteLine($"wrote {outputFile} ({canvas.Width}x{canvas.Height})");
            return StyleCommands.ExitOk;
        });
        return command;
    }

    private static Dictionary<char, double> ParseShifts(string text)
    {
        var result = new Dictionary<char, double>();
        foreach (string part in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] pair = part.Split('=');
            if (pair.Length == 2 && pair[0].Length == 1 && double.TryParse(pair[1], System.Globalization.CultureInfo.InvariantCulture, out double value))
            {
                result[pair[0][0]] = value;
            }
        }

        return result;
    }

    private static Canvas DrawLetters(StylePack pack, string letters, TtfFont underlay, TextPainter text, Dictionary<char, double> shifts)
    {
        const double S = 170.0; // пикселей на x-height
        const double MinU = -1.0;
        const double MaxU = 2.3;
        const double TopV = 2.25;
        const double BottomV = -0.55;
        const int Columns = 3;
        double cellW = (MaxU - MinU) * S;
        double cellH = ((TopV - BottomV) * S) + 110;
        int rows = (letters.Length + Columns - 1) / Columns;
        var canvas = new Canvas((int)(cellW * Columns) + 20, (int)(cellH * rows) + 70, Rgb.White);
        text.Draw(canvas, "Буквы блока 1: серое — контур шрифта-подложки Playwrite US Trad, синее — траектория пера (цифры — порядок, треугольники — направление)", 20, 34, 22, TextColor);
        double xFont = underlay.MeasureXHeight();
        StyleManifest style = pack.Manifest;

        for (int index = 0; index < letters.Length; index++)
        {
            pack.TryGetGlyph(letters[index].ToString(), "default", out Glyph? maybeGlyph);
            double ox = 10 + ((index % Columns) * cellW) - (MinU * S);
            double oy = 60 + ((index / Columns) * cellH) + (TopV * S);
            (double X, double Y) P(Vec2 v) => (ox + (v.X * S), oy - (v.Y * S));
            DrawGuides(canvas, style, ox, oy, S, MinU, MaxU, TopV, BottomV);

            // Подложка: масштаб по x-height, левый край чернил — по левому краю тела глифа.
            double bodyMinU = maybeGlyph is null ? 0.0 : maybeGlyph.Strokes.Min(s => s.Path.GetBounds().Min.X);
            int g = underlay.GlyphIndex(letters[index]);
            List<List<(double X, double Y)>> contours = underlay.Contours(g);
            double fontMin = contours.Count == 0 ? 0.0 : contours.Min(c => c.Min(p => p.X));
            double k = 1.0 / xFont;
            var polygons = new List<IReadOnlyList<(double X, double Y)>>();
            foreach (List<(double X, double Y)> contour in contours)
            {
                polygons.Add([.. contour.Select(p => (ox + ((((p.X - fontMin) * k) + bodyMinU + shifts.GetValueOrDefault(letters[index])) * S), oy - (p.Y * k * S)))]);
            }

            canvas.Fill(polygons, Underlay);
            if (maybeGlyph is not { } glyph)
            {
                // Формы ещё нет (авторинг): показываем только подложку.
                text.Draw(canvas, $"{letters[index]}: глифа нет, только подложка", ox + (MinU * S) + 8, oy - (BottomV * S) + 30, 20, TextColor);
                continue;
            }

            // Вход/выход и соединения.
            if (glyph.LeadIn is { } lead)
            {
                canvas.Polyline([.. lead.Flatten(0.003).Select(P)], 4, Grey, dashed: true);
                canvas.Disc(P(lead.Start), 7, new Rgb(30, 150, 60));
            }

            if (glyph.LeadOut is { } leadOut)
            {
                canvas.Polyline([.. leadOut.Flatten(0.003).Select(P)], 4, Grey, dashed: true);
            }

            foreach (PenStroke pen in glyph.PenStrokes)
            {
                Rgb color = pen.IsDeferred ? Deferred : Ink;
                Vec2[] flat = pen.Path.Flatten(0.002);
                if (flat.Length == 1 || pen.Path.Length < 0.05)
                {
                    canvas.Disc(P(pen.Path.Start), 8, color);
                }
                else
                {
                    canvas.Polyline([.. flat.Select(P)], 6, color);
                }
            }

            canvas.Disc(P(glyph.Entry.Point), 6, new Rgb(235, 140, 20));
            canvas.Disc(P(glyph.Exit.Point), 6, new Rgb(130, 50, 170));
            foreach (AnimationArrow arrow in glyph.Animation.Arrows)
            {
                PenStroke? pen = glyph.FindPenStroke(arrow.StrokeId);
                if (pen is not null)
                {
                    DrawArrow(canvas, P(pen.Path.PointAtFraction(arrow.T)), pen.Path.TangentAtFraction(arrow.T), pen.IsDeferred ? Deferred : Ink);
                }
            }

            foreach (AnimationNumber number in glyph.Animation.Numbers)
            {
                PenStroke? pen = glyph.FindPenStroke(number.StrokeId);
                if (pen is null)
                {
                    continue;
                }

                (double X, double Y) c = P(number.At);
                canvas.Disc(c, 13, Rgb.White);
                canvas.Ring(c, 13, 2.5, pen.IsDeferred ? Deferred : Ink);
                text.Draw(canvas, pen.Number.ToString(System.Globalization.CultureInfo.InvariantCulture), c.X, c.Y + 7, 20, pen.IsDeferred ? Deferred : Ink, center: true);
            }

            string caption = $"{glyph.Symbol}: штрихов {glyph.PenStrokes.Length}, вход {glyph.Entry.Class.ToWireName()}, выход {glyph.Exit.Class.ToWireName()}";
            text.Draw(canvas, caption, ox + (MinU * S) + 8, oy - (BottomV * S) + 30, 20, TextColor);
            text.Draw(canvas, "оранж. — вход, фиол. — выход, зел. — старт, пунктир — подвод/хвост", ox + (MinU * S) + 8, oy - (BottomV * S) + 56, 15, Grey);
        }

        return canvas;
    }

    private static Canvas DrawWords(StylePack pack, string[] words, int perRow, TextPainter text)
    {
        const double S = 100.0;
        const double Gap = 1.1;
        const double TopV = 2.25;
        const double BottomV = -0.5;
        var templates = words.Select(w => WordTemplateBuilder.Build(pack, w)).ToArray();
        double rowW = 0;
        for (int start = 0; start < templates.Length; start += perRow)
        {
            rowW = Math.Max(rowW, templates.Skip(start).Take(perRow).Sum(t => t.Advance + 1.9 + Gap));
        }

        double rowH = ((TopV - BottomV) * S) + 36;
        int rows = (templates.Length + perRow - 1) / perRow;
        int width = (int)(rowW * S) + 40;
        var canvas = new Canvas(width, (int)(rowH * rows) + 60, Rgb.White);
        text.Draw(canvas, "Слова блока 1 из глифов с соединениями (образец для ребёнка; оранжевый — соединение вынесено в отдельный цвет)", 20, 34, 20, TextColor);
        StyleManifest style = pack.Manifest;
        for (int row = 0; row < rows; row++)
        {
            double oy = 60 + (row * rowH) + (TopV * S) + 30;
            DrawGuides(canvas, style, 20, oy, S, 0, (width - 40) / S, TopV, BottomV);
            double u = 0.9;
            foreach (WordTemplate word in templates.Skip(row * perRow).Take(perRow))
            {
                double ox = 20 + (u * S);
                (double X, double Y) P(Vec2 v) => (ox + (v.X * S), oy - (v.Y * S));
                foreach (WordPenStroke pen in word.PenStrokes)
                {
                    foreach (WordPart part in pen.Parts)
                    {
                        Rgb color = part.Kind switch
                        {
                            WordPartKind.Join => new Rgb(225, 110, 10),
                            WordPartKind.LeadIn or WordPartKind.LeadOut => new Rgb(120, 150, 215),
                            _ => Ink,
                        };
                        canvas.Polyline([.. part.Path.Flatten(0.002).Select(P)], 7, color);
                    }
                }

                foreach (WordDeferred deferred in word.Deferred)
                {
                    Vec2[] flat = deferred.Path.Flatten(0.002);
                    if (deferred.Kind == DeferredKind.Dot)
                    {
                        canvas.Disc(P(deferred.Path.PointAtFraction(0.5)), 6.5, Ink);
                    }
                    else
                    {
                        canvas.Polyline([.. flat.Select(P)], 7, Ink);
                    }
                }

                text.Draw(canvas, word.Text, ox - (0.9 * S) + 10, oy - (TopV * S) + 12, 18, Grey);
                u += word.Advance + 1.9 + Gap;
            }
        }

        return canvas;
    }

    private static void DrawGuides(Canvas canvas, StyleManifest style, double ox, double oy, double s, double minU, double maxU, double topV, double bottomV)
    {
        // Наклонные направляющие каждые 0.5 x-height.
        double tan = Math.Tan(style.SlantDeg.GetValueOrDefault(20.0) * Math.PI / 180.0);
        for (double u = minU - (topV * tan); u <= maxU; u += 0.5)
        {
            canvas.Line((ox + (u * s), oy - (bottomV * s)), (ox + ((u + ((topV - bottomV) * tan)) * s), oy - (topV * s)), 1, new Rgb(235, 235, 245));
        }

        void H(double v, Rgb color, double w) => canvas.Line((ox + (minU * s), oy - (v * s)), (ox + (maxU * s), oy - (v * s)), w, color);
        H(style.Lines.Ascender, new Rgb(190, 205, 230), 2);
        H(style.Lines.XHeight, new Rgb(235, 170, 170), 2);
        H(style.Lines.Baseline, new Rgb(60, 60, 60), 2.5);
    }

    private static void DrawArrow(Canvas canvas, (double X, double Y) at, Vec2 tangent, Rgb color)
    {
        double dx = tangent.X;
        double dy = -tangent.Y;
        double nx = -dy;
        double ny = dx;
        const double L = 13;
        const double W = 8;
        canvas.Fill([[(at.X + (dx * L), at.Y + (dy * L)), (at.X - (dx * L / 2) + (nx * W), at.Y - (dy * L / 2) + (ny * W)), (at.X - (dx * L / 2) - (nx * W), at.Y - (dy * L / 2) - (ny * W))]], color);
    }
}
