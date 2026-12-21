namespace PenForLang.Tools.Cli.Preview;

/// <summary>Цвет RGB 0..255.</summary>
internal readonly record struct Rgb(byte R, byte G, byte B)
{
    public static Rgb White => new(255, 255, 255);
}

/// <summary>
/// Растровый холст с гладкими краями (подвыборка 4 по вертикали и точное покрытие по горизонтали) и запись PNG без пакетов.
/// Рисует только в память/файл — окон и снимков экрана нет.
/// </summary>
internal sealed class Canvas
{
    private const int SubRows = 4;
    private readonly float[] _pixels;

    public Canvas(int width, int height, Rgb background)
    {
        Width = width;
        Height = height;
        _pixels = new float[width * height * 3];
        for (int i = 0; i < width * height; i++)
        {
            _pixels[(i * 3) + 0] = background.R;
            _pixels[(i * 3) + 1] = background.G;
            _pixels[(i * 3) + 2] = background.B;
        }
    }

    public int Width { get; }

    public int Height { get; }

    /// <summary>Заливка набора контуров по правилу ненулевой обмотки (дыры шрифта — встречным обходом).</summary>
    public void Fill(IReadOnlyList<IReadOnlyList<(double X, double Y)>> polygons, Rgb color, double alpha = 1.0)
    {
        double minY = double.MaxValue;
        double maxY = double.MinValue;
        foreach (IReadOnlyList<(double X, double Y)> poly in polygons)
        {
            foreach ((double _, double y) in poly)
            {
                minY = Math.Min(minY, y);
                maxY = Math.Max(maxY, y);
            }
        }

        if (minY > maxY)
        {
            return;
        }

        int row0 = Math.Max(0, (int)Math.Floor(minY));
        int row1 = Math.Min(Height - 1, (int)Math.Ceiling(maxY));
        var coverage = new float[Width];
        var crossings = new List<(double X, int Dir)>();
        for (int row = row0; row <= row1; row++)
        {
            Array.Clear(coverage);
            bool any = false;
            for (int sub = 0; sub < SubRows; sub++)
            {
                double y = row + ((sub + 0.5) / SubRows);
                crossings.Clear();
                foreach (IReadOnlyList<(double X, double Y)> poly in polygons)
                {
                    for (int i = 0; i < poly.Count; i++)
                    {
                        (double X, double Y) a = poly[i];
                        (double X, double Y) b = poly[(i + 1) % poly.Count];
                        if ((a.Y <= y && b.Y > y) || (b.Y <= y && a.Y > y))
                        {
                            double x = a.X + ((y - a.Y) / (b.Y - a.Y) * (b.X - a.X));
                            crossings.Add((x, b.Y > a.Y ? 1 : -1));
                        }
                    }
                }

                if (crossings.Count < 2)
                {
                    continue;
                }

                crossings.Sort((p, q) => p.X.CompareTo(q.X));
                int winding = 0;
                for (int k = 0; k + 1 < crossings.Count; k++)
                {
                    winding += crossings[k].Dir;
                    if (winding != 0)
                    {
                        AddSpan(coverage, crossings[k].X, crossings[k + 1].X);
                        any = true;
                    }
                }
            }

            if (!any)
            {
                continue;
            }

            for (int x = 0; x < Width; x++)
            {
                float c = coverage[x] / SubRows * (float)alpha;
                if (c > 0f)
                {
                    int at = ((row * Width) + x) * 3;
                    _pixels[at + 0] += (color.R - _pixels[at + 0]) * c;
                    _pixels[at + 1] += (color.G - _pixels[at + 1]) * c;
                    _pixels[at + 2] += (color.B - _pixels[at + 2]) * c;
                }
            }
        }
    }

    /// <summary>Отрезок толщины <paramref name="width"/> с круглыми концами.</summary>
    public void Line((double X, double Y) a, (double X, double Y) b, double width, Rgb color, double alpha = 1.0)
    {
        double dx = b.X - a.X;
        double dy = b.Y - a.Y;
        double len = Math.Sqrt((dx * dx) + (dy * dy));
        if (len < 1e-9)
        {
            Disc(a, width / 2, color, alpha);
            return;
        }

        double nx = -dy / len * width / 2;
        double ny = dx / len * width / 2;
        Fill([[(a.X + nx, a.Y + ny), (b.X + nx, b.Y + ny), (b.X - nx, b.Y - ny), (a.X - nx, a.Y - ny)]], color, alpha);
    }

