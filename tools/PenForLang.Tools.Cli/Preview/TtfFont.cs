using System.Buffers.Binary;
using System.Text;

namespace PenForLang.Tools.Cli.Preview;

/// <summary>
/// Минимальный читатель контуров TrueType (таблицы glyf/loca/cmap/hmtx) — только для авторинга форм букв по шрифту-подложке.
/// Берётся основной (default) мастер переменного шрифта, подстановки GSUB не применяются. Пакетов не требует.
/// </summary>
internal sealed class TtfFont
{
    private const int MaxCompositeDepth = 6;
    private readonly byte[] _data;
    private readonly Dictionary<string, (int Offset, int Length)> _tables = new(StringComparer.Ordinal);
    private readonly Dictionary<int, int> _cmap = [];
    private readonly int[] _loca;
    private readonly int _numHMetrics;

    private TtfFont(byte[] data)
    {
        _data = data;
        int tableCount = U16(4);
        for (int i = 0; i < tableCount; i++)
        {
            int record = 12 + (i * 16);
            string tag = Encoding.ASCII.GetString(data, record, 4);
            _tables[tag] = (I32(record + 8), I32(record + 12));
        }

        UnitsPerEm = U16(Table("head") + 18);
        bool longLoca = S16(Table("head") + 50) != 0;
        int glyphCount = U16(Table("maxp") + 4);
        _numHMetrics = U16(Table("hhea") + 34);
        int loca = Table("loca");
        _loca = new int[glyphCount + 1];
        for (int i = 0; i <= glyphCount; i++)
        {
            _loca[i] = longLoca ? I32(loca + (i * 4)) : U16(loca + (i * 2)) * 2;
        }

        ReadCmap();
    }

    /// <summary>Единиц шрифта на em.</summary>
    public int UnitsPerEm { get; }

    /// <summary>Читает файл шрифта.</summary>
    public static TtfFont Load(string path) => new(File.ReadAllBytes(path));

    /// <summary>Номер глифа символа или 0.</summary>
    public int GlyphIndex(char c) => _cmap.TryGetValue(c, out int g) ? g : 0;

    /// <summary>Есть ли символ в шрифте.</summary>
    public bool Has(char c) => _cmap.ContainsKey(c);

    /// <summary>Ширина продвижения в единицах шрифта.</summary>
    public double Advance(int glyph)
    {
        int index = Math.Min(glyph, _numHMetrics - 1);
        return U16(Table("hmtx") + (index * 4));
    }

    /// <summary>Контуры глифа (ломаные, единицы шрифта, ось y вверх). Кривые второго порядка разбиты на отрезки.</summary>
    public List<List<(double X, double Y)>> Contours(int glyph) => Contours(glyph, 0);

    /// <summary>Высота строчной «x» по контуру: опора для приведения к линейке x-height.</summary>
    public double MeasureXHeight()
    {
        double top = 0.0;
        foreach (List<(double X, double Y)> contour in Contours(GlyphIndex('x')))
        {
            top = Math.Max(top, contour.Max(p => p.Y));
        }

        return top;
    }

    private List<List<(double X, double Y)>> Contours(int glyph, int depth)
    {
        var result = new List<List<(double X, double Y)>>();
        if (glyph < 0 || glyph >= _loca.Length - 1 || _loca[glyph] == _loca[glyph + 1] || depth > MaxCompositeDepth)
        {
            return result;
        }

        int p = Table("glyf") + _loca[glyph];
        int contourCount = S16(p);
        if (contourCount >= 0)
        {
            ReadSimple(p, contourCount, result);
            return result;
        }

        p += 10;
        bool more = true;
        while (more)
        {
            int flags = U16(p);
            int component = U16(p + 2);
            p += 4;
            double dx;
            double dy;
            if ((flags & 1) != 0)
            {
                dx = S16(p);
                dy = S16(p + 2);
                p += 4;
            }
            else
            {
                dx = (sbyte)_data[p];
                dy = (sbyte)_data[p + 1];
                p += 2;
            }

            if ((flags & 2) == 0)
            {
                dx = 0;
                dy = 0;
            }

            double a = 1, b = 0, c = 0, d = 1;
            if ((flags & 8) != 0)
            {
                a = d = F2Dot14(p);
                p += 2;
            }
            else if ((flags & 0x40) != 0)
            {
                a = F2Dot14(p);
                d = F2Dot14(p + 2);
                p += 4;
            }
            else if ((flags & 0x80) != 0)
            {
                a = F2Dot14(p);
                b = F2Dot14(p + 2);
                c = F2Dot14(p + 4);
                d = F2Dot14(p + 6);
                p += 8;
            }

            foreach (List<(double X, double Y)> contour in Contours(component, depth + 1))
            {
                result.Add([.. contour.Select(pt => ((a * pt.X) + (c * pt.Y) + dx, (b * pt.X) + (d * pt.Y) + dy))]);
            }

            more = (flags & 0x20) != 0;
        }

        return result;
    }

