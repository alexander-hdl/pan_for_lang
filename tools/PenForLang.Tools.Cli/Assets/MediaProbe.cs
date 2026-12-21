using System.Buffers.Binary;

namespace PenForLang.Tools.Cli.Assets;

/// <summary>Сигнатуры и заголовки файлов: размер PNG/JPEG и длительность WAV читаются вручную, без пакетов.</summary>
public static class MediaProbe
{
    /// <summary>Распознаёт формат по сигнатуре (первые байты); <c>null</c> — формат неизвестен.</summary>
    public static string? DetectFormat(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 8 && data[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
        {
            return "png";
        }

        if (data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF)
        {
            return "jpeg";
        }

        if (data.Length >= 12 && data[..4].SequenceEqual("RIFF"u8) && data[8..12].SequenceEqual("WAVE"u8))
        {
            return "wav";
        }

        if (data.Length >= 4 && data[..4].SequenceEqual("OggS"u8))
        {
            return "ogg";
        }

        if (data.Length >= 3 && data[..3].SequenceEqual("ID3"u8))
        {
            return "mp3";
        }

        if (data.Length >= 2 && data[0] == 0xFF && (data[1] & 0xE0) == 0xE0)
        {
            return "mp3";
        }

        return null;
    }

    /// <summary>Формат, который обещает расширение файла (без точки, любой регистр); <c>null</c> — расширение незнакомо.</summary>
    public static string? FormatOfExtension(string extension) => extension.ToLowerInvariant() switch
    {
        "png" => "png",
        "jpg" or "jpeg" => "jpeg",
        "wav" => "wav",
        "mp3" => "mp3",
        "ogg" => "ogg",
        _ => null,
    };

    /// <summary>Размер PNG из заголовка IHDR.</summary>
    public static bool TryReadPngSize(ReadOnlySpan<byte> data, out int width, out int height)
    {
        width = height = 0;
        if (data.Length < 24 || !data[12..16].SequenceEqual("IHDR"u8))
        {
            return false;
        }

        width = (int)BinaryPrimitives.ReadUInt32BigEndian(data[16..20]);
        height = (int)BinaryPrimitives.ReadUInt32BigEndian(data[20..24]);
        return width > 0 && height > 0;
    }

    /// <summary>Размер JPEG из первого маркера SOFn.</summary>
    public static bool TryReadJpegSize(ReadOnlySpan<byte> data, out int width, out int height)
    {
        width = height = 0;
        int i = 2;
        while (i + 4 <= data.Length)
        {
            if (data[i] != 0xFF)
            {
                return false;
            }

            byte marker = data[i + 1];
            if (marker == 0xFF)
            {
                i++;
                continue;
            }

            if (marker is 0x01 or (>= 0xD0 and <= 0xD8))
            {
                i += 2;
                continue;
            }

            int length = BinaryPrimitives.ReadUInt16BigEndian(data[(i + 2)..]);
            bool sof = marker is >= 0xC0 and <= 0xCF && marker is not (0xC4 or 0xC8 or 0xCC);
            if (sof)
            {
                if (i + 9 > data.Length)
                {
                    return false;
                }

                height = BinaryPrimitives.ReadUInt16BigEndian(data[(i + 5)..]);
                width = BinaryPrimitives.ReadUInt16BigEndian(data[(i + 7)..]);
                return width > 0 && height > 0;
            }

            if (length < 2)
            {
                return false;
            }

            i += 2 + length;
        }

        return false;
    }

    /// <summary>Длительность WAV по заголовку (данные ÷ байт в секунду), мс. Размер блока данных ограничивается длиной файла.</summary>
    public static bool TryReadWavDurationMs(ReadOnlySpan<byte> data, out int durationMs)
    {
        durationMs = 0;
        if (data.Length < 12)
        {
            return false;
        }

        int position = 12;
        uint byteRate = 0;
        while (position + 8 <= data.Length)
        {
            ReadOnlySpan<byte> id = data.Slice(position, 4);
            long size = BinaryPrimitives.ReadUInt32LittleEndian(data[(position + 4)..]);
            int body = position + 8;
            if (id.SequenceEqual("fmt "u8))
            {
                if (size < 16 || body + 16 > data.Length)
                {
                    return false;
                }

                byteRate = BinaryPrimitives.ReadUInt32LittleEndian(data[(body + 8)..]);
            }
            else if (id.SequenceEqual("data"u8))
            {
                if (byteRate == 0)
                {
                    return false;
                }

                long available = Math.Min(size, data.Length - body);
                durationMs = (int)Math.Min(int.MaxValue, available * 1000L / byteRate);
                return true;
            }

            position = (int)Math.Min(int.MaxValue, body + size + (size & 1));
        }

        return false;
    }
}
