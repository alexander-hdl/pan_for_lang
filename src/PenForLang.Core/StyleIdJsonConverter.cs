using System.Text.Json;
using System.Text.Json.Serialization;

namespace PenForLang.Core;

/// <summary>
/// Сериализация <see cref="StyleId"/> строкой (для <c>default</c> — пустая строка). Подключается через
/// <c>JsonSourceGenerationOptions.Converters</c> контекстов DTO, а не атрибутом: тип <see cref="StyleId"/> остаётся как в V0.
/// </summary>
public sealed class StyleIdJsonConverter : JsonConverter<StyleId>
{
    /// <inheritdoc />
    public override StyleId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        string text = reader.GetString() ?? throw new JsonException("StyleId must be a string.");
        return text.Length == 0 ? default : new StyleId(text);
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, StyleId value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Value);
}