    /// <summary>Ломаная заданной толщины: сплошным штрихом (одним проходом, без накопления прозрачности).</summary>
    public void Polyline(IReadOnlyList<(double X, double Y)> points, double width, Rgb color, bool dashed = false)
    {
        var polys = new List<IReadOnlyList<(double X, double Y)>>();
        double run = 0.0;
        for (int i = 0; i + 1 < points.Count; i++)
        {
            (double X, double Y) a = points[i];
            (double X, double Y) b = points[i + 1];
            double dx = b.X - a.X;
            double dy = b.Y - a.Y;
            double len = Math.Sqrt((dx * dx) + (dy * dy));
            bool draw = !dashed || ((int)(run / (width * 3)) % 2 == 0);
            run += len;
            if (len < 1e-9 || !draw)
            {
                continue;
            }

            double nx = -dy / len * width / 2;
            double ny = dx / len * width / 2;
            // Каждый отрезок — отдельный контур с одинаковым обходом, чтобы ненулевая обмотка слила перекрытия.
            polys.Add([(a.X + nx, a.Y + ny), (b.X + nx, b.Y + ny), (b.X - nx, b.Y - ny), (a.X - nx, a.Y - ny)]);
            if (!dashed)
            {
                polys.Add(Circle(a, width / 2));
            }
        }

        if (!dashed && points.Count > 0)
        {
            polys.Add(Circle(points[^1], width / 2));
        }

        FillNormalized(polys, color);
    }

    public void Disc((double X, double Y) center, double radius, Rgb color, double alpha = 1.0) =>
        Fill([Circle(center, radius)], color, alpha);

    public void Ring((double X, double Y) center, double radius, double width, Rgb color)
    {
        var pts = Circle(center, radius).ToList();
        pts.Add(pts[0]);
        Polyline(pts, width, color);
    }

    /// <summary>Сохраняет PNG (8 бит RGB).</summary>
    public void SavePng(string path)
    {
        var raw = new byte[(Width * 3 + 1) * Height];
        for (int y = 0; y < Height; y++)
        {
            int row = y * ((Width * 3) + 1);
            for (int x = 0; x < Width * 3; x++)
            {
                raw[row + 1 + x] = (byte)Math.Clamp((int)Math.Round(_pixels[(y * Width * 3) + x]), 0, 255);
            }
        }

        using var compressed = new MemoryStream();
        using (var z = new System.IO.Compression.ZLibStream(compressed, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
        {
            z.Write(raw);
        }

        using var file = new FileStream(path, FileMode.Create, FileAccess.Write);
        file.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(0), Width);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), Height);
        header[8] = 8;
        header[9] = 2;
        WriteChunk(file, "IHDR", header);
        WriteChunk(file, "IDAT", compressed.ToArray());
        WriteChunk(file, "IEND", []);
    }

    private static void AddSpan(float[] coverage, double x0, double x1)
    {
        if (x1 <= 0 || x0 >= coverage.Length)
        {
            return;
        }

        x0 = Math.Max(0, x0);
        x1 = Math.Min(coverage.Length, x1);
        int i0 = (int)x0;
        int i1 = (int)x1;
        if (i0 == i1)
        {
            coverage[i0] += (float)(x1 - x0);
            return;
        }

        coverage[i0] += (float)(i0 + 1 - x0);
        for (int i = i0 + 1; i < i1; i++)
        {
            coverage[i] += 1f;
        }

        if (i1 < coverage.Length)
        {
            coverage[i1] += (float)(x1 - i1);
        }
    }

    private static List<(double X, double Y)> Circle((double X, double Y) c, double r)
    {
        const int N = 24;
        var pts = new List<(double X, double Y)>(N);
        for (int i = 0; i < N; i++)
        {
            double a = i * 2 * Math.PI / N;
            pts.Add((c.X + (r * Math.Cos(a)), c.Y + (r * Math.Sin(a))));
        }

        return pts;
    }

    private void FillNormalized(List<IReadOnlyList<(double X, double Y)>> polys, Rgb color)
    {
        // Приводим все контуры к одному обходу (положительная площадь), иначе встречные обходы вычли бы друг друга.
        var fixedPolys = new List<IReadOnlyList<(double X, double Y)>>(polys.Count);
        foreach (IReadOnlyList<(double X, double Y)> poly in polys)
        {
            double area = 0;
            for (int i = 0; i < poly.Count; i++)
            {
                (double X, double Y) a = poly[i];
                (double X, double Y) b = poly[(i + 1) % poly.Count];
                area += (a.X * b.Y) - (b.X * a.Y);
            }

            fixedPolys.Add(area < 0 ? [.. poly.Reverse()] : poly);
        }

        Fill(fixedPolys, color);
    }

    private static void WriteChunk(Stream stream, string type, byte[] data)
    {
        var length = new byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
        stream.Write(length);
        byte[] typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
        stream.Write(typeBytes);
        stream.Write(data);
        uint crc = Crc32(typeBytes, data);
        var crcBytes = new byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(crcBytes, crc);
        stream.Write(crcBytes);
    }

    private static uint Crc32(byte[] a, byte[] b)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte value in a.Concat(b))
        {
            crc ^= value;
            for (int k = 0; k < 8; k++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
            }
        }

        return ~crc;
    }
}
