using System.Text.Json;
using System.Text.Json.Serialization;

namespace PenForLang.Core;

/// <summary>
/// Ключ аудиоклипа в <c>AudioCatalog</c> (ARCHITECTURE.md §8.1), например <c>word/cat</c>. Ключ — <b>без суффикса голоса</b>:
/// голос выбирает <c>VoicePolicy</c> в <c>AudioCatalog</c> (ротация по seed или один диктор).
/// </summary>
/// <param name="Value">Текст ключа.</param>
[JsonConverter(typeof(AudioKeyJsonConverter))]
public readonly record struct AudioKey(string Value)
{
    /// <inheritdoc />
    public override string ToString() => Value;
}

/// <summary>Сериализация <see cref="AudioKey"/> строкой.</summary>
public sealed class AudioKeyJsonConverter : JsonConverter<AudioKey>
{
    /// <inheritdoc />
    public override AudioKey Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        new(reader.GetString() ?? throw new JsonException("AudioKey must be a string."));

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, AudioKey value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Value);
}
