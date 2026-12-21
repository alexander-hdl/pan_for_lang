using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PenForLang.Core.Config;

/// <summary>Каноническая запись JSON конфигурации и хеш (ARCHITECTURE.md §3.6, §6.6).</summary>
internal static class ConfigCanonical
{
    /// <summary>Служебные ключи верхнего уровня файла: не числа методики, в снимок и хеш не входят.</summary>
    internal static bool IsReserved(string topLevelName) => topLevelName is "schema" or "version" or "meta";

    /// <summary>Канонический JSON элемента: ключи объектов по <see cref="StringComparer.Ordinal"/>, без пробелов; числа — как в файле.</summary>
    internal static string Write(JsonElement element)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            WriteElement(writer, element);
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>
    /// SHA-256 (hex, нижний регистр) канонического JSON: один объект «ключ → значение», ключи отсортированы по
    /// <see cref="StringComparer.Ordinal"/>. Не зависит от порядка ключей и пробелов в файлах и от комментариев.
    /// </summary>
    internal static string Hash(IEnumerable<KeyValuePair<string, string>> flat)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            foreach ((string path, string raw) in flat.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            {
                writer.WritePropertyName(path);
                writer.WriteRawValue(raw, skipInputValidation: true);
            }

            writer.WriteEndObject();
        }

        return Convert.ToHexStringLower(SHA256.HashData(stream.ToArray()));
    }

    private static void WriteElement(Utf8JsonWriter writer, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (JsonProperty p in element.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(p.Name);
                    WriteElement(writer, p.Value);
                }

                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (JsonElement item in element.EnumerateArray())
                {
                    WriteElement(writer, item);
                }

                writer.WriteEndArray();
                break;
            case JsonValueKind.String:
                writer.WriteStringValue(element.GetString());
                break;
            case JsonValueKind.Number:
                writer.WriteRawValue(element.GetRawText());
                break;
            case JsonValueKind.True:
                writer.WriteBooleanValue(true);
                break;
            case JsonValueKind.False:
                writer.WriteBooleanValue(false);
                break;
            default:
                writer.WriteNullValue();
                break;
        }
    }
}