    private void ReadSimple(int p, int contourCount, List<List<(double X, double Y)>> result)
    {
        var ends = new int[contourCount];
        for (int i = 0; i < contourCount; i++)
        {
            ends[i] = U16(p + 10 + (i * 2));
        }

        int pointCount = contourCount == 0 ? 0 : ends[^1] + 1;
        int cursor = p + 10 + (contourCount * 2);
        cursor += 2 + U16(cursor);
        var flags = new byte[pointCount];
        for (int i = 0; i < pointCount;)
        {
            byte f = _data[cursor++];
            flags[i++] = f;
            if ((f & 8) != 0)
            {
                int repeat = _data[cursor++];
                while (repeat-- > 0 && i < pointCount)
                {
                    flags[i++] = f;
                }
            }
        }

        var xs = new double[pointCount];
        var ys = new double[pointCount];
        int value = 0;
        for (int i = 0; i < pointCount; i++)
        {
            if ((flags[i] & 2) != 0)
            {
                int delta = _data[cursor++];
                value += (flags[i] & 16) != 0 ? delta : -delta;
            }
            else if ((flags[i] & 16) == 0)
            {
                value += S16(cursor);
                cursor += 2;
            }

            xs[i] = value;
        }

        value = 0;
        for (int i = 0; i < pointCount; i++)
        {
            if ((flags[i] & 4) != 0)
            {
                int delta = _data[cursor++];
                value += (flags[i] & 32) != 0 ? delta : -delta;
            }
            else if ((flags[i] & 32) == 0)
            {
                value += S16(cursor);
                cursor += 2;
            }

            ys[i] = value;
        }

        int start = 0;
        for (int c = 0; c < contourCount; c++)
        {
            int end = ends[c];
            var raw = new List<(double X, double Y, bool On)>();
            for (int i = start; i <= end; i++)
            {
                raw.Add((xs[i], ys[i], (flags[i] & 1) != 0));
            }

            start = end + 1;
            if (raw.Count >= 2)
            {
                result.Add(FlattenQuadratic(raw));
            }
        }
    }

    private static List<(double X, double Y)> FlattenQuadratic(List<(double X, double Y, bool On)> raw)
    {
        // Между двумя подряд внеконтурными точками стоит неявная оконтурная в середине.
        var pts = new List<(double X, double Y, bool On)>();
        for (int i = 0; i < raw.Count; i++)
        {
            (double X, double Y, bool On) cur = raw[i];
            (double X, double Y, bool On) next = raw[(i + 1) % raw.Count];
            pts.Add(cur);
            if (!cur.On && !next.On)
            {
                pts.Add(((cur.X + next.X) / 2, (cur.Y + next.Y) / 2, true));
            }
        }

        int first = pts.FindIndex(q => q.On);
        if (first < 0)
        {
            return [];
        }

        pts = [.. pts.Skip(first), .. pts.Take(first)];
        var outline = new List<(double X, double Y)> { (pts[0].X, pts[0].Y) };
        for (int i = 1; i <= pts.Count; i++)
        {
            (double X, double Y, bool On) q = pts[i % pts.Count];
            if (q.On)
            {
                outline.Add((q.X, q.Y));
                continue;
            }

            (double X, double Y, bool On) end = pts[(i + 1) % pts.Count];
            (double X, double Y) start = outline[^1];
            const int Steps = 10;
            for (int s = 1; s <= Steps; s++)
            {
                double t = (double)s / Steps;
                double u = 1 - t;
                outline.Add(((u * u * start.X) + (2 * u * t * q.X) + (t * t * end.X), (u * u * start.Y) + (2 * u * t * q.Y) + (t * t * end.Y)));
            }

            i++;
        }

        return outline;
    }

    private void ReadCmap()
    {
        int cmap = Table("cmap");
        int count = U16(cmap + 2);
        int best = -1;
        for (int i = 0; i < count; i++)
        {
            int platform = U16(cmap + 4 + (i * 8));
            int encoding = U16(cmap + 6 + (i * 8));
            int offset = cmap + I32(cmap + 8 + (i * 8));
            int format = U16(offset);
            if (format == 12 || (format == 4 && best < 0 && (platform == 3 || platform == 0)))
            {
                best = offset;
                if (format == 12)
                {
                    break;
                }
            }

            _ = encoding;
        }

        if (best < 0)
        {
            throw new InvalidDataException("The font has no usable cmap (format 4 or 12).");
        }

        if (U16(best) == 12)
        {
            int groups = I32(best + 12);
            for (int g = 0; g < groups; g++)
            {
                int at = best + 16 + (g * 12);
                int startCode = I32(at);
                int endCode = I32(at + 4);
                int startGlyph = I32(at + 8);
                for (int c = startCode; c <= endCode && c < 0x3000; c++)
                {
                    _cmap[c] = startGlyph + (c - startCode);
                }
            }

            return;
        }

        int segX2 = U16(best + 6);
        int endAt = best + 14;
        int startAt = endAt + segX2 + 2;
        int deltaAt = startAt + segX2;
        int rangeAt = deltaAt + segX2;
        for (int s = 0; s < segX2 / 2; s++)
        {
            int end = U16(endAt + (s * 2));
            int start = U16(startAt + (s * 2));
            int delta = S16(deltaAt + (s * 2));
            int range = U16(rangeAt + (s * 2));
            for (int c = start; c <= end && c < 0xFFFF; c++)
            {
                int glyph;
                if (range == 0)
                {
                    glyph = (c + delta) & 0xFFFF;
                }
                else
                {
                    int at = rangeAt + (s * 2) + range + ((c - start) * 2);
                    int g = U16(at);
                    glyph = g == 0 ? 0 : (g + delta) & 0xFFFF;
                }

                if (glyph != 0)
                {
                    _cmap[c] = glyph;
                }
            }
        }
    }

    private int Table(string tag) =>
        _tables.TryGetValue(tag, out (int Offset, int Length) t) ? t.Offset : throw new InvalidDataException($"The font has no '{tag}' table.");

    private int U16(int at) => BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(at, 2));

    private int S16(int at) => BinaryPrimitives.ReadInt16BigEndian(_data.AsSpan(at, 2));

    private int I32(int at) => BinaryPrimitives.ReadInt32BigEndian(_data.AsSpan(at, 4));

    private double F2Dot14(int at) => S16(at) / 16384.0;
}
